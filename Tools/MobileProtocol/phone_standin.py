#!/usr/bin/env python3
"""A stand-in phone on the user's own storage (docs/mobile-protocol.md §6-§8.3), built on reference.py: the E2E cases'
and a developer's way to check what the PC put on a real WebDAV or S3 server without the Android app.

    phone_standin.py serve --port 8783 --state standin.json   # the HTTP control the E2E cases call (the test machine, start.sh)
    phone_standin.py join  --qr 'typeleaf-pair:1:...' --passphrase ... [--name ...]
    phone_standin.py receive --device <id>
    phone_standin.py list  --qr ... --passphrase ...          # every file under the inbox's root
    phone_standin.py make-bucket --url ... --akid ... --secret ... --bucket ...

It does what the phone app must: reads tlm-inbox.json, joins by writing its device record, lists the ready markers,
downloads, checks size and SHA-256, opens the object with the inbox key, reads the package and checks every file
against meta.json, then writes its ack (acks/<object>.<device>.json). It never deletes objects (the PC does).
Plain standard library besides reference.py's own needs (cryptography, argon2-cffi). Test use only.
"""
import argparse
import datetime
import hashlib
import json
import os
import re
import secrets
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import reference as R  # noqa: E402


def now_text(delta_days=0):
    t = datetime.datetime.now(datetime.timezone.utc).replace(microsecond=0) + datetime.timedelta(days=delta_days)
    return t.strftime("%Y-%m-%dT%H:%M:%SZ")


class StorageError(Exception):
    def __init__(self, status, text):
        super().__init__("%s %s" % (status, text[:300]))
        self.status = status


# --------------------------------------------------------------------------------------------------------- storage


class WebDav:
    def __init__(self, url, directory, user, password):
        if not R.plain_http_allowed(url):
            raise StorageError(0, "plain http only on the local network")
        self.url, self.dir, self.user, self.password = url, directory or "", user, password

    def address(self, rel):
        return R.webdav_url(self.url, self.dir, rel)

    def _req(self, method, rel, data=None, headers=None):
        request = urllib.request.Request(self.address(rel), data=data, method=method, headers=dict(headers or {}))
        token = ("%s:%s" % (self.user, self.password)).encode()
        import base64
        request.add_header("Authorization", "Basic " + base64.b64encode(token).decode())
        try:
            with urllib.request.urlopen(request, timeout=30) as r:
                return r.status, r.read()
        except urllib.error.HTTPError as e:
            return e.code, e.read()

    def list(self, folder):
        """[(name, size, modified, is_dir)] of the folder (relative to the root, ending in / or empty); [] if missing."""
        status, body = self._req("PROPFIND", folder, b'<?xml version="1.0"?><propfind xmlns="DAV:"><allprop/></propfind>',
                                 {"Depth": "1", "Content-Type": "application/xml"})
        if status == 404:
            return []
        if status != 207:
            raise StorageError(status, body.decode("utf-8", "replace"))
        own = urllib.parse.urlsplit(self.address(folder)).path.rstrip("/")
        out = []
        for resp in ET.fromstring(body).findall("{DAV:}response"):
            href = urllib.parse.urlsplit(resp.findtext("{DAV:}href")).path
            path = urllib.parse.unquote(href).rstrip("/")
            if path == urllib.parse.unquote(own):
                continue
            name = path.rsplit("/", 1)[-1]
            prop = resp.find("{DAV:}propstat/{DAV:}prop")
            is_dir = prop is not None and prop.find("{DAV:}resourcetype/{DAV:}collection") is not None
            size = int(prop.findtext("{DAV:}getcontentlength") or 0) if prop is not None else 0
            modified = prop.findtext("{DAV:}getlastmodified") if prop is not None else None
            out.append((name, size, modified, is_dir))
        return out

    def get(self, rel):
        status, body = self._req("GET", rel)
        if status == 404:
            return None
        if status != 200:
            raise StorageError(status, body.decode("utf-8", "replace"))
        return body

    def put(self, rel, data):
        status, body = self._req("PUT", rel, data, {"Content-Type": "application/octet-stream"})
        if status == 409:
            parts = (self.dir + rel).split("/")[:-1]
            for i in range(1, len(parts) + 1):
                sub = "/".join(parts[:i]) + "/"
                self.dir, saved = "", self.dir
                try:
                    self._req("MKCOL", sub)
                finally:
                    self.dir = saved
            status, body = self._req("PUT", rel, data, {"Content-Type": "application/octet-stream"})
        if status not in (200, 201, 204):
            raise StorageError(status, body.decode("utf-8", "replace"))

    def delete(self, rel):
        status, body = self._req("DELETE", rel)
        if status not in (200, 204, 404):
            raise StorageError(status, body.decode("utf-8", "replace"))


class S3:
    def __init__(self, url, region, bucket, prefix, style, akid, secret):
        if not R.plain_http_allowed(url):
            raise StorageError(0, "plain http only on the local network")
        self.url, self.region, self.bucket, self.prefix = url, region or "us-east-1", bucket, prefix or ""
        self.style, self.akid, self.secret = style or "host", akid, secret

    def _req(self, method, key, query="", data=b""):
        url = R.s3_url(self.url, self.bucket, key, self.style) + (("?" + query) if query else "")
        payload = hashlib.sha256(data or b"").hexdigest()
        amz = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
        headers = {"x-amz-content-sha256": payload, "x-amz-date": amz}
        signed = R.sigv4(method, url, headers, payload, self.akid, self.secret, self.region, amz)
        request = urllib.request.Request(url, data=data if method == "PUT" else None, method=method)
        for k, v in headers.items():
            request.add_header(k, v)
        request.add_header("Authorization", signed["authorization"])
        try:
            with urllib.request.urlopen(request, timeout=30) as r:
                return r.status, r.read()
        except urllib.error.HTTPError as e:
            return e.code, e.read()

    def make_bucket(self):
        status, body = self._req("PUT", "")
        if status not in (200, 409):
            raise StorageError(status, body.decode("utf-8", "replace"))

    def list(self, folder):
        out, token = [], None
        ns = "{http://s3.amazonaws.com/doc/2006-03-01/}"
        while True:
            q = {"list-type": "2", "prefix": self.prefix + folder, "delimiter": "/"}
            if token:
                q["continuation-token"] = token
            query = "&".join("%s=%s" % (R.uri_encode(k, False), R.uri_encode(v, False)) for k, v in sorted(q.items()))
            status, body = self._req("GET", "", query)
            if status != 200:
                raise StorageError(status, body.decode("utf-8", "replace"))
            root = ET.fromstring(body)
            for c in root.findall(ns + "Contents"):
                name = c.findtext(ns + "Key")[len(self.prefix + folder):]
                out.append((name, int(c.findtext(ns + "Size")), c.findtext(ns + "LastModified"), False))
            for p in root.findall(ns + "CommonPrefixes"):
                out.append((p.findtext(ns + "Prefix")[len(self.prefix + folder):].rstrip("/"), 0, None, True))
            if root.findtext(ns + "IsTruncated") != "true":
                return out
            token = root.findtext(ns + "NextContinuationToken")

    def get(self, rel):
        status, body = self._req("GET", self.prefix + rel)
        if status == 404:
            return None
        if status != 200:
            raise StorageError(status, body.decode("utf-8", "replace"))
        return body

    def put(self, rel, data):
        status, body = self._req("PUT", self.prefix + rel, "", data)
        if status != 200:
            raise StorageError(status, body.decode("utf-8", "replace"))

    def delete(self, rel):
        status, body = self._req("DELETE", self.prefix + rel)
        if status not in (200, 204, 404):
            raise StorageError(status, body.decode("utf-8", "replace"))


def storage_of(p):
    if p["t"] == "webdav":
        return WebDav(p["url"], p.get("dir", ""), p["user"], p["pass"])
    if p["t"] == "s3":
        return S3(p["url"], p.get("region"), p["bucket"], p.get("prefix", ""), p.get("style"), p["akid"], p["secret"])
    raise ValueError("not own storage: " + str(p.get("t")))


def list_all(storage, folder=""):
    """Every file under the root (or a folder of it), as relative paths."""
    out = []
    for name, _, _, is_dir in storage.list(folder):
        if is_dir:
            out += list_all(storage, folder + name + "/")
        else:
            out.append(folder + name)
    return sorted(out)


# ----------------------------------------------------------------------------------------------------------- phone


class Phone:
    def __init__(self, payload, device=None, name="Stand-in phone", processed=None, docs=None, features=None):
        self.payload = payload
        self.storage = storage_of(payload)
        self.inbox = R.id_bytes(payload["inbox"])
        self.keys = {R.id_bytes(payload["kid"]): R.unb64u(payload["key"])}
        self.device = device or R.id_text(secrets.token_bytes(16))
        self.name = name
        self.processed = set(processed or [])
        self.docs = docs or []
        # What its reader honours (protocol 4.5, second revision): ["to"] skips objects for other phones; none - an older phone.
        self.features = list(features or [])

    def state(self):
        return {"payload": self.payload, "device": self.device, "name": self.name, "processed": sorted(self.processed),
                "docs": self.docs, "features": self.features}

    def check_inbox(self):
        raw = self.storage.get("tlm-inbox.json")
        if raw is None:
            raise R.Rejected("no tlm-inbox.json at the root")
        inbox = json.loads(raw)
        if inbox.get("v") != 1:
            raise R.Rejected("inbox file version: update the app")
        if inbox["inbox"] != self.payload["inbox"]:
            raise R.Rejected("the inbox was started over on the PC: pair again")

    def join(self):
        """The device record (sealed, its object id the device id) and its marker (§6.3)."""
        self.check_inbox()
        body = R.device_record_body(self.device, "phone", self.name, now_text(), self.features)
        oid = R.id_bytes(self.device)
        kid = next(iter(self.keys))
        blob = R.seal_object("device", self.inbox, oid, kid, self.keys[kid], secrets.token_bytes(16), secrets.token_bytes(12), body)
        self.storage.put("devices/%s.tlm" % self.device, blob)
        self.storage.put("devices/%s.json" % self.device, R.ready_marker(oid, blob, now_text(), now_text(3650)))

    def leave(self):
        self.storage.delete("devices/%s.json" % self.device)
        self.storage.delete("devices/%s.tlm" % self.device)

    def registered(self):
        return any(n == self.device + ".json" for n, _, _, _ in self.storage.list("devices/"))

    def receive(self):
        """New objects read, checked, opened and acked; returns what came (§6.2)."""
        self.check_inbox()
        got = []
        names = {n for n, _, _, d in self.storage.list("objects/") if not d}
        for name in sorted(names):
            m = re.fullmatch(r"([a-z2-7]{26})\.json", name)
            if not m or m.group(1) in self.processed:
                continue
            oid_text = m.group(1)
            marker = self.storage.get("objects/" + name)
            blob = self.storage.get("objects/%s.tlm" % oid_text)
            if marker is None or blob is None:
                continue  # listed but not there (yet or any more): next time
            mk = json.loads(marker)
            if "to" in self.features:
                to = mk.get("to")
                if to is not None and not (isinstance(to, list) and all(isinstance(x, str) for x in to)):
                    continue  # a malformed list: not for it (protocol 4.6)
                if not R.for_me(mk, self.device):
                    continue  # for other phones: not downloaded, not acknowledged
            if mk["id"] != oid_text or mk["size"] != len(blob) or mk["sha256"] != hashlib.sha256(blob).hexdigest():
                got.append({"object": oid_text, "rejected": "does not match its marker"})
                continue
            try:
                kind, _, _, plain = R.open_object(blob, self.keys, self.inbox, R.id_bytes(oid_text))
            except R.Rejected as e:
                got.append({"object": oid_text, "rejected": str(e)})
                continue
            item = {"object": oid_text, "type": kind}
            if kind == "package":
                meta, files = R.read_package_zip(plain)
                item.update(doc=meta["doc"], version=meta["version"], title=meta["title"], sent=meta["sent"],
                            html=files["content.html"].decode("utf-8"), source=files["source.md"].decode("utf-8"),
                            resources=[r["path"] for r in meta["resources"]], sender=meta["from"]["name"])
                self.docs.append({k: item[k] for k in ("object", "doc", "version", "title")})
            else:
                item["body"] = json.loads(plain)
            self.storage.put("acks/%s.%s.json" % (oid_text, self.device), R.ack_file(now_text()))
            self.processed.add(oid_text)
            got.append(item)
        return got


def pair_by_code(storage_payload, typed, name, timeout=120):
    """The phone's side (A) of §8.3 on own storage: the storage typed in by hand, then the 8-letter code."""
    storage = storage_of(storage_payload)
    slot, secret = R.parse_code(typed)
    w = R.code_w(slot, secret)
    x = int.from_bytes(secrets.token_bytes(40), "big") % R.ORDER
    pa = R.add(R.mul(w, R.M), R.mul(x, R.G))
    pa_bytes = R.encode_point(pa)
    base = "pair/%s/" % slot
    if storage.get(base + "a") is not None:
        raise R.Rejected("the slot is taken")
    storage.put(base + "a", pa_bytes)
    until = time.time() + timeout

    def wait(name_):
        while time.time() < until:
            data = storage.get(base + name_)
            if data is not None:
                return data
            time.sleep(1)
        raise R.Rejected("the PC did not answer in time (%s)" % name_)

    pb_bytes = wait("b")
    k = R.mul(x, R.add(R.decode_point(pb_bytes), R.neg(R.mul(w, R.N))))
    tt = R.transcript(R.PHONE_ID, R.PC_ID, pa_bytes, pb_bytes, R.encode_point(k), w)
    ke, ka, kca, kcb, ca, cb = R.spake2_keys(tt, R.pairing_aad(slot))
    storage.put(base + "ca", ca)
    if wait("cb") != cb:
        raise R.Rejected("the PC's confirmation does not match: wrong code")
    bundle = R.open_bundle(ke, slot, wait("k"))
    payload = dict(bundle)
    for key in R.CREDENTIALS + ("url", "dir", "bucket", "prefix", "region", "style"):
        if key in storage_payload:
            payload[key] = storage_payload[key]
    if payload["t"] != storage_payload["t"]:
        raise R.Rejected("the bundle is for another kind of storage")
    phone = Phone(payload, name=name)
    phone.join()
    return phone


# ------------------------------------------------------------------------------------------------- the HTTP control


class Phones:
    def __init__(self, path):
        self.path, self.lock = path, threading.Lock()
        self.phones = {}
        if path and os.path.exists(path):
            for d, s in json.load(open(path, encoding="utf-8")).items():
                try:
                    self.phones[d] = Phone(s["payload"], d, s["name"], s["processed"], s["docs"], s.get("features"))
                except Exception as e:  # a payload of an older run that no longer opens
                    print("dropped", d, e, flush=True)

    def save(self):
        if self.path:
            tmp = self.path + ".tmp"
            with open(tmp, "w", encoding="utf-8") as f:
                json.dump({d: p.state() for d, p in self.phones.items()}, f)
            os.replace(tmp, self.path)

    def add(self, phone):
        with self.lock:
            self.phones[phone.device] = phone
            self.save()
        return phone


def handler_for(phones):
    class Handler(BaseHTTPRequestHandler):
        def reply(self, status, obj):
            body = json.dumps(obj, ensure_ascii=False).encode()
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            self.reply(200, {"ok": True}) if self.path == "/health" else self.reply(404, {"error": "not found"})

        def do_POST(self):
            try:
                n = int(self.headers.get("Content-Length") or 0)
                req = json.loads(self.rfile.read(n) or b"{}")
                route = self.path.rstrip("/")
                if route == "/join":
                    payload = R.qr_read(req["qr"], req.get("passphrase"))
                    # "device": one that was removed pairing again with its own id (PR54); else a new one.
                    phone = Phone(payload, device=req.get("device"), name=req.get("name") or "Stand-in phone", features=req.get("features"))
                    phone.join()
                    phones.add(phone)
                    return self.reply(200, {"device": phone.device, "t": payload["t"]})
                if route == "/pair":
                    phone = phones.add(pair_by_code(req["storage"], req["code"], req.get("name") or "Stand-in phone"))
                    return self.reply(200, {"device": phone.device})
                if route == "/receive":
                    phone = phones.phones[req["device"]]
                    with phones.lock:
                        got = phone.receive()
                        phones.save()
                    return self.reply(200, {"received": got, "registered": phone.registered()})
                if route == "/record":
                    # The phone's record written again: renamed, or updated to a version that reads "to" (4.5).
                    phone = phones.phones[req["device"]]
                    with phones.lock:
                        if "name" in req:
                            phone.name = req["name"]
                        if "features" in req:
                            phone.features = list(req["features"])
                        phone.join()
                        phones.save()
                    return self.reply(200, {"device": phone.device, "features": phone.features})
                if route == "/get":
                    data = storage_of(req["storage"]).get(req["path"])
                    return self.reply(200 if data is not None else 404, {"text": data.decode("utf-8", "replace") if data is not None else None})
                if route == "/leave":
                    phones.phones[req["device"]].leave()
                    return self.reply(200, {"left": True})
                if route == "/list":
                    storage = phones.phones[req["device"]].storage if "device" in req else storage_of(
                        R.qr_read(req["qr"], req.get("passphrase")) if "qr" in req else req["storage"])
                    return self.reply(200, {"files": list_all(storage)})
                return self.reply(404, {"error": "not found"})
            except KeyError as e:
                return self.reply(400, {"error": "missing or unknown: %s" % e})
            except (R.Rejected, StorageError, ValueError) as e:
                return self.reply(422, {"error": str(e)})
            except Exception as e:  # noqa: BLE001 - a test service says what went wrong
                return self.reply(500, {"error": "%s: %s" % (type(e).__name__, e)})

        def log_message(self, fmt, *args):
            print("%s %s" % (self.address_string(), fmt % args), flush=True)

    return Handler


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("command", choices=["serve", "join", "receive", "list", "make-bucket"])
    ap.add_argument("--port", type=int, default=8783)
    ap.add_argument("--state", default=os.path.expanduser("~/.tl-standin.json"))
    ap.add_argument("--qr")
    ap.add_argument("--passphrase")
    ap.add_argument("--name", default="Stand-in phone")
    ap.add_argument("--device")
    ap.add_argument("--url")
    ap.add_argument("--akid")
    ap.add_argument("--secret")
    ap.add_argument("--bucket")
    a = ap.parse_args()
    if a.command == "make-bucket":
        S3(a.url, "us-east-1", a.bucket, "", "path", a.akid, a.secret).make_bucket()
        print("bucket", a.bucket, "ready")
        return
    phones = Phones(a.state)
    if a.command == "serve":
        server = ThreadingHTTPServer(("0.0.0.0", a.port), handler_for(phones))
        print("stand-in phone on port", a.port, flush=True)
        server.serve_forever()
    elif a.command == "join":
        phone = phones.add(Phone(R.qr_read(a.qr, a.passphrase), name=a.name))
        phone.join()
        phones.save()
        print(phone.device)
    elif a.command == "receive":
        got = phones.phones[a.device].receive()
        phones.save()
        print(json.dumps(got, ensure_ascii=False, indent=1))
    elif a.command == "list":
        print("\n".join(list_all(storage_of(R.qr_read(a.qr, a.passphrase)))))


if __name__ == "__main__":
    main()
