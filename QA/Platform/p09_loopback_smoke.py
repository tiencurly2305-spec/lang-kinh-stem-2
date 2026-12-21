"""Run the released P09 Windows relay on loopback with a synthetic JPEG fixture."""
import argparse
import hashlib
import http.client
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time
from urllib.parse import parse_qs, urlsplit

EXPECTED_P09_SHA256 = "da4fd7289a7c27ce63e73e3689a40f1ed98add5dcd04bb12e8a226c41cb5a0be"
def check_contracts(w08, i10):
    legacy = (w08 / "Assets/_Project/Scripts/Stereo/SpectatorBroadcast.cs").read_text(encoding="utf-8-sig")
    page = (w08 / "Xem-tren-laptop.html").read_text(encoding="utf-8-sig")
    if 'GET /" + sessionKey' in legacy and ':8765/video?' in page:
        print("FAIL STATIC W08 bundled page uses /video; exact server route is /<session-code>.")
    else:
        raise RuntimeError("Review changed W08 route before classifying")
    if 'using var client = session.AcceptTcpClient();' in legacy and 'while (listener == session)' in legacy:
        print("FINDING STATIC W08 accepts the next viewer only after the current connection exits.")
    manifest = (i10 / "Assets/StemCast/I10CastHost.cs").read_text(encoding="utf-8-sig")
    documentation = (i10 / "Tools/Cast/LAN.md").read_text(encoding="utf-8-sig")
    assert "1280, 720" in manifest and "8797" in documentation
    print("PASS STATIC I10 mono 1280x720 path and P09 HTTPS provisioning contract found.")

def request(port, path, expect, token="", data=None, seq=None, method="POST"):
    headers = {"X-P09":"1","X-Cast":token}
    if seq is not None:
        headers["X-Seq"] = str(seq)
    conn = http.client.HTTPConnection("127.0.0.1", port, timeout=3)
    try:
        conn.request(method, path, data, headers)
        response = conn.getresponse()
        payload = response.read()
        if response.status != expect:
            raise RuntimeError(f"{path} returned HTTP {response.status}; expected {expect}")
        return payload, response.getheader("X-Seq")
    finally:
        conn.close()

def response_json(port, path, token, body=None):
    return json.loads(request(port, path, 200, token, json.dumps(body or {}).encode())[0])

def run_relay(jpeg, folder, runtime):
    control = folder / "control.url"
    deadline = time.monotonic() + 8
    while not control.exists() or control.stat().st_size == 0:
        if runtime.poll() is not None or time.monotonic() >= deadline:
            raise RuntimeError("Loopback control endpoint failed to start")
        time.sleep(.05)
    url = urlsplit(control.read_text(encoding="utf-8").strip())
    assert url.hostname == "127.0.0.1" and url.scheme == "http"
    port, admin = url.port, parse_qs(url.fragment)["admin"][0]
    viewer_page = request(port, "/", 200, method="GET")[0]
    assert b'id="entry"' in viewer_page and b'src="/app.js"' in viewer_page
    print("PASS DESKTOP P09 verified Windows binary starts and serves its viewer on loopback.")
    room = response_json(port, "/new", admin, {"kind":"sim","mode":"jpeg","minutes":4})
    invite = response_json(port, "/invite", admin)
    clients = [response_json(port, "/join", "", {"code":invite["code"]})["token"] for _ in range(3)]
    request(port, "/join", 409, data=json.dumps({"code":invite["code"]}).encode())
    source = room["source"]
    request(port, "/frame", 200, source, jpeg, 1)
    for viewer in clients:
        payload, seq = request(port, "/latest", 200, viewer, b"{}", 0)
        assert payload == jpeg and seq == "1"
    request(port, "/latest", 204, clients[0], b"{}", 1)
    print("PASS SIMULATED three local viewers receive identical payload; fourth is refused.")

    time.sleep(.40)
    request(port, "/latest", 204, clients[0], b"{}", 0)
    request(port, "/frame", 200, source, jpeg, 2)
    payload, seq = request(port, "/latest", 200, clients[0], b"{}", 1)
    assert payload == jpeg and seq == "2"
    print("PASS SIMULATED frame stall hides old frame; real relay resumes on next fresh payload.")

    response_json(port, "/leave", clients[2])
    replacement = response_json(port, "/join", "", {"code":invite["code"]})["token"]
    assert response_json(port, "/status", replacement)["count"] == 3
    response_json(port, "/leave", source)
    request(port, "/status", 410, replacement, b"{}")
    print("PASS SIMULATED viewer reconnect frees slot; source leave revokes the room.")

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("relay", type=Path)
    parser.add_argument("codex_worktree", type=Path)
    parser.add_argument("jpeg", type=Path, help="Synthetic 16:9 JPEG fixture")
    args = parser.parse_args()
    jpeg = args.jpeg.read_bytes()
    if not jpeg.startswith(bytes.fromhex("ffd8")) or len(jpeg) > 65536:
        raise RuntimeError("Expected a small synthetic JPEG")
    w08 = Path(__file__).resolve().parents[2]
    check_contracts(w08, args.codex_worktree)
    relay = args.relay.resolve(strict=True)
    if hashlib.sha256(relay.read_bytes()).hexdigest() != EXPECTED_P09_SHA256:
        raise RuntimeError("P09 binary differs from verified I10 shipment")
    with tempfile.TemporaryDirectory(prefix="i11-p09-") as name:
        folder = Path(name)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        environment = dict(os.environ, P09_CONTROL_FILE=str(folder / "control.url"))
        runtime = subprocess.Popen([str(relay), "-port", str(port)], cwd=folder, env=environment,
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                   creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            run_relay(jpeg, folder, runtime)
        finally:
            runtime.terminate()
            runtime.wait(timeout=5)
    print("NOT TESTED HONOR / Wi-Fi LAN / browser presentation / real latency or heat.")

if __name__ == "__main__":
    main()
