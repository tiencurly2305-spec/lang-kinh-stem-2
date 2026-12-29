"""Exercise the managed AURA child and the unchanged CAST relay side by side."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import http.client
import json
import os
from pathlib import Path
from queue import Queue
import secrets
import socket
import ssl
import statistics
import subprocess
import sys
import tempfile
import threading
import time
from urllib.parse import parse_qs, urlsplit

GEMINI = Path(__file__).resolve().parents[1]
LOOPBACK = "127.0.0.1"


def free_port():
    with socket.socket() as sock:
        sock.bind((LOOPBACK, 0))
        return sock.getsockname()[1]


def request_http(conn, path, body=None, **headers):
    if isinstance(body, dict):
        body = json.dumps(body).encode()
        headers["Content-Type"] = "application/json"
    conn.request("GET" if body is None else "POST", path, body, headers)
    response = conn.getresponse()
    return response.status, dict(response.getheaders()), response.read()


class Worker:
    def __init__(self, child, python, cwd):
        env = os.environ.copy()
        env.pop("AURA_GEMMA_API_KEY", None)
        self.proc = subprocess.Popen(
            [python, "-I", "-B", str(child)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL, env=env, encoding="ascii", cwd=cwd,
        )
        self.messages = Queue()
        self.number = 0

        def read():
            for line in self.proc.stdout:
                self.messages.put(json.loads(line))
            self.messages.put(None)

        threading.Thread(target=read, daemon=True).start()
        init = self.messages.get(timeout=8)
        assert init and init["event"] == "ready" and init["state"] == "idle"

    def call(self, op, **args):
        self.number += 1
        start = time.monotonic()
        self.proc.stdin.write(json.dumps(dict(id=self.number, op=op, **args)) + "\n")
        self.proc.stdin.flush()
        answer = self.messages.get(timeout=4)
        assert answer and answer["id"] == self.number
        return answer, time.monotonic() - start

    def shutdown(self):
        try:
            if self.proc.poll() is None:
                self.call("shutdown")
            self.proc.wait(timeout=4)
        finally:
            if self.proc.poll() is None:
                self.proc.kill()
                self.proc.wait(timeout=4)


def cast_requests(port, room_admin, fixture):
    def cast_post(path, grant="", body=None, sequence=None, conn=None):
        headers = {"X-P09": "1"}
        if grant:
            headers["X-Cast"] = grant
        if sequence is not None:
            headers["X-Seq"] = str(sequence)
        payload = {} if body is None else body
        if conn:
            return request_http(conn, path, payload, **headers)
        with closing(http.client.HTTPConnection(LOOPBACK, port, timeout=3)) as connection:
            return request_http(connection, path, payload, **headers)

    def body(path, grant="", payload=None):
        status, _, data = cast_post(path, grant, payload)
        assert status == 200, (path, status)
        return json.loads(data)

    room = body("/new", room_admin, {"kind": "unity", "mode": "jpeg"})
    host = room["watch"]
    writer = body("/pair", payload={"code": room["pair"]})["token"]
    viewers = [host]
    invite = body("/invite", host)
    for _ in range(3):
        viewers.append(body("/join", payload={"code": invite["code"]})["token"])

    def stream(seconds, ask, first, status=None):
        frames = seconds * 30
        sent = {}
        reads = [[] for _ in viewers]
        latencies = []
        control = []
        start = time.monotonic() + 0.12
        end = start + seconds + 0.12

        def send():
            with closing(http.client.HTTPConnection(LOOPBACK, port, timeout=3)) as conn:
                for index in range(frames):
                    time.sleep(max(0, start + index / 30 - time.monotonic()))
                    seq = index + first
                    sent[seq] = time.monotonic()
                    status, _, _ = cast_post("/frame", writer, fixture, seq, conn)
                    assert status == 200, status

        def view(index, token):
            sequence = first - 1
            with closing(http.client.HTTPConnection(LOOPBACK, port, timeout=3)) as conn:
                while time.monotonic() < end:
                    status, headers, payload = cast_post("/latest", token, sequence=sequence, conn=conn)
                    if status == 200:
                        sequence = int(headers["X-Seq"])
                        assert payload == fixture
                        if sequence >= first:
                            now = time.monotonic()
                            reads[index].append(now)
                            latencies.append(max(0, now - sent[sequence]))
                    else:
                        assert status == 204, status
                    time.sleep(0.008)

        with ThreadPoolExecutor(max_workers=6) as pool:
            jobs = [pool.submit(send), *[pool.submit(view, i, v) for i, v in enumerate(viewers)]]
            if ask is not None:
                time.sleep(max(0, start + 1 - time.monotonic()))
                request = pool.submit(ask)
                if status:
                    reply, dt = status()
                    assert reply["state"] == "listening" and dt < 1
                    print(f"AURA status during query: {dt * 1000:.1f}ms.")
            else:
                request = None
            for job in jobs:
                job.result()
            if request:
                control.append(request.result())
        rates = [len(items) / seconds for items in reads]
        max_gap = max((b - a for items in reads for a, b in zip(items, items[1:])), default=0)
        percentile = statistics.quantiles(latencies, n=20, method="inclusive")[18] * 1000
        print(f"CAST synthetic 1080p30: {frames}/{frames} accepted, laptop+3 viewer FPS "
              f"{', '.join(f'{rate:.2f}' for rate in rates)}, send-to-poll p95 {percentile:.2f}ms, "
              f"max inter-frame gap {max_gap * 1000:.2f}ms.")
        if control:
            print(f"Concurrent AURA result: HTTP {control[0][0]}, {control[0][1]}, {control[0][2]:.3f}s.")
        assert len(sent) == frames and min(rates) >= 29, rates
        assert max_gap < 0.15 and percentile < 250, (max_gap, percentile)
        return control

    return cast_post, host, stream


def run(args):
    picture = subprocess.run([
        "ffmpeg", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=1920x1080:rate=30",
        "-frames:v", "1", "-threads", "1", "-f", "image2pipe", "-c:v", "mjpeg", "-",
    ], capture_output=True, timeout=10, check=True).stdout
    with tempfile.TemporaryDirectory(prefix="desktop-aura-") as name:
        tmp = Path(name)
        cert, key = tmp / "cert", tmp / "key"
        subprocess.run([
            "openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1",
            "-subj", "/CN=localhost", "-addext", "subjectAltName=IP:127.0.0.1",
            "-keyout", str(key), "-out", str(cert),
        ], capture_output=True, timeout=15, check=True)
        context = ssl.create_default_context(cafile=str(cert))
        control_file = tmp / "cast-control"
        env = dict(os.environ, P09_CONTROL_FILE=str(control_file))
        port = free_port()
        cast = subprocess.Popen([str(Path(args.cast).resolve()), "-port", str(port)], cwd=tmp,
                                env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        startup = time.monotonic()
        while not control_file.is_file() and cast.poll() is None and time.monotonic() - startup < 10:
            time.sleep(0.05)
        worker = None
        try:
            admin = parse_qs(urlsplit(control_file.read_text().strip()).fragment)["admin"][0]
            post, host, stream = cast_requests(port, admin, picture)
            outside = tmp / "Ngoài thư mục ứng dụng"
            outside.mkdir()
            worker = Worker(Path(args.worker).resolve(), args.python, outside)
            assert worker.call("start")[0]["error"] == "approval_required"
            token = secrets.token_urlsafe(24)
            options = dict(approved=True, provider="ollama" if args.model else "cards",
                           model=args.model or "qwen3:4b", listen_ip=LOOPBACK,
                           session=token, certificate=str(cert), tls_key=str(key))

            def question(session):
                start = time.monotonic()
                with closing(http.client.HTTPSConnection(LOOPBACK, 8788, context=context, timeout=18)) as conn:
                    status, _, payload = request_http(conn, "/ask", "Tim".encode(), Authorization="Bearer " + session)
                source = "ollama" if payload.startswith("Ollama".encode()) else "card"
                return status, source, time.monotonic() - start

            print("CAST solo:")
            stream(5, None, 1)
            invalid_tls = dict(options, certificate=str(tmp / "missing-cert"))
            failed, _ = worker.call("start", **invalid_tls)
            assert failed["error"] == "start_failed" and post("/status", host)[0] == 200
            ready, _ = worker.call("start", **options)
            assert ready["state"] == "listening"
            if args.model:
                assert ready["cpu_threads"] == 2
            assert worker.call("start", **options)[0]["error"] == "active"
            assert question(secrets.token_urlsafe(24))[0] == 403
            print("CAST + managed AURA:")
            [[status, source, elapsed]] = stream(12, lambda: question(token), 151, lambda: worker.call("status"))
            assert status == 200
            if args.require_provider:
                assert source == "ollama", "model did not answer within the existing deadline"
            assert worker.call("status")[0]["last_source"] == source
            print(f"AURA HTTPS 0.2: {source}, {elapsed:.3f}s. Playback and real glasses NOT RUN.")
            stop, latency = worker.call("stop")
            assert stop["state"] == "idle" and latency < 1
            assert post("/status", host)[0] == 200
            print(f"AURA stop {latency * 1000:.1f}ms; CAST still healthy.")
            new_token = secrets.token_urlsafe(24)
            assert worker.call("start", **dict(options, session=new_token, provider="cards"))[0]["ok"]
            assert question(token)[0] == 403
            assert question(new_token)[:2] == (200, "card")
            print("AURA session rotation rejects old bearer; offline cards work with the new session.")
            if sys.platform.startswith("linux"):
                for name, pid in (("CAST", cast.pid), ("AURA", worker.proc.pid)):
                    rss = next(line.strip() for line in Path(f"/proc/{pid}/status").read_text().splitlines()
                               if line.startswith("VmHWM:"))
                    print(f"{name} process peak RSS: {rss.split(':', 1)[1].strip()}.")
            worker.shutdown()
            assert worker.proc.returncode == 0 and post("/status", host)[0] == 200
        finally:
            if worker is not None:
                worker.shutdown()
            cast.terminate()
            try:
                cast.wait(timeout=5)
            except subprocess.TimeoutExpired:
                cast.kill()
                cast.wait(timeout=5)
        print("Clean exit for both task-owned children.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--cast", required=True)
    parser.add_argument("--worker", default=GEMINI / "desktop_host.py")
    parser.add_argument("--python", default=sys.executable)
    parser.add_argument("--model")
    parser.add_argument("--require-provider", action="store_true")
    run(parser.parse_args())
