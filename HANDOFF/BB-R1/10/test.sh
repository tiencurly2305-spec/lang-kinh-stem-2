#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
root=$(dirname "$(readlink -f "$(command -v dotnet)")")
refs=()
for f in "$root"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$f"); done
dotnet "$root"/sdk/8.*/Roslyn/bincore/csc.dll -nologo -warnaserror -out:"$tmp/test.dll" "${refs[@]}" *.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$tmp/test.runtimeconfig.json"
dotnet "$tmp/test.dll" "$tmp/result.csv"
cat "$tmp/result.csv"
