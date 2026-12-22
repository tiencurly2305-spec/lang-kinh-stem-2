"""R13 mailbox. Python 3.9+, standard library, local files only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile
import uuid
from datetime import datetime, timezone

ROLES = ("plus", "gemini", "business01", "business10")
DEFAULT = Path.home() / "Documents" / "Lang-Kinh-STEM" / "01-Unity" / "STEM-Collaboration" / "R13-Handoff"
SAFE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9_.-]{0,119}$")
HEX = re.compile(r"^(?:[0-9a-f]{40}|[0-9a-f]{64})$")

def digest(path):
    with path.open("rb") as stream:
        h = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
        return h.hexdigest()

def safe_name(name):
    if not SAFE.fullmatch(name) or name in (".", "..") or name.endswith("."):
        raise ValueError("Use ASCII letters, digits, dot, underscore, hyphen: " + name)
    if name.split(".")[0].upper() in {"CON","PRN","AUX","NUL", *(f"COM{i}" for i in range(1,10)), *(f"LPT{i}" for i in range(1,10))}:
        raise ValueError("Reserved Windows name: " + name)
    return name

def init(root):
    (root / "ready").mkdir(parents=True, exist_ok=True)
    (root / "staging").mkdir(parents=True, exist_ok=True)

def publish(root, sender, receiver, checkpoint, base, head, report, payloads=(), reply_to=None):
    if sender not in ROLES or receiver not in ROLES or sender == receiver:
        raise ValueError("Use two distinct known roles")
    safe_name(checkpoint)
    if not HEX.fullmatch(base) or not HEX.fullmatch(head):
        raise ValueError("base/head must be full git object IDs; describe unavailable repo in report and use actual local source commit where applicable")
    if reply_to:
        safe_name(reply_to)
        prev = verify(root, reply_to)
        if prev["sender"] != receiver or prev["receiver"] != sender:
            raise ValueError("Reply must reverse original sender/receiver")
    init(root)
    items = [Path(report), *map(Path, payloads)]
    names = [safe_name(p.name) for p in items]
    if len({n.casefold() for n in names}) != len(names) or "manifest.json" in (n.casefold() for n in names):
        raise ValueError("Duplicate/reserved payload name")
    ident = f"{sender}-{checkpoint}-{uuid.uuid4().hex[:12]}"
    safe_name(ident)
    temp = Path(tempfile.mkdtemp(prefix="msg-", dir=root / "staging"))
    try:
        manifest = {"schema": 1, "id": ident, "sender": sender, "receiver": receiver,
                    "checkpoint": checkpoint, "base": base, "head": head,
                    "utc": datetime.now(timezone.utc).isoformat(), "reply_to": reply_to,
                    "report": names[0], "files": []}
        for src, name in zip(items, names):
            if not src.is_file() or src.is_symlink():
                raise ValueError("Payload must be a regular file: " + str(src))
            copy = temp / name
            before = digest(src)
            shutil.copyfile(src, copy)
            if digest(copy) != before or digest(src) != before:
                raise ValueError("Source changed while copying: " + str(src))
            manifest["files"].append({"name": name, "bytes": copy.stat().st_size, "sha256": before})
        (temp / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
        # Both directories are under root on one volume. Only complete directories are visible in ready.
        temp.rename(root / "ready" / ident)
    finally:
        if temp.exists():
            shutil.rmtree(temp)
    return ident

def verify(root, ident):
    safe_name(ident)
    folder = root / "ready" / ident
    if folder.is_symlink() or not folder.is_dir():
        raise ValueError("Unknown message")
    p = folder / "manifest.json"
    if p.is_symlink():
        raise ValueError("Manifest is a link")
    m = json.loads(p.read_text(encoding="utf-8"))
    if m.get("schema") != 1 or m.get("id") != ident or m.get("sender") not in ROLES or m.get("receiver") not in ROLES or m["sender"] == m["receiver"]:
        raise ValueError("Invalid manifest")
    if not HEX.fullmatch(m["base"]) or not HEX.fullmatch(m["head"]):
        raise ValueError("Invalid commit")
    names = [safe_name(f["name"]) for f in m["files"]]
    if not names or len({n.casefold() for n in names}) != len(names) or "manifest.json" in (n.casefold() for n in names) or m["report"] not in names:
        raise ValueError("Invalid file list")
    if set(x.name for x in folder.iterdir()) != {"manifest.json", *names}:
        raise ValueError("Missing or unexpected files")
    for f in m["files"]:
        path = folder / f["name"]
        if path.is_symlink() or not path.is_file() or path.stat().st_size != f["bytes"] or digest(path) != f["sha256"]:
            raise ValueError("Hash/size mismatch: " + f["name"])
    return m

def inbox(root, receiver):
    init(root)
    result = []
    for p in sorted((root / "ready").iterdir()):
        try:
            m = verify(root, p.name)
        except (OSError, ValueError, KeyError, TypeError) as exc:
            result.append({"id": p.name, "error": str(exc)})
            continue
        if m["receiver"] == receiver:
            result.append(m)
    return sorted(result, key=lambda x: (x.get("utc", ""), x["id"]))

def cli():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=DEFAULT)
    subs = parser.add_subparsers(dest="command", required=True)
    subs.add_parser("init")
    p = subs.add_parser("publish")
    p.add_argument("--from", dest="sender", choices=ROLES, required=True)
    p.add_argument("--to", dest="receiver", choices=ROLES, required=True)
    p.add_argument("--checkpoint", required=True)
    p.add_argument("--base", required=True)
    p.add_argument("--head", required=True)
    p.add_argument("--report", required=True, type=Path)
    p.add_argument("--payload", action="append", default=[], type=Path)
    p.add_argument("--reply-to")
    p = subs.add_parser("list")
    p.add_argument("--for", dest="receiver", choices=ROLES, required=True)
    p = subs.add_parser("verify")
    p.add_argument("id")
    args = parser.parse_args()
    root = args.root.resolve()
    try:
        if args.command == "init":
            init(root); print(root)
        elif args.command == "publish":
            print(publish(root,args.sender,args.receiver,args.checkpoint,args.base,args.head,args.report,args.payload,args.reply_to))
        elif args.command == "list":
            print(json.dumps(inbox(root,args.receiver),ensure_ascii=False,indent=2))
        else:
            print(json.dumps(verify(root,args.id),ensure_ascii=False,indent=2))
    except (OSError, ValueError, KeyError, TypeError) as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1
    return 0

if __name__ == "__main__":
    sys.exit(cli())
