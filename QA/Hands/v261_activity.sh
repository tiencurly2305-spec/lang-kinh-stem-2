#!/usr/bin/env bash
# Exercise production geometry and RushRules with deterministic vectors.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
compiler=$(find "$sdk/sdk" -path '*/8.*/Roslyn/bincore/csc.dll' | sort -V | tail -1)
refs=()
for dll in "$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll; do refs+=("-r:$dll"); done
p=Assets/_Project/Demos/Paint/Scripts
u=Assets/_Project/Demos/Rush/Scripts
if grep -nE 'HandTracker|PinchRouter|WebCamTexture' "$p/PaintDemo.cs" "$u/RushDemo.cs"; then exit 1; fi
{
cat <<'CS'
using System;
using UnityEngine;
using CardboardXR.Demos.Rush;
namespace UnityEngine {
    record struct Vector3(float x,float y,float z) {
        public float sqrMagnitude=>Dot(this,this);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator *(float b,Vector3 a)=>a*b;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>a+b*(-1);
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    }
    public record struct Vector2(float x,float y) {
        public float magnitude=>MathF.Sqrt(x*x+y*y);
        public static float Distance(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y).magnitude;
    }
    static class Mathf {
        public static float Clamp01(float f)=>Math.Clamp(f,0,1);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*t;
        public static float Abs(float f)=>Math.Abs(f);
        public static int Min(int a,int b)=>Math.Min(a,b);
    }
}
class Activity {
CS
sed -n '/internal static bool NearSegment(/,/^        }/p' "$p/PaintStroke.cs"
sed -n '/internal static bool ProjectStrike(/,/^        }/p' "$u/RushDemo.cs"
cat <<'CS'
    static void Main() {
        var a=new Vector3(-.2f,0,.45f);
        var b=new Vector3( .2f,0,.45f);
        if(!NearSegment(new(0,.018f,.45f),a,b,.025f) || NearSegment(new(.3f,0,.45f),a,b,.025f) ||
           NearSegment(new(0,0,.7f),a,b,.025f) || !NearSegment(a,a,a,.025f)) throw new Exception("eraser");
        Console.WriteLine("PASS SIM Paint erase mid-segment, outside, depth, degenerate");
        if(!ProjectStrike(default,a,RushRules.k_ArrivalDistance,out var left) ||
           !ProjectStrike(default,b,RushRules.k_ArrivalDistance,out var right) ||
           ProjectStrike(default,new(0,0,-1),.45f,out _) || ProjectStrike(default,new(1,0,0),.45f,out _))
            throw new Exception("strike plane");
        var both=new[]{left,right};
        if(!RushRules.Touches(a,both) || !RushRules.Touches(b,both) ||
           RushRules.Touches(b,new[]{left}) || RushRules.Touches(new(.2f,0,.8f),both) ||
           RushRules.Judge(.45f)!=Judgement.Perfect || RushRules.Judge(1.3f)!=Judgement.None)
            throw new Exception("wrong hit");
        Console.WriteLine("PASS SIM Rush both rays, lost hand, misses, timing and score");
    }
}
CS
} | sed 's/^    record struct Vector3/    public record struct Vector3/' > "$dir/check.cs"
dotnet "$compiler" -nologo -out:"$dir/test.dll" "${refs[@]}" "$dir/check.cs" "$u/RushRules.cs"
echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$dir/test.runtimeconfig.json"
dotnet "$dir/test.dll"
dotnet "$compiler" -nologo -out:"$dir/test.dll" "${refs[@]}" QA/Hands/StudyRegression.cs Assets/_Project/Scripts/Demos/I10StudyMath.cs
dotnet "$dir/test.dll"
# State saved and restored by I10HandHost. Test doubles never run a physics solver.
{
cat <<'CS'
using System;
partial class BodyRestore {
    enum CollisionDetectionMode { Discrete, ContinuousDynamic, ContinuousSpeculative }
    record struct Vector3(float x){public static Vector3 zero=>new(0);}
    record struct Quaternion(float x);
    class Transform {
        public Transform parent;
        public Vector3 localPosition, localScale;
        public Vector3 position=>localPosition;
        public Quaternion localRotation;
        public Quaternion rotation=>localRotation;
        public void SetLocalPositionAndRotation(Vector3 p, Quaternion q){localPosition=p;localRotation=q;}
    }
    class Rigidbody {
        public Transform transform=new();
        public bool isKinematic,useGravity,awake;
        public CollisionDetectionMode collisionDetectionMode;
        public Vector3 position,linearVelocity,angularVelocity;
        public Quaternion rotation;
        public void WakeUp()=>awake=true;
        public static implicit operator bool(Rigidbody v)=>v!=null;
    }
CS
sed -n '/readonly struct BodyState/,/^        }/p' Assets/_Project/Scripts/Demos/I10HandHost.cs
cat <<'CS'
    static void Main(){
        foreach(bool fixedBody in new[]{true,false})
        foreach(bool gravity in new[]{true,false})
        foreach(bool cancel in new[]{true,false}){
            var mode=fixedBody?CollisionDetectionMode.Discrete:CollisionDetectionMode.ContinuousDynamic;
            var rb=new Rigidbody{isKinematic=fixedBody,useGravity=gravity,collisionDetectionMode=mode};
            rb.transform.parent=new Transform();
            rb.transform.localPosition=new(3);rb.transform.localScale=new(4);rb.transform.localRotation=new(5);
            var saved=new BodyState(rb);
            rb.isKinematic=true;rb.useGravity=false;rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            rb.transform.localPosition=new(12);rb.transform.localScale=new(11);rb.transform.localRotation=new(10);
            rb.linearVelocity=new(1);rb.angularVelocity=new(2);
            saved.Restore(rb,cancel);
            if(rb.isKinematic!=fixedBody || rb.useGravity!=gravity || rb.collisionDetectionMode!=mode ||
               !fixedBody && (!rb.awake || rb.linearVelocity.x!=0 || rb.angularVelocity.x!=0) ||
               rb.transform.localPosition.x!=(fixedBody && cancel?3:12) ||
               rb.transform.localScale.x!=(fixedBody && cancel?4:11) ||
               rb.transform.localRotation.x!=(fixedBody && cancel?5:10)) throw new Exception("body state");
        }
        Console.WriteLine("PASS SIM 8 Rigidbody restore combinations, original mode, kinematic home, gravity, no retained launch velocity");
    }
}
CS
} > "$dir/restore.cs"
dotnet "$compiler" -nologo -out:"$dir/test.dll" "${refs[@]}" "$dir/restore.cs"
dotnet "$dir/test.dll"
