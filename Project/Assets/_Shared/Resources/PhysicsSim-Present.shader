// Copies a picture made off screen onto the camera: one triangle that covers the screen
Shader "Hidden/PhysicsSim/Present"
{
    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert (float4 position : POSITION)
            {
                Varyings o;
                o.uv = position.xy;
                o.positionCS = float4(position.xy * 2 - 1, UNITY_NEAR_CLIP_VALUE, 1);
                // _ProjectionParams.x is -1 where the camera renders upside down into its target
                o.positionCS.y *= _ProjectionParams.x;
                return o;
            }

            half4 frag (Varyings i) : SV_Target { return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv); }
            ENDHLSL
        }
    }
}
