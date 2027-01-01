#!/usr/bin/env bash
# Deterministic AR source and model responses, with production capture, mapping and queue.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
h=Assets/_Project/Scripts/Hands
{
  echo 'using UnityEngine; namespace CardboardXR.Hands { public static class HandGeometry {'
  sed -n '/public static void ImageAxesOnScreen/,/^        }/p; /static Vector2 RoundToAxis/,+1p' "$h/HandGeometry.cs"
  echo '} }'
} > "$dir/axes.cs"
{
  echo '#define UNITY_ANDROID'
  echo 'using System.Collections; using UnityEngine; partial class ArStartup {'
  if grep -q 'int verifiedGeneration;' "$h/../Demos/MrCamera.cs"; then
    sed -n '/int verifiedGeneration;/,/^        }/p; /void StopCapture()/,/^        }/p' "$h/../Demos/MrCamera.cs"
    echo 'int CameraSessionGeneration;'
    core_flags=(-define:SESSION_GENERATION)
  else
    echo 'bool ArMainVerified;'
    core_flags=()
  fi
  sed -n '/public static bool ShouldFallback(/,+1p; /IEnumerator StartCamera(/,/^        }/p; /Camera2PhysicalDescriptor\[\] inventory;/,/^        void Update()/p; /void Update()/,/^        }/{/void Update()/!p;}' "$h/../Demos/MrCamera.cs"
  echo '}'
} > "$dir/startup.cs"
framepose="$h/../Stereo/FramePose.cs"
if [ ! -f "$framepose" ]; then
  # A standalone H09 checkpoint requires 01's matching Core in the integration tree.
  framepose="$dir/FramePose.cs"
  git show caf49ecc4db854411c198aacdd02882c511777ce:Assets/_Project/Scripts/Stereo/FramePose.cs > "$framepose"
fi
dotnet "$compiler" -nologo "$framepose" "${core_flags[@]}" -out:"$dir/ar.dll" "${refs[@]}" "$dir/axes.cs" "$dir/startup.cs" QA/Hands/{ArStartup,ArStubs,ArSession,RegionAgeRegression}.cs \
  "$h"/{ImageSampler,HandRegion,PalmDecoder}.cs "$h/../Stereo/CameraClock.cs" \
  "$h"/AuraHands/{Aura,Bimanual,Bottle,Contract,Gestures,HandPipeline,JointFilter,LessonGate,PairTracker,ReleaseGate,Spatial,H09Adapter,H09Capture,I10FrameBridge,RgbPipeline,Projection,TwoPalmDecoder}.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$dir/ar.runtimeconfig.json"
dotnet "$dir/ar.dll"
