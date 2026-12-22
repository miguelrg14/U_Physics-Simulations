// Everything solid in demo 13: the car, the trees, the grass and the road, which draws its own lines and kerbs.
// Lives in Resources so it is always included in player builds (WebGL included).
Shader "Hidden/PhysicsSim/Vehicle"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _SunDirection ("Towards the sun", Vector) = (0.4, 0.8, -0.4, 0)
        _Kind ("0 solid, 1 grass, 2 road, 3 tarmac", Float) = 0
        _Glow ("Brake lights", Float) = 0
        _Wet ("Wet", Float) = 0
        _Bias ("Depth bias", Float) = 0
        _Clear ("Clear air", Float) = 1
        _Haze ("Haze", Color) = (0.62, 0.72, 0.82, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Color, _Haze;
        float4 _SunDirection;
        float _Kind, _Glow, _Wet, _Bias, _Clear;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            Offset [_Bias], [_Bias]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float2 uv : TEXCOORD2; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                // Alpha: 1 paint that takes the tint, 0.5 left as it is, 0 a brake light
                output.color = half4(input.color.rgb * lerp(half3(1, 1, 1), _Color.rgb, step(0.75, input.color.a)), input.color.a);
                output.uv = input.uv;
                return output;
            }

            float hash (float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            // 1 between a and b, without jagged edges
            float band (float x, float a, float b) { float w = fwidth(x) + 1e-4; return smoothstep(a - w, a + w, x) - smoothstep(b - w, b + w, x); }

            half4 frag (Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(input.normal), away = _WorldSpaceCameraPos - input.world, view = normalize(away), sun = _SunDirection.xyz;
                if (dot(n, view) < 0 && _Kind < 0.5) n = -n;
                half3 albedo = input.color.rgb;
                float2 p = input.world.xz;
                float gloss = 0.45, sharp = 90, far = length(away);
                if (_Kind > 0.5 && _Kind < 1.5)
                {
                    float big = noise(p * 0.035), small = noise(p * 1.7) * saturate(1 - far * 0.012);
                    albedo = lerp(half3(0.115, 0.2, 0.05), half3(0.23, 0.29, 0.08), big) * (0.8 + 0.4 * small);
                    // Mown in stripes
                    albedo *= 0.94 + 0.12 * smoothstep(-0.05, 0.05, sin(p.x * 0.35 + p.y * 0.22));
                    gloss = 0;
                }
                else if (_Kind > 1.5)
                {
                    float grain = noise(p * 9) * saturate(1 - far * 0.03), patch = noise(p * 0.21);
                    half3 tar = half3(0.105, 0.108, 0.115) * (0.86 + 0.3 * grain + 0.2 * patch);
                    tar = lerp(tar, tar * 0.45, _Wet);
                    albedo = tar;
                    if (_Kind < 2.5)
                    {
                        float side = abs(input.uv.x);
                        albedo = lerp(albedo, half3(0.72, 0.72, 0.7), band(side, 4.9, 5.08));
                        float stripes = step(0.5, frac(input.uv.y / 3.2));
                        albedo = lerp(albedo, lerp(half3(0.62, 0.06, 0.04), half3(0.75, 0.75, 0.72), stripes), step(5.2, side));
                        albedo = lerp(albedo, step(0.5, frac(input.uv.x * 0.8 + 0.5 * step(1.2, input.uv.y))) * half3(0.8, 0.8, 0.8), step(input.uv.y, 2.4) * step(side, 4.9));
                    }
                    else
                    {
                        float2 wide = fwidth(input.uv) + 1e-4, edge = abs(frac(input.uv / 10 - 0.5) - 0.5) * 10;
                        float2 lines = (1 - smoothstep(0.05, 0.05 + wide, edge)) * saturate(1 - wide * 1.2);
                        albedo = lerp(albedo, half3(0.36, 0.37, 0.38), max(lines.x, lines.y) * 0.55);
                        albedo *= input.color.rgb;
                    }
                    gloss = 0.05 + _Wet * 0.9; sharp = lerp(14, 60, _Wet);
                }
                float shade = 1;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                shade = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                #endif
                half3 sky = lerp(half3(0.2, 0.2, 0.16), half3(0.42, 0.52, 0.66), n.y * 0.5 + 0.5);
                half3 color = albedo * (half3(1.5, 1.36, 1.12) * saturate(dot(n, sun)) * shade + sky);
                color += pow(saturate(dot(n, normalize(view + sun))), sharp) * shade * gloss * half3(1.2, 1.1, 0.95);
                // The sky in the paint, and in wet tarmac
                float mirror = (0.03 + 0.97 * pow(1 - saturate(dot(n, view)), 5)) * (_Kind < 0.5 ? 0.55 : _Kind > 1.5 ? _Wet * 0.8 : 0);
                float up = reflect(-view, n).y;
                color += mirror * lerp(half3(0.2, 0.24, 0.16), lerp(_Haze.rgb, half3(0.2, 0.42, 0.75), saturate(up * 1.4)), smoothstep(-0.05, 0.08, up));
                if (input.color.a < 0.25) color += half3(2.2, 0.08, 0.04) * _Glow;
                color = lerp(color, _Haze.rgb, 1 - exp(-pow(far * 0.0042 * _Clear, 2)));
                return half4(color, 1);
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
