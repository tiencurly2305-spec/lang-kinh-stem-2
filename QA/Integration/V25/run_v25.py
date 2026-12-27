"""Independent TRIAL build for #7/#19. Python 3.11+. Use reviewed private sources only."""
import argparse
from datetime import datetime, timezone
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

PACKAGE = "vn.langkinhstem.mr01.i10.integrated"
V24 = "1f346630b87eb4dbe0acf115367eb7728ac7416737cfe46f1b9fbf3fb32202d0"
# PR #12 3f260075134f37be6f2d5fc86e1962404f9dda9d, LF-normalized.
KIT = {"unity.py": "9517fdc5fe584c1be24d139015b0b985fc27bc848e3c8f0c88e63603fa245b4b",
       "UnityAudit.cs": "b01cb6325f5b552c8fad4d37646119694946e59085b4404b81e23b80ca9464a2"}
CATALOG = "[MR-01 Audit] Catalog=63 | ValidPrefabs=62 | Disabled(U04)=1 | Missing=0"
BUILD = ("STEM CHECK PASS", "I13 CONTENT PASS", "I13 LIQUID PASS", "I13 NAVIGATION PASS")


def require(value, message):
    if not value:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def kit(folder):
    for name, expected in KIT.items():
        data = (folder / name).read_bytes().replace(b"\r\n", b"\n")
        require(hashlib.sha256(data).hexdigest() == expected, "Unexpected #12 file " + name)
    spec = importlib.util.spec_from_file_location("unity12", folder / "unity.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def identity(text, min_version_code=26):
    packages = [line for line in text.splitlines() if line.startswith("package:")]
    require(len(packages) == 1, "Expected one APK package")
    fields = dict(re.findall(r"(\w+)='([^']*)'", packages[0]))
    require(fields.get("name") == PACKAGE, "Wrong package or LAN trial")
    code = fields.get("versionCode", "")
    require(re.fullmatch("[1-9][0-9]*", code) and int(code) >= min_version_code, f"Need versionCode >= {min_version_code}")
    name = fields.get("versionName", "").strip()
    require(name and name not in ("0.13.2-r2", "0.13.2-r3"), "Missing/stale versionName")
    require("application-debuggable" in text.splitlines(), "Expected development build")
    return {"package": PACKAGE, "versionCode": int(code), "versionName": name}


def certificate(text):
    require(re.search(r"(?m)^Verified using v2 scheme [^\n]*: true\s*$", text), "Need verified v2")
    fingerprints = re.findall(r"(?im)^Signer #\d+ certificate SHA-256 digest: ([0-9a-f]{64})\s*$", text)
    require(len(fingerprints) == 1, "Expected one signing certificate")
    return fingerprints[0].lower()


def check_apk(u, sdk, apk, previous, min_version_code=26):
    java, jar, align, aapt = sdk
    signer = lambda p: certificate(u.command(java, "-jar", jar, "verify", "--verbose", "--print-certs", p))
    u.apk_contents(apk)
    u.command(align, "-c", "4", apk)
    aapt2 = aapt.with_name("aapt2" + aapt.suffix)
    report = identity(u.command(aapt2, "dump", "badging", apk), min_version_code)
    report.update(apk_sha256=digest(apk), apk_bytes=apk.stat().st_size,
                  signer_sha256=signer(apk), signing_match_v24="NOT RUN")
    if previous:
        require(digest(previous) == V24, "V24 baseline hash mismatch")
        require(signer(previous) == report["signer_sha256"], "V24 signing mismatch")
        report["signing_match_v24"] = "PASS"
    return report


def edit(u, xml):
    count = u.edit_mode(xml)
    require_hand = "GravityReleaseFallsAndStopsAtSolidSurface"
    require(any(t.get("name") == require_hand or t.get("fullname", "").endswith("." + require_hand)
                for t in ET.parse(xml).iter("test-case")), "Missing #17 gravity regression")
    return count


def precheck(root):
    tests = (root / "Assets/_Project/Tests/EditMode/HandInteractionTests.cs").read_text("utf-8-sig")
    require("EditorSceneManager.NewPreviewScene(" in tests and
            not re.search(r"\bSceneManager\.CreateScene\s*\(", tests), "Check V24 #17 preview scene backport")
    catalog = (root / "Assets/External/Gemini/Scripts/MR01/Mr01ScreenCatalog.cs").read_text("utf-8-sig")
    require(re.search(r"Mr01ScreenId\.U04,[^;\n]*disabled:\s*true", catalog), "Review U04 disabled")
    manifest = json.loads((root / "DESIGN-SYSTEM/models.json").read_bytes())
    require(len(manifest) >= 198, "Missing Grap model inventory")
    actual = {p.relative_to(root).as_posix(): digest(p) for p in (root / "Assets").rglob("*")
              if p.suffix.lower() in {".fbx", ".obj", ".glb", ".gltf", ".blend"}}
    require(actual == manifest, "Model path or hash mismatch")
    return len(actual)


def execute(a, report):
    u = kit(a.kit.resolve())
    repo, out = a.repo.resolve(), a.out.resolve()
    u.source(repo, a.sha)
    report.update(stage="tools", unity=u.VERSION, revision=u.REVISION, audit_sha256=digest(u.AUDIT))
    require(a.editor, "Set --editor or UNITY")
    editor = Path(a.editor).resolve()
    sdk = u.tools(editor)
    require(sdk[-1].with_name("aapt2" + sdk[-1].suffix).is_file(), "Missing aapt2")
    if a.preflight:
        report["status"] = "PREREQUISITES_ONLY"
        return
    require(os.name == "nt" or os.getenv("DISPLAY") or os.getenv("WAYLAND_DISPLAY"), "Need graphics session")
    env = os.environ.copy()
    env.pop("STEM_AURA_LAN_TRIAL", None)
    report["stage"] = "checkout"
    # Unity/Gradle can retain directory handles on Windows after a successful build.
    # Never suppress build/validation exceptions; only best-effort temp cleanup.
    with tempfile.TemporaryDirectory(prefix="q25-", dir=out.parent,
                                     ignore_cleanup_errors=os.name == "nt") as folder:
        root = Path(folder)
        git = lambda *cmd: u.command("git", "-C", root, *cmd).strip()
        git("init", "-q")
        git("config", "core.autocrlf", "false")
        git("fetch", "-q", "--no-tags", "--depth=1", str(repo), a.sha)
        git("checkout", "-q", "--detach", a.sha)
        require(git("rev-parse", "HEAD") == a.sha and not git("status", "--porcelain"), "Dirty checkout")
        apk = root / u.APK
        require(not apk.exists(), "Stale APK")
        report["stage"] = "inputs"
        report["models"] = precheck(root)
        with (root / "Assets/Editor/CoordinationAudit.cs").open("xb") as f:
            f.write(u.AUDIT.read_bytes())

        def run(stage, *flags, markers=()):
            report["stage"] = stage
            path = out / (stage + ".log")
            subprocess.run([editor, "-batchmode", "-projectPath", root, "-buildTarget", "Android",
                            "-logFile", path, *flags], cwd=root, env=env, timeout=3600, check=True)
            data = path.read_text("utf-8-sig", errors="replace")
            u.validate_log(data, markers)
            return data

        run("references", "-quit", "-executeMethod", "CoordinationAudit.Run",
            markers=("CoordinationAudit completed",))
        run("catalog", "-quit", "-executeMethod", "CardboardXR.Gemini.Editor.Mr01BatchCaptureRunner.AuditCatalog",
            markers=(CATALOG,))
        run("cast", "-quit", "-executeMethod", "Stem.Cast.CastV25Audit.Run",
            markers=("[CAST V25] Scope/geometry/mono structural audit PASS. DEVICE_PENDING.",))
        report["cast_structural"] = "PASS"
        xml = out / "edit.xml"
        run("edit", "-runTests", "-testPlatform", "EditMode", "-testResults", xml)
        report["edit_passed"] = edit(u, xml)
        u.play(run("play", "-executeMethod", "MrSmoke.Run"))
        report["play_callbacks"] = 20
        require(not apk.exists(), "Unexpected prebuild APK")
        run("build", "-quit", "-executeMethod", "StemTrialBuild.Run", markers=BUILD)
        report["stage"] = "apk"
        report.update(check_apk(u, sdk, apk, a.previous, a.min_version_code))
        apk.replace(out / apk.name)
    report["checkout_cleanup"] = "RESIDUE" if root.exists() else "PASS"
    report.update(stage="complete", status="TRIAL_CHECKED" if a.previous else "TRIAL_SIGNING_PENDING")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ("repo", "out", "kit"):
        p.add_argument("--" + key, type=Path, required=True)
    p.add_argument("--sha", required=True)
    p.add_argument("--previous", type=Path, help="Original V24 APK for update compatibility")
    p.add_argument("--editor", default=os.getenv("UNITY"))
    p.add_argument("--preflight", action="store_true")
    p.add_argument("--min-version-code", type=int, choices=(25, 26), default=26,
                   help="Use 25 only to reproduce the old V25 trial; V25.1 requires 26+")
    a = p.parse_args()
    a.out.mkdir(parents=True, exist_ok=False)
    result = dict(sha=a.sha, stage="source", status="BLOCKED", runner_sha256=digest(Path(__file__)),
                  device="DEVICE_PENDING", runtime_binding="NOT RUN", full_offline="NOT RUN",
                  min_version_code=a.min_version_code)
    try:
        execute(a, result)
    except Exception as exc:
        print("STOP", result["stage"], exc, file=sys.stderr)
        return 1
    finally:
        result["utc"] = datetime.now(timezone.utc).isoformat()
        result["evidence"] = {p.name: digest(p) for p in a.out.iterdir() if p.is_file()}
        (a.out / "evidence.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(result["status"], "DEVICE_PENDING")
    return 0


if __name__ == "__main__":
    sys.exit(main())
