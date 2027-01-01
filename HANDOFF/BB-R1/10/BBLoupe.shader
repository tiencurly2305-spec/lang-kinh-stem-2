Shader "BB10/Loupe" {
 Properties {
    _MainTex ("Per-eye source",2D)="white"{}
    _Center ("UV centre",Vector)=(0.5,0.5,0,0)
    _Radius ("Radius / height", Range(0.02,0.5))=0.18
    _Zoom ("Visual zoom",Range(1,12))=2
 }
 SubShader {
    Tags { "Queue"="Transparent" "RenderType"="Transparent" }
    Pass {
        ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize, _Center;
        float _Radius, _Zoom;
        struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
        v2f vert(appdata_img v) {
            v2f o;
            o.pos=UnityObjectToClipPos(v.vertex);
            o.uv=v.texcoord;
            return o;
        }
        float4 frag(v2f i):SV_Target {
            float2 d=i.uv-_Center.xy;
            float dist=length(d*float2(_MainTex_TexelSize.z/_MainTex_TexelSize.w,1));
            clip(_Radius-dist);
            float2 uv=_Center.xy+d/clamp(_Zoom,1,12);
            clip(min(min(uv.x,uv.y),min(1-uv.x,1-uv.y)));
            return tex2D(_MainTex,uv);
        }
        ENDHLSL
    }
 }
}
