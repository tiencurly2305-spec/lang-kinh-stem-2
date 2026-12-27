"""Measure the paired relay on the Dell. Prints status, source and elapsed time only."""
import argparse
from getpass import getpass
import http.client
import ipaddress
import json
from pathlib import Path
import ssl
import time

SOURCES = {
    "Gemma 4 26B · Giải thích tham khảo": "gemma26b",
    "Ollama · Giải thích tham khảo": "ollama",
    "Thẻ học liệu ngoại tuyến": "card",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ip", type=ipaddress.IPv4Address)
    parser.add_argument("certificate", type=Path, help="Trusted local relay certificate")
    parser.add_argument("--require", choices=tuple(SOURCES.values()))
    args = parser.parse_args()
    networks = ("127.0.0.0/8", "192.168.0.0/16", "10.0.0.0/8", "172.16.0.0/12")
    if not any(args.ip in ipaddress.ip_network(network) for network in networks):
        parser.error("Use the paired Dell LAN address")
    token = getpass("Temporary AURA session: ").strip()
    if len(token) < 32 or not token.isascii() or any(c.isspace() for c in token):
        parser.error("Invalid session format")
    topics = json.loads((Path(__file__).resolve().parents[1] / "cards.json").read_bytes())
    context = ssl.create_default_context(cafile=str(args.certificate))
    failed = False
    for i, theme in enumerate(list(topics)[4:7], 1):
        client = http.client.HTTPSConnection(str(args.ip), 8788, timeout=40, context=context)
        started = time.monotonic()
        try:
            client.request("POST", "/ask", theme.encode(), {
                "Authorization": "Bearer " + token, "Content-Type": "text/plain; charset=utf-8",
            })
            response = client.getresponse()
            header = response.read(4096).decode("utf8").partition("\n")[0]
            source = SOURCES.get(header, "unknown")
            failed |= response.status != 200 or source == "unknown" or (
                args.require is not None and source != args.require
            )
            print(f"sample={i} status={response.status} source={source} ms={1000*(time.monotonic()-started):.1f}")
        except (OSError, http.client.HTTPException, UnicodeError) as exc:
            print(f"sample={i} error={type(exc).__name__} ms={1000*(time.monotonic()-started):.1f}")
            failed = True
        finally:
            client.close()
        if i < 3:
            time.sleep(3.1)
    return int(failed)


if __name__ == "__main__":
    raise SystemExit(main())
