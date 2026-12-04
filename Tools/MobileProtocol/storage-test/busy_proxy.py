#!/usr/bin/env python3
"""A WebDAV server that can be told to refuse (PR33, 2026-12-04): forwards every request to the test WsgiDAV
(127.0.0.1:8780) and counts them; switched to "busy" it answers 503 with a Retry-After instead, as Jianguoyun does past its
request limit. The case checks that the PC stops asking.

    busy_proxy.py --port 8784 --target 127.0.0.1:8780
    GET /_ctl                     {"busy": false, "count": 12, "since": ...}  (the count since the last reset)
    GET /_ctl?busy=1&retry=120    refuse from now on (Retry-After: 120); busy=0 forwards again
    GET /_ctl?reset=1             the count back to 0
"""
import argparse, http.client, http.server, json, threading, time, urllib.parse

state = {"busy": False, "retry": 120, "count": 0, "since": time.time()}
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
                if "retry" in q:
                    state["retry"] = int(q["retry"][0])
                if "reset" in q or "busy" in q:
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
                busy, retry = state["busy"], state["retry"]
            if busy:
                return self.reply(503, b"busy", {"Retry-After": str(retry), "Content-Type": "text/plain"})
            c = http.client.HTTPConnection(host, int(port), timeout=60)
            headers = {k: v for k, v in self.headers.items() if k.lower() not in ("host", "connection", "content-length")}
            c.request(self.command, self.path, body=data, headers=headers)
            r = c.getresponse()
            body = r.read()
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
