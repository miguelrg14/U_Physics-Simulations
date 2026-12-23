// Everything solid in demo 15: wood with its planks, paint, sails that let the light through.
// Vertex alpha 1 takes the tint; uv.y >= 0 counts planks across and uv.x metres along them.
Shader "Hidden/PhysicsSim/Afloat"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Cloth ("Sail", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Color;
        float _Cloth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Afloat-Sky.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.color = half4(input.color.rgb * lerp(half3(1, 1, 1), _Color.rgb, step(0.75, input.color.a)), input.color.a);
                o.uv = input.uv;
                return o;
            }

            half4 frag (Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 away = _WorldSpaceCameraPos - input.world, view = normalize(away), n = normalize(input.normal), sun = _SunDirection.xyz;
                if (dot(n, view) < 0) n = -n;
                half3 albedo = input.color.rgb;
                float gloss = 0.35;
                if (input.uv.y >= 0)
                {
                    float row = floor(input.uv.y), across = frac(input.uv.y);
                    float run = input.uv.x / 2.6 + hash21(float2(row, 3.7));
                    float tone = 0.82 + 0.36 * hash21(float2(row, floor(run)));
                    float grain = noise2(float2(input.uv.x * 3, input.uv.y * 23));
                    float wide = fwidth(input.uv.y) + 1e-4, long_ = fwidth(run) + 1e-4;
                    float seam = max(1 - smoothstep(0.04, 0.04 + wide, min(across, 1 - across)), 1 - smoothstep(0.003, 0.003 + long_, min(frac(run), 1 - frac(run))));
                    seam *= saturate(1.4 - wide * 2);
                    albedo *= tone * (0.9 + 0.2 * grain) * (1 - 0.55 * seam);
                    gloss = 0.12;
                }
                float shade = 1;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                shade = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                #endif
                half3 light = sunColour() * 1.35;
                half3 around = lerp(half3(0.09, 0.14, 0.17), lerp(half3(0.34, 0.43, 0.6), half3(0.3, 0.32, 0.36), _Overcast), n.y * 0.5 + 0.5);
                half3 c = albedo * (light * saturate(dot(n, sun)) * shade + around);
                if (_Cloth > 0.5)
                {
                    // The sun through the cloth, and the seams of its panels
                    c += albedo * light * saturate(dot(-n, sun)) * 0.55;
                    c *= 0.93 + 0.07 * smoothstep(0.02, 0.06, abs(frac(input.world.y * 1.6) - 0.5));
                    gloss = 0.05;
                }
                c += pow(saturate(dot(n, normalize(view + sun))), 60) * gloss * shade * light;
                float far = length(away);
                c = lerp(c, horizonColour(), 1 - exp(-far * far * lerp(0.0000035, 0.00002, _Overcast)));
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            float4 vert (float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float4 clip = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(position.xyz), TransformObjectToWorldNormal(normal), _LightDirection));
                #if UNITY_REVERSED_Z
                clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
                #else
                clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }

            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
