#!/usr/bin/env bash
set -eu
cd "$(git rev-parse --show-toplevel)"
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
d=$(mktemp -d)
trap 'rm -rf "$d"' EXIT
s=Assets/_Project/Scripts
{
  echo 'using UnityEngine; using System.Collections.Generic; partial class Probe {'
  sed -n '/public readonly struct Camera2PhysicalDescriptor/,/^        }/p; /public static bool TryFindBestPhysicalMain1xDescriptor(/,/^        }/p; /public static bool VerifyArCoreIntrinsicsMatchMain1x(/,/^        }/p; /public static string CheckIdentity(/,/^        }/p' "$s/Demos/MrCamera.cs"
  sed -n '/public sealed class AnchorRequestGate/,/^        }/p; /public static bool IsPointInPolygon2D/,/public static bool IsOrientedFootprintInsidePlane/{/public static bool IsOrientedFootprintInsidePlane/!p;}' "$s/Stereo/AnchorPlacer.cs"
  echo '}'
} > "$d/rules.cs"
dotnet "$compiler" -nologo -out:"$d/check.dll" "${refs[@]}" "$d/rules.cs" QA/Camera/FrameProbe.cs "$s/Stereo/FramePose.cs"
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$d/check.runtimeconfig.json"
dotnet "$d/check.dll"
