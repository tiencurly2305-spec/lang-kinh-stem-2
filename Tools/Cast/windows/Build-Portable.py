#!/usr/bin/env python3
"""Build exact, hash-pinned CAST source; no APK, credentials or captured media."""
import argparse
import hashlib
import http.client
import json
import os
from pathlib import Path
import re
import shutil
import socket
import struct
import subprocess
import sys
import tempfile
import time
from urllib.parse import parse_qs, urlsplit
import zipfile

ROOT = Path(__file__).resolve().parents[3]
CAST = ROOT / "Tools/Cast"
MANIFEST = CAST / "windows/Portable-Source.json"
EXPECTED_SOURCE = "88548d4b276aa9430ee07d259d6d3d58a110b8e3"
VERSION = "P09-Cast-C08.13-win-x64"
COPY = [
    "Mo-Trinh-Chieu.bat", "P13-LAN.bat", "Cau-Hinh-WiFi.bat",
    "README.md", "LAN.md", "THIRD-PARTY.txt",
    "windows/settings.json", "windows/Start-LAN.ps1", "windows/Doc-So-Lieu.ps1",
    "docs/UNITY.md", "docs/QA.md", "docs/honor-template.csv",
]
LOG = []

def note(line):
    LOG.append(line)
    print(line, flush=True)

def require(ok, message):
    if not ok:
        raise RuntimeError(message)

def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def verify_source():
    data = json.loads(MANIFEST.read_text(encoding="utf-8"))
    require(data["source_sha"] == EXPECTED_SOURCE, "source SHA mismatch")
    for name, entry in data["files"].items():
        p = ROOT / name
        require(p.is_file() and not p.is_symlink() and p.resolve().is_relative_to(ROOT.resolve()), "unsafe or missing source file")
        raw = p.read_bytes()
        require(sha(p) == entry["sha256"] and len(raw) == entry["bytes"] and
                hashlib.sha1(b"blob " + str(len(raw)).encode() + b"\0" + raw).hexdigest() == entry["git_blob"],
                "source mismatch: " + name)
    # No unverified Go files or embedded website files can enter the build.
    admitted = set(data["files"])
    for folder, suffixes in [(CAST/"relay", {".go"}), (CAST/"viewer", {".go", ".html", ".css", ".js"})]:
        actual = {p.relative_to(ROOT).as_posix() for p in folder.iterdir()
                  if p.is_file() and p.suffix in suffixes}
        require(actual == {x for x in admitted if x.startswith(folder.relative_to(ROOT).as_posix()+"/")}, "unexpected build input")
    note(f"PASS verified {len(data['files'])} exact source/document blobs; SHA {EXPECTED_SOURCE}")
    return data

def run(label, cmd, env=None, timeout=300):
    p = subprocess.run(cmd, cwd=CAST, capture_output=True, timeout=timeout, env=env)
    if p.returncode:
        # Tool output can contain local network details or temporary data;
        # never publish raw failure output or include it in an exception.
        raise RuntimeError(f"{label} failed (exit {p.returncode})")
    return p.stdout

def tests():
    go = run("Go version", ["go", "version"]).decode(errors="replace")
    require(re.search(r"\bgo1\.27\.5\b", go), "Go 1.27.5 is required by pinned go.mod")
    note("PASS pinned Go 1.27.5")
    run("Go module download", ["go", "mod", "download"], timeout=600)
    run("Go module verify", ["go", "mod", "verify"], timeout=300)
    raw = run("Go tests", ["go", "test", "-mod=readonly", "-json", "./...", "-count=1"], timeout=600)
    events = [json.loads(line) for line in raw.splitlines() if line.startswith(b"{")]
    passed = {e["Test"] for e in events if e.get("Action")=="pass" and e.get("Test","").startswith("Test") and "/" not in e["Test"]}
    require(len(passed)==14 and {"TestAbandonedOpenHostLeaseExpiresWithoutStop","TestCanceledNewDoesNotReplaceCurrentRoom"} <= passed,
            "Go test count/scope mismatch")
    note("PASS Go 14/14 top-level tests incl. lease, role, TLS, loss/recovery, JPEG, canceled open (test-local)")
    paths = [p.relative_to(CAST).as_posix() for p in sorted((CAST/"tests").glob("*.test.cjs"))]
    raw = run("Node tests", ["node", "--test", "--test-reporter=tap", *paths], timeout=120).decode(errors="replace")
    require(re.search(r"^# tests 54\s*$",raw,re.M) and re.search(r"^# pass 54\s*$",raw,re.M) and re.search(r"^# fail 0\s*$",raw,re.M), "Node test count mismatch")
    note("PASS Node 54/54 deterministic regression (not device/browser performance)")

def pe_x64(path):
    b = path.read_bytes()
    require(len(b)>64 and b[:2]==b"MZ", "not PE")
    offset = struct.unpack_from("<I",b,0x3c)[0]
    require(offset+26<len(b) and b[offset:offset+4]==b"PE\0\0" and struct.unpack_from("<H",b,offset+4)[0]==0x8664
            and struct.unpack_from("<H",b,offset+24)[0]==0x20b, "not Windows PE32+ AMD64")

def jpeg_card():
    # Generate a solid synthetic card with standard Go, in RAM only. It is
    # not a photo, real frame, sensor data or stored recording.
    with tempfile.TemporaryDirectory() as d:
        p=Path(d)/"card.go"
        p.write_text('package main\nimport ("image"; "image/jpeg"; "os")\nfunc main(){if err:=jpeg.Encode(os.Stdout,image.NewRGBA(image.Rect(0,0,160,90)),nil);err!=nil{os.Exit(1)}}\n',encoding="utf-8")
        return run("Synthetic JPEG generation", ["go","run",str(p)], timeout=120)

def windows_smoke(exe):
    # Local-only process. Never log the private control file, grants, QR
    # image, URLs or generated JPEG bytes. The temporary directory is removed.
    img=jpeg_card()
    with socket.socket(socket.AF_INET,socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1",0)); port=s.getsockname()[1]
    with tempfile.TemporaryDirectory(prefix="cast-smoke-") as d:
        control=Path(d)/"control"
        env=os.environ.copy(); env["P09_CONTROL_FILE"]=str(control)
        proc=subprocess.Popen([str(exe),"-port",str(port)],env=env,cwd=d,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        try:
            def request(path, method="GET", grant="", body=None, seq=None):
                conn=http.client.HTTPConnection("127.0.0.1",port,timeout=3)
                try:
                    headers={"X-P09":"1"}
                    if grant: headers["X-Cast"]=grant
                    if seq is not None: headers["X-Seq"]=str(seq)
                    if isinstance(body,dict):
                        body=json.dumps(body).encode();headers["Content-Type"]="application/json"
                    conn.request(method,path,body=body,headers=headers)
                    r=conn.getresponse()
                    return r.status,dict((k.lower(),v) for k,v in r.getheaders()),r.read()
                finally: conn.close()
            for _ in range(150):
                require(proc.poll() is None, "relay exited before smoke")
                if control.is_file():
                    try:
                        if request("/")[0]==200: break
                    except (OSError,http.client.HTTPException): pass
                time.sleep(.1)
            else: raise RuntimeError("relay startup timeout")
            u=urlsplit(control.read_text(encoding="utf-8").strip())
            require(u.hostname=="127.0.0.1" and u.port==port and u.scheme=="http", "unexpected control endpoint")
            a=parse_qs(u.fragment).get("admin",[])
            require(len(a)==1 and len(a[0])>=24,"missing ephemeral control grant");admin=a[0]
            code,headers,data=request("/")
            require(code==200 and data==(CAST/"viewer/index.html").read_bytes(), "incorrect embedded HTML")
            require("camera=()" in headers.get("permissions-policy","") and "microphone=()" in headers.get("permissions-policy","")
                    and headers.get("cache-control")=="no-store","privacy headers")
            code,_,data=request("/app.js")
            require(code==200 and data==(CAST/"viewer/playout.js").read_bytes()+b"\n"+(CAST/"viewer/app.js").read_bytes(),"embedded viewer not exact")
            note("PASS Windows localhost EXE startup, exact embedded HTML/JS, camera/mic/no-store headers")
            def post(path, grant="", body=None, want=200, seq=None):
                status,_,payload=request(path,"POST",grant,{} if body is None else body,seq)
                require(status==want,f"HTTP {path} unexpected status")
                return json.loads(payload) if want==200 and path!="/latest" else payload
            post("/new",body={"kind":"unity","mode":"jpeg"},want=403)
            room=post("/new",admin,{"kind":"unity","mode":"jpeg"})
            watch=room["watch"]
            source=post("/pair",body={"code":room["pair"]})["token"]
            invite=post("/invite",watch)
            require(invite["qr"].startswith("data:image/png;base64,") and invite["code"]!=room["pair"],"QR separate")
            guest=post("/join",body={"code":invite["code"]})["token"]
            post("/stop",guest,want=403)
            post("/invite",guest,want=403)
            post("/pair-code",guest,want=403)
            post("/frame",source,img,seq=1)
            status,_,received=request("/latest","POST",guest,body=b"{}",seq=0)
            # Relay keeps frames only 300 ms; retry with a fresh frame if
            # scheduling on the hosted runner delayed the first check.
            if status==204:
                post("/frame",source,img,seq=2)
                status,_,received=request("/latest","POST",guest,body=b"{}",seq=0)
            require(status==200 and received==img,"synthetic JPEG not relayed")
            time.sleep(.4)
            post("/latest",guest,want=204,seq=0)
            post("/status",guest)
            post("/frame",source,img,seq=3)
            status,_,received=request("/latest","POST",guest,body=b"{}",seq=0)
            require(status==200 and received==img,"JPEG recovery")
            note("PASS Windows localhost synthetic JPEG, pair/QR, view-only guest, stale-frame expiry and resumed frame")
            replacement=post("/new",admin,{"kind":"unity","mode":"rtc"})
            post("/stop",watch,want=403)
            post("/status",replacement["watch"])
            post("/stop",replacement["watch"])
            post("/status",replacement["watch"],want=410)
            note("PASS Windows localhost source replacement, stale host revocation, RTC room configuration and final stop")
        finally:
            if proc.poll() is None:
                proc.terminate()
                try: proc.wait(timeout=10)
                except subprocess.TimeoutExpired: proc.kill();proc.wait()
    note("PASS Windows smoke process and private temporary grant removed; no captured media")

def package(out, require_smoke):
    verify_source()
    tests()
    # Ensure toolchain did not rewrite the pinned sources/module versions.
    verify_source()
    out.mkdir(parents=True,exist_ok=True)
    zip_path=out/(VERSION+".zip"); zip_sha=out/(VERSION+".zip.sha256")
    log_path=out/"BUILD-TEST-LOG.txt"
    require(not any(p.exists() for p in (zip_path,zip_sha,log_path)),"output already exists; use a fresh output directory")
    with tempfile.TemporaryDirectory(prefix="cast-package-") as d:
        stage=Path(d)/VERSION;(stage/"windows").mkdir(parents=True)
        exe=stage/"windows/P09-Cast.exe"
        env=os.environ.copy()
        env.update({"CGO_ENABLED":"0","GOOS":"windows","GOARCH":"amd64"})
        run("Windows amd64 build",["go","build","-mod=readonly","-trimpath","-buildvcs=false","-ldflags=-s -w","-o",str(exe),"./relay"],env,600)
        pe_x64(exe);note("PASS PE32+ AMD64 Windows EXE (unsigned); exact source built")
        if sys.platform=="win32":
            windows_smoke(exe)
        else:
            require(not require_smoke, "Windows smoke requires Windows x64")
            note("NOT RUN Windows EXE smoke (cross-build host)")
        for name in COPY:
            dest=stage/name;dest.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(CAST/name,dest)
        shutil.copyfile(ROOT/"LICENSE",stage/"LICENSE")
        shutil.copyfile(ROOT/"HANDOFF/08/C08.13-tests.txt",stage/"C08.13-Node-regression.txt")
        shutil.copyfile(ROOT/"HANDOFF/08/C08.12-public.md",stage/"HONOR-test-plan.md")
        shutil.copyfile(MANIFEST,stage/"SOURCE-MANIFEST.json")
        (stage/"BAT-DAU-C08.13.txt").write_text(
            "LANG KINH STEM 2.0 — CAST C08.13\nSource: "+EXPECTED_SOURCE+
            "\nExtract the entire ZIP on Dell Windows x64. Double-click Mo-Trinh-Chieu.bat for a local simulation. "
            "For HONOR on a trusted private school Wi-Fi, read LAN.md, configure TLS with school IT, then run P13-LAN.bat. "
            "In Edge/Chrome select Doi nguon > Ghep kinh Unity W08; choose WebRTC or JPEG, pair from the consented single-view preview, "
            "share a fresh viewer QR, use Fullscreen on the projector. Stop before changing rooms; fresh preview/consent is required. "
            "Do not share pairing credentials, disable TLS checks, or use public Wi-Fi. "
            "No recording/video storage; numeric telemetry only. Unsigned EXE: follow school IT approval, no security bypass. "
            "Read BUILD-TEST-LOG.txt and HONOR-test-plan.md. Real device/browser/LAN/2K/FPS/latency/thermal/5 rooms NOT RUN here. No APK.\n",
            encoding="utf-8")
        note("NOT RUN actual browser decoding, physical Wi-Fi/LAN, Unity, Android/HONOR/no-ARCore, five rooms, 2K/FPS/latency/thermal; HOLD APK")
        note("PASS package allowlist; no real user data, certificates, private keys, pairing grants, images or recordings")
        (stage/"BUILD-TEST-LOG.txt").write_text("\n".join(LOG)+"\n",encoding="utf-8")
        files=sorted(p for p in stage.rglob("*") if p.is_file())
        (stage/"SHA256SUMS.txt").write_text("".join(sha(p)+"  "+p.relative_to(stage).as_posix()+"\n" for p in files),encoding="utf-8")
        with zipfile.ZipFile(zip_path,"x",compression=zipfile.ZIP_DEFLATED,compresslevel=6) as z:
            for p in sorted(stage.rglob("*")):
                if p.is_file(): z.write(p,p.relative_to(stage).as_posix())
        with zipfile.ZipFile(zip_path) as z:
            require(z.testzip() is None,"ZIP integrity failure")
            require("windows/P09-Cast.exe" in z.namelist() and not any(n.lower().endswith((".crt",".key",".pem",".pfx",".apk")) for n in z.namelist()),"unsafe package")
        zip_sha.write_text(sha(zip_path)+"  "+zip_path.name+"\n",encoding="ascii")
        note("PASS ZIP integrity and SHA256 generated")
        log_path.write_text("\n".join(LOG)+"\nZIP SHA256: "+sha(zip_path)+"\n",encoding="utf-8")

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--verify-only",action="store_true")
    parser.add_argument("--out",type=Path,default=ROOT/"cast-dist")
    parser.add_argument("--require-windows-smoke",action="store_true")
    args=parser.parse_args()
    try:
        if args.verify_only: verify_source()
        else: package(args.out.resolve(),args.require_windows_smoke)
    except RuntimeError as e:
        print("FAIL: "+str(e),file=sys.stderr)
        return 1
    except (OSError,subprocess.SubprocessError,ValueError):
        # A failure must not echo temporary grants, private paths, endpoints
        # or captured media. No artifact is marked PASS on failure.
        print("FAIL: package/verification step failed; no verified portable handoff. See earlier safe progress.",file=sys.stderr)
        return 1
    return 0

if __name__=="__main__":
    sys.exit(main())
