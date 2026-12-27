#!/bin/bash
# Disposable clone only, no live user settings or production credentials.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
: "${UNITY:?Need licensed 6000.6.8f1 executable}"
test -x "$UNITY"
test -z "$(git status --porcelain)"
test ! -e Builds/I10-HONOR.apk
test ! -e Assets/Editor/CoordinationAudit.cs
mkdir -p Logs
out=$(mktemp -d "$PWD/Logs/gate.XXXXXX")
echo "$out"
unset STEM_AURA_LAN_TRIAL
( set -C; cat TESTS/UnityAudit.cs > Assets/Editor/CoordinationAudit.cs )
run() {
    local name=$1
    shift
    "$UNITY" -batchmode -projectPath "$PWD" -buildTarget Android -logFile "$out/$name.log" "$@"
    grep -Fq '6000.6.8f1' "$out/$name.log"
}
run references -quit -executeMethod CoordinationAudit.Run
grep -Fq 'CoordinationAudit completed' "$out/references.log"
run edit -runTests -testPlatform EditMode -testResults "$out/edit.xml"
python3 - "$out/edit.xml" <<'PY'
import sys,xml.etree.ElementTree as E
r=E.parse(sys.argv[1]).getroot()
if r.get('result')!='Passed' or int(r.get('passed',0))<1 or int(r.get('skipped',0)):sys.exit('EditMode incomplete')
PY
run play -executeMethod MrSmoke.Run
grep -Fq '[MR01 SMOKE] PASS completed 20/20' "$out/play.log"
run build -quit -executeMethod StemTrialBuild.Run
test -s Builds/I10-HONOR.apk
sha256sum Builds/I10-HONOR.apk | tee "$out/checksum.txt"
