Shader "CardboardXR/ModelOutline"
{
    Properties { _OutlineWidth("Outline width (m)", Float) = 0.0015 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+2" }
        Pass
        {
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma multi_compile_instancing
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _OutlineWidth;
            CBUFFER_END
            struct Attributes { UNITY_VERTEX_INPUT_INSTANCE_ID  float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { UNITY_VERTEX_OUTPUT_STEREO  float4 positionCS : SV_POSITION; };
            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(positionWS + normal * _OutlineWidth);
                return output;
            }
            half4 Fragment(Varyings input) : SV_Target { return half4(0.014,0.018,0.028,1); }
            ENDHLSL
        }
    }
}
