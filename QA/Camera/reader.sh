#!/usr/bin/env bash
# Linux ABI fixture only. Compile the production Android code path against narrow host types.
set -eu
cd "$(git rev-parse --show-toplevel)"
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
d=$(mktemp -d)
trap 'rm -rf "$d"' EXIT
cc -Wall -Werror -std=c11 -shared -fPIC -o "$d/libarcore_sdk_c.so" QA/Camera/reader.c
dotnet "$compiler" -nologo -define:UNITY_ANDROID -main:ReaderProbe -out:"$d/check.dll" "${refs[@]}" \
    QA/Camera/ReaderProbe.cs Assets/_Project/Scripts/Stereo/{FramePose,ArFrameReader}.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$d/check.runtimeconfig.json"
dotnet "$d/check.dll"
