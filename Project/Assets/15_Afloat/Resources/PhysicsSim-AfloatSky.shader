// The dome around the camera in demo 15. Lives in Resources so it is always in player builds.
Shader "Hidden/PhysicsSim/AfloatSky"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Afloat-Sky.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 way : TEXCOORD0; };

            Varyings vert (float4 position : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.way = world - _WorldSpaceCameraPos;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.way);
                // Under the horizon it is what shows through clear water: dark
                float3 c = d.y < 0 ? lerp(horizonColour(), float3(0.004, 0.034, 0.055), saturate(-d.y * 14)) : sky(d, 1);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
