// Scene and surface doubles only. p0_guards imports the actual H09 grip lookup,
// anatomy contact loop, release handler and contact gate from this checkout.
using System;
using System.Collections.Generic;
using AuraHands;
partial class ToolProbe : IGripAuthority
{
    enum BioDissectionTool { Scalpel=1, Scissors, Forceps }
    sealed class Node {
        public bool activeInHierarchy=true,enabled=true;
        public Node gameObject=>this;
        public Node transform=>this;
        public Vector3 position,center=default,size=new(.1f);
        public Vector3 localPosition=>position;
        public Quaternion rotation=>new();
        public bool TryGetComponent<T>(out T value) where T:class {value=this as T;return value!=null;}
        public Vector3 TransformPoint(Vector3 p)=>position+p;
        public Vector3 InverseTransformPoint(Vector3 p)=>new(p.z-position.z);
        public void SetPositionAndRotation(Vector3 p,Quaternion q)=>position=p;
        public static implicit operator bool(Node n)=>n!=null;
    }
    readonly record struct Quaternion {
        public static Quaternion Inverse(Quaternion q)=>q;
        public static Quaternion operator *(Quaternion a,Quaternion b)=>a;
    }
    readonly record struct Vector3(float z) {
        public static Vector3 forward=>new(1);
        public static float Distance(Vector3 a,Vector3 b)=>Math.Abs(a.z-b.z);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.z*b);
    }
    class Part {
        public readonly Node Transform=new(),Renderer=new();
        public float Surface=.004f;
    }
    sealed class Capture {
        public Node ObjectToMove;
        public long LastMotion;
        public Capture Target=>this;
        public Hit Hit=>new Hit {Id="tool"};
    }
    public GripRequest Acquire(GripRequest r)=>r;
    public bool Current(GripRequest r)=>valid;
    public void Revoke(GripRequest r){}
    bool valid=true,CanApplyWorldInput=true;
    readonly Dictionary<Side,Capture> capture=new();
    readonly Dictionary<Side,GripRequest> leases=new();
    readonly (long TimestampMs,int id) view=(42,1);
    readonly Node[] dissectionTools=new Node[3];
    readonly Node model=new();
    readonly bool[] touching=new bool[3];
    readonly List<Part> parts=new(){new Part()};
    readonly HashSet<Part> detachedParts=new();
    const float PhysicalToolContactRadiusMeters=.012f;
    BioDissectionTool activeTool;
    ToolProbe Core=>this;
    ToolProbe HandsI10=>this;
    public static implicit operator bool(ToolProbe probe)=>probe!=null;
    bool BioReady()=>true;
    bool Held(Node item)=>false;
    Vector3 ToolSlot(int index)=>default;
    void DockTool(Node item,int index){}
    int releases, cuts;
    void ReleasePart(Node item)=>releases++;
    void Select(Part part){}
    void DissectSelectedPart()=>cuts++;
    float SurfaceGap(float gap,Vector3 tip,Node grip)=>gap;
    static void Check(bool value){if(!value)throw new Exception("anatomy lease or release");}

    public void Test(){
        var tool=dissectionTools[2]=new Node();
        var part=parts[0];
        detachedParts.Add(part);
        var c=capture[Side.Right]=new Capture{ObjectToMove=tool,LastMotion=42};
        GripRequest Lease(long generation)=>new("session","tool",Side.Right,3,generation,40,false);
        leases[Side.Right]=Lease(1);
        CheckPhysicalDissectionToolContacts();
        Check(carried==part);
        tool.position=new(.02f);
        CheckPhysicalDissectionToolContacts();
        Check(part.Transform.position.z==.02f);
        c.LastMotion=41;tool.position=new(.06f);
        CheckPhysicalDissectionToolContacts();
        Check(carried==part && part.Transform.position.z==.02f);
        Check(ReleaseTool(tool) && releases==1 && carried==null);
        c.LastMotion=42;
        CheckPhysicalDissectionToolContacts();
        leases[Side.Right]=Lease(2);
        CheckPhysicalDissectionToolContacts();
        Check(carried==null && releases==1);
        valid=false;
        CheckPhysicalDissectionToolContacts();
        valid=true;
        CheckPhysicalDissectionToolContacts();
        Check(carried==part);
        CanApplyWorldInput=false;
        CheckPhysicalDissectionToolContacts();
        Check(carried==null && releases==1);
        CanApplyWorldInput=true;
        dissectionTools[2]=null; dissectionTools[0]=tool;
        detachedParts.Clear();
        tool.enabled=false;CheckPhysicalDissectionToolContacts();Check(cuts==0);
        tool.enabled=true; CheckPhysicalDissectionToolContacts(); CheckPhysicalDissectionToolContacts();
        Check(cuts==1 && activeTool==BioDissectionTool.Scalpel);
        Console.WriteLine("PASS SIM forceps grip, freeze at pending release, one dock callback, new lease, pose loss, disabled collider, single blade contact");
    }
}
