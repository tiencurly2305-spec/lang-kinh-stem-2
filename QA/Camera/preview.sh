#!/bin/bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
ref=$(find "$sdk/packs/Microsoft.NETCore.App.Ref" -path '*/8.*/ref/net8.0' | sort -V | tail -1)
test -n "$compiler" && test -n "$ref" || { echo "Requires .NET SDK 8"; exit 1; }
refs=()
for dll in "$ref"/*.dll; do refs+=("-r:$dll"); done
out=$(mktemp -d)
dotnet "$compiler" -nologo -out:"$out"/preview.dll "${refs[@]}" QA/Camera/PreviewTest.cs Assets/_Project/Scripts/Stereo/RgbPreviewBounds.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$out"/preview.runtimeconfig.json
dotnet "$out"/preview.dll
