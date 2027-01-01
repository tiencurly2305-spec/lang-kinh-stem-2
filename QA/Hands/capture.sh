#!/bin/bash
set -eu
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
cd "$(git rev-parse --show-toplevel)"
h=Assets/_Project/Scripts/Hands/AuraHands
{
  echo 'using System; using System.Threading.Tasks;'
  sed -n '/internal sealed class I10CaptureGate/,/^    }/p' "$h/../../Demos/I10HandHost.cs"
  echo 'sealed class Background { public bool BackgroundDisplayVisible {get; private set;} = true;'
  echo 'bool m_On=true, m_HasImage=true, rgb=false, calibratedPreview=false, sourceVerified=true, hasDisplayedFrame=true; class Node {public bool enabled, EyesAtCamera, MonoEyes, Selected;}'
  echo 'readonly Node m_Screen=new(), m_Fusion=new(), m_Rig=new(), m_Toggle=new();'
  echo 'static class VirtualEnvironment {public static void SetAllHidden(bool hidden) {}}'
  sed -n '/public void ToggleBackgroundDisplay()/,/^        }/p' "$h/../../Stereo/PassthroughController.cs"
  echo '}'
} > "$dir/route.cs"
dotnet "$compiler" -nologo -out:"$dir"/test.dll "${refs[@]}" "$dir/route.cs" QA/Hands/CaptureRegression.cs "$h"/{Aura,Bimanual,Bottle,Contract,Gestures,HandPipeline,JointFilter,LessonGate,PairTracker,ReleaseGate,Spatial}.cs
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$dir"/test.runtimeconfig.json
dotnet "$dir"/test.dll "$@"
