#!/usr/bin/env python3
"""Reference implementation of the Typeleaf mobile protocol, version 1 (docs/mobile-protocol.md), and its test vectors.

    python3 Tools/MobileProtocol/reference.py           # check, then write docs/mobile-protocol-vectors.json
    python3 Tools/MobileProtocol/reference.py --check   # check only (the vectors file must match what it would write)

It is the yardstick for the C# (PC) and Kotlin (phone) implementations: both must reproduce every vector. Written for
clarity, not speed; the P-256 arithmetic here is not constant-time and is not for production. Needs `cryptography` and
`argon2-cffi`.
"""
import base64
import hashlib
import hmac
import io
import json
import os
import re
import struct
import sys
import unicodedata
import zipfile

from argon2.low_level import Type, hash_secret_raw
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.kdf.hkdf import HKDF

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
VECTORS = os.path.join(ROOT, "docs", "mobile-protocol-vectors.json")

# ---------------------------------------------------------------------------------------------------------- encodings


def b64u(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")


def unb64u(text: str) -> bytes:
    return base64.urlsafe_b64decode(text + "=" * (-len(text) % 4))


def id_text(raw: bytes) -> str:
    """A 16-byte id as 26 lowercase base32 letters and digits, no padding: safe as a file name on any storage."""
    assert len(raw) == 16
    return base64.b32encode(raw).decode("ascii").rstrip("=").lower()


def id_bytes(text: str) -> bytes:
    raw = base64.b32decode(text.upper() + "=" * (-len(text) % 8))
    assert len(raw) == 16 and id_text(raw) == text, "not a canonical id"
    return raw


def compact_json(obj) -> bytes:
    return json.dumps(obj, ensure_ascii=False, separators=(",", ":"), sort_keys=True).encode("utf-8")


def hkdf(ikm: bytes, salt, info: bytes, length: int) -> bytes:
    return HKDF(algorithm=hashes.SHA256(), length=length, salt=salt, info=info).derive(ikm)


# ---------------------------------------------------------------------------------------------- encrypted objects (§4)

MAGIC = b"TLM1"
FORMAT_VERSION = 1
TYPES = {"package": 1, "command": 2, "device": 3, "key-update": 4}
TYPE_NAMES = {v: k for k, v in TYPES.items()}
HEADER_LEN = 4 + 1 + 1 + 16 + 16 + 16          # the bytes bound as associated data
PREFIX_LEN = HEADER_LEN + 16 + 12               # plus salt and nonce


def object_subkey(content_key: bytes, salt: bytes, type_code: int) -> bytes:
    return hkdf(content_key, salt, b"typeleaf-mobile/1 object" + bytes([type_code]), 32)


def seal_object(type_name, inbox, object_id, key_id, content_key, salt, nonce, plaintext) -> bytes:
    type_code = TYPES[type_name]
    header = MAGIC + bytes([FORMAT_VERSION, type_code]) + inbox + object_id + key_id
    assert len(header) == HEADER_LEN and len(salt) == 16 and len(nonce) == 12 and len(content_key) == 32
    ct = AESGCM(object_subkey(content_key, salt, type_code)).encrypt(nonce, plaintext, header)
    return header + salt + nonce + ct


class Rejected(Exception):
    pass


def open_object(blob: bytes, keys: dict, expect_inbox: bytes, expect_id: bytes = None):
    """keys: key id -> content key. Returns (type name, object id, key id, plaintext); raises Rejected otherwise."""
    if len(blob) < PREFIX_LEN + 16 or blob[:4] != MAGIC:
        raise Rejected("not an object")
    if blob[4] != FORMAT_VERSION:
        raise Rejected("format version %d: update the app" % blob[4])
    type_code = blob[5]
    if type_code not in TYPE_NAMES:
        raise Rejected("unknown type %d" % type_code)
    inbox, object_id, key_id = blob[6:22], blob[22:38], blob[38:54]
    if inbox != expect_inbox or (expect_id is not None and object_id != expect_id):
        raise Rejected("object belongs elsewhere")
    if key_id not in keys:
        raise Rejected("no such key")
    salt, nonce = blob[54:70], blob[70:82]
    try:
        plaintext = AESGCM(object_subkey(keys[key_id], salt, type_code)).decrypt(nonce, blob[82:], blob[:HEADER_LEN])
    except Exception:
        raise Rejected("authentication failed")
    return TYPE_NAMES[type_code], object_id, key_id, plaintext


def ready_marker(object_id: bytes, blob: bytes, created: str, expires: str) -> bytes:
    return compact_json({"v": 1, "id": id_text(object_id), "size": len(blob),
                         "sha256": hashlib.sha256(blob).hexdigest(), "created": created, "expires": expires})


# ----------------------------------------------------------------------------------------------------- packages (§5)

ZIP_TIME = (2026, 12, 1, 0, 0, 0)


def build_package_zip(meta: dict, files: dict, compress: bool = True) -> bytes:
    """files: path inside the package -> bytes. The vectors store without compression: deflate output differs between
    zlib versions, and the vectors must come out the same on any machine."""
    method = zipfile.ZIP_DEFLATED if compress else zipfile.ZIP_STORED
    out = io.BytesIO()
    with zipfile.ZipFile(out, "w") as z:
        for path in ["meta.json"] + sorted(files):
            info = zipfile.ZipInfo(path, ZIP_TIME)
            info.compress_type = method
            z.writestr(info, compact_json(meta) if path == "meta.json" else files[path])
    return out.getvalue()


def read_package_zip(data: bytes):
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        names = z.namelist()
        for name in names:
            if name.startswith("/") or ".." in name.split("/") or "\\" in name:
                raise Rejected("unsafe path %r" % name)
        meta = json.loads(z.read("meta.json"))
        files = {n: z.read(n) for n in names if n != "meta.json"}
    for entry in [meta["html"], meta["source"]] + meta["resources"]:
        body = files.get(entry["path"])
        if body is None or hashlib.sha256(body).hexdigest() != entry["sha256"] or len(body) != entry["size"]:
            raise Rejected("missing or altered %s" % entry["path"])
    return meta, files


def describe(path: str, body: bytes, **extra) -> dict:
    return dict({"path": path, "size": len(body), "sha256": hashlib.sha256(body).hexdigest()}, **extra)


# ---------------------------------------------------------------------------------------------------- QR codes (§7)

QR_PREFIX = "typeleaf-pair:1:"
LOCK_AAD = b"typeleaf-pair:1:lock"


def normalize_passphrase(passphrase: str) -> bytes:
    return unicodedata.normalize("NFC", passphrase).encode("utf-8")


def lock_key(passphrase: str, salt: bytes, m: int, t: int, p: int) -> bytes:
    return hash_secret_raw(normalize_passphrase(passphrase), salt, t, m, p, 32, Type.ID)


def qr_text(payload: dict, lock=None) -> str:
    """lock: None, or (passphrase, salt, nonce, m, t, p) to lock the code with a passphrase."""
    inner = compact_json(payload)
    if lock is None:
        return QR_PREFIX + b64u(inner)
    passphrase, salt, nonce, m, t, p = lock
    ct = AESGCM(lock_key(passphrase, salt, m, t, p)).encrypt(nonce, inner, LOCK_AAD)
    outer = {"lock": {"kdf": "argon2id", "m": m, "t": t, "p": p, "salt": b64u(salt), "nonce": b64u(nonce), "ct": b64u(ct)}}
    return QR_PREFIX + b64u(compact_json(outer))


COMPACT_PREFIX = "TLP2:R:"
DEFAULT_RELAY = "https://send.typeleaf.uk/"


def compact_name(name) -> str:
    """The PC's name as the compact code keeps it: upper case, QR alphanumeric characters but ':' (the separator)."""
    kept = "".join(c for c in (name or "").upper() if c.isascii() and (c.isalnum() or c in " $%*+-./"))
    kept = re.sub(" {2,}", " ", kept).strip()
    return kept[:40]


def qr_text_compact(payload: dict):
    """The compact relay code (§7.1): None unless the payload is for the default relay."""
    if payload.get("t") != "relay" or payload.get("url") != DEFAULT_RELAY:
        return None
    key = unb64u(payload["key"])
    if len(key) != 32:
        return None
    for k in ("inbox", "kid", "code"):
        id_bytes(payload[k])
    body = ":".join((payload["inbox"], payload["kid"], id_text(key[:16]) + id_text(key[16:]), payload["code"])).upper()
    return COMPACT_PREFIX + body + ":" + compact_name(payload.get("name"))


def qr_read_compact(text: str) -> dict:
    parts = text[len(COMPACT_PREFIX):].split(":", 4)
    if len(parts) != 5 or len(parts[2]) != 52:
        raise Rejected("not a pairing code")
    inbox, kid, key_text, code = (x.lower() for x in parts[:4])
    for k in (inbox, kid, code):
        id_bytes(k)
    key = id_bytes(key_text[:26]) + id_bytes(key_text[26:])
    return {"v": 1, "t": "relay", "name": parts[4].upper(), "url": DEFAULT_RELAY, "code": code, "inbox": inbox, "kid": kid,
            "key": b64u(key)}


def qr_read(text: str, passphrase: str = None) -> dict:
    if text[:len(COMPACT_PREFIX)].upper() == COMPACT_PREFIX:
        return qr_read_compact(text)
    if not text.startswith("typeleaf-pair:"):
        raise Rejected("not a pairing code")
    if not text.startswith(QR_PREFIX):
        raise Rejected("pairing code version: update the app")
    obj = json.loads(unb64u(text[len(QR_PREFIX):]))
    if "lock" not in obj:
        return obj
    lock = obj["lock"]
    if lock.get("kdf") != "argon2id":
        raise Rejected("unknown lock")
    if passphrase is None:
        raise Rejected("passphrase needed")
    key = lock_key(passphrase, unb64u(lock["salt"]), lock["m"], lock["t"], lock["p"])
    try:
        inner = AESGCM(key).decrypt(unb64u(lock["nonce"]), unb64u(lock["ct"]), LOCK_AAD)
    except Exception:
        raise Rejected("wrong passphrase")
    return json.loads(inner)


# ------------------------------------------------------------------------------------- P-256 and SPAKE2 (§8, RFC 9382)

P = 2**256 - 2**224 + 2**192 + 2**96 - 1
A_COEF = P - 3
B_COEF = 0x5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B
ORDER = 0xFFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551
G = (0x6B17D1F2E12C4247F8BCE6E563A440F277037D812DEB33A0F4A13945D898C296,
     0x4FE342E2FE1A7F9B8EE7EB4A7C0F9E162BCE33576B315ECECBB6406837BF51F5)


def on_curve(pt):
    x, y = pt
    return (y * y - (x * x * x + A_COEF * x + B_COEF)) % P == 0


def add(p1, p2):
    if p1 is None:
        return p2
    if p2 is None:
        return p1
    (x1, y1), (x2, y2) = p1, p2
    if x1 == x2 and (y1 + y2) % P == 0:
        return None
    if p1 == p2:
        lam = (3 * x1 * x1 + A_COEF) * pow(2 * y1, -1, P) % P
    else:
        lam = (y2 - y1) * pow(x2 - x1, -1, P) % P
    x3 = (lam * lam - x1 - x2) % P
    return (x3, (lam * (x1 - x3) - y1) % P)


def mul(k, pt):
    result = None
    k %= ORDER
    while k:
        if k & 1:
            result = add(result, pt)
        pt = add(pt, pt)
        k >>= 1
    return result


def neg(pt):
    return None if pt is None else (pt[0], (-pt[1]) % P)


def encode_point(pt) -> bytes:
    return b"\x04" + pt[0].to_bytes(32, "big") + pt[1].to_bytes(32, "big")


def decode_point(data: bytes):
    if len(data) == 65 and data[0] == 4:
        pt = (int.from_bytes(data[1:33], "big"), int.from_bytes(data[33:], "big"))
    elif len(data) == 33 and data[0] in (2, 3):
        x = int.from_bytes(data[1:], "big")
        y = pow((x * x * x + A_COEF * x + B_COEF) % P, (P + 1) // 4, P)
        if (y & 1) != (data[0] & 1):
            y = P - y
        pt = (x, y)
    else:
        raise Rejected("bad point encoding")
    if not on_curve(pt):
        raise Rejected("point not on the curve")
    return pt


M = decode_point(bytes.fromhex("02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f"))
N = decode_point(bytes.fromhex("03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49"))


def le8(n: int) -> bytes:
    return struct.pack("<Q", n)


def transcript(a_id, b_id, pa, pb, k, w) -> bytes:
    wb = w.to_bytes(32, "big")
    return b"".join(le8(len(x)) + x for x in (a_id, b_id, pa, pb, k, wb))


def spake2_keys(tt: bytes, aad: bytes):
    h = hashlib.sha256(tt).digest()
    ke, ka = h[:16], h[16:]
    kc = hkdf(ka, None, b"ConfirmationKeys" + aad, 32)
    kca, kcb = kc[:16], kc[16:]
    return ke, ka, kca, kcb, hmac.new(kca, tt, hashlib.sha256).digest(), hmac.new(kcb, tt, hashlib.sha256).digest()


def spake2_run(a_id, b_id, w, x, y, aad=b""):
    """Both sides at once with fixed x and y, for vectors. A (the phone) uses M, B (the PC) uses N."""
    pa = add(mul(w, M), mul(x, G))
    pb = add(mul(w, N), mul(y, G))
    k_a = mul(x, add(pb, neg(mul(w, N))))
    k_b = mul(y, add(pa, neg(mul(w, M))))
    assert k_a == k_b
    tt = transcript(a_id, b_id, encode_point(pa), encode_point(pb), encode_point(k_a), w)
    return {"pA": encode_point(pa), "pB": encode_point(pb), "K": encode_point(k_a), "TT": tt,
            "keys": spake2_keys(tt, aad)}


# ------------------------------------------------------------------------------------------- the pairing code (§8)

CODE_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ"     # 24 letters: no I, no O
PHONE_ID = b"typeleaf-phone"
PC_ID = b"typeleaf-pc"


def parse_code(typed: str):
    code = "".join(ch for ch in typed.upper() if ch not in "- ")
    if len(code) != 8 or any(ch not in CODE_ALPHABET for ch in code):
        raise Rejected("a pairing code is 8 letters")
    return code[:3], code[3:]


def code_w(slot: str, secret: str) -> int:
    digest = hashlib.sha512(b"typeleaf-mobile/1 pairing w|" + slot.encode() + b"|" + secret.encode()).digest()
    return int.from_bytes(digest[:40], "big") % ORDER


def pairing_aad(slot: str) -> bytes:
    return b"typeleaf-mobile/1 pairing " + slot.encode()


def bundle_aad(slot: str) -> bytes:
    return b"typeleaf-mobile/1 pairing bundle " + slot.encode()


def seal_bundle(ke: bytes, slot: str, nonce: bytes, payload: dict) -> bytes:
    key = hkdf(ke, None, b"typeleaf-mobile/1 pairing bundle", 32)
    return nonce + AESGCM(key).encrypt(nonce, compact_json(payload), bundle_aad(slot))


def open_bundle(ke: bytes, slot: str, blob: bytes) -> dict:
    key = hkdf(ke, None, b"typeleaf-mobile/1 pairing bundle", 32)
    try:
        return json.loads(AESGCM(key).decrypt(blob[:12], blob[12:], bundle_aad(slot)))
    except Exception:
        raise Rejected("bundle authentication failed")


# ---------------------------------------------------------------------------------------- own storage (§6, §7.0)

import ipaddress
import urllib.parse


def inbox_file(inbox_text: str, created: str) -> bytes:
    """tlm-inbox.json at the inbox's root."""
    return compact_json({"v": 1, "inbox": inbox_text, "created": created})


def ack_file(at: str) -> bytes:
    """acks/<object>.<device>.json: a small JSON rather than an empty file (some services handle those badly)."""
    return compact_json({"v": 1, "at": at})


def storage_paths(object_text: str, device_text: str) -> dict:
    """Where things are, relative to the inbox's root (§6)."""
    return {"inbox": "tlm-inbox.json", "object": "objects/%s.tlm" % object_text, "marker": "objects/%s.json" % object_text,
            "device": "devices/%s.tlm" % device_text, "device_marker": "devices/%s.json" % device_text,
            "ack": "acks/%s.%s.json" % (object_text, device_text), "pair_slot": "pair/KQP/a"}


def parse_ack_name(name: str):
    """acks/<object>.<device>.json -> (object, device), or None for anything else."""
    m = re.fullmatch(r"([a-z2-7]{26})\.([a-z2-7]{26})\.json", name)
    return (m.group(1), m.group(2)) if m else None


CREDENTIALS = ("user", "pass", "akid", "secret")


def own_storage_bundle(payload: dict) -> dict:
    """The key bundle of a pairing by code on own storage (§8.3): the QR code's inner JSON without the credentials."""
    return {k: v for k, v in payload.items() if k not in CREDENTIALS}


def plain_http_allowed(url: str) -> bool:
    """https always; http only to a host on the local network (§7.0)."""
    parts = urllib.parse.urlsplit(url)
    if parts.scheme == "https":
        return True
    if parts.scheme != "http":
        return False
    host = (parts.hostname or "").lower()
    if host == "localhost" or host.endswith(".local"):
        return True
    try:
        ip = ipaddress.ip_address(host)
    except ValueError:
        return False
    if ip.version == 4:
        return any(ip in ipaddress.ip_network(n) for n in ("127.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16"))
    return ip == ipaddress.ip_address("::1") or any(ip in ipaddress.ip_network(n) for n in ("fc00::/7", "fe80::/10"))


def uri_encode(text: str, keep_slash: bool) -> str:
    """RFC 3986 unreserved characters kept, everything else %XX (upper case), as SigV4 wants it."""
    return urllib.parse.quote(text, safe="-_.~" + ("/" if keep_slash else ""))


def webdav_url(url: str, directory: str, rel: str = "") -> str:
    """The address of a path under the inbox's root: url, then dir and the path, each segment encoded."""
    base = url if url.endswith("/") else url + "/"
    segments = [x for x in (directory + rel).split("/")]
    return base + "/".join(uri_encode(x, False) for x in segments)


def s3_url(endpoint: str, bucket: str, key: str, style: str) -> str:
    """An object's address, path style (endpoint/bucket/key) or virtual host (bucket.endpoint/key)."""
    parts = urllib.parse.urlsplit(endpoint if "://" in endpoint else "https://" + endpoint)
    path = "/" + uri_encode(key, True)
    if style == "path":
        return "%s://%s/%s%s" % (parts.scheme, parts.netloc, uri_encode(bucket, False), path if key else "/")
    return "%s://%s.%s%s" % (parts.scheme, bucket, parts.netloc, path)


def sigv4(method: str, url: str, headers: dict, payload_hash: str, akid: str, secret: str, region: str, amz_date: str) -> dict:
    """Signature Version 4 for S3: the canonical request, the string to sign and the Authorization header. headers: the
    signed headers (host is added from the URL); their names lower case."""
    parts = urllib.parse.urlsplit(url)
    query = urllib.parse.parse_qsl(parts.query, keep_blank_values=True)
    canonical_query = "&".join("%s=%s" % (uri_encode(k, False), uri_encode(v, False)) for k, v in sorted(query))
    signed = dict((k.lower(), v.strip()) for k, v in headers.items())
    signed["host"] = parts.netloc
    names = sorted(signed)
    canonical = "\n".join([method, parts.path or "/", canonical_query, "".join("%s:%s\n" % (n, signed[n]) for n in names),
                           ";".join(names), payload_hash])
    scope = "%s/%s/s3/aws4_request" % (amz_date[:8], region)
    to_sign = "\n".join(["AWS4-HMAC-SHA256", amz_date, scope, hashlib.sha256(canonical.encode()).hexdigest()])
    key = ("AWS4" + secret).encode()
    for part in (amz_date[:8], region, "s3", "aws4_request"):
        key = hmac.new(key, part.encode(), hashlib.sha256).digest()
    signature = hmac.new(key, to_sign.encode(), hashlib.sha256).hexdigest()
    return {"canonical_request": canonical, "string_to_sign": to_sign, "signature": signature,
            "authorization": "AWS4-HMAC-SHA256 Credential=%s/%s,SignedHeaders=%s,Signature=%s" % (akid, scope, ";".join(names), signature)}


EMPTY_SHA256 = hashlib.sha256(b"").hexdigest()

# ------------------------------------------------------------------------------------------------------- the vectors


def fixed(label: str, n: int) -> bytes:
    """Deterministic stand-ins for random values, so the vectors are reproducible."""
    out = b""
    i = 0
    while len(out) < n:
        out += hashlib.sha256(b"typeleaf-mobile vectors|" + label.encode() + b"|" + str(i).encode()).digest()
        i += 1
    return out[:n]


def build_vectors() -> dict:
    inbox = fixed("inbox", 16)
    key_id = fixed("key id", 16)
    content_key = fixed("content key", 32)
    pc = fixed("device pc", 16)
    phone = fixed("device phone", 16)
    created, expires = "2026-12-01T08:00:00Z", "2026-12-04T08:00:00Z"
    v = {"comment": "Typeleaf mobile protocol v1 test vectors. Binary values are lowercase hex unless the key ends in _b64u "
                    "(base64url, no padding) or _text. Generated by Tools/MobileProtocol/reference.py; every implementation "
                    "must reproduce them.",
         "ids": {"inbox_hex": inbox.hex(), "inbox_text": id_text(inbox), "key_id_hex": key_id.hex(),
                 "key_id_text": id_text(key_id), "content_key_hex": content_key.hex(),
                 "pc_device_text": id_text(pc), "phone_device_text": id_text(phone)}}

    # A package (§5): one document with a picture in light and dark variants, sealed as an object (§4).
    html = ('<h1 id="h-1">Notes</h1>\n<p>Hello, phone.</p>\n'
            '<img class="tl-only-light" src="assets/d1.light.svg" alt="diagram">'
            '<img class="tl-only-dark" src="assets/d1.dark.svg" alt="diagram">\n').encode()
    source = "# Notes\n\nHello, phone.\n\n```mermaid\ngraph LR; A-->B\n```\n".encode()
    light = b'<svg xmlns="http://www.w3.org/2000/svg"><text fill="#000">A-B</text></svg>'
    dark = b'<svg xmlns="http://www.w3.org/2000/svg"><text fill="#fff">A-B</text></svg>'
    doc = fixed("document", 16)
    meta = {"v": 1, "doc": id_text(doc), "version": 2,
            "base": {"version": 1, "source_sha256": hashlib.sha256(b"# Notes\n").hexdigest()},
            "direction": "pc-to-phone", "title": "Notes", "path": "D:\\Notes\\notes.md",
            "from": {"device": id_text(pc), "name": "DESKTOP-1"}, "sent": created,
            "toc": [{"level": 1, "text": "Notes", "anchor": "h-1"}],
            "html": describe("content.html", html), "source": describe("source.md", source),
            "resources": [describe("assets/d1.dark.svg", dark, type="image/svg+xml", variant="dark"),
                          describe("assets/d1.light.svg", light, type="image/svg+xml", variant="light")]}
    zipped = build_package_zip(meta, {"content.html": html, "source.md": source,
                                      "assets/d1.light.svg": light, "assets/d1.dark.svg": dark}, compress=False)
    package_id = fixed("package", 16)
    salt, nonce = fixed("package salt", 16), fixed("package nonce", 12)
    blob = seal_object("package", inbox, package_id, key_id, content_key, salt, nonce, zipped)
    v["package"] = {"object_id_text": id_text(package_id), "salt_hex": salt.hex(), "nonce_hex": nonce.hex(),
                    "subkey_hex": object_subkey(content_key, salt, TYPES["package"]).hex(),
                    "plaintext_zip_b64u": b64u(zipped), "meta": meta, "object_b64u": b64u(blob),
                    "object_sha256": hashlib.sha256(blob).hexdigest(),
                    "ready_marker_text": ready_marker(package_id, blob, created, expires).decode()}

    # The other object types (§4.3).
    def small(type_name, label, body):
        oid, s, n = fixed(label, 16), fixed(label + " salt", 16), fixed(label + " nonce", 12)
        b = seal_object(type_name, inbox, oid, key_id, content_key, s, n, compact_json(body))
        return {"object_id_text": id_text(oid), "salt_hex": s.hex(), "nonce_hex": n.hex(), "body": body,
                "object_b64u": b64u(b)}
    v["command_recall"] = small("command", "recall", {"v": 1, "cmd": "recall", "doc": id_text(doc), "up_to": 2,
                                                      "at": created})
    v["device"] = small("device", "device record", {"v": 1, "device": id_text(phone), "kind": "phone",
                                                    "name": "Pixel 8", "added": created})
    new_key_id, new_key = fixed("new key id", 16), fixed("new content key", 32)
    v["key_update"] = small("key-update", "key update", {"v": 1, "new_key_id": id_text(new_key_id),
                                                         "new_key": b64u(new_key), "revoked": [id_text(pc)],
                                                         "at": created})

    # QR codes (§7).
    webdav = {"v": 1, "t": "webdav", "name": "NAS", "url": "https://nas.example/dav/", "dir": "Typeleaf Inbox/",
              "user": "phone1", "pass": "app-password-1", "inbox": id_text(inbox), "kid": id_text(key_id),
              "key": b64u(content_key)}
    relay = {"v": 1, "t": "relay", "name": "Typeleaf", "url": "https://send.typeleaf.uk/", "code": id_text(
        fixed("registration code", 16)), "inbox": id_text(inbox), "kid": id_text(key_id), "key": b64u(content_key)}
    lock = ("correct horse", fixed("qr salt", 16), fixed("qr nonce", 12), 65536, 3, 1)
    v["qr"] = {"webdav_payload": webdav, "webdav_text": qr_text(webdav),
               "relay_payload": relay, "relay_text": qr_text(relay),
               "relay_compact_text": qr_text_compact(dict(relay, name="DESKTOP-A5J02C2 (Typedown)")),
               "relay_compact_payload": dict(relay, name="DESKTOP-A5J02C2 TYPEDOWN"),
               "locked": {"passphrase_text": lock[0], "argon2id_key_hex": lock_key(lock[0], lock[1], *lock[3:]).hex(),
                          "text": qr_text(webdav, lock), "payload": webdav}}

    # The 8-letter pairing code and SPAKE2 over the inbox (§8).
    typed = "kqpm-txrd"
    slot, secret = parse_code(typed)
    w = code_w(slot, secret)
    x = int.from_bytes(fixed("spake2 x", 32), "big") % ORDER
    y = int.from_bytes(fixed("spake2 y", 32), "big") % ORDER
    run = spake2_run(PHONE_ID, PC_ID, w, x, y, pairing_aad(slot))
    ke, ka, kca, kcb, ca, cb = run["keys"]
    bundle_payload = {"v": 1, "t": "relay", "url": "https://send.typeleaf.uk/", "code": relay["code"],
                      "inbox": id_text(inbox), "kid": id_text(key_id), "key": b64u(content_key)}
    bundle = seal_bundle(ke, slot, fixed("bundle nonce", 12), bundle_payload)
    v["pairing"] = {"typed_text": typed, "slot_text": slot, "secret_text": secret, "w_hex": "%064x" % w,
                    "x_hex": "%064x" % x, "y_hex": "%064x" % y, "aad_hex": pairing_aad(slot).hex(),
                    "a_text": PHONE_ID.decode(), "b_text": PC_ID.decode(),
                    "pA_hex": run["pA"].hex(), "pB_hex": run["pB"].hex(), "K_hex": run["K"].hex(),
                    "TT_hex": run["TT"].hex(), "Ke_hex": ke.hex(), "Ka_hex": ka.hex(), "KcA_hex": kca.hex(),
                    "KcB_hex": kcb.hex(), "cA_hex": ca.hex(), "cB_hex": cb.hex(),
                    "bundle_payload": bundle_payload, "bundle_hex": bundle.hex()}

    # Own storage (§6, §7.0, §8.3).
    s3 = {"v": 1, "t": "s3", "name": "DESKTOP-1", "url": "https://s3.eu-central-1.amazonaws.com", "region": "eu-central-1",
          "bucket": "my-notes", "prefix": "typeleaf-inbox/", "style": "host", "akid": "AKIAEXAMPLEPHONE",
          "secret": "phone-secret-1", "inbox": id_text(inbox), "kid": id_text(key_id), "key": b64u(content_key)}
    akid, secret = "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY"
    list_url = s3_url("http://192.168.1.5:9000", "notes", "", "path") + "?list-type=2&prefix=" + uri_encode(
        "typeleaf-inbox/objects/", False) + "&delimiter=%2F"
    v["storage"] = {
        "inbox_file_text": inbox_file(id_text(inbox), created).decode(),
        "ack_text": ack_file(created).decode(),
        "paths": storage_paths(id_text(package_id), id_text(phone)),
        "s3_payload": s3, "s3_text": qr_text(s3),
        "bundle_payload": own_storage_bundle(webdav),
        "webdav_url": {"url": "https://nas.example/dav/", "dir": "Typeleaf Inbox/", "path": "objects/x.tlm",
                       "address": webdav_url("https://nas.example/dav/", "Typeleaf Inbox/", "objects/x.tlm")},
        "s3_urls": {"path": s3_url("http://192.168.1.5:9000", "notes", "typeleaf-inbox/objects/x.tlm", "path"),
                    "host": s3_url("https://oss-cn-hangzhou.aliyuncs.com", "notes", "typeleaf-inbox/objects/x.tlm", "host")},
        "sigv4": {
            "aws_get_object": dict(sigv4("GET", "https://examplebucket.s3.amazonaws.com/test.txt",
                                         {"range": "bytes=0-9", "x-amz-content-sha256": EMPTY_SHA256, "x-amz-date": "20130524T000000Z"},
                                         EMPTY_SHA256, akid, secret, "us-east-1", "20130524T000000Z"),
                                   method="GET", url="https://examplebucket.s3.amazonaws.com/test.txt", akid=akid, secret=secret,
                                   region="us-east-1", amz_date="20130524T000000Z",
                                   headers={"range": "bytes=0-9", "x-amz-content-sha256": EMPTY_SHA256, "x-amz-date": "20130524T000000Z"}),
            "list_path_style": dict(sigv4("GET", list_url, {"x-amz-content-sha256": EMPTY_SHA256, "x-amz-date": "20261201T080000Z"},
                                          EMPTY_SHA256, "phone1", "phone-secret-1", "us-east-1", "20261201T080000Z"),
                                    method="GET", url=list_url, akid="phone1", secret="phone-secret-1", region="us-east-1",
                                    amz_date="20261201T080000Z",
                                    headers={"x-amz-content-sha256": EMPTY_SHA256, "x-amz-date": "20261201T080000Z"}),
        },
        "plain_http": {u: plain_http_allowed(u) for u in (
            "https://dav.example.com/", "http://dav.example.com/", "http://192.168.1.5:9000", "http://10.0.0.2/dav/",
            "http://172.20.1.1/", "http://172.32.0.1/", "http://100.101.102.103:8781", "http://100.128.0.1/", "http://localhost:8080/", "http://nas.local/", "http://[::1]:9000/",
            "http://[fd00::5]/", "http://8.8.8.8/", "ftp://192.168.1.5/")},
    }
    return v


# ------------------------------------------------------------------------------------------------------- the checks

RFC9382_VECTOR_1 = {
    "w": 0x2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f,
    "x": 0x43dd0fd7215bdcb482879fca3220c6a968e66d70b1356cac18bb26c84a78d729,
    "y": 0xdcb60106f276b02606d8ef0a328c02e4b629f84f89786af5befb0bc75b6e66be,
    "pA": "04a56fa807caaa53a4d28dbb9853b9815c61a411118a6fe516a8798434751470f9010153ac33d0d5f2047ffdb1a3e42c9b4e6be662766e1eeb4116988ede5f912c",
    "pB": "0406557e482bd03097ad0cbaa5df82115460d951e3451962f1eaf4367a420676d09857ccbc522686c83d1852abfa8ed6e4a1155cf8f1543ceca528afb591a1e0b7",
    "K": "0412af7e89717850671913e6b469ace67bd90a4df8ce45c2af19010175e37eed69f75897996d539356e2fa6a406d528501f907e04d97515fbe83db277b715d3325",
    "Ke": "0e0672dc86f8e45565d338b0540abe69", "Ka": "15bdf72e2b35b5c9e5663168e960a91b",
    "KcA": "00c12546835755c86d8c0db7851ae86f", "KcB": "a9fa3406c3b781b93d804485430ca27a",
    "cA": "58ad4aa88e0b60d5061eb6b5dd93e80d9c4f00d127c65b3b35b1b5281fee38f0",
    "cB": "d3e2e547f1ae04f2dbdbf0fc4b79f8ecff2dff314b5d32fe9fcef2fb26dc459b",
}


def expect(cond, what):
    if not cond:
        raise SystemExit("FAILED: " + what)
    print("ok  " + what)


def check(v: dict):
    # The curve arithmetic agrees with a real library.
    for k in (1, 2, 7, 0x1234567890ABCDEF, ORDER - 1, int.from_bytes(fixed("k", 32), "big") % ORDER):
        nums = ec.derive_private_key(k, ec.SECP256R1()).public_key().public_numbers()
        assert mul(k, G) == (nums.x, nums.y)
    expect(on_curve(M) and on_curve(N) and mul(ORDER, M) is None, "P-256 arithmetic matches cryptography; M and N on the curve")

    # SPAKE2 reproduces RFC 9382 Appendix B, first vector (A='server', B='client', no AAD).
    r = RFC9382_VECTOR_1
    run = spake2_run(b"server", b"client", r["w"], r["x"], r["y"])
    ke, ka, kca, kcb, ca, cb = run["keys"]
    expect(run["pA"].hex() == r["pA"] and run["pB"].hex() == r["pB"] and run["K"].hex() == r["K"]
           and ke.hex() == r["Ke"] and ka.hex() == r["Ka"] and kca.hex() == r["KcA"] and kcb.hex() == r["KcB"]
           and ca.hex() == r["cA"] and cb.hex() == r["cB"], "SPAKE2 matches RFC 9382 Appendix B")

    ids = v["ids"]
    inbox, key_id = bytes.fromhex(ids["inbox_hex"]), bytes.fromhex(ids["key_id_hex"])
    keys = {key_id: bytes.fromhex(ids["content_key_hex"])}
    expect(id_bytes(ids["inbox_text"]) == inbox and len(ids["inbox_text"]) == 26, "ids: 26 lowercase base32 characters")

    # The package opens, its files match the manifest, and tampering of any kind is refused.
    pkg = v["package"]
    blob = unb64u(pkg["object_b64u"])
    kind, oid, kid, plain = open_object(blob, keys, inbox, id_bytes(pkg["object_id_text"]))
    meta, files = read_package_zip(plain)
    expect(kind == "package" and meta == pkg["meta"] and files["content.html"].startswith(b'<h1 id="h-1">'),
           "package opens and its files match meta.json")
    marker = json.loads(pkg["ready_marker_text"])
    expect(marker["sha256"] == hashlib.sha256(blob).hexdigest() and marker["size"] == len(blob),
           "ready marker names the object's size and SHA-256")
    for what, bad in [("a flipped ciphertext byte", blob[:-1] + bytes([blob[-1] ^ 1])),
                      ("another object id in the header", blob[:22] + bytes(16) + blob[38:]),
                      ("another type in the header", blob[:5] + bytes([2]) + blob[6:])]:
        try:
            open_object(bad, keys, inbox)
            expect(False, "refuses " + what)
        except Rejected:
            expect(True, "refuses " + what)
    try:
        open_object(blob, keys, fixed("another inbox", 16))
        expect(False, "refuses an object of another inbox")
    except Rejected:
        expect(True, "refuses an object of another inbox")

    for name, type_name in (("command_recall", "command"), ("device", "device"), ("key_update", "key-update")):
        o = v[name]
        kind, _, _, plain = open_object(unb64u(o["object_b64u"]), keys, inbox, id_bytes(o["object_id_text"]))
        expect(kind == type_name and json.loads(plain) == o["body"], name + " opens as " + type_name)

    q = v["qr"]
    expect(qr_read(q["webdav_text"]) == q["webdav_payload"] and qr_read(q["relay_text"]) == q["relay_payload"],
           "QR codes decode")
    expect(qr_read(q["relay_compact_text"]) == q["relay_compact_payload"] and q["relay_compact_text"] == q["relay_compact_text"].upper()
           and qr_text_compact(q["webdav_payload"]) is None, "the compact relay code decodes; it is all upper case; only for the relay")
    expect(qr_read(q["locked"]["text"], q["locked"]["passphrase_text"]) == q["locked"]["payload"],
           "locked QR code opens with its passphrase")
    try:
        qr_read(q["locked"]["text"], "wrong horse")
        expect(False, "locked QR code refuses a wrong passphrase")
    except Rejected:
        expect(True, "locked QR code refuses a wrong passphrase")

    pr = v["pairing"]
    slot, secret = parse_code(pr["typed_text"])
    expect((slot, secret) == (pr["slot_text"], pr["secret_text"]) and parse_code("KQPMTXRD") == (slot, secret),
           "pairing code parses (case and dash ignored)")
    for bad in ("KQPM-TXR", "KQPM-TXRO", "KQPM-TXR1"):
        try:
            parse_code(bad)
            expect(False, "refuses %s" % bad)
        except Rejected:
            expect(True, "refuses %s" % bad)
    ke = bytes.fromhex(pr["Ke_hex"])
    expect(open_bundle(ke, slot, bytes.fromhex(pr["bundle_hex"])) == pr["bundle_payload"], "key bundle opens with Ke")
    wrong = spake2_run(PHONE_ID, PC_ID, code_w(slot, "AAAAA"), int(pr["x_hex"], 16), int(pr["y_hex"], 16),
                       pairing_aad(slot))
    # A phone that typed the wrong secret computes other confirmation keys: its cA cannot match what the PC expects.
    expect(wrong["keys"][4].hex() != pr["cA_hex"], "a wrong secret gives a confirmation the PC refuses")

    st = v["storage"]
    aws = st["sigv4"]["aws_get_object"]
    # AWS's own example (S3 API reference, "Signature Calculations for the Authorization Header", GET Object).
    expect(aws["signature"] == "f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41",
           "S3 SigV4 matches AWS's documented GET Object example")
    expect(qr_read(st["s3_text"]) == st["s3_payload"] and not any(k in st["bundle_payload"] for k in CREDENTIALS),
           "the S3 QR code decodes; an own-storage key bundle carries no credentials")
    expect(parse_ack_name(st["paths"]["ack"][len("acks/"):]) == (v["package"]["object_id_text"], ids["phone_device_text"])
           and parse_ack_name("x.y.json") is None, "ack names parse back to object and device")
    expect(st["plain_http"]["http://192.168.1.5:9000"] and not st["plain_http"]["http://dav.example.com/"]
           and not st["plain_http"]["http://172.32.0.1/"] and st["plain_http"]["http://[fd00::5]/"],
           "plain http only to the local network")
    expect(st["webdav_url"]["address"] == "https://nas.example/dav/Typeleaf%20Inbox/objects/x.tlm",
           "a WebDAV address encodes each segment of dir and path")


def main():
    vectors = build_vectors()
    check(vectors)
    text = json.dumps(vectors, ensure_ascii=False, indent=1, sort_keys=True) + "\n"
    if "--check" in sys.argv[1:]:
        with open(VECTORS, encoding="utf-8") as f:
            expect(f.read() == text, "docs/mobile-protocol-vectors.json is up to date")
        return
    with open(VECTORS, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", os.path.relpath(VECTORS, ROOT))


if __name__ == "__main__":
    main()
