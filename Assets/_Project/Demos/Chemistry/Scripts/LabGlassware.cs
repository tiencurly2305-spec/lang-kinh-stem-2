using UnityEngine;

namespace CardboardXR.Demos.Chemistry
{
    public partial class ChemistryLab
    {
        // Revolve a cross-section around the vertical axis. The last two rings form the open lip.
        Transform Vessel(Transform owner,string name,Vector2[] profile)
        {
            const int sides=20;
            var vertices=new Vector3[sides*profile.Length];
            var triangles=new int[(profile.Length-1)*sides*6];
            int index=0;
            for (int ring=0;ring<profile.Length;ring++)
            {
                for (int j=0;j<sides;j++)
                {
                    float a=2*Mathf.PI*j/sides;
                    int k=ring*sides+j, next=ring*sides+(j+1)%sides;
                    vertices[k]=V(profile[ring].x*Mathf.Cos(a),profile[ring].y,profile[ring].x*Mathf.Sin(a));
                    if (ring==profile.Length-1) continue;
                    triangles[index++]=k; triangles[index++]=k+sides; triangles[index++]=next;
                    triangles[index++]=next; triangles[index++]=k+sides; triangles[index++]=next+sides;
                }
            }
            var mesh=new Mesh {name=name,vertices=vertices,triangles=triangles};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            vesselMeshes.Add(mesh);
            var obj=Node(name,owner,Vector3.zero);
            obj.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            obj.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Paint(Glass);
            return obj;
        }

        void Glassware(Transform tool,int kind)
        {
            switch(kind)
            {
                case 0:
                    Vessel(tool,"Ống đáy tròn",new[]{new Vector2(.001f,.006f),new Vector2(.026f,.022f),new Vector2(.038f,.045f),new Vector2(.038f,.32f),new Vector2(.043f,.325f),new Vector2(.031f,.325f),new Vector2(.031f,.052f)});
                    break;
                case 1:
                    Vessel(tool,"Cốc có vạch",new[]{new Vector2(.001f,.004f),new Vector2(.111f,.008f),new Vector2(.111f,.245f),new Vector2(.103f,.245f),new Vector2(.103f,.016f)});
                    for (int i=1;i<=4;i++) Box(tool,V(.05f,i*.043f,-.101f),V(.050f,.006f,.006f),Navy);
                    break;
                case 2:
                    Vessel(tool,"Pipet",new[]{new Vector2(.008f,.012f),new Vector2(.021f,.065f),new Vector2(.021f,.23f)});
                    Ball(tool,V(0,.25f,0),.083f,Teal).localScale=V(.075f,.13f,.075f);
                    break;
                case 3:
                    Vessel(tool,"Bình nón",new[]{new Vector2(.001f,.006f),new Vector2(.118f,.009f),new Vector2(.118f,.044f),new Vector2(.038f,.217f),new Vector2(.038f,.305f),new Vector2(.045f,.312f),new Vector2(.032f,.312f),new Vector2(.032f,.22f)});
                    break;
                case 4:
                    Jar(tool,V(0,.12f,0),.165f,.22f,"#AC7143");
                    Jar(tool,V(0,.245f,0),.075f,.05f,"#AC7143");
                    Jar(tool,V(0,.29f,0),.09f,.047f,Navy);
                    break;
                case 5:
                    Jar(tool,V(0,.014f,0),.16f,.027f,Teal);
                    Vessel(tool,"Ống chia độ",new[]{new Vector2(.047f,.025f),new Vector2(.047f,.32f),new Vector2(.040f,.32f),new Vector2(.040f,.03f)});
                    for (int i=1;i<=6;i++) Box(tool,V(.012f,.045f+i*.039f,-.045f),V(.036f,.004f,.004f),Navy);
                    break;
                case 6:
                    Jar(tool,V(0,.235f,0),.034f,.29f,Glass);
                    Jar(tool,V(0,.074f,0),.012f,.10f,Glass);
                    Box(tool,V(.012f,.11f,0),V(.056f,.019f,.044f),Teal);
                    for (int i=0;i<6;i++) Box(tool,V(0,.14f+i*.039f,-.018f),V(.027f,.003f,.004f),Navy);
                    break;
            }
        }
    }
}
