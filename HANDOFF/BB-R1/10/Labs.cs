using System;
using System.Collections.Generic;
using V=System.Numerics.Vector3;
namespace BB10 {
public sealed class Bottle {
    public readonly float Capacity;
    public readonly string Unit;
    public float Amount {get;private set;}
    readonly Dictionary<string,float> contents=new Dictionary<string,float>();
    public IEnumerable<string> Contents=>contents.Keys;
    public Bottle(string id,float capacity,float amount,string unit="mL") {
        if(!(capacity>0 && capacity<float.PositiveInfinity && amount>=0 && amount<=capacity)
            || (unit!="g" && unit!="mL")) throw new ArgumentException();
        Capacity=capacity; Amount=amount; Unit=unit;
        if(amount>0) contents.Add(id,amount);
    }
    public float Transfer(Bottle to,float requested) {
        if(to==null || to==this || to.Unit!=Unit || !(requested>0 && requested<float.PositiveInfinity)) return 0;
        float quantity=Math.Min(Math.Min(requested,Amount),to.Capacity-to.Amount);
        if(quantity<=0 || contents.Count!=1) return 0;
        var it=contents.GetEnumerator(); it.MoveNext(); var id=it.Current.Key;
        to.contents.TryGetValue(id,out float before);
        to.contents[id]=before+quantity; to.Amount+=quantity;
        Amount-=quantity;
        if(Amount==0) contents.Clear(); else contents[id]=Amount;
        return quantity;
    }
}
[Serializable] public class Stock {
    public string id, group, state, unit;
    public float capacity,amount;
    public Bottle Spawn()=>new Bottle(id,capacity,amount,unit);
}
[Serializable] public class Lesson {
    public string chapter,kind,label;
    public string[] ids,effects;
    public bool illustrativeOnly;
}
[Serializable] public class Lab {
    public Stock[] bottles;
    public Lesson[] library;
    public IEnumerable<Lesson> Guide(string chapter) {
        foreach(var lesson in library) if(chapter==lesson.chapter) yield return lesson;
    }
    // null means unknown. No inference from colour or unlisted combinations.
    public Lesson Observe(IEnumerable<string> chemicals) {
        var set=new HashSet<string>(chemicals);
        foreach(var lesson in library) if(set.SetEquals(lesson.ids)) return lesson;
        return null;
    }
}
public enum Layer { Skin, Skeleton, Organs, Vessels, Nerves }
public class Anatomy {
    public readonly Dictionary<string,Item> Parts=new Dictionary<string,Item>();
    public int Mask=31;
    public string Isolated;
    public float Cut=float.PositiveInfinity;
    public bool Visible(string organ,Layer layer,float localZ)=>
        (Isolated==null || organ==Isolated) && (Mask&(1<<(int)layer))!=0 && localZ<=Cut;
    public bool Reassemble(Hands hands,bool confirmed) {
        if(!confirmed || !hands.World) return false;
        foreach(var p in Parts.Values) if(p.Owners!=0 || !p.Enabled || !p.Socket) return false;
        foreach(var p in Parts.Values) if(p.Detached) hands.Button(p,false,true);
        return true;
    }
    // Simplified two-circuit schematic with both valve pairs closed during transitions.
    public static (bool av,bool outflow,float contraction,string right,string left) Heart(double seconds,int bpm) {
        if(bpm<30 || bpm>200 || !(seconds>=0 && seconds<double.PositiveInfinity)) throw new ArgumentException();
        double phase=seconds*(bpm/60.0)%1;
        bool fill=phase<.52, eject=phase>=.6 && phase<.91;
        float squeeze=(float)Math.Clamp(Math.Min((phase-.52)/.18,(1-phase)/.09),0,1);
        return (fill,eject,squeeze,fill?"RA→RV":eject?"RV→lungs":"",fill?"LA→LV":eject?"LV→body":"");
    }
}
public static class Loupe {
    // Screen-space UVs only. No implied change of physical scale.
    public static bool Sample(V uv,V center,float aspect,float radius,float zoom,out V source) {
        V d=uv-center; source=center+d/Math.Clamp(zoom,1,12);
        return aspect>0 && radius>0 && d.X*d.X*aspect*aspect+d.Y*d.Y<=radius*radius
            && source.X>=0 && source.Y>=0 && source.X<=1 && source.Y<=1;
    }
}
}
