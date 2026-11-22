"""Loopback-only network interruption fixture for Unity Play Mode."""

from http.client import HTTPConnection
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from os import environ
from threading import Event

backend = ("127.0.0.1", int(environ.get("ALGOVENTURE_PROXY_BACKEND_PORT", "18081")))
offline = Event()
completion_unavailable = Event()


class FixtureProxy(BaseHTTPRequestHandler):
    def handle_request(self):
        body = self.rfile.read(int(self.headers.get("Content-Length", "0")))
        if self.path == "/_fixture/network" and self.command == "PUT":
            if body == b"offline":
                offline.set()
            elif body == b"online":
                offline.clear()
                completion_unavailable.clear()
            elif body == b"completion-unavailable":
                offline.clear()
                completion_unavailable.set()
            else:
                self.send_error(400)
                return
            self.send_response(204)
            self.end_headers()
            return
        if offline.is_set() or (completion_unavailable.is_set()
                                and self.command == "POST" and self.path == "/api/game/me/completions"):
            self.respond(503, {"Content-Type": "application/json"}, b'{"message":"QA network unavailable"}')
            return
        connection = HTTPConnection(*backend, timeout=15)
        try:
            headers = {k: v for k, v in self.headers.items() if k.lower() not in ("host", "connection", "content-length")}
            connection.request(self.command, self.path, body if body else None, headers)
            response = connection.getresponse()
            self.respond(response.status, {"Content-Type": response.getheader("Content-Type", "application/json")}, response.read())
        except OSError:
            self.send_error(502)
        finally:
            connection.close()

    def respond(self, status, headers, body):
        self.send_response(status)
        for key, value in headers.items():
            self.send_header(key, value)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        if body:
            self.wfile.write(body)

    do_GET = do_POST = do_PUT = do_DELETE = handle_request


if __name__ == "__main__":
    with ThreadingHTTPServer(("127.0.0.1", int(environ.get("ALGOVENTURE_PROXY_PORT", "18082"))), FixtureProxy) as proxy:
        proxy.serve_forever()
