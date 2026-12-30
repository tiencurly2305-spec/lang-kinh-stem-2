#!/usr/bin/env bash
# Runs the H09 Unity PlayMode assembly and checks its XML. Does not build a player or an APK.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
editor=${UNITY:-$(command -v Unity || command -v unity-editor || true)}
if [[ -z "$editor" || ! -x "$editor" ]]; then
    echo 'NOT RUN: licensed Unity 6000.6.8f1 executable is unavailable (set UNITY).'
    exit 2
fi
if [[ $# != 1 ]]; then
    echo 'Usage: QA/Hands/run_playmode.sh /absolute/path/to/results-directory' >&2
    exit 2
fi
mkdir -p "$1"
out=$(cd "$1" && pwd)
xml="$out/h09-playmode.xml"
log="$out/h09-playmode.log"
if [[ -e "$xml" || -e "$log" ]]; then
    echo 'Use a new results directory to keep existing evidence.' >&2
    exit 2
fi
printf 'H09 SHA %s\n' "$(git rev-parse HEAD)" | tee "$out/checkpoint.txt"
"$editor" -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode \
    -assemblyNames CardboardXR.Hands.PlayMode.Tests -testResults "$xml" -logFile "$log"
python3 - "$xml" "$log" <<'PY'
import sys
from pathlib import Path
from xml.etree import ElementTree
xml, log = map(Path, sys.argv[1:])
root = ElementTree.parse(xml).getroot()
expected = {
    'StudyModelChangesLineAndRestoresLocalPose',
    'IndependentVesselsRenderDropsAndDissolvingPrecipitate',
    'ReleasedPartUsesLiveSocketAfterScaleAndRotation',
    'OpenHandPreservesOtherPartsDragAcrossEightRenderedFrames',
    'TwoSupportedBodiesMoveAndDropIndependentlyOntoASolidSurface',
    'AuthoredPalmCanvasIsInspectableOnlyWhileOpen',
    'CapturedObjectsTranslateIndependentlyAndPairChangesOnlyItsOwnTransform',
    'RoomTransitionNotifiesOwnersBeforeFirstYield',
    'G26ChangesRectTransformAndStopsWhenCancelledOrPinned',
}
passed = {case.get('name') for case in root.findall('.//test-case') if case.get('result') == 'Passed'}
if ('6000.6.8f1' not in log.read_text(errors='replace') or
        root.get('result') != 'Passed' or not expected.issubset(passed)):
    sys.exit('FAIL: wrong Unity version, incomplete H09 PlayMode XML, or a failed test')
print(f'PASS H09 PlayMode: {len(passed)} cases')
PY
