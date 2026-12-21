Shader "CardboardXR/LabSurface"
{
    Properties { _BaseColor ("Color", Color) = (1,1,1,1)
        _FormLighting ("Form lighting", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _FormLighting;
            CBUFFER_END
            struct Input { float4 pos:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos:SV_POSITION; half light:TEXCOORD0; half3 normalWS:TEXCOORD1; float3 world:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input i)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(i.pos.xyz);
                float3 n=TransformObjectToWorldNormal(i.n);
                o.world=TransformObjectToWorld(i.pos.xyz);
                o.normalWS=n;
                o.light=.64+.36*saturate(dot(n,normalize(float3(-.35,.85,-.5))));
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n=normalize(i.normalWS);
                half3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
                half3 key=normalize(float3(-.48,.72,-.52));
                half wrapped=saturate(dot(n,key)*.55+.45);
                half sheen=pow(saturate(dot(n,SafeNormalize(key+v))),28.0h);
                half3 shaped=_BaseColor.rgb*(.45+.59*wrapped)+half3(1,.91,.78)*(.22*sheen);
                return half4(lerp(_BaseColor.rgb*i.light,shaped,_FormLighting),1);
            }
            ENDHLSL
        }
    }
}
