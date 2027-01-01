#if UNITY_5_3_OR_NEWER
using UnityEngine;
using System;

namespace BB10 {
public sealed class BBAtlas : MonoBehaviour {
    [Serializable] public class Node {
        public string organ,part;
        public Layer layer;
        public BBTarget target;
    }
    public BBInput input;
    public Node[] nodes;
    public Transform pulse;
    public Animator valves;
    public ParticleSystem rightIn,leftIn,rightOut,leftOut;
    public BBTarget lens;
    public Material lensInstance;
    public int bpm=72;
    readonly Anatomy anatomy=new Anatomy();
    Vector3 rest;
    void Start() {
        if(pulse!=null) rest=pulse.localScale;
        foreach(var n in nodes) if(n.organ=="heart" && n.target.socket)
            anatomy.Parts.Add(n.part,n.target.State);
    }
    // Object-level section preview. Does not generate a cap or alter the mesh.
    public bool Show(int mask,string organ,float plane) {
        foreach(var n in nodes) if(n.target.State.Owners!=0) return false;
        anatomy.Mask=mask; anatomy.Isolated=organ; anatomy.Cut=plane;
        foreach(var n in nodes) {
            float z=transform.InverseTransformPoint(n.target.transform.position).z;
            n.target.gameObject.SetActive(anatomy.Visible(n.organ,n.layer,z));
        }
        return true;
    }
    public void AssembleAll() {
        if(!input.Engine.World) return;
        foreach(var p in anatomy.Parts.Values) if(p.Owners!=0) return;
        if(Show(31,null,float.PositiveInfinity)) anatomy.Reassemble(input.Engine,true);
    }
    static void Flow(ParticleSystem particles,bool value) {
        if(particles==null) return;
        var e=particles.emission; e.enabled=value;
    }
    void Update() {
        if(lens!=null && lensInstance!=null) lensInstance.SetFloat("_Zoom",lens.State.Zoom);
        var phase=Anatomy.Heart(Time.timeAsDouble,Mathf.Clamp(bpm,30,200));
        if(pulse!=null) pulse.localScale=rest*(1-.06f*phase.contraction);
        if(valves!=null) {
            valves.SetBool("AV",phase.av);
            valves.SetBool("Outflow",phase.outflow);
        }
        Flow(rightIn,phase.av); Flow(leftIn,phase.av);
        Flow(rightOut,phase.outflow); Flow(leftOut,phase.outflow);
    }
}
}
#endif
