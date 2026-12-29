// Planet ground: vertex colours from the terrain height with some grain, one sun and the blue of the air at the rim.
// Writes its distance along the view axis in alpha, which the water drawn after it reads.
Shader "Hidden/PhysicsSim/Planet"
{
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Sun;
            float _PlanetRadius, _Amplitude;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float4 world : TEXCOORD1; half4 color : COLOR;
            };

            float Hash (float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
            float Noise (float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
            }

            Varyings vert (Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.world = float4(world, -TransformWorldToView(world).z);
                output.color = input.color;
                return output;
            }

            float4 frag (Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS), p = input.world.xyz, up = normalize(p);
                float grain = Noise(p * 9) * 0.6 + Noise(p * 27) * 0.4;
                float3 colour = input.color.rgb * (0.72 + 0.56 * grain);
                // Per pixel, what the vertex colours blur: a sharp beach at the coast and contour shades up the hills
                float height = (length(p) - _PlanetRadius) / max(_Amplitude, 1e-3) + (grain - 0.5) * 0.06;
                float soft = max(fwidth(height), 0.01);
                float beach = smoothstep(-0.09 - soft, -0.09 + soft, height) * smoothstep(0.08 + soft, 0.08 - soft, height);
                colour = lerp(colour, float3(0.62, 0.5, 0.27) * (0.85 + 0.3 * grain), beach);
                colour *= 1 - 0.18 * smoothstep(0.5 - soft * 6, 0.5, frac(height * 6)) * step(0.1, height);
                float sun = dot(n, _Sun.xyz), day = dot(up, _Sun.xyz);
                colour *= float3(0.1, 0.13, 0.2) + float3(1.15, 1.08, 0.95) * saturate(sun) * smoothstep(-0.15, 0.25, day);
                // Haze: thicker the more sideways we look through the air
                float3 view = normalize(_WorldSpaceCameraPos - p);
                float rim = pow(1 - saturate(dot(up, view)), 3);
                colour = lerp(colour, float3(0.16, 0.38, 0.85) * saturate(day + 0.4), rim * 0.75);
                return float4(colour, input.world.w);
            }
            ENDHLSL
        }
    }
}
