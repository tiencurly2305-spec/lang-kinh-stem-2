#!/bin/bash
set -eu
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
dir=$(mktemp -d)
cd "$(git rev-parse --show-toplevel)"
h=Assets/_Project/Scripts/Hands/AuraHands
dotnet "$compiler" -nologo -out:"$dir"/test.dll "${refs[@]}" "$(dirname "$0")/Hands.cs" "$h"/{Aura,Bimanual,Bottle,Contract,Gestures,HandPipeline,JointFilter,LessonGate,PairTracker,ReleaseGate,Spatial}.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$dir"/test.runtimeconfig.json
dotnet "$dir"/test.dll
