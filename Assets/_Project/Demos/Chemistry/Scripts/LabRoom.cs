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
        void Shell()
        {
            Box(world,V(0,-.09f,2),V(11,.18f,11),"#819C9C");
            for(int i=-5;i<=5;i++) {
                Box(world,V(i,.001f,2),V(.012f,.003f,11),"#627D81");
                Box(world,V(0,.001f,i+2),V(11,.003f,.012f),"#627D81");
            }
            Box(world,V(0,2.1f,6),V(11,4.2f,.12f),"#D1E4DE");
            Box(world,V(0,2.1f,-3.5f),V(11,4.2f,.12f),"#CCDFD9");
            foreach(int side in new[]{-1,1}){
                Box(world,V(side*5.5f,2.1f,1.25f),V(.14f,4.2f,9.5f),"#BDD2CB");
                for(int j=0;j<3;j++)
                    Box(world,V(side*5.41f,2.45f,-1+j*2.5f),V(.05f,1.5f,2.2f),"#DEF4F7");
            }
            Box(world,V(0,4.22f,1.25f),V(11,.12f,9.6f),White);
            for(int i=-1;i<=1;i++) Box(world,V(i*3,4.13f,1.8f),V(.24f,.06f,4),White);
            Box(world,V(0,3.25f,5.88f),V(9,.59f,.12f),Navy);
            // Rear worktop, sink and the base cabinets along the back wall.
            Box(world,V(0,.94f,5.45f),V(8.8f,.09f,.63f),Navy);
            for (var n=-3;n<=3;n++){
                Box(world,V(n*1.22f,.46f,5.53f),V(1.18f,.89f,.49f),"#A5BBB0");
                Box(world,V(n*1.22f,.72f,5.27f),V(.25f,.032f,.025f),Navy);
            }
            Box(world,V(2.2f,.995f,5.41f),V(.70f,.022f,.35f),"#506A70");
            Jar(world,V(2.2f,1.15f,5.66f),.045f,.33f,Glass);
            Box(world,V(2.2f,1.30f,5.55f),V(.05f,.05f,.24f),Glass);
            Label(world,"PHÒNG THÍ NGHIỆM HÓA HỌC",V(0,3.25f,5.805f),7,.34f);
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
