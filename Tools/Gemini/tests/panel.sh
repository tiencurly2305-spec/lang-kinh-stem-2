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
sed -n '/^namespace CardboardXR.Demos/,/^        public static RectTransform/{ /public static RectTransform/!p; }' "$d/AuraCards.cs" > "$out/Cards.cs"
printf '        public static UnityEngine.RectTransform ShowControls(UnityEngine.Transform parent, UnityEngine.Transform head, UnityEngine.Events.UnityAction closed) => new UnityEngine.RectTransform();\n    } }\n' >> "$out/Cards.cs"
# Compile the production H09 lease in both console profiles.
{
    echo 'using System; using System.Threading.Tasks; namespace CardboardXR.Demos {'
    sed -n '/^    internal sealed class I10CaptureGate/,/^    }/p' "$d/I10HandHost.cs"
    echo '}'
} > "$out/CaptureGate.cs"
for mode in desktop android android-release foreground; do
    flags=(-define:DEVELOPMENT_BUILD)
    if [[ "$mode" == android ]]; then flags+=(-define:UNITY_ANDROID,STUB_JNI); fi
    if [[ "$mode" == android-release ]]; then flags=(-define:UNITY_ANDROID,STUB_JNI,AURA_OFFLINE_SPEECH); fi
    if [[ "$mode" == foreground ]]; then flags=(-define:UNITY_ANDROID,AURA_OFFLINE_SPEECH,HOST_DIALOGUE -main:ForegroundTests); fi
    printf 'Profile %s\n' "$mode"
    dotnet "$compiler" -nologo -langversion:9 "${flags[@]}" -out:"$out/test.dll" "${refs[@]}" \
        Tools/Gemini/tests/panel/*.cs Tools/Gemini/tests/{LibraryTests,MockJni}.cs "$out/Cards.cs" "$out/CaptureGate.cs" \
        "$d"/{AuraVoice,AuraSpeechPort,AuraLibrary,AuraBridge,AuraLocalRequest,AuraConsole,AuraForeground,AuraTutor,AuraAudio,AuraSpeakerProbe}.cs \
        "$h"/{Aura,Bimanual,Bottle,Contract,Gestures,HandPipeline,JointFilter,LessonGate,PairTracker,ReleaseGate,Spatial}.cs
    printf '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}\n' > "$out/test.runtimeconfig.json"
    dotnet "$out/test.dll"
    if [[ "$mode" == foreground ]]; then
        for scenario in stable pose anchor grip session poseEpoch ownerEpoch anchorEpoch quiet english; do
            dotnet "$out/test.dll" "$scenario"
        done
    fi
done
