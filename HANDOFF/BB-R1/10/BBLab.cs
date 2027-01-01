#if UNITY_5_3_OR_NEWER
using UnityEngine;
using System;

namespace BB10 {
public sealed class BBLab : MonoBehaviour {
    [Serializable] public class Station {
        public BBTarget bottle;
        public string chemical;
        public Transform spout;
        public Collider cupMouth;
        public Transform fill, cupFill;
        public ParticleSystem stream;
        public bool open;
        [NonSerialized] public Bottle receiver;
        [NonSerialized] public float before;
    }
    public TextAsset catalog;
    public Station[] stations;
    public Lab Data {get;private set;}
    public event Action<Station,Lesson> Observed;
    void Start() {
        Data=JsonUtility.FromJson<Lab>(catalog.text);
        foreach(var s in stations) {
            var stock=Array.Find(Data.bottles,x=>x.id==s.chemical);
            if(stock==null || stock.unit!="mL") throw new ArgumentException("Unknown or non-liquid stock");
            var target=s.bottle.State;
            target.Source=stock.Spawn();
            if(s.receiver==null) s.receiver=new Bottle("",150,0);
            foreach(var other in stations) if(other.cupMouth==s.cupMouth) other.receiver=s.receiver;
            target.Cup=s.receiver; target.CanTilt=true;
        }
    }
    static void Level(Transform fill,Bottle b) {
        if(fill==null) return;
        var size=fill.localScale; size.y=b.Amount/b.Capacity; fill.localScale=size;
    }
    public void ToggleCap(int i)=>stations[i].open=!stations[i].open;
    void Update() {
        foreach(var s in stations) {
            var item=s.bottle.State;
            item.Open=s.open;
            item.OverCup=s.cupMouth.enabled && s.cupMouth.gameObject.activeInHierarchy &&
                (s.cupMouth.ClosestPoint(s.spout.position)-s.spout.position).sqrMagnitude<.0001f;
            Level(s.fill,item.Source); Level(s.cupFill,item.Cup);
            bool flow=item.Source.Amount<s.before;
            if(s.stream!=null) {var e=s.stream.emission;e.enabled=flow;}
            if(flow) Observed?.Invoke(s,Data.Observe(item.Cup.Contents));
            s.before=item.Source.Amount;
        }
    }
    void OnDisable() {
        foreach(var s in stations) {
            s.bottle.State.OverCup=false;
            if(s.stream!=null) s.stream.Stop();
        }
    }
}
}
#endif
