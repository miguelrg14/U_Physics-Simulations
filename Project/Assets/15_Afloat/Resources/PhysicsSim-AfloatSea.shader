// The water of demo 15: the same sum of waves the physics uses, moved on the graphics card, with no compute shaders.
// Foam at the crests, along the hulls and in the wake; no water is drawn inside a hull.
Shader "Hidden/PhysicsSim/AfloatSea"
{
    SubShader
    {
        Tags { "Queue" = "Transparent-20" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Afloat-Sky.hlsl"

            #define WAVES 12
            #define HULLS 8
            float4 _WaveA[WAVES], _WaveB[WAVES];   // direction x z, k, amplitude · omega, phase, pinch
            float4x4 _HullM[HULLS];                // world to hull
            float4 _HullA[HULLS], _HullB[HULLS], _HullC[HULLS]; // length beam depth stern · bow stern round sheer · rocker keel speed
            float _Hulls, _SeaTime, _Clear, _Wind;
            float4 _Centre, _Wind2, _Isle, _WakeBox;
            TEXTURE2D(_Wake); SAMPLER(sampler_Wake);

            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float2 source : TEXCOORD1; };

            float depthAt (float2 p) { return _Isle.z > 0 ? clamp((length(p - _Isle.xy) - _Isle.z) * 0.22, 0, 12) : 12; }

            float2 wakeAt (float2 p)
            {
                float2 uv = (p - _WakeBox.xy) * _WakeBox.z;
                float edge = saturate((0.5 - max(abs(uv.x - 0.5), abs(uv.y - 0.5))) * 12);
                return SAMPLE_TEXTURE2D_LOD(_Wake, sampler_Wake, uv, 0).rg * edge;
            }

            Varyings vert (float4 position : POSITION)
            {
                Varyings o;
                float2 p = position.xz + _Centre.xz;
                float3 w = float3(p.x, 0, p.y);
                float far = length(position.xz);
                for (int i = 0; i < WAVES; i++)
                {
                    float4 a = _WaveA[i], b = _WaveB[i];
                    // Waves shorter than the mesh can carry die out with distance
                    float keep = saturate(2 - far * a.z * 0.035);
                    float t = a.z * dot(a.xy, p) - b.x * _SeaTime + b.y, s, c;
                    sincos(t, s, c);
                    w.xz -= a.xy * (s * a.w * b.z * keep);
                    w.y += a.w * c * keep;
                }
                w.y += wakeAt(w.xz).r * 0.5;
                o.world = w; o.source = p;
                o.positionCS = TransformWorldToHClip(w);
                return o;
            }

            // Slope of small ripples: a few trains of noise running with the wind
            float2 ripples (float2 p, float far)
            {
                float2 slope = 0;
                float size = 2.4, strength = 0.14;
                for (int i = 0; i < 4; i++)
                {
                    float fade = saturate(1 - far / (size * 75));
                    float2 q = p / size + _Wind2.xy * (_SeaTime * (0.9 + i * 0.35) / sqrt(size)) + i * 17.3;
                    q = float2(q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8);
                    float n = noise2(q), nx = noise2(q + float2(0.12, 0)), nz = noise2(q + float2(0, 0.12));
                    float2 g = float2(nx - n, nz - n) / 0.12;
                    g = float2(g.x * 0.8 + g.y * 0.6, -g.x * 0.6 + g.y * 0.8);
                    slope += g * strength * fade;
                    size *= 0.47; strength *= 0.85;
                }
                return slope * (0.35 + _Wind * 0.75);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 away = _WorldSpaceCameraPos - i.world;
                float far = length(away);
                float3 view = away / far;

                // No water inside the hulls; foam against them
                float hullFoam = 0;
                for (int h = 0; h < (int)_Hulls; h++)
                {
                    float3 q = mul(_HullM[h], float4(i.world, 1)).xyz;
                    float4 a = _HullA[h], b = _HullB[h], c = _HullC[h];
                    float halfLength = a.x * 0.5;
                    if (abs(q.x) > a.y || abs(q.z) > halfLength + 2) continue;
                    float s = clamp(q.z / halfLength, -1, 1), s2 = s * s;
                    float along = s > 0 ? 1 - pow(abs(s), b.x) : 1 - (1 - a.w) * pow(abs(s), b.y);
                    float keel = c.y + c.x * s2 * s2 * (s > 0 ? 1 : 0.5), deck = c.y + a.z + b.w * s2 * (s > 0 ? 1 : 0.35);
                    float f = (q.y - keel) / max(0.05, deck - keel);
                    float wide = a.y * 0.5 * max(0.015, along) * pow(saturate(f), b.z);
                    if (abs(q.z) < halfLength && f > 0 && f < 1 && abs(q.x) < wide * 0.985) discard;
                    if (f <= -0.05 || f >= 1.25) continue;
                    float side = max(0, abs(q.x) - wide), end = max(0, abs(q.z) - halfLength);
                    float d = sqrt(side * side + end * end);
                    float reach = 0.16 + c.z * 0.16 * saturate(s + 0.3) + (c.z > 1 ? 0.5 * saturate(-s) : 0);
                    hullFoam = max(hullFoam, saturate(1 - d / reach) * (0.75 + 0.1 * c.z));
                }

                // The slope of the waves, exactly, from where this water came from
                float2 p = i.source;
                float3 tx = float3(1, 0, 0), tz = float3(0, 0, 1);
                float high = 0, total = 0.001;
                for (int k = 0; k < WAVES; k++)
                {
                    float4 a = _WaveA[k], b = _WaveB[k];
                    float keep = saturate(2 - far * a.z * 0.012);
                    float t = a.z * dot(a.xy, p) - b.x * _SeaTime + b.y, s, c;
                    sincos(t, s, c);
                    float ak = a.w * a.z * keep, q = ak * b.z * c;
                    tx += float3(-a.x * a.x * q, -a.x * ak * s, -a.x * a.y * q);
                    tz += float3(-a.x * a.y * q, -a.y * ak * s, -a.y * a.y * q);
                    high += a.w * c; total += a.w;
                }
                float3 n = normalize(cross(tz, tx));
                float2 wake = wakeAt(i.world.xz);
                float texel = 1.0 / 128;
                float2 cell = float2(1, 0) * texel / _WakeBox.z;
                float2 wakeSlope = float2(wakeAt(i.world.xz + cell.xy).r - wakeAt(i.world.xz - cell.xy).r,
                                          wakeAt(i.world.xz + cell.yx).r - wakeAt(i.world.xz - cell.yx).r) * 0.5 / (2 * cell.x);
                float2 small = ripples(i.world.xz, far);
                n = normalize(n + float3(-small.x - wakeSlope.x, 0, -small.y - wakeSlope.y));
                if (dot(n, view) < 0.02) n = normalize(n + view * (0.02 - dot(n, view)));

                float3 sun = _SunDirection.xyz;
                float facing = saturate(dot(n, view));
                float fresnel = 0.02 + 0.98 * pow(1 - facing, 5);
                float3 r = reflect(-view, n); r.y = abs(r.y);
                float3 mirror = sky(r, 0);

                // The body of the water: dark when deep, green where light comes through the crests, pale over sand
                float crest = saturate(high / total * 0.8 + 0.3);
                float3 deep = lerp(float3(0.004, 0.038, 0.066), float3(0.012, 0.03, 0.036), _Overcast);
                float through = pow(saturate(dot(view, -float3(sun.x, 0, sun.z)) * 0.5 + 0.5), 3) * crest;
                float3 body = deep + float3(0.008, 0.11, 0.1) * (through * 0.8 + crest * crest * 0.25) * (1 - 0.6 * _Overcast);
                float depth = depthAt(i.world.xz);
                float shallow = exp(-depth * 0.55);
                body = lerp(body, float3(0.05, 0.34, 0.31), shallow);

                float3 colour = lerp(body, mirror, fresnel);
                // Glitter: the sun in thousands of little mirrors
                float glint = saturate(dot(r, sun));
                colour += sunColour() * (pow(glint, 1600) * 3 + pow(glint, 200) * 0.25);

                // Foam
                float2 fp = i.world.xz * 2.3 + _Wind2.xy * _SeaTime * 0.5;
                float grain = noise2(fp) * 0.6 + noise2(fp * 2.7 - _SeaTime * 0.3) * 0.4;
                float jacobian = tx.x * tz.z - tx.z * tz.x;
                float breaking = saturate((0.75 - jacobian) * 2.2) * saturate(high / total * 2) * saturate(_Wind - 0.35) * 1.6;
                float shore = _Isle.z > 0 ? saturate(1 - depth / 0.55) * (0.6 + 0.4 * sin(depth * 14 - _SeaTime * 1.7)) : 0;
                float foam = max(max(breaking, hullFoam), max(wake.g, shore));
                foam = saturate(smoothstep(1 - foam, 1.25 - foam * 0.6, grain) * saturate(foam * 3));
                float3 white = float3(0.62, 0.67, 0.7) * (0.55 + 0.55 * saturate(dot(n, sun)) * (1 - 0.6 * _Overcast));
                colour = lerp(colour, white, foam);

                float mist = 1 - exp(-far * far * lerp(0.0000035, 0.00002, _Overcast));
                colour = lerp(colour, horizonColour(), mist);
                float alpha = lerp(_Clear, 1, max(fresnel * 2, max(foam, mist)));
                alpha *= lerp(1, 0.45, shallow);
                return half4(colour, saturate(max(alpha, foam)));
            }
            ENDHLSL
        }
    }
}
