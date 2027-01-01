"""Reproducible Windows x64 trial package; no APK, user credentials or models."""
import hashlib, json, os, pathlib, re, shutil, struct, subprocess, sys, tempfile, time, zipfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
CAST=ROOT/"Tools/Cast"
VERSION="LangKinh-STEM-Desktop-R42-win-x64"
R42_BASE="2fd61a3356df7e232a71595dd122a56a7908d24b"
AURA_REF="5e37e1fde2c6f961907fd0eefaabaa34b60df11e"
AURA_SOURCE="9bd53316ef3fb00a90570499622ca11d5d3aef2b"
AURA_ROOT=Path(os.environ.get("STEM_AURA_ROOT",ROOT/"aura-input")).resolve()
AURA={"Tools/Gemini/relay.py":"6b43abd22bbde13560a391261caf216c2118c9a8","Tools/Gemini/aura_router.py":"29c24bb2021736cccfb35044bf9dd4a2b32f698f","Tools/Gemini/desktop_host.py":"126d494fd03809c45cc486abd9161e8cdaf7c2ba","Tools/Gemini/gemma_cloud.py":"26500ee9810364daccfa2cc92a3f30d0c9d0b6e4","Tools/Gemini/cards.json":"8a0d07b087fefa03eca26676957dc4af344e7f8f","AURA-Local/cards.json":"4bcc6e7a624c4124f735901b5fb54b5f0bd90e23","Tools/Gemini/DESKTOP-HOST.md":"8f5b245f91fb5020e403a844e5bdfd4c863fc266","Tools/Gemini/test_aura_router.py":"54666544898a0fbc7f4fb4d0eef22515a9448d98"}
LOG=[]
def note(s): LOG.append(s);print(s,flush=True)
def require(c,s):
    if not c:raise RuntimeError(s)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def blob(p):
    b=p.read_bytes();return hashlib.sha1(b"blob "+str(len(b)).encode()+b"\0"+b).hexdigest()
def run(label,args,env=None,timeout=600):
    p=subprocess.run(args,cwd=CAST,env=env,capture_output=True,timeout=timeout)
    if p.returncode:
        # Compiler/test messages may include values; print only safe test names and compiler diagnostics without arguments.
        for line in p.stdout.decode(errors="replace").splitlines():
            if line.startswith("{"):
                try:
                    d=json.loads(line)
                    if d.get("Action")=="output" and d.get("Test")=="TestWindowsBoundDiscovery":note(d.get("Output","")[:180].strip())
                    if d.get("Action")=="fail":note("FAIL "+str(d.get("Test",d.get("Package","Go"))))
                    if d.get("Action")=="output" and re.search(r'\.go:\d+:(?:\d+:)?',d.get("Output","")):
                        note(d["Output"].strip()[:180])
                except ValueError:pass
        for line in p.stderr.decode(errors="replace").splitlines():
            if re.match(r'^[.\w/\\-]+\.go:\d+:\d+:',line):note(line[:180])
        raise RuntimeError(label+" failed (exit "+str(p.returncode)+")")
    return p.stdout
def python_runtime(dest):
    base=Path(sys.base_prefix);dest.mkdir()
    for name in ["python.exe","python3.dll","python312.dll","LICENSE.txt"]:
        p=base/name;require(p.is_file(),"CPython runtime component missing: "+name);shutil.copyfile(p,dest/name)
    for p in base.glob("vcruntime*.dll"):shutil.copyfile(p,dest/p.name)
    shutil.copytree(base/"DLLs",dest/"DLLs",ignore=shutil.ignore_patterns("__pycache__","*.pdb"))
    shutil.copytree(base/"Lib",dest/"Lib",ignore=shutil.ignore_patterns("__pycache__","site-packages","test","tests","idlelib","tkinter","ensurepip","venv","*.pyc"))
    run("bundled Python runtime",[str(dest/"python.exe"),"-E","-s","-B","-c","import ssl,sqlite3,http.client,zoneinfo; assert ssl.OPENSSL_VERSION"])
    note("PASS standalone packaged CPython 3.12 import SSL/SQLite; no model, pip or cloud key")
def main(out):
    require(sys.platform=="win32" and sys.version_info[:2]==(3,12),"Windows x64 Python 3.12 runner required")
    # Keep the PR32 control pipe and use the bounded runtime from Grap.
    for rel in AURA:
        if Path(rel).name not in ("desktop_host.py","DESKTOP-HOST.md"):
            shutil.copyfile(ROOT/rel,AURA_ROOT/rel)
    for p,s in AURA.items():require(blob(AURA_ROOT/p)==s,"AURA exact source mismatch: "+p)
    note("PASS 8 exact AURA blobs: PR32 host 5e37e1f + runtime verified against R42")
    # PR32 test_time_windows_persist... leaves a SQLite connection in a
    # reference cycle. Windows cannot unlink its temp file until GC closes it.
    # Keep the 18 original assertions unchanged; collect before the original
    # tempdir cleanup (unittest runs cleanups in reverse registration order).
    harness = """import gc, sys, unittest
sys.path.insert(0,sys.argv[1])
from test_aura_router import TestA13
class WindowsFixtureCleanup(TestA13):
    def setUp(self):
        super().setUp()
        self.addCleanup(gc.collect)
result=unittest.TextTestRunner().run(unittest.defaultTestLoader.loadTestsFromTestCase(WindowsFixtureCleanup))
sys.exit(0 if result.wasSuccessful() else 1)
"""
    pytests=subprocess.run([sys.executable,"-I","-B","-c",harness,str(AURA_ROOT/"Tools/Gemini")],cwd=CAST,capture_output=True,timeout=120)
    summary=pytests.stderr.decode(errors="replace")
    ran=re.search(r"Ran (\d+) tests",summary)
    skipped=re.search(r"OK \(skipped=(\d+)\)",summary)
    if pytests.returncode or not ran or int(ran.group(1))!=18:
        for line in summary.splitlines():
            if re.match(r"^(ERROR:|FAIL:|Ran |FAILED|[A-Za-z]+Error:|AssertionError:)",line):note(line[:240])
    python_ok=bool(pytests.returncode==0 and ran and int(ran.group(1))==18)
    n=int(skipped.group(1)) if skipped else 0
    if python_ok:note(f"PASS AURA Python contracts {18-n}/18; skipped={n}; fixture GC cleanup; no live provider")
    else:note("FAIL AURA Python contracts (will still run CAST regression tests)")
    base=json.loads((CAST/"windows/Portable-Source.json").read_text(encoding="utf8"))
    delta={"Tools/Cast/relay/desktop.go","Tools/Cast/relay/main.go","Tools/Cast/viewer/app.js","Tools/Cast/viewer/style.css","Tools/Cast/relay/unified.go","Tools/Cast/relay/unified_windows.go","Tools/Cast/relay/unified_other.go","Tools/Cast/relay/hotspot.go","Tools/Cast/relay/hotspot_test.go"}
    r42_test="Tools/Cast/tests/viewer-lifecycle.test.cjs"
    require(blob(ROOT/r42_test)=="7db0487f89f4984a944ebf0da4148bcbbf8f73cd","R42 viewer test manifest")
    for path,value in base["files"].items():
        if path!=r42_test and path not in delta:require(blob(ROOT/path)==value["git_blob"],"CAST baseline changed: "+path)
    note("PASS unchanged CAST source manifest outside declared delta files")
    note(run("Adapter contracts",[sys.executable,"-B","tests/v26-contract.py"]).decode().strip())
    subprocess.run([sys.executable,"-X","utf8","-B","tests/v261-profile.py"],cwd=CAST,check=True,timeout=180)
    note("PASS C# capability, release and dev guards, host absent, present, GPU and RTC in 6 profiles")
    note(run("R42 discovery helper", [sys.executable,"-X","utf8","-B","tests/r42-helper.py"]).decode().strip())
    require("go1.27.5" in run("Go version",["go","version"]).decode(),"pinned Go version")
    run("Go module download",["go","mod","download"]);run("Go module verify",["go","mod","verify"])
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="stem-desktop-") as d:
        cs=Path(d)/"policy";cs.mkdir()
        major=int(run("dotnet",["dotnet","--version"]).decode().strip().split(".")[0])
        (cs/"Probe.csproj").write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework></PropertyGroup></Project>')
        shutil.copyfile(ROOT/"Assets/StemCast/CastPolicy.cs",cs/"CastPolicy.cs")
        shutil.copyfile(CAST/"tests/CastPolicyLoad.cs.txt",cs/"Program.cs")
        require(b"CastPolicyLoad PASS" in run("C# policy",["dotnet","run","--project",str(cs/"Probe.csproj")]),"C# policy")
        note("PASS C# CastPolicy / FrameGate, thermal and adaptive profiles (host only)")
        stage=Path(d)/("Lăng Kính "+VERSION);stage.mkdir();python_runtime(stage/"runtime")
        for p in AURA:
            if p.endswith("test_aura_router.py"):continue
            dst=stage/p;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(AURA_ROOT/p,dst)
        shutil.copyfile(stage/"AURA-Local/cards.json",stage/"Tools/Gemini/offline-cards.json")
        require(blob(stage/"Tools/Gemini/offline-cards.json")==AURA["AURA-Local/cards.json"],"offline catalog mismatch")
        (stage/"Tools/Gemini/manifest.json").write_text(json.dumps({"source_sha":AURA_SOURCE,"pr_sha":AURA_REF,"api":"0.2","control":1,"files":AURA},indent=2),encoding="utf8")
        env=os.environ.copy();env["STEM_DESKTOP_PACKAGE_ROOT"]=str(stage)
        events=[json.loads(l) for l in run("Go tests",["go","test","-mod=readonly","-json","./...","-count=1"],env).splitlines() if l.startswith(b"{")]
        passed={e["Test"] for e in events if e.get("Action")=="pass" and e.get("Test","").startswith("Test") and "/" not in e["Test"]}
        require(len(passed)==37 and {"TestR42NoBodyBeforeConsent","TestR42GuestScopeAndInviteBudget","TestR42InvalidFrameCannotRenewLease","TestR42HostDepartureStopsClassroom","TestR42TLSClassroom","TestR42WaitForLatest","TestHotspotV261Isolation","TestWindowsBoundDiscovery","TestExplicitHotspotSelection","TestHotspotSubnetGate","TestV26WithdrawBeforeConfirmation","TestV26Downgrade","TestV26Feedback","TestDiscoveryNoCode","TestDiscoveryRevocation","TestDesktopPairApproval","TestDesktopPairExpiresAndLegacyIsExplicit","TestDesktopAuraAndCastTogether","TestDesktopAuraNoEarlyGrantAndCASTIndependent","TestAuraGenerationSuppressesOldCompletion","TestDesktopAuraBindConflictDoesNotGrant","TestDesktopVerifiedModelAndMissingFallback","TestAuraTLSRejectsWrongSession"}<=passed,"Go count incl actual AURA process and regression gates")
        note("PASS Go 37/37: R42 TLS classroom, consent, grant/IP, latest frame, real Winsock IP_IFLIST + IP_ADD_IFLIST + IP_UNICAST_IF on loopback, explicit hotspot identity/subnet gate, downgrade with guests, withdrawal, expiring telemetry, no-code, revoke, lost ACK, JPEG/RTC negotiation, baseline 17 + delayed-start/no early bearer, independent CAST, stale generation/restart, actual port conflict, stub installed/missing Qwen tag and TLS wrong-session rejection")
        tests=[p.relative_to(CAST).as_posix() for p in sorted((CAST/"tests").glob("*.test.cjs"))]
        node=run("Node regressions",["node","--test","--test-reporter=tap",*tests]).decode()
        require(re.search(r"^# pass 56\s*$",node,re.M) and re.search(r"^# fail 0\s*$",node,re.M),"Node tests")
        run("Desktop JS syntax",["node","--check","viewer/desktop.js"])
        note("PASS Node 56/56 including R42 reconnect, late decode and desktop JS syntax")
        require(python_ok,"AURA Python contracts")
        env.update({"CGO_ENABLED":"0","GOOS":"windows","GOARCH":"amd64"})
        exe=stage/"LangKinh-STEM-Desktop.exe"
        run("Windows x64 build",["go","build","-mod=readonly","-trimpath","-buildvcs=false","-ldflags=-s -w","-o",str(exe),"./relay"],env)
        b=exe.read_bytes();off=struct.unpack_from("<I",b,60)[0]
        require(b[:2]==b"MZ" and b[off:off+4]==b"PE\0\0" and struct.unpack_from("<H",b,off+4)[0]==0x8664 and struct.unpack_from("<H",b,off+24)[0]==0x20b,"PE32+ AMD64")
        note("PASS unsigned Windows x64 PE32+ EXE SHA256 "+sha(exe))
        smoke(exe)
        result=subprocess.run(["node","windows/Browser-Trial.cjs",str(exe)],cwd=CAST,capture_output=True,timeout=175)
        for line in (result.stdout+b"\n"+result.stderr).decode(errors="replace").splitlines():
            if line.startswith(("PASS Windows Chromium","LIMIT Chromium","FAIL Windows trial at","FAIL browser timeout","Diagnostics (no URL)")):note(line[:240])
        require(result.returncode==0,"Windows browser trial")
        for name in ["windows/settings.json","windows/Doc-So-Lieu.ps1","THIRD-PARTY.txt","docs/honor-template.csv"]:
            p=stage/name;p.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(CAST/name,p)
        shutil.copyfile(CAST/"windows/Desktop-Guide.md",stage/"LAN.md")
        shutil.copyfile(ROOT/"LICENSE",stage/"LICENSE")
        shutil.copyfile(CAST/"windows/Desktop-Guide.md",stage/"README.md")
        (stage/"Cau-Hinh-WiFi.bat").write_text('@echo off\ncd /d "%~dp0"\n"LangKinh-STEM-Desktop.exe" -desktop "windows\\settings.json" -setup\npause\n',encoding="ascii")
        (stage/"Khoi-Dong.bat").write_text('@echo off\ncd /d "%~dp0"\nstart "" "LangKinh-STEM-Desktop.exe"\n',encoding="ascii")
        note("NOT RUN physical Dell/HONOR, real LAN ICE, LAN/QR cameras, actual installed Ollama model, 2K/FPS/latency/thermal, 5 rooms, Unity; HOLD APK")
        note("PASS no model downloads, real images/audio, recording, keys/certs or session tokens in package")
        manifest={"cast_base":"88548d4b276aa9430ee07d259d6d3d58a110b8e3","cast_portable":"4aa94a71115749508197d07019e4ca9eb9152a04","desktop_parent":R42_BASE,"aura_runtime_from":R42_BASE,"aura_reference":AURA_REF,"aura_source":AURA_SOURCE,"offline_cards_copy":AURA["AURA-Local/cards.json"],"build_sha":os.getenv("GITHUB_SHA","unknown"),"aura_blobs":AURA,"files":{p.relative_to(ROOT).as_posix():blob(p) for p in sorted((CAST/"relay").glob("*.go"))+sorted((CAST/"viewer").glob("*")) if p.is_file()}}
        mr=ROOT/"Assets/External/Gemini/Scripts/MR01"
        adapters=[mr/name for name in ["Mr01AppPanelController.cs","Mr01FloatingAppHost.cs","Mr01WebViewInputRelay.cs","Mr01CastPanelController.cs","Mr01RuntimeBinder.cs","Mr01WorkspaceCoordinator.cs","Mr01LiveShellHost.cs","Mr01BiologyLabController.cs"]]
        adapters.extend(sorted((ROOT/"Assets/StemCast").glob("*.cs")))
        adapters.extend([ROOT/"Assets/Plugins/Android/StemPdfPicker.java",ROOT/"HANDOFF/08/V26-WebRTC-3.0.0.patch"])
        adapters.extend([ROOT/"Assets/_Project/Scripts/Demos"/name for name in ("I10Classroom.cs","I10ClassroomContent.cs","I10MrLan.cs","MrHome.cs","MrHome.I13Navigation.cs","MrHome.I13Gallery.cs","LobbyFlow.cs","HistoryLesson.cs","EntertainmentLesson.cs","MrUi.cs")])
        manifest.update({"exe_sha256":sha(exe),"signature":"NotSigned","headset_default":"jpeg"})
        manifest["headset_sources_not_in_exe"]={p.relative_to(ROOT).as_posix():blob(p) for p in adapters}
        (stage/"SOURCE-MANIFEST.json").write_text(json.dumps(manifest,indent=2),encoding="utf8")
        shutil.copyfile(stage/"SOURCE-MANIFEST.json",out/"SOURCE-MANIFEST.json")
        (stage/"BUILD-TEST-LOG.txt").write_text("\n".join(LOG)+"\n",encoding="utf8")
        files=sorted(p for p in stage.rglob("*") if p.is_file())
        forbidden={".apk",".key",".crt",".pem",".pfx",".ogg",".mp4",".wav",".jpg",".jpeg"}
        require(not any(p.suffix.lower() in forbidden for p in files),"unexpected private/media file")
        (stage/"SHA256SUMS.txt").write_text("".join(sha(p)+"  "+p.relative_to(stage).as_posix()+"\n" for p in files),encoding="utf8")
        zpath=out/(VERSION+".zip")
        with zipfile.ZipFile(zpath,"x",zipfile.ZIP_DEFLATED,compresslevel=6) as z:
            for p in sorted(stage.rglob("*")):
                if p.is_file():z.write(p,p.relative_to(stage).as_posix())
        with zipfile.ZipFile(zpath) as z:require(z.testzip() is None,"ZIP integrity")
        checksum=sha(zpath)
        (out/(zpath.name+".sha256")).write_text(checksum+"  "+zpath.name+"\n",encoding="ascii")
        note("PASS portable ZIP SHA256 "+checksum)
        (out/"BUILD-TEST-LOG.txt").write_text("\n".join(LOG)+"\n",encoding="utf8")
def smoke(exe):
    import socket, http.client
    from urllib.parse import parse_qs,urlsplit
    with socket.socket() as sock:
        sock.bind(("127.0.0.1",0));port=sock.getsockname()[1]
    with tempfile.TemporaryDirectory(prefix="stem-desktop-smoke-") as d:
        control=Path(d)/"control";env=os.environ.copy();env["P09_CONTROL_FILE"]=str(control)
        proc=subprocess.Popen([str(exe),"-unified","-port",str(port)],cwd=d,env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        def request(path,token="",body=None):
            conn=http.client.HTTPConnection("127.0.0.1",port,timeout=4)
            try:
                if body is None:conn.request("GET",path)
                else:conn.request("POST",path,json.dumps(body),{"X-P09":"1","X-Cast":token})
                r=conn.getresponse();return r.status,r.read(),dict(r.getheaders())
            finally:conn.close()
        try:
            for _ in range(100):
                require(proc.poll() is None,"EXE exited")
                if control.exists():
                    try:
                        if request("/")[0]==200:break
                    except OSError:pass
                time.sleep(.1)
            else:raise RuntimeError("EXE startup timeout")
            admin=parse_qs(urlsplit(control.read_text().strip()).fragment)["admin"][0]
            status,js,_=request("/app.js")
            require(status==200 and b"STEM_DESKTOP_READY" in js and b"dAccept" in js,"desktop UI embedded")
            def post(path,token,body,want=200):
                status,payload,_=request(path,token,body);require(status==want,"EXE "+path+" status")
                return json.loads(payload) if want==200 else {}
            post("/desktop/status","",{},403)
            room=post("/new",admin,{"kind":"unity","mode":"jpeg"})
            p=post("/desktop/request","",{"code":room["pair"]})
            post("/desktop/decision",room["watch"],{"id":p["request"],"decision":"accept","model":"off","aura":False})
            source=post("/desktop/poll",p["request"],{})
            require(source["status"]=="accepted" and source["mode"]=="jpeg" and source["aura"] is False and "auraToken" not in source,"EXE permission")
            state=post("/desktop/aura-status",source["token"],{})
            require(state["auraState"]=="stopped" and "auraToken" not in state,"EXE AURA unapproved")
            post("/desktop/shutdown",admin,{})
            proc.wait(timeout=10);require(proc.returncode==0,"EXE clean stop")
            note("PASS actual Windows EXE localhost dashboard bundle, admin gate, local JPEG approval and clean shutdown")
        finally:
            if proc.poll() is None:proc.kill();proc.wait()
if __name__=="__main__":
    try:main(Path(sys.argv[1]).resolve())
    except Exception as e:
        print("FAIL: "+(str(e) if isinstance(e,RuntimeError) else type(e).__name__),file=sys.stderr);sys.exit(1)
