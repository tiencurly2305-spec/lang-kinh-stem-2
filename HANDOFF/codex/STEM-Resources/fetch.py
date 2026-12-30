"""Offline catalog browser. Explicit downloads only. Python 3.9+."""
import argparse
import csv
import hashlib
from pathlib import Path
import re
import shutil
import sys
import tempfile
from urllib.parse import urlsplit
from urllib.request import build_opener, HTTPRedirectHandler, Request

ROOT = Path(__file__).resolve().parent
HOSTS = {"raw.githubusercontent.com", "mint.gg", "cdn.mint.gg", "cdn.jsdelivr.net",
         "pubchem.ncbi.nlm.nih.gov", "cdn.humanatlas.io"}


def validate(url):
    p = urlsplit(url)
    if p.scheme != "https" or p.netloc not in HOSTS:
        raise ValueError("unapproved host or protocol")
    return p


class RestrictedRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        validate(newurl)
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def stage(r, dest):
    key = r["asset_id"]
    url = r["direct_url"]
    p = validate(url)
    suffix = ".glb"
    size = int(r["bytes_checked"])
    sha = r["sha256"]
    if not (re.fullmatch("[A-Z]{3}-[0-9]{3}", key) and 0 < size <= 35000000
            and re.fullmatch("[a-f0-9]{64}", sha) and p.path.lower().endswith(suffix)):
        raise ValueError("invalid catalog entry")
    if any((q / "ProjectSettings/ProjectVersion.txt").exists() or q.name.lower() == "assets"
           for q in (dest, *dest.parents)):
        raise ValueError("choose a directory outside Unity")
    dest.mkdir(parents=True, exist_ok=True)
    target = dest / (key + suffix)
    if target.is_symlink():
        raise ValueError("symlink refused")
    if target.exists():
        if target.stat().st_size == size and hashlib.sha256(target.read_bytes()).hexdigest() == sha:
            return "CACHED"
        raise ValueError("different local file, refusing overwrite")
    with tempfile.TemporaryFile(dir=dest) as tmp:
        digest = hashlib.sha256()
        count = 0
        req = Request(url, headers={"User-Agent": "STEM-resources/1.0 (catalog check)"})
        with build_opener(RestrictedRedirect).open(req, timeout=45) as resp:
            validate(resp.geturl())
            while True:
                chunk = resp.read(131072)
                if not chunk:
                    break
                count += len(chunk)
                if count > size:
                    raise ValueError("oversized response")
                digest.update(chunk)
                tmp.write(chunk)
        if count != size or digest.hexdigest() != sha:
            raise ValueError("content changed, review required")
        tmp.seek(0)
        with target.open("xb") as out:
            shutil.copyfileobj(tmp, out)
    return "VERIFIED"


def main():
    ap = argparse.ArgumentParser(description="Select IDs or groups. Defaults to an offline listing.")
    ap.add_argument("ids", nargs="*", help="e.g. CHM-006 BIO-007 or GEO")
    ap.add_argument("--download", action="store_true", help="fetch eligible data for review only")
    ap.add_argument("--out", type=Path, default=Path.home()/"Downloads"/"STEM-review")
    args = ap.parse_args()
    with (ROOT / "catalog.csv").open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    sel = {i.upper() for i in args.ids}
    known = {a for r in rows for a in (r["asset_id"], r["asset_id"][:3])}
    if sel - known or (args.download and not sel):
        ap.error("supply valid IDs or a group for download")
    failed = saved = 0
    for r in rows:
        key = r["asset_id"]
        if sel and key not in sel and key[:3] not in sel:
            continue
        if not args.download or r["policy"] != "STAGE_ONLY" or r["check"] != "FILE_HASHED":
            print(key, r["policy"], r["check"], r["name"], r["direct_url"])
            if args.download and key in sel:
                failed += 1
            continue
        try:
            print(key, stage(r, args.out.expanduser().resolve()))
            saved += 1
        except (OSError, ValueError) as exc:
            print(key, "FAILED", str(exc), file=sys.stderr)
            failed += 1
    if args.download:
        print("Verified or cached:", saved, "| Failed or restricted individual IDs:", failed)
    return int(bool(failed or (args.download and not saved)))


if __name__ == "__main__":
    sys.exit(main())
