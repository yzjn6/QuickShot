from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json, subprocess, sys, threading, time

seen = []
class Fixture(BaseHTTPRequestHandler):
    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        seen.append((self.path,body))
        if self.path == "/slow":
            time.sleep(2)
            return
        if self.path == "/redirect":
            self.send_response(307)
            self.send_header("Location","/unexpected")
            self.end_headers()
            return
        result=json.dumps({"translatedText":"测试译文"}).encode()
        self.send_response(200)
        self.send_header("Content-Type","application/json")
        self.send_header("Content-Length",str(len(result)))
        self.end_headers()
        self.wfile.write(result)
    def log_message(self,*args):
        pass

with ThreadingHTTPServer(("127.0.0.1",0),Fixture) as server:
    threading.Thread(target=server.serve_forever,daemon=True).start()
    subprocess.run([sys.argv[1],"http://127.0.0.1:%d/translate"%server.server_port],check=True,timeout=12)
    server.shutdown()
assert [path for path,_ in seen]==["/redirect","/slow","/translate"], seen
assert all(data==dict(q="fixture",source="en",target="zh",format="text") for _,data in seen)
print("localhost fixture received only permitted text and language fields")
