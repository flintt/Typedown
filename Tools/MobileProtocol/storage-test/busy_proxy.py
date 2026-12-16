#!/usr/bin/env python3
"""A WebDAV server that can be told to misbehave (PR33, 2026-12-04; the failure classes the user's services showed):
forwards every request to the test WsgiDAV (127.0.0.1:8780) and counts them, or, as told, fails the way a service does.

    busy_proxy.py --port 8784 --target 127.0.0.1:8780
    GET /_ctl                         {"mode": "forward", "count": 12, ...}  (the count since the last reset)
    GET /_ctl?busy=1&retry=120        503 with Retry-After: 120 from now on (Jianguoyun past its limit); busy=0 forwards
    GET /_ctl?mode=forward            everything forwarded (also busy=0)
    GET /_ctl?mode=silent             every request read and never answered, the connection held open
    GET /_ctl?mode=dropidle           the first request on a connection answered (kept alive), any later one on it never
                                      (a kept-alive connection a gateway dropped without a word)
    GET /_ctl?mode=slow&delay=3       each answer after 3 s
    GET /_ctl?mode=flaky&every=3      every third request answered 500, the rest forwarded
    GET /_ctl?mode=noslash            PROPFIND of a collection without its trailing "/" answered 404 (Synology)
    GET /_ctl?mode=jianguoyun         PROPFIND Depth: infinity and MKCOL directly under /dav/ refused (403)
    GET /_ctl?reset=1                 the count back to 0
  Remote documents (docs/remote-tree-design.md §4.1, 2026-12-16):
    GET /_ctl?mode=noetag             no ETag header, no <getetag>/<ETag> in a listing
    GET /_ctl?mode=weaketag           every ETag given as weak (W/"...")
    GET /_ctl?mode=gzipetag           a GET's ETag gets "-gzip" (Apache's compressed answer); If-Match with it fails
    GET /_ctl?mode=touchetag          ETags carry a generation ("...-g1"); /_ctl?touch=1 starts the next one: every file's
                                      ETag changes and its content does not (a sync client touched it)
    GET /_ctl?mode=ignoreifmatch      If-Match taken off writes (a server that ignores it)
    GET /_ctl?mode=ignoreifnonematch  If-None-Match taken off writes
    GET /_ctl?mode=full               PUT answered 507
    GET /_ctl?mode=locked             PUT, MOVE, DELETE answered 423
    GET /_ctl?mode=cutput             a PUT's body read half way, then the connection closed without an answer
    GET /_ctl?mode=auth               everything answered 401 (the password was changed elsewhere)
    GET /_ctl?mode=lie200             PUT answered 201 and not written
    GET /_ctl?mode=html200            GET answered 200 with an HTML login page
    GET /_ctl?mode=redirect           everything answered 302 to another host
    GET /_ctl?mode=stale              PROPFIND and GET answered as they were when stale was set (a cache's old list)
    GET /_ctl?mode=forward&methods=1  the count of each method since the reset, in "methods"
  --keep-host forwards the client's Host header (S3: the signature names it; port 8785 in front of MinIO).
"""
import re
import argparse, http.client, http.server, json, threading, time, urllib.parse

state = {"busy": False, "mode": "forward", "retry": 120, "delay": 3, "every": 3, "count": 0, "since": time.time(), "gen": 1, "methods": {}}
# The last answer to each read (method, path, depth), and the copy taken when stale was set.
cache, frozen = {}, {}
ETAG_ELEMENT = re.compile(rb"<([A-Za-z0-9]*:?(?:getetag|ETag))>(.*?)</\1>", re.S)
LOGIN_PAGE = b"<!DOCTYPE html><html><head><title>Sign in to the network</title></head><body><form>Wi-Fi login</form></body></html>"


def rewrite_etag(value, mode, method):
    """An ETag as the mode gives it (value with its quotes)."""
    if mode == "weaketag" and not value.startswith("W/"):
        return "W/" + value
    if mode == "gzipetag" and method == "GET":
        return value[:-1] + '-gzip"' if value.endswith('"') else value + "-gzip"
    if mode == "touchetag":
        return value[:-1] + '-g%d"' % state["gen"] if value.endswith('"') else value + "-g%d" % state["gen"]
    return value


def rewrite_body(body, mode, method):
    if mode == "noetag":
        return ETAG_ELEMENT.sub(b"", re.sub(rb"<[A-Za-z0-9]*:?getetag\s*/>", b"", body))
    if mode in ("weaketag", "touchetag"):
        def one(m):
            raw = m.group(2).decode("utf-8", "replace")
            value = rewrite_etag(raw.replace("&quot;", '"').replace("&#34;", '"'), mode, method)
            return b"<%s>%s</%s>" % (m.group(1), value.replace('"', "&quot;").encode(), m.group(1))
        return ETAG_ELEMENT.sub(one, body)
    return body
lock = threading.Lock()


def handler_for(target, keep_host=False):
    host, port = target.split(":")

    class Handler(http.server.BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def reply(self, status, body=b"", headers=None):
            self.send_response(status)
            for k, v in (headers or {}).items():
                self.send_header(k, v)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def control(self):
            q = urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query)
            with lock:
                if "busy" in q:
                    state["busy"] = q["busy"][0] == "1"
                    state["mode"] = "busy" if state["busy"] else "forward"
                if "mode" in q:
                    state["mode"] = q["mode"][0]
                    state["busy"] = state["mode"] == "busy"
                for key in ("delay", "every"):
                    if key in q:
                        state[key] = float(q[key][0]) if key == "delay" else int(q[key][0])
                if "retry" in q:
                    state["retry"] = int(q["retry"][0])
                if "touch" in q:
                    state["gen"] += 1
                if q.get("mode") == ["stale"]:
                    frozen.clear()
                    frozen.update(cache)
                if "reset" in q or "busy" in q or "mode" in q:
                    state["count"] = 0
                    state["methods"] = {}
                    state["since"] = time.time()
                body = json.dumps(state).encode()
            self.reply(200, body, {"Content-Type": "application/json"})

        def forward(self):
            if self.path.startswith("/_ctl"):
                return self.control()
            length = int(self.headers.get("Content-Length") or 0)
            with lock:
                state["count"] += 1
                state["methods"][self.command] = state["methods"].get(self.command, 0) + 1
                mode, retry, count = state["mode"], state["retry"], state["count"]
            if mode == "cutput" and self.command == "PUT" and length > 1:
                # Half the body read, then the connection closed: no answer.
                self.rfile.read(length // 2)
                self.close_connection = True
                try:
                    import socket
                    self.connection.shutdown(socket.SHUT_RDWR)
                except OSError:
                    pass
                return
            data = self.rfile.read(length) if length else None
            if mode == "auth":
                return self.reply(401, b"wrong password", {"WWW-Authenticate": 'Basic realm="test"', "Content-Type": "text/plain"})
            if mode == "full" and self.command == "PUT":
                return self.reply(507, b"insufficient storage", {"Content-Type": "text/plain"})
            if mode == "locked" and self.command in ("PUT", "MOVE", "DELETE"):
                return self.reply(423, b"locked", {"Content-Type": "text/plain"})
            if mode == "lie200" and self.command == "PUT":
                return self.reply(201, b"", {"ETag": '"lie-%d"' % count})
            if mode == "html200" and self.command == "GET":
                return self.reply(200, LOGIN_PAGE, {"Content-Type": "text/html; charset=utf-8"})
            if mode == "redirect":
                return self.reply(302, b"", {"Location": "http://elsewhere.invalid" + self.path})
            key = (self.command, urllib.parse.urlparse(self.path).path, self.headers.get("Depth") or "")
            if mode == "stale" and self.command in ("GET", "PROPFIND") and key in frozen:
                st, hd, bd = frozen[key]
                return self.reply(st, bd, hd)
            served = getattr(self, "served", 0)
            self.served = served + 1
            if mode == "busy":
                return self.reply(503, b"busy", {"Retry-After": str(retry), "Content-Type": "text/plain"})
            if mode == "silent" or (mode == "dropidle" and served >= 1):
                # Read, never answered; the connection stays open until the client gives up (or ten minutes).
                time.sleep(600)
                self.close_connection = True
                return
            if mode == "slow":
                time.sleep(state["delay"])
            if mode == "flaky" and count % max(1, state["every"]) == 0:
                return self.reply(500, b"flaky", {"Content-Type": "text/plain"})
            path = urllib.parse.urlparse(self.path).path
            if mode == "jianguoyun":
                if self.command == "PROPFIND" and (self.headers.get("Depth") or "").lower() == "infinity":
                    return self.reply(403, b"Depth: infinity refused", {"Content-Type": "text/plain"})
                if self.command == "MKCOL" and path.rstrip("/").count("/") == 2 and path.startswith("/dav/"):
                    return self.reply(403, b"no new folders at the root", {"Content-Type": "text/plain"})
            c = http.client.HTTPConnection(host, int(port), timeout=60)
            dropped = ("connection", "content-length") if keep_host else ("host", "connection", "content-length")
            if mode == "ignoreifmatch":
                dropped += ("if-match",)
            if mode == "ignoreifnonematch":
                dropped += ("if-none-match",)
            headers = {k: v for k, v in self.headers.items() if k.lower() not in dropped}
            # A MOVE's or COPY's Destination names this proxy: the server is given its own address (WsgiDAV answers 502 to
            # a destination on another server).
            for k in [k for k in headers if k.lower() == "destination"]:
                d = urllib.parse.urlparse(headers[k])
                headers[k] = d._replace(netloc="%s:%s" % (host, port)).geturl()
            if mode == "touchetag" and "If-Match" in headers:
                m = re.match(r'^(W/)?"(.*)-g(\d+)"$', headers["If-Match"].strip())
                if m and int(m.group(3)) != state["gen"]:
                    return self.reply(412, b"changed", {"Content-Type": "text/plain"})
                if m:
                    headers["If-Match"] = '%s"%s"' % (m.group(1) or "", m.group(2))
            if mode == "gzipetag" and "If-Match" in headers and headers["If-Match"].endswith('-gzip"'):
                return self.reply(412, b"no such version", {"Content-Type": "text/plain"})
            c.request(self.command, self.path, body=data, headers=headers)
            r = c.getresponse()
            body = r.read()
            if mode == "noslash" and self.command == "PROPFIND" and not path.endswith("/") and b"collection" in body.lower():
                c.close()
                return self.reply(404, b"not found", {"Content-Type": "text/plain"})
            out = {}
            for k, v in r.getheaders():
                if k.lower() in ("transfer-encoding", "connection", "content-length"):
                    continue
                if k.lower() == "etag":
                    if mode == "noetag":
                        continue
                    v = rewrite_etag(v, mode, self.command)
                out[k] = v
            body = rewrite_body(body, mode, self.command)
            if self.command in ("GET", "PROPFIND") and r.status < 400:
                with lock:
                    cache[key] = (r.status, out, body)
            if self.command == "HEAD":
                # No body, and the Content-Length is the object's (S3 sizes come from it).
                self.send_response(r.status)
                for k, v in out.items():
                    self.send_header(k, v)
                self.send_header("Content-Length", r.getheader("Content-Length") or "0")
                self.end_headers()
            else:
                self.reply(r.status, body, out)
            c.close()

        do_GET = do_PUT = do_DELETE = do_PROPFIND = do_MKCOL = do_MOVE = do_COPY = do_HEAD = do_POST = do_OPTIONS = forward

        def log_message(self, fmt, *args):
            pass

    return Handler


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=8784)
    ap.add_argument("--target", default="127.0.0.1:8780")
    ap.add_argument("--keep-host", action="store_true")
    a = ap.parse_args()
    http.server.ThreadingHTTPServer(("", a.port), handler_for(a.target, a.keep_host)).serve_forever()


if __name__ == "__main__":
    main()
