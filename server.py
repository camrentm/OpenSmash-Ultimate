# stand-in for GameBanana on this PC only: every mod number is given the next made-up zip; speed in bytes a second from speed.txt
import http.server, json, os, sys, time
HERE = os.path.dirname(os.path.abspath(__file__)); PORT = 9438; given = {}
def say(t): print(time.strftime("%H:%M:%S"), t, flush=True)
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        path = self.path.split("?")[0]
        if path.startswith("/apiv11/"):
            n = given.setdefault(path, len(given) % 8 + 1); size = os.path.getsize(f"{HERE}/zips/made-up-{n}.zip")
            say(f"asked {path} -> {n}")
            b = json.dumps({"_sName": f"Made up {n}", "_aPreviewMedia": {}, "_aSubmitter": {"_sName": "nobody"}, "_aCategory": {"_sName": "Test"},
                "_aFiles": [{"_idRow": n, "_sFile": f"made-up-{n}.zip", "_nFilesize": size, "_sAvResult": "clean", "_sDownloadUrl": f"http://127.0.0.1:{PORT}/file/{n}"}]}).encode()
            self.send_response(200); self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b); return
        n = int(path.rsplit("/", 1)[1]); data = open(f"{HERE}/zips/made-up-{n}.zip", "rb").read(); rate = float(open(f"{HERE}/speed.txt").read())
        self.send_response(200); self.send_header("Content-Length", str(len(data))); self.end_headers(); say(f"download {n} begins"); t = time.time(); sent = 0
        try:
            while sent < len(data):
                self.wfile.write(data[sent:sent + 16384]); sent += 16384; time.sleep(max(0, t + sent / rate - time.time()))
            say(f"download {n} whole in {time.time() - t:.1f} s")
        except OSError as e: say(f"download {n} broken off after {sent} bytes")
http.server.ThreadingHTTPServer(("127.0.0.1", PORT), H).serve_forever()
