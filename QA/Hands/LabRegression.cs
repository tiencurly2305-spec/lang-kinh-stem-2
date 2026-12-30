// Only the Unity scene and clock are stand-ins. The runner extracts the same lab
// methods used in the two rooms. Never treat this as a Unity or device test.
using System;
using System.Collections.Generic;
using CardboardXR.Demos;
namespace CardboardXR.Demos {
    public readonly record struct Color(float r,float g,float b,float a);
    class GameObject {
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        public GameObject(float x=0,float y=0,float z=0) { transform=new Transform(this,x,y,z); }
        public void SetActive(bool value)=>activeInHierarchy=value;
        public static implicit operator bool(GameObject g)=>g!=null;
    }
    class Transform {
        public string name="sim";
        public readonly GameObject gameObject;
        public Vector3 position;
        public Transform(GameObject obj,float x,float y,float z){gameObject=obj;position=new(x,y,z);}
        public Vector3 InverseTransformPoint(Vector3 world)=>world-position;
        public static implicit operator bool(Transform t)=>t!=null;
    }
    readonly record struct Vector3(float x,float y,float z) {
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static float Distance(Vector3 a,Vector3 b) {
            var d=a-b; return MathF.Sqrt(d.x*d.x+d.y*d.y+d.z*d.z);
        }
    }
    static class Time { public static float unscaledTime=>1f; }
    class Renderer {}
    partial class ChemistryLab {
        bool anchored=true, pausedFlow, mixed, tipInside;
        float nextStatus, flow=0, stirringTravel;
        double delivered;
        readonly Transform freeLab=new GameObject().transform;
        Transform receiver,rod,mouth,sourceBottle,held,freeLiquidVisual,freeSolidIronVisual;
        Renderer freeLiquidRenderer;
        readonly Transform[] freeBubbles=new Transform[10];
        readonly GameObject[] extras=new GameObject[6];
        readonly GameObject freeLabToolsCab=new(-.89f,0,.59f),freeLabChemicalsCab=new(.89f,0,.59f);
        readonly Dictionary<Transform,ChemVesselState> vesselStates=new();
        I13Solution solutionInCup,remaining=new(100),overflow=new(10000);
        object bottleGrip;
        string ActivePointedItemLabel;
        bool LabReady()=>anchored;
        bool Held(Transform t)=>t==held;
        void BuildVesselVisualsForState(ChemVesselState s){}
        void UpdateFreeStatus(){}
        void StopFreeFlow()=>flow=0;
        void Retire(Transform t)=>t.gameObject.SetActive(false);
        static int failed;
        static void Test(bool ok,string label) {
            Console.WriteLine((ok?"PASS ":"FAIL ")+label);
            if(!ok) failed++;
        }
        void Run(){
            var cup=extras[0]=new GameObject();
            var tube=extras[2]=new GameObject();
            var stirrer=extras[5]=new GameObject(-.89f,.78f,.30f);
            rod=stirrer.transform;
            remaining.Fill("A",100,1);
            ActivateVesselAsReceiver(tube.transform,20);
            Pour(25);
            mixed=true;
            Test(solutionInCup.VolumeMl==20 && overflow.VolumeMl==5 && Math.Abs(solutionInCup.Amount("A")-.02)<1e-8,
                "20 mL tube + 5 mL spill, moles conserved");
            ActivateVesselAsReceiver(cup.transform,250);
            Test(overflow.VolumeMl==0 && delivered==0 && !mixed,"independent overflow and mix state");
            anchored=false;
            Pour(5);
            Test(solutionInCup.VolumeMl==0 && remaining.VolumeMl==75,"anchor loss blocks transfer");
            anchored=true;
            pausedFlow=true; Pour(5);
            Test(solutionInCup.VolumeMl==0,"paused lab blocks transfer");
            pausedFlow=false;
            Pour(10);
            ActivateVesselAsReceiver(tube.transform,20);
            Test(mixed && delivered==25 && overflow.VolumeMl==5,"receiver switch restores prior state");
            ActivateVesselAsReceiver(cup.transform,250);
            tube.transform.position=new(-.89f,.05f,.59f);
            Test(!TryStoreItemInNearestCabinet(tube.transform),"nonselected full tube preserved");
            tube.transform.position=new(-.89f,1.08f,.3f);
            Test(!TryStoreItemInNearestCabinet(tube.transform),"full vessel cannot be stowed at shelf");
            held=rod;
            Test(!TryStoreItemInNearestCabinet(rod),"held rod protected");
            held=null;
            Test(TryStoreItemInNearestCabinet(stirrer.transform) && !stirrer.activeInHierarchy && !extras[5],
                "empty tool returns at shelf height");
            sourceBottle=new GameObject(-.89f,.78f,.30f).transform;
            Test(!TryStoreItemInNearestCabinet(sourceBottle),"wrong cabinet rejected");
            sourceBottle.position=new(.89f,.78f,.30f);
            Test(TryStoreItemInNearestCabinet(sourceBottle) && sourceBottle==null,"bottle returns to reagent cabinet");
            var unknown=new I13Solution(100);
            unknown.Fill("Fe",5,1); unknown.Fill("HCl",10,1);
            Test(EvaluateFreeLabReaction(unknown).OutcomeCode==0,"recognized binary reaction");
            unknown.Fill("X",1,1);
            Test(EvaluateFreeLabReaction(unknown).OutcomeCode==3,"no false reaction for unverified mixture");
            var protein=new I13Solution(100);
            protein.Fill("Protein",1,1); protein.Fill("Biuret",1,1);
            Test(EvaluateFreeLabReaction(protein).OutcomeCode==0,"qualitative protein lesson");
#if V26
            Test(MouthAligned(0,.02f,.13f,0) && !MouthAligned(2,.03f,.18f,0) &&
                !MouthAligned(1,0,.06f,0) && MouthAligned(2,0,.18f,0),"vessel-specific mouth and rim clearance");
            bool prior=false; float travel=0;
            bool Step(bool own,float d)=>AdvanceStir(own,true,d,ref prior,ref travel);
            Test(!Step(false,.06f) && !Step(true,.1f) && !Step(true,.02f) && !Step(false,.02f) && !Step(true,.02f) &&
                !Step(true,.02f) && Step(true,.02f),"stir requires fresh continuous motion by actual owner");
            Test(!InCabinetReach(0,0,0,.34f) && !InCabinetReach(float.NaN,1,0,.34f),"floor pivot and bad geometry rejected");
#endif
        }
        static int Main(){
            new ChemistryLab().Run();
            return failed==0?0:1;
        }
    }
}
