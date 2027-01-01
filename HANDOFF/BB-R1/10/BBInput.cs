#if UNITY_5_3_OR_NEWER
using UnityEngine;
using System.Collections.Generic;
using static BB10.BBTarget;

namespace BB10 {
public sealed class BBInput : MonoBehaviour {
    public BBTarget[] targets;
    public LayerMask uiMask,worldMask;
    public bool assignIds;
    readonly Association association=new Association();
    public readonly Hands Engine=new Hands();
    readonly Dictionary<Item,BBTarget> byItem=new Dictionary<Item,BBTarget>();
    public event System.Action<G,int,Item> Intent;
    void Awake() {
        foreach(var t in targets) byItem.Add(t.State,t);
        Engine.On=(gesture,mask,item)=>{
            if(item!=null && byItem.TryGetValue(item,out var target) && target!=null) target.Apply(gesture);
            Intent?.Invoke(gesture,mask,item);
        };
    }
    static Vector3 Vec(System.Numerics.Vector3 v)=>new Vector3(v.X,v.Y,v.Z);
    void Pick(Sample h,bool world) {
        if(h==null || !h.Valid) return;
        h.Hit=null;
        var ray=new Ray(Vec(h.P[8]),Vec(h.Ray));
        if(Hit(ray,uiMask,true,h)) return;
        if(world && h.Depth) Hit(ray,worldMask,false,h);
    }
    bool Hit(Ray ray,LayerMask mask,bool ui,Sample h) {
        if(!Physics.Raycast(ray,out var hit,5f,mask,QueryTriggerInteraction.Collide)) return false;
        var t=hit.collider.GetComponentInParent<BBTarget>();
        if(t==null || !t.isActiveAndEnabled || t.ui!=ui || !byItem.ContainsKey(t.State)) return false;
        h.Hit=t.State; h.Near=hit.distance<.08f;
        return true;
    }
    // Call even on empty frames. Camera pose and metric landmarks must share the epoch.
    public void Submit(long now,int generation,bool anchored,bool stable,Pose camera,Sample a,Sample b) {
        if(!isActiveAndEnabled) return;
        if(assignIds) association.Assign(now,generation,a,b);
        Pick(a,anchored); Pick(b,anchored);
        Engine.Frame(now,generation,anchored,stable,ToV(camera.rotation*Vector3.forward),
            ToV(camera.rotation*Vector3.up),a,b);
    }
    public void ResetTarget(BBTarget t)=>Engine.Button(t.State,true,true);
    public void Reattach(BBTarget t)=>Engine.Button(t.State,false,true);
    void OnApplicationPause(bool pause) {if(pause) Engine.Stop();}
    void OnDisable()=>Engine.Stop();
}
}
#endif
