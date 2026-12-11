"""Test stand-in for the Ollama and OpenAI HTTP APIs, used only by Ledge's UI self-test (Ollama itself can't be
installed in the build container). It answers in the documented formats and logs every request to a JSON-lines file
so the self-test can check what Ledge really sent (which model, which key, which blobs).
Usage: python3 ollama_standin.py <port> <logfile>"""
import hashlib, json, sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

PORT, LOG = int(sys.argv[1]), sys.argv[2]
KEY = "sk-selftest-123"
blobs = {}
models = {
    "llama3.2:3b": {"family": "llama", "parameter_size": "3.2B", "quantization_level": "Q4_K_M", "caps": ["completion", "tools"]},
    "llava:7b": {"family": "llama", "parameter_size": "7B", "quantization_level": "Q4_0", "caps": ["completion", "vision"]},
    "nomic-embed-text:latest": {"family": "nomic-bert", "parameter_size": "137M", "quantization_level": "F16", "caps": ["embedding"]},
}


def log(entry):
    with open(LOG, "a") as f:
        f.write(json.dumps(entry) + "\n")


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send(self, code, obj=None):
        body = b"" if obj is None else json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(body)

    def body(self):
        n = int(self.headers.get("Content-Length") or 0)
        return self.rfile.read(n) if n else b""

    def do_HEAD(self):
        log({"method": "HEAD", "path": self.path})
        if self.path.startswith("/api/blobs/"):
            return self.send(200 if self.path.split("/")[-1] in blobs else 404)
        self.send(404)

    def do_GET(self):
        auth = self.headers.get("Authorization", "")
        log({"method": "GET", "path": self.path, "auth": auth})
        if self.path == "/api/tags":
            return self.send(200, {"models": [{"name": n, "size": 2_000_000_000, "details": {"format": "gguf", "family": m["family"], "parameter_size": m["parameter_size"], "quantization_level": m["quantization_level"]}} for n, m in models.items()]})
        if self.path == "/v1/models":
            if auth != "Bearer " + KEY:
                return self.send(401, {"error": {"message": "Incorrect API key provided"}})
            return self.send(200, {"object": "list", "data": [{"id": i, "owned_by": "selftest"} for i in ["gpt-4o-mini", "text-embedding-3-small", "whisper-1", "dall-e-3"]]})
        self.send(404, {"error": "not found"})

    def do_POST(self):
        raw = self.body()
        auth = self.headers.get("Authorization", "")
        if self.path.startswith("/api/blobs/"):
            digest = self.path.split("/")[-1]
            ok = "sha256:" + hashlib.sha256(raw).hexdigest() == digest
            log({"method": "POST", "path": self.path, "bytes": len(raw), "digest_ok": ok})
            if not ok:
                return self.send(400, {"error": "digest mismatch"})
            blobs[digest] = len(raw)
            return self.send(201)
        data = json.loads(raw or b"{}")
        log({"method": "POST", "path": self.path, "auth": auth, "json": data})
        if self.path == "/api/show":
            m = models.get(data.get("model"))
            if not m:
                return self.send(404, {"error": "model not found"})
            return self.send(200, {"capabilities": m["caps"], "model_info": {m["family"] + ".context_length": 131072}})
        if self.path == "/api/create":
            files = data.get("files", {})
            if not files or any(d not in blobs for d in files.values()):
                return self.send(400, {"error": "missing blob"})
            models[data["model"] + ":latest"] = {"family": "llama", "parameter_size": "tiny", "quantization_level": "F32", "caps": ["completion"]}
            return self.send(200, {"status": "success"})
        if self.path in ("/v1/chat/completions", "/chat/completions"):
            if self.path == "/chat/completions" and auth != "Bearer " + KEY:
                return self.send(401, {"error": {"message": "Incorrect API key provided"}})
            model = data.get("model")
            return self.send(200, {"choices": [{"message": {"role": "assistant", "content": f"OK (stand-in, model {model})"}}]})
        self.send(404, {"error": "not found"})


ThreadingHTTPServer(("127.0.0.1", PORT), H).serve_forever()
