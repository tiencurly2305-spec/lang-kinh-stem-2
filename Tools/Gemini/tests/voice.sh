#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"/../../..
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
h=Assets/_Project/Scripts/Hands/AuraHands
d=Assets/_Project/Scripts/Demos
for mode in desktop jni; do
flags=()
if [[ "$mode" == jni ]]; then flags+=(-define:UNITY_ANDROID,AURA_OFFLINE_SPEECH,STUB_JNI); fi
dotnet "$compiler" "${flags[@]}" -warnaserror -nologo -langversion:9 -out:"$out/test.dll" "${refs[@]}" \
    Tools/Gemini/tests/*.cs "$d"/{AuraVoice,AuraSpeechPort}.cs \
    "$h"/{Aura,Bimanual,Bottle,Contract,Gestures,HandPipeline,JointFilter,LessonGate,PairTracker,ReleaseGate,Spatial}.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$out/test.runtimeconfig.json"
dotnet "$out/test.dll"
done
