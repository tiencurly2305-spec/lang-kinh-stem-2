"""I13 desktop verification on a reviewed Git object, isolated from the control tree."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile

VERSION = "6000.6.8f1"
REVISION = "237b6593792b"
APK = "Builds/I10-HONOR.apk"
AUDIT = Path(__file__).resolve().with_name("UnityAudit.cs")


def need(condition, message):
    if not condition:
        raise RuntimeError(message)


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def command(*args, cwd=None, timeout=300):
    return subprocess.run(args, check=True, timeout=timeout, cwd=cwd, stdout=subprocess.PIPE,
                          encoding="utf-8", errors="replace").stdout


def source(repo, sha):
    need(re.fullmatch("[0-9a-f]{40}", sha), "Use the full reviewed commit SHA")
    def git(*args):
        return command("git", "-C", repo, *args).strip()
    need(git("rev-parse", "--verify", sha + "^{commit}") == sha, "Commit mismatch")
    version = git("show", sha + ":ProjectSettings/ProjectVersion.txt").splitlines()
    need("m_EditorVersion: " + VERSION in version and
         f"m_EditorVersionWithRevision: {VERSION} ({REVISION})" in version, "Wrong Unity pin")
    for file in ("StemTrialBuild", "MrSmoke", "StemCheck", "StemI13Check"):
        git("cat-file", "-e", sha + ":Assets/Editor/" + file + ".cs")


def tools(editor):
    need(editor.is_file() and os.access(editor, os.X_OK), "Missing Unity executable")
    android = editor.parent / "Data/PlaybackEngines/AndroidPlayer"
    ext = ".exe" if os.name == "nt" else ""
    java = android / "OpenJDK/bin" / ("java" + ext)
    need(java.is_file(), "Missing Unity OpenJDK")
    need((android / "NDK/source.properties").is_file(), "Missing Unity Android NDK")
    need((android / "SDK/platforms").is_dir(), "Missing Unity Android SDK platforms")
    versions = [p for p in (android / "SDK/build-tools").glob("*")
                if re.fullmatch(r"\d+\.\d+\.\d+", p.name)]
    need(versions, "Missing Unity Android SDK build-tools")
    sdk = max(versions, key=lambda p: tuple(map(int, p.name.split("."))))
    binaries = (java, sdk / "lib/apksigner.jar", sdk / ("zipalign" + ext), sdk / ("aapt" + ext))
    for tool in binaries:
        need(tool.is_file(), "Missing " + str(tool))
    return binaries


def edit_mode(path):
    root = ET.parse(path).getroot()
    cases = list(root.iter("test-case"))
    need(root.tag == "test-run" and root.get("result") == "Passed" and cases and
         len(cases) == int(root.get("passed", -1)) == int(root.get("total", -1)) and
         all(int(root.get(k, -1)) == 0 for k in ("failed", "skipped", "inconclusive")) and
         all(c.get("result") == "Passed" for c in cases), "Incomplete EditMode run")
    return len(cases)


def validate_log(log, markers=()):
    need(re.search(r"(?m)^(?:Initialize engine version: |Unity Editor version:\s*)"
                   + re.escape(VERSION + " (" + REVISION + ")"), log), "Editor mismatch")
    need(not re.search(r"error CS\d{4}|Scripts have compiler errors|"
                       r"\[MR01 SMOKE\] FAIL|Build completed with a result of 'Failed'", log),
         "Editor error in log")
    for marker in markers:
        need(marker in log, "Missing evidence " + marker)


def play(log):
    steps = re.findall(r"\[MR01 SMOKE\] PASS step (\d+)\b", log)
    need(steps == [str(i) for i in range(20)] and
         "[MR01 SMOKE] PASS completed 20/20" in log, "Missing Play Mode callbacks")


def apk_contents(apk):
    with ZipFile(apk) as z:
        need(z.testzip() is None, "APK CRC")
        libs = {e.filename for e in z.infolist() if e.filename.startswith("lib/")
                and e.filename.endswith(".so") and e.file_size > 0}
        need("lib/arm64-v8a/libil2cpp.so" in libs and
             all(s.startswith("lib/arm64-v8a/") for s in libs), "Expected ARM64 IL2CPP only")


def apk_check(apk, sdk, out):
    apk_contents(apk)
    java, signer, align, aapt = sdk
    result = command(java, "-jar", signer, "verify", "--verbose", apk)
    (out / "signature.txt").write_text(result, encoding="utf-8")
    need(re.search(r"Verified using v2 scheme .*: true", result), "Missing APK v2 signature")
    command(align, "-c", "4", apk)
    details = command(aapt, "dump", "badging", apk)
    (out / "badging.txt").write_text(details, encoding="utf-8")
    need("package: name='vn.langkinhstem.mr01.i10.integrated' versionCode='22' versionName='0.13.2-r2'"
         in details and "application-debuggable" in details, "Unexpected development variant")


def verify(args, report):
    out = args.out.resolve()
    repo = args.repo.resolve(strict=True)
    source(repo, args.sha)
    report["audit_sha256"] = digest(AUDIT)
    report["stage"] = "prerequisites"
    need(args.editor, "Set UNITY or --editor to the Unity executable")
    editor = Path(args.editor).resolve()
    sdk = tools(editor)
    if args.preflight:
        report["status"] = "PREREQUISITES_ONLY"
        return
    need(os.name == "nt" or os.getenv("DISPLAY") or os.getenv("WAYLAND_DISPLAY"),
         "Play Mode needs a graphics session")
    env = os.environ.copy()
    env.pop("STEM_AURA_LAN_TRIAL", None)
    report["stage"] = "checkout"
    # Keep paths short on Windows. A fresh directory excludes old logs, APK and Library.
    with tempfile.TemporaryDirectory(prefix="u-", dir=out.parent) as temp:
        project = Path(temp)
        command("git", "init", "-q", project)
        def git(*cmd):
            return command("git", "-C", project, *cmd).strip()
        git("fetch", "-q", "--no-tags", "--depth=1", str(repo), args.sha)
        git("checkout", "--detach", "-q", args.sha)
        need(git("rev-parse", "HEAD") == args.sha and not git("status", "--porcelain"),
             "Unexpected checkout")
        need(not (project / APK).exists(), "Pre-existing APK")
        with (project / "Assets/Editor/CoordinationAudit.cs").open("xb") as f:
            f.write(AUDIT.read_bytes())

        def run(stage, *flags, markers=()):
            report["stage"] = stage
            print(stage, flush=True)
            log = out / (stage + ".log")
            subprocess.run([editor, "-batchmode", "-projectPath", project, "-buildTarget",
                            "Android", "-logFile", log, *flags], cwd=project, env=env,
                           timeout=3600, check=True)
            data = log.read_text(encoding="utf-8-sig", errors="replace")
            validate_log(data, markers)
            return data

        run("references", "-quit", "-executeMethod", "CoordinationAudit.Run",
            markers=("CoordinationAudit completed",))
        xml = out / "edit.xml"
        run("edit", "-runTests", "-testPlatform", "EditMode", "-testResults", xml)
        report["edit_passed"] = edit_mode(xml)
        play(run("play", "-executeMethod", "MrSmoke.Run"))
        report["play_smoke_callbacks"] = 20
        need(not (project / APK).exists(), "APK present before build")
        run("build", "-quit", "-executeMethod", "StemTrialBuild.Run",
            markers=("STEM CHECK PASS", "I13 CONTENT PASS", "I13 LIQUID PASS", "I13 NAVIGATION PASS"))
        report["stage"] = "apk"
        apk = project / APK
        apk_check(apk, sdk, out)
        report["apk_sha256"] = digest(apk)
        apk.replace(out / apk.name)
    report.update(status="DESKTOP_VERIFIED", stage="complete")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--sha", required=True)
    p.add_argument("--editor", default=os.getenv("UNITY"))
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--preflight", action="store_true")
    args = p.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = dict(sha=args.sha, editor_required=VERSION, revision=REVISION, device="NOT_RUN",
                  stage="source", status="BLOCKED", runner_sha256=digest(Path(__file__)))
    try:
        verify(args, report)
    except Exception as error:
        print("STOP", report["stage"], error, file=sys.stderr)
        return 1
    finally:
        report["utc"] = datetime.now(timezone.utc).isoformat()
        report["evidence"] = {f.name: digest(f) for f in args.out.iterdir() if f.is_file()}
        (args.out / "evidence.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(report["status"], args.out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
