Shader "CardboardXR/ModelLine"
{
    Properties { _BaseColor("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma multi_compile_instancing
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Attributes { UNITY_VERTEX_INPUT_INSTANCE_ID  float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { UNITY_VERTEX_OUTPUT_STEREO  float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            half4 Fragment(Varyings input) : SV_Target
            {
                half fill = smoothstep(.07,.22,min(input.uv.y,1-input.uv.y));
                return half4(lerp(half3(.014,.018,.028), _BaseColor.rgb,fill),1);
            }
            ENDHLSL
        }
    }
}
