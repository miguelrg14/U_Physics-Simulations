// Solids with one sun, its shadow and a sky, for demo 12. The ground draws its own grid, in metres.
// Lives in Resources so it is always included in player builds (WebGL included).
Shader "Hidden/PhysicsSim/Solid"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _SunDirection ("Towards the sun", Vector) = (0.4, 0.8, -0.4, 0)
        _Ground ("Is the ground", Float) = 0
        _Haze ("Background", Color) = (0.05, 0.06, 0.08, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Color, _Haze;
        float4 _SunDirection;
        float _Ground;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color * _Color;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 n = normalize(input.normal), view = normalize(_WorldSpaceCameraPos - input.world), sun = _SunDirection.xyz;
                half3 albedo = input.color.rgb;
                float fade = 0;
                if (_Ground > 0.5)
                {
                    float2 uv = input.world.xz, wide = fwidth(uv), edge = abs(frac(uv - 0.5) - 0.5);
                    float2 lines = (1 - smoothstep(wide * 0.5, wide * 1.5, edge)) * saturate(1 - wide * 4);
                    albedo = lerp(albedo, albedo * 1.7, max(lines.x, lines.y));
                    fade = smoothstep(8, 27, length(uv));
                }
                float shade = 1;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                shade = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                #endif
                float direct = saturate(dot(n, sun)) * shade;
                half3 sky = lerp(half3(0.16, 0.15, 0.15), half3(0.42, 0.48, 0.58), n.y * 0.5 + 0.5);
                float shine = pow(saturate(dot(n, normalize(view + sun))), 60) * shade * 0.35 * (1 - _Ground);
                float rim = pow(1 - saturate(dot(n, view)), 4) * 0.12;
                half3 color = albedo * (half3(1.25, 1.15, 1.0) * direct + sky) + shine + rim * sky;
                return half4(lerp(color, _Haze.rgb, fade), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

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
