using System;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine;

namespace CardboardXR.Demos.Chemistry
{
    public partial class ChemistryLab
    {
        const string Navy="#16343C", Teal="#007E78", Amber="#F5BA68", White="#FAF7ED", Wood="#BF9163", Glass="#BCE5E6";
        readonly List<Mesh> vesselMeshes = new();
        readonly Dictionary<string, Material> materials = new();
        static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
        static Color Hue(string hex) => ColorUtility.TryParseHtmlString(hex,out var c) ? c : Color.white;
        Transform Node(string name,Transform parent,Vector3 position)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            return t;
        }
        Material Paint(string color)
        {
            if (materials.TryGetValue(color,out var m)) return m;
            m=new Material(surfaceShader);
            m.SetColor("_BaseColor", Hue(color));
            m.enableInstancing=true;
            materials.Add(color,m);
            return m;
        }
        Transform Shape(PrimitiveType type,string name,Transform parent,Vector3 p,Vector3 size,string color)
        {
            var g=GameObject.CreatePrimitive(type);
            var c=g.GetComponent<Collider>();
            c.enabled=false;
            Destroy(c);
            g.name=name;
            var t=g.transform;
            t.SetParent(parent,false);
            t.localPosition=p;
            t.localScale=size;
            g.GetComponent<Renderer>().sharedMaterial=Paint(color);
            return t;
        }
        Transform Box(Transform t,Vector3 p,Vector3 size,string col) => Shape(PrimitiveType.Cube,"Khối",t,p,size,col);
        Transform Ball(Transform t,Vector3 p,float d,string col) => Shape(PrimitiveType.Sphere,"Hạt",t,p,V(d,d,d),col);
        Transform Jar(Transform t,Vector3 p,float diameter,float height,string col) =>
            Shape(PrimitiveType.Cylinder,"Thân",t,p,V(diameter,height*.5f,diameter),col);
        TextMesh Label(Transform t,string content,Vector3 p,float width,float height,string color=White)
        {
            var root=Node(content,t,p);
            var tx=root.gameObject.AddComponent<TextMesh>();
            tx.font=labelFont;
            tx.GetComponent<Renderer>().sharedMaterial=typeMaterial;
            tx.fontSize=64;
            tx.characterSize=.1f;
            tx.alignment=TextAlignment.Center;
            tx.anchor=TextAnchor.MiddleCenter;
            tx.color=Hue(color);
            tx.text=content;
            Fit(tx,width,height);
            RefreshAtlas(labelFont);
            return tx;
        }
        static void Fit(TextMesh tx,float w,float h)
        {
            var bounds=tx.GetComponent<Renderer>().localBounds.size;
            tx.transform.localScale=Vector3.one*Mathf.Min(w/Mathf.Max(.001f,bounds.x),h/Mathf.Max(.001f,bounds.y));
        }
        void Target(Transform t,Vector3 centre,Vector3 size,Action press)
        {
            var hit=t.gameObject.AddComponent<BoxCollider>();
            hit.center=centre; hit.size=size;
            var target=t.gameObject.AddComponent<LabTarget>();
            target.Click=press;
            target.Marker=Box(t,centre+V(0,-size.y*.5f,-size.z*.5f-.003f),V(size.x,.012f,.01f),Amber);
            target.Marker.gameObject.SetActive(false);
        }
        // A hand pinch can physically take an item; the same action advances the lesson when the
        // tracked hand first selects it. The gaze target remains as the touch/cardboard fallback.
        void MakeGrabbable(Transform t,Action onGrab)
        {
            t.gameObject.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>().BeginHold = onGrab;
            var body=t.gameObject.AddComponent<Rigidbody>();
            body.isKinematic=true;
            body.useGravity=false;
            var grab=t.gameObject.AddComponent<XRGrabInteractable>();
            grab.movementType=XRBaseInteractable.MovementType.Kinematic;
            grab.selectEntered.AddListener(_=>onGrab?.Invoke());
        }
        Transform Button(Transform t,string caption,Vector3 p,float width,Action press,string color=Teal)
        {
            var b=Node(caption,t,p);
            Box(b,Vector3.zero,V(width,.18f,.04f),color);
            Label(b,caption,V(0,0,-.024f),width-.05f,.09f);
            Target(b,Vector3.zero,V(width,.19f,.06f),press);
            return b;
        }
        Transform Bottle(Transform t,string formula,Vector3 p,string color)
        {
            var b=Node(formula,t,p);
            Jar(b,V(0,.13f,0),.19f,.26f,color);
            Jar(b,V(0,.282f,0),.10f,.065f,color);
            Jar(b,V(0,.327f,0),.13f,.055f,Navy).name="Nắp";
            Box(b,V(0,.14f,-.09f),V(.214f,.094f,.015f),White);
            Label(b,formula,V(0,.14f,-.100f),.205f,.065f,Navy);
            return b;
        }
        Transform Cabinet(float x,string title)
        {
            var c=Node(title,world,V(x,0,3.7f));
            Box(c,V(0,1.25f,.23f),V(2.6f,2.5f,.1f),Navy);
            foreach(float side in new[]{-1.28f,1.28f}) Box(c,V(side,1.25f,0),V(.09f,2.5f,.55f),Wood);
            for(int j=0;j<4;j++) Box(c,V(0,.58f+.48f*j,0),V(2.55f,.06f,.54f),Wood);
            Box(c,V(0,2.54f,0),V(2.60f,.19f,.13f),Navy);
            Label(c,title,V(0,2.54f,-.078f),2.32f,.12f);
            return c;
        }
        static readonly string[] Chemicals={
            "HCl","Fe","Cu","Zn","Al","Mg","Ag","S",
            "NaOH","KOH","Ca(OH)₂","CuO","Fe₂O₃","SiO₂","CaCO₃","NaHCO₃",
            "NaCl","CuSO₄","FeCl₂","AgNO₃","Na₂CO₃","KNO₃","CaCl₂","KI",
            "H₂SO₄","HNO₃","CH₃COOH","C₂H₅OH","Glucozơ","Tinh bột","Saccarozơ","H₂O"};
        static readonly string[] ChemicalNames = {
            "Axit clohiđric","Sắt","Đồng","Kẽm","Nhôm","Magie","Bạc","Lưu huỳnh",
            "Natri hiđroxit","Kali hiđroxit","Canxi hiđroxit","Đồng(II) oxit","Sắt(III) oxit","Silic đioxit","Canxi cacbonat","Natri hiđrocacbonat",
            "Natri clorua","Đồng(II) sunfat","Sắt(II) clorua","Bạc nitrat","Natri cacbonat","Kali nitrat","Canxi clorua","Kali iodua",
            "Axit sunfuric","Axit nitric","Axit axetic","Etanol","Glucozơ","Tinh bột","Saccarozơ","Nước"};
        void Stock()
        {
            var shelf=Cabinet(3.35f,"TỦ HÓA CHẤT");
            string[] extra = { "NH₃", "FeSO₄", "KMnO₄", "FeCl₃", "I₂", "Protein", "Thuốc thử biuret" };
            string[] colors = { "#8CAA9F", "#A0BE9A", "#8B68B6", "#C5935C", "#AA7352", "#DDD0A5", "#567FB6" };
            for (int i = 0; i < extra.Length; i++)
            {
                var id = extra[i];
                var bottle = Bottle(shelf,id,V(-1.06f+.35f*i,.13f,-.10f),colors[i]);
                Target(bottle,V(0,.16f,0),V(.27f,.35f,.23f),()=>Choose(id,Station.Chemicals));
                MakeGrabbable(bottle,()=>Choose(id,Station.Chemicals));
            }
            for(int i=0;i<Chemicals.Length;i++)
            {
                string id=Chemicals[i];
                var b=Bottle(shelf,id,V(-1.09f+.31f*(i%8),2.05f-.48f*(i/8),-.1f),
                    i==1?"#89999B":i/8==3?"#B46F38":i/8==2?"#5DA6B1":"#88BBAE");
                Target(b,V(0,.16f,0),V(.27f,.35f,.23f),()=>Choose(id,Station.Chemicals));
                MakeGrabbable(b,()=>Choose(id,Station.Chemicals));
            }
            var tools=Cabinet(-3.35f,"TỦ DỤNG CỤ");
            string[] toolsList={"Ống nghiệm","Cốc thủy tinh","Ống nhỏ giọt","Bình tam giác","Chai thuốc thử","Ống đong","Buret"};
            for(int i=0;i<toolsList.Length;i++){
                var p=V(-.82f+.82f*(i%3),1.09f+.48f*(i/3),-.10f);
                var id=toolsList[i];
                var tool=Node(id,tools,p);
                Glassware(tool,i);
                Label(tool,id,V(0,-.018f,-.20f),.70f,.075f);
                Target(tool,V(0,.17f,0),V(.48f,.40f,.30f),()=>Choose(id,Station.Tools));
                MakeGrabbable(tool,()=>Choose(id,Station.Tools));
            }
        }
    }
}
