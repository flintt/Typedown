"""The simulated storage over HTTP, so real clients (the phone's Kotlin OwnInbox/StorageClient) run against it: WebDAV
under /dav/ and S3 (path style) at /<bucket>/, the same SimStorage and knobs as in-process, plus a control API
under /_sim/ that runs the Python PC (model.Pc, today's or a fixed policy) on the same storage and checks the
invariants with the phones' state as they report it.

    python3 -m sim.server --port 8790            # from Tools/MobileProtocol

Who made a request is the user name: WebDAV Basic user, S3 access key id (the phone's name in the tests). No
signature is checked. Faults map to HTTP: busy -> 503/429 with Retry-After; drop -> the connection closed without an
answer (before or after the change was made); timeout -> the same (a slow answer would only slow the tests down);
partial -> a truncated file left (knob) and the connection closed; full -> 507.

Control (JSON in, JSON out):
  POST /_sim/reset   {"seed", "policy", "topology"}   a new world: the topology's PCs (no phones: the clients are)
  POST /_sim/knobs   {"fault_rate", "list_lag", "ghost_lag", "stale_lag", "fault_kinds", "partial_leaves_file",
                      "strict_slash", "page_size", "scheduled": [{"method", "path_contains", "who", "kind", "status",
                      "retry_after", "applied"}]}
  POST /_sim/clock   {"advance": seconds}             -> {"t"}
  POST /_sim/pc      {"pc", "action": send|open|remove|startover|recall|qr, "path", "content", "device", "to"}
  POST /_sim/phone   the phone's state (see ExternalPhone)  -> violations so far
  POST /_sim/calm    faults and lag off, then settled
  POST /_sim/check   {"after_expiry"}                 -> quiescence checks with the reported phone states
  GET  /_sim/state   files (no lag), violations, trace tail
"""
import argparse
import base64
import json
import random
import re
import sys
import threading
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

from . import model, world as worldmod
from .model import Library
from .run import POLICIES
from .simstore import Fault

LOCK = threading.RLock()
STATE = {"world": None, "strict_slash": True, "page_size": 1000}
S3NS = "http://s3.amazonaws.com/doc/2006-03-01/"


class ExternalPhone:
    """A phone that is a real client: what the world needs of it, as it last reported (POST /_sim/phone)."""

    def __init__(self, name):
        self.name = name
        self.device = ""
        self.features = []
        self.vault = {}
        self.gone = {}
        self.library = Library()
        self.dormant = False

    def removed_by_pc(self, inbox):
        return self.gone.get(inbox) is True or self.gone.get(inbox + "/restarted") is True

    def restart(self):
        pass

    def update(self, o):
        self.device = o["device"]
        self.features = o.get("features", [])
        self.vault = {i: {"root": v["root"], "kid": {}, "pc": ""} for i, v in o.get("inboxes", {}).items()}
        self.gone = {}
        for i, v in o.get("inboxes", {}).items():
            if v.get("removed"):
                self.gone[i] = True
            if v.get("restarted"):
                self.gone[i + "/restarted"] = True
        lib = Library()
        lib.highest = {k: int(v) for k, v in o.get("highest", {}).items()}
        lib.recalled = {k: int(v) for k, v in o.get("recalled", {}).items()}
        lib.seen = set(o.get("seen", []))
        for doc, d in o.get("docs", {}).items():
            lib.docs[doc] = {"version": int(d["version"]), "inbox": d.get("inbox"), "content": d.get("content"),
                             "path": d.get("path"), "from": d.get("from"), "root": self.vault.get(d.get("inbox"), {}).get("root")}
        self.library = lib


def new_world(seed, policy, topology):
    topo = dict(worldmod.TOPOLOGIES[topology])
    topo["phones"] = []
    worldmod.TOPOLOGIES["_server"] = topo
    w = worldmod.World(seed=seed, policy=POLICIES[policy], topology="_server")
    w.external = {}
    return w


def world():
    if STATE["world"] is None:
        STATE["world"] = new_world(0, "today", "a-1pc-3phones")
    return STATE["world"]


def external(w, name):
    if name not in w.external:
        ph = ExternalPhone(name)
        w.external[name] = ph
        w.phones.append(ph)
    return w.external[name]


def run_pc(w, o):
    pc = w.pc_by_name(o.get("pc", w.pcs[0].name))
    action = o["action"]
    if action == "qr":
        return {"qr": pc.qr()}
    if action == "send":
        gen = pc.send(o["path"], o["content"], o.get("to"))
    elif action == "open":
        gen = pc.open_dialog()
    elif action == "remove":
        gen = pc.remove_phone(o["device"])
    elif action == "startover":
        gen = pc.setup()
    elif action == "recall":
        gen = pc.recall(o["path"])
    elif action == "crash":
        w.crash(pc)
        return {"result": "crashed"}
    else:
        raise ValueError(action)
    t = w.run_now(pc, action, gen)
    w.drain()  # its background clean-up too
    return {"result": t.result, "error": str(t.error) if t.error else None, "qr": pc.qr()}


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *a):
        pass

    # ------------------------------------------------------------------------------------------------ plumbing
    def body(self):
        n = int(self.headers.get("Content-Length") or 0)
        return self.rfile.read(n) if n else b""

    def answer(self, status, body=b"", ctype="application/octet-stream", headers=None):
        self.send_response(status)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        for k, v in (headers or {}).items():
            self.send_header(k, v)
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(body)

    def json_answer(self, obj, status=200):
        self.answer(status, json.dumps(obj, ensure_ascii=False).encode(), "application/json")

    def drop(self):
        self.close_connection = True
        try:
            self.connection.shutdown(2)
        except OSError:
            pass

    def who(self):
        a = self.headers.get("Authorization", "")
        if a.startswith("Basic "):
            try:
                return base64.b64decode(a[6:]).decode().split(":", 1)[0]
            except Exception:
                return "?"
        m = re.search(r"Credential=([^/]+)/", a)
        return m.group(1) if m else "?"

    def fault(self, f, write_body=None):
        if f.kind == "busy":
            h = {"Retry-After": str(f.retry_after)} if f.retry_after is not None else {}
            self.answer(f.status, b"busy", "text/plain", h)
        elif f.kind == "full":
            self.answer(507, b"insufficient storage", "text/plain")
        else:
            self.drop()

    def dispatch(self):
        path = urllib.parse.urlsplit(self.path)
        with LOCK:
            try:
                if path.path.startswith("/_sim/"):
                    return self.control(path.path[6:])
                if path.path.startswith("/dav/"):
                    return self.dav(urllib.parse.unquote(path.path[5:]))
                # S3, path style: /<bucket>/<key> (an endpoint has no path of its own in SigV4's path style)
                return self.s3(path)
            except Fault as f:
                self.fault(f)

    do_GET = do_PUT = do_DELETE = do_PROPFIND = do_MKCOL = do_POST = do_HEAD = dispatch

    # ---------------------------------------------------------------------------------------------- WebDAV
    def dav(self, rel):
        s = world().store
        who = self.who()
        m = self.command
        body = self.body() if m in ("PUT", "PROPFIND", "MKCOL", "POST") else b""
        is_dir = rel == "" or rel.endswith("/")
        if m == "PROPFIND":
            depth = self.headers.get("Depth", "1")
            if not is_dir:
                if s.exists_dir(rel + "/") and rel + "/" not in ("",):
                    # Synology-like: a collection asked for without its "/" is not found
                    if STATE["strict_slash"]:
                        s._record(who, "PROPFIND", rel, "404 (no slash)")
                        return self.answer(404)
                    rel, is_dir = rel + "/", True
                else:
                    e = s.files.get(s.key(rel))
                    if e is None:
                        return self.answer(404)
                    return self.answer(207, multistatus([(rel, False, len(e.data), e.mtime)]), "application/xml; charset=utf-8")
            if not s.exists_dir(rel):
                s._record(who, "LIST", rel, "404")
                return self.answer(404)
            entries = s.list(rel, who)
            items = [(rel, True, 0, None)]
            if depth != "0":
                items += [(rel + n + ("/" if d else ""), d, size, mt) for (n, size, mt, d) in entries]
            return self.answer(207, multistatus(items), "application/xml; charset=utf-8")
        if m in ("GET", "HEAD"):
            if is_dir:
                return self.answer(404 if not s.exists_dir(rel) else 200, b"")
            data = s.get(rel, who)
            return self.answer(404, b"") if data is None else self.answer(200, data)
        if m == "PUT":
            parent = rel.rsplit("/", 1)[0] + "/" if "/" in rel else ""
            if parent and not s.exists_dir(parent):
                s._record(who, "PUT", rel, "409")
                return self.answer(409)
            try:
                s.put(rel, body, who)
            except Fault as f:
                return self.fault(f)
            return self.answer(201)
        if m == "DELETE":
            if is_dir:
                s.delete_folder(rel, who)
                return self.answer(204)
            existed = s.delete(rel, who)
            return self.answer(204 if existed else 404)
        if m == "MKCOL":
            if s.exists_dir(rel if is_dir else rel + "/"):
                return self.answer(405)
            s.mkcol(rel if is_dir else rel + "/", who)
            return self.answer(201)
        self.answer(405)

    # -------------------------------------------------------------------------------------------------- S3
    def s3(self, path):
        s = world().store
        who = self.who()
        parts = urllib.parse.unquote(path.path[1:]).split("/", 1)
        bucket, key = parts[0], parts[1] if len(parts) > 1 else ""
        q = dict(urllib.parse.parse_qsl(path.query, keep_blank_values=True))
        m = self.command
        body = self.body() if m == "PUT" else b""
        if m == "GET" and key == "" and q.get("list-type") == "2":
            prefix = q.get("prefix", "")
            folder = prefix if prefix.endswith("/") or prefix == "" else prefix.rsplit("/", 1)[0] + "/" if "/" in prefix else ""
            entries = s.list(folder, who)
            out = []
            for (n, size, mt, d) in entries:
                full = folder + n + ("/" if d else "")
                if full.startswith(prefix):
                    out.append((full, d, size, mt))
            start = int(q.get("continuation-token") or 0)
            size_page = min(int(q.get("max-keys") or 1000), STATE["page_size"])
            page = out[start:start + size_page]
            more = start + size_page < len(out)
            x = ['<?xml version="1.0" encoding="UTF-8"?><ListBucketResult xmlns="%s"><Name>%s</Name><Prefix>%s</Prefix>' % (S3NS, xe(bucket), xe(prefix))]
            for (full, d, size, mt) in page:
                if d:
                    x.append("<CommonPrefixes><Prefix>%s</Prefix></CommonPrefixes>" % xe(full))
                else:
                    x.append("<Contents><Key>%s</Key><Size>%d</Size><LastModified>%s</LastModified></Contents>" % (xe(full), size, iso(mt)))
            x.append("<IsTruncated>%s</IsTruncated>" % ("true" if more else "false"))
            if more:
                x.append("<NextContinuationToken>%d</NextContinuationToken>" % (start + size_page))
            x.append("</ListBucketResult>")
            return self.answer(200, "".join(x).encode(), "application/xml")
        if m in ("GET", "HEAD"):
            data = s.get(key, who)
            return self.answer(404, b"<Error><Code>NoSuchKey</Code></Error>", "application/xml") if data is None else self.answer(200, data)
        if m == "PUT":
            try:
                s.put(key, body, who)
            except Fault as f:
                return self.fault(f)
            return self.answer(200)
        if m == "DELETE":
            s.delete(key, who)
            return self.answer(204)
        self.answer(405)

    # ---------------------------------------------------------------------------------------------- control
    def control(self, what):
        raw = self.body() if self.command == "POST" else b""
        o = json.loads(raw) if raw else {}
        w = world()
        if what == "reset":
            STATE["world"] = new_world(int(o.get("seed", 0)), o.get("policy", "today"), o.get("topology", "a-1pc-3phones"))
            STATE["strict_slash"], STATE["page_size"] = True, 1000
            w = STATE["world"]
            w.store.fault_rate = 0
            return self.json_answer({"pcs": [{"name": p.name, "folder": p.folder, "qr": p.qr()} for p in w.pcs]})
        if what == "knobs":
            s = w.store
            for k in ("fault_rate", "list_lag", "ghost_lag", "stale_lag", "partial_leaves_file"):
                if k in o:
                    setattr(s, k, o[k])
            if "fault_kinds" in o:
                s.fault_kinds = list(o["fault_kinds"])
            if "strict_slash" in o:
                STATE["strict_slash"] = bool(o["strict_slash"])
            if "page_size" in o:
                STATE["page_size"] = int(o["page_size"])
            for f in o.get("scheduled", []):
                def pred(method, path, who, f=f):
                    return (f.get("method") in (None, method)) and f.get("path_contains", "") in path and f.get("who") in (None, who)

                def make(method, path, f=f):
                    return Fault(f["kind"], f.get("status", 0), f.get("retry_after"), f.get("applied", False), method, path)
                s.scheduled.append((pred, make))
            return self.json_answer({"ok": True})
        if what == "clock":
            w.clock.advance(float(o.get("advance", 0)))
            return self.json_answer({"t": w.clock.t})
        if what == "pc":
            return self.json_answer(run_pc(w, o))
        if what == "phone":
            ph = external(w, o["name"])
            ph.device = o.get("device", ph.device)
            if "joining" in o:
                (w.joining.add if o["joining"] else w.joining.discard)(o["name"])
                for inbox in o.get("joined", []):
                    w.removed.pop((inbox, o["device"]), None)
                if "inboxes" not in o:
                    return self.json_answer({"ok": True})
            ph.update(o)
            return self.json_answer({"violations": [repr(v) for v in w.violations]})
        if what == "calm":
            w.store.calm()
            w.drain()
            w.store.settle()
            return self.json_answer({"ok": True})
        if what == "check":
            # acknowledgements of things the phones did not keep (the external phones' acks, from the files)
            for ph in w.external.values():
                for pc in w.pcs:
                    if pc.saved is None:
                        continue
                    for p, d in w.store.snapshot(pc.folder + "acks/").items():
                        a = model.ref.parse_ack_name(p.rsplit("/", 1)[1])
                        if a and a[1] == ph.device:
                            ob = w.objects.get(a[0])
                            if ob is not None and ob["inbox"] in ph.vault and not w.got(ph, ob):
                                w.violate("I3-ack-unkept", "%s acknowledged %s (%s v%d) without keeping it" % (ph.name, a[0][:6], ob["path"], ob["version"]))
            w.check_quiet(bool(o.get("after_expiry")))
            return self.json_answer({"violations": [{"code": v.code, "message": v.message} for v in w.violations],
                                     "codes": sorted(w.codes)})
        if what == "state":
            return self.json_answer({"t": w.clock.t, "files": sorted(w.store.snapshot().keys()), "codes": sorted(w.codes),
                                     "violations": [repr(v) for v in w.violations], "trace": w.trace[-200:],
                                     "requests": w.store.log[-200:]})
        self.answer(404)


def multistatus(items):
    x = ['<?xml version="1.0" encoding="utf-8"?><D:multistatus xmlns:D="DAV:">']
    for (rel, d, size, mt) in items:
        href = "/dav/" + urllib.parse.quote(rel)
        x.append("<D:response><D:href>%s</D:href><D:propstat><D:prop>" % xe(href))
        x.append("<D:resourcetype>%s</D:resourcetype>" % ("<D:collection/>" if d else ""))
        if not d:
            x.append("<D:getcontentlength>%d</D:getcontentlength>" % size)
        if mt is not None:
            x.append("<D:getlastmodified>%s</D:getlastmodified>" % http_date(mt))
        x.append("</D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>")
    x.append("</D:multistatus>")
    return "".join(x).encode()


def xe(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def iso(t):
    return model.rfc3339(t or 0).replace("Z", ".000Z")


def http_date(t):
    import email.utils
    return email.utils.formatdate(model.Clock.EPOCH + (t or 0), usegmt=True)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--host", default="0.0.0.0")
    ap.add_argument("--port", type=int, default=8790)
    a = ap.parse_args()
    srv = ThreadingHTTPServer((a.host, a.port), Handler)
    print("simulated storage on http://%s:%d/ (WebDAV /dav/, S3 /<bucket>/, control /_sim/)" % (a.host, a.port), flush=True)
    try:
        srv.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    sys.exit(main())
