"""Managed AURA 0.2 LAN worker. The desktop launcher owns its private pipes."""
import http.client
import json
import os
from pathlib import Path
import re
import sys
import threading

# Windows embeddable Python is isolated. Resolve only the packaged sibling modules.
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

from aura_router import DESKTOP_MODEL_THREADS, LOCAL_MODEL, ProviderError, make_router
import relay

API = "0.2"
CONTROL = 1
PORT = 8788
MAX_COMMAND = 16384
TOKEN = re.compile(r"[a-zA-Z0-9_-]{32,128}\Z")
PROVIDERS = frozenset({"cards", "ollama", "gemma26b"})


def build_revision():
    try:
        revision = json.loads((HERE / "manifest.json").read_text(encoding="utf-8"))["source_sha"]
    except (OSError, ValueError, KeyError, TypeError):
        return None
    return revision if isinstance(revision, str) and re.fullmatch(r"[0-9a-f]{40}", revision) else None


BUILD = build_revision()


def offline_catalog():
    portable = HERE / "offline-cards.json"
    if portable.is_file():
        return portable
    return HERE.parents[1] / "AURA-Local" / "cards.json"


class DesktopHost:
    def __init__(self):
        self.server = None
        self.worker = None
        self.provider = "cards"
        self.model = None
        self.readiness = "disabled"
        self.gemma = "disabled"
        self.last_source = None

    def status(self):
        return {
            "api": API, "control": CONTROL, "build": BUILD,
            "state": "listening" if self.worker and self.worker.is_alive() else "idle",
            "port": PORT if self.server else None,
            "provider": self.provider, "model": self.model,
            "cpu_threads": DESKTOP_MODEL_THREADS if self.model else None,
            "ollama": self.readiness, "gemma": self.gemma, "last_source": self.last_source,
        }

    def probe(self, server, local):
        while not server.revoked.is_set():
            try:
                readiness = local.availability()
            except (OSError, http.client.HTTPException, ProviderError, ValueError, RecursionError):
                readiness = "unavailable"
            if self.server is server and not server.revoked.is_set():
                self.readiness = readiness
            if server.revoked.wait(5):
                break

    def start(self, request):
        if self.server:
            return "active"
        if request.get("approved") is not True:
            return "approval_required"
        provider = request.get("provider", "cards")
        model = request.get("model", "qwen3:4b")
        session = request.get("session")
        ip = request.get("listen_ip")
        cert = request.get("certificate")
        key = request.get("tls_key")
        if not all(isinstance(item, str) for item in (provider, model, session, ip, cert, key)):
            return "invalid_config"
        if provider not in PROVIDERS or not TOKEN.fullmatch(session) or not Path(cert).is_absolute() or not Path(key).is_absolute():
            return "invalid_config"
        if provider != "cards" and (not LOCAL_MODEL.fullmatch(model) or "cloud" in model.lower()):
            return "invalid_model"

        gemma_allowed = (provider == "gemma26b" and request.get("university18Plus") is True
                         and request.get("trustedLan") is True)
        gemma_key = os.environ.get("AURA_GEMMA_API_KEY", "").strip() if gemma_allowed else None
        router = make_router(offline_catalog(), "off" if provider == "cards" else model,
                             desktop=True, gemma_key=gemma_key)
        server = None

        def record(source):
            if self.server is server and not server.revoked.is_set():
                self.last_source = source

        server = relay.serve(ip, cert, key, session, PORT, router,
                             server_type=relay.BoundedRelay, on_source=record)
        self.server = server
        self.provider = provider
        self.model = router.local.model if router.local else None
        self.gemma = ("configured" if router.primary else "consent_or_key_required") if provider == "gemma26b" else "disabled"
        self.last_source = None
        self.readiness = "checking" if router.local else "disabled"
        self.worker = threading.Thread(target=server.serve_forever, args=(0.05,), daemon=True)
        self.worker.start()
        if router.local:
            threading.Thread(target=self.probe, args=(server, router.local), daemon=True).start()
        return None

    def stop(self):
        server = self.server
        if not server:
            return
        server.revoked.set()
        server.shutdown()
        server.server_close()
        self.worker.join()
        self.__init__()


def write_message(message):
    print(json.dumps(message, ensure_ascii=True, separators=(",", ":")), flush=True)


def main():
    host = DesktopHost()
    try:
        write_message({"event": "ready", **host.status()})
        while True:
            raw = sys.stdin.buffer.readline(MAX_COMMAND + 1)
            if not raw:
                return
            if len(raw) > MAX_COMMAND:
                write_message({"ok": False, "error": "command_too_large"})
                return
            try:
                request = json.loads(raw)
            except (ValueError, RecursionError):
                request = None
            if not isinstance(request, dict) or type(request.get("id")) is not int:
                write_message({"ok": False, "error": "invalid_command"})
                continue
            op = request.get("op")
            error = None
            if op == "start":
                try:
                    error = host.start(request)
                except (OSError, ValueError):
                    error = "start_failed"
            elif op == "stop" or op == "shutdown":
                host.stop()
            elif op != "status":
                error = "invalid_command"
            event = {"id": request["id"], "ok": error is None, **host.status()}
            if error:
                event["error"] = error
            write_message(event)
            if op == "shutdown":
                return
    finally:
        host.stop()


if __name__ == "__main__":
    main()
