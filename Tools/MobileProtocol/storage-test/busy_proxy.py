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
"""
import argparse, http.client, http.server, json, threading, time, urllib.parse

state = {"busy": False, "mode": "forward", "retry": 120, "delay": 3, "every": 3, "count": 0, "since": time.time()}
lock = threading.Lock()


def handler_for(target):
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
                if "reset" in q or "busy" in q or "mode" in q:
                    state["count"] = 0
                    state["since"] = time.time()
                body = json.dumps(state).encode()
            self.reply(200, body, {"Content-Type": "application/json"})

        def forward(self):
            if self.path.startswith("/_ctl"):
                return self.control()
            length = int(self.headers.get("Content-Length") or 0)
            data = self.rfile.read(length) if length else None
            with lock:
                state["count"] += 1
                mode, retry, count = state["mode"], state["retry"], state["count"]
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
            headers = {k: v for k, v in self.headers.items() if k.lower() not in ("host", "connection", "content-length")}
            c.request(self.command, self.path, body=data, headers=headers)
            r = c.getresponse()
            body = r.read()
            if mode == "noslash" and self.command == "PROPFIND" and not path.endswith("/") and b"collection" in body.lower():
                c.close()
                return self.reply(404, b"not found", {"Content-Type": "text/plain"})
            self.reply(r.status, body, {k: v for k, v in r.getheaders() if k.lower() not in ("transfer-encoding", "connection", "content-length")})
            c.close()

        do_GET = do_PUT = do_DELETE = do_PROPFIND = do_MKCOL = do_MOVE = do_HEAD = do_POST = do_OPTIONS = forward

        def log_message(self, fmt, *args):
            pass

    return Handler


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=8784)
    ap.add_argument("--target", default="127.0.0.1:8780")
    a = ap.parse_args()
    http.server.ThreadingHTTPServer(("", a.port), handler_for(a.target)).serve_forever()


if __name__ == "__main__":
    main()
