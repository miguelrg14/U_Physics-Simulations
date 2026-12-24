// The shop window: backdrop, shadows, walls, moving things and each material shaded as a body from its splatted field.
// Colours are worked out as seen (sRGB) and turned linear at the end. Lives in Resources so builds include it.
Shader "Hidden/PhysicsSim/Matter"
{
    Properties
    {
        _Colour ("Colour", 2D) = "black" {}
        _Cover ("Cover", 2D) = "black" {}
        _Extra ("Extra", 2D) = "black" {}
        _Walls ("Walls", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_Colour); SAMPLER(sampler_Colour);
            TEXTURE2D(_Cover); SAMPLER(sampler_Cover);
            TEXTURE2D(_Extra); SAMPLER(sampler_Extra);
            TEXTURE2D(_Walls); SAMPLER(sampler_Walls);

            float2 _Box;          // size of the box in world units
            float4 _WallMap;      // scale and offset from world to the wall texture
            float4 _Solids[16];   // ends of each moving capsule
            float4 _SolidRadii[4];
            int _SolidCount;
            float _Clock;
            float _Flat;          // 1: backdrop, walls and solids only, for the diagnostic views

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 world : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS.xyz).xy;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float4 Fields(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Cover, sampler_Cover, uv, 0); }
            float Total(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Colour, sampler_Colour, uv, 0).a; }
            float Wall(float2 world) { return SAMPLE_TEXTURE2D_LOD(_Walls, sampler_Walls, world * _WallMap.xy + _WallMap.zw, 0).r; }

            // Signed distance to the nearest moving solid and the direction away from it
            float Solid(float2 p, out float2 away, out float radius)
            {
                float best = 100;
                away = float2(0, 1);
                radius = 1;
                for (int i = 0; i < _SolidCount; i++)
                {
                    float2 a = _Solids[i].xy, ab = _Solids[i].zw - a;
                    float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-5));
                    float2 d = p - a - t * ab;
                    float r = _SolidRadii[i / 4][i % 4], len = length(d), s = len - r;
                    if (s < best) { best = s; away = d / max(len, 1e-5); radius = r; }
                }
                return best;
            }

            // A body from its field: coverage at the edge and the slope of the surface
            float Body(float field, float2 slope, float softness, out float3 normal, out float depth)
            {
                float w = max(fwidth(field), softness);
                depth = saturate((field - 0.24) * 2.6);
                normal = normalize(float3(-slope * (1 - 0.6 * depth) * 3.2, 0.55));
                return smoothstep(0.24 - w, 0.24 + w, field);
            }

            half4 frag (Varyings input) : SV_Target
            {
                float2 world = input.world, uv = world / _Box;
                float2 inside = min(world, _Box - world);
                float edge = min(inside.x, inside.y);
                float px = fwidth(world.x);
                const float3 light = normalize(float3(-0.45, 0.65, 0.62));
                const float2 toLight = float2(-0.57, 0.82);

                // Backdrop: evening blue above, warm plaster below, a pool of light from the upper left
                float up = saturate(uv.y);
                float3 col = lerp(float3(0.36, 0.27, 0.33), float3(0.13, 0.17, 0.29), smoothstep(0, 0.85, up));
                col += float3(0.20, 0.15, 0.11) * exp(-dot(world - _Box * float2(0.3, 0.72), world - _Box * float2(0.3, 0.72)) * 0.075);
                col *= 0.975 + 0.05 * Noise(world * 9) * Noise(world * 2.3);
                // Faint tiles
                float2 tile = abs(frac(world / 1.25) - 0.5) * 1.25;
                col *= 1 - 0.05 * smoothstep(0.625 - px * 2, 0.625, max(tile.x, tile.y));

                // Soft shadows of everything on the backdrop
                float shade = 0;
                for (int k = 1; k <= 3; k++)
                {
                    float2 off = toLight * (0.09 * k + 0.05);
                    float2 side = float2(off.y, -off.x) * 0.45;
                    float2 at = world + off;
                    shade += smoothstep(0.1, 0.45, Total((at + side) / _Box)) * (1 - _Flat);
                    shade += smoothstep(0.1, 0.45, Total((at - side) / _Box)) * (1 - _Flat);
                    shade += 2 * smoothstep(0.3, 0.7, Wall(at));
                }
                float2 sa; float sr;
                float cast = Solid(world + toLight * 0.22, sa, sr);
                col *= 1 - 0.36 * saturate(shade / 9 + 0.8 * smoothstep(0.14, -0.06, cast));
                // Darker in the corners of the window
                col *= 0.8 + 0.2 * smoothstep(0, 1.4, edge);

                float2 texel = float2(1.0 / 256, 1.0 / 256) * 1.6;
                float4 c = SAMPLE_TEXTURE2D(_Colour, sampler_Colour, uv);
                float4 f = Fields(uv), fl = Fields(uv - float2(texel.x, 0)), fr = Fields(uv + float2(texel.x, 0)), fd = Fields(uv - float2(0, texel.y)), fu = Fields(uv + float2(0, texel.y));
                float4 gx = fr - fl, gy = fu - fd;
                float3 extra = SAMPLE_TEXTURE2D(_Extra, sampler_Extra, uv).rgb;
                float3 n; float depth;
                float show = (1 - _Flat) * step(0, edge);

                // Water, behind the solid materials: clear, deeper colour with depth, a bright line on top
                float a = Body(f.a, float2(gx.a, gy.a), 0.015, n, depth) * show;
                if (a > 0)
                {
                    float below = smoothstep(0, 0.9, extra.b);
                    float3 water = lerp(float3(0.36, 0.80, 0.82), float3(0.07, 0.28, 0.50), below);
                    water += 0.06 * sin(world.x * 5 + world.y * 9 - _Clock * 2.2 + 3 * Noise(world * 2 + _Clock * 0.3)) * (1 - below);
                    water = lerp(water, float3(0.9, 0.98, 0.98), saturate(extra.g * 1.1));
                    water += pow(saturate(dot(n, light)), 24) * 0.35;
                    col = lerp(col, water, a * (0.72 + 0.2 * below));
                    float top = smoothstep(0.36, 0.25, f.a) * saturate(-gy.a * 9) * a;
                    col = lerp(col, float3(0.86, 0.99, 1.0), top);
                }

                // Sand: matt, grainy, a warm rim where the light catches it
                float2 grainAt = world * 38;
                float grain = Noise(grainAt) - 0.5, fine = Hash(floor(world * 55)) - 0.5;
                a = Body(f.b + grain * 0.07, float2(gx.b, gy.b), 0.02, n, depth) * show;
                if (a > 0)
                {
                    float3 sand = c.rgb * (0.80 + 0.30 * saturate(dot(n, light)));
                    sand *= 1 + grain * 0.22 + fine * 0.16;
                    sand += step(0.47, fine) * 0.16;
                    sand *= 0.86 + 0.14 * saturate(world.y * 0.45 + (1 - depth));
                    col = lerp(col, sand, a);
                }

                // Clay: soft and matt, with the marks of its layers
                float field = extra.r;
                float2 slope = float2(SAMPLE_TEXTURE2D(_Extra, sampler_Extra, uv + float2(texel.x, 0)).r - SAMPLE_TEXTURE2D(_Extra, sampler_Extra, uv - float2(texel.x, 0)).r,
                                      SAMPLE_TEXTURE2D(_Extra, sampler_Extra, uv + float2(0, texel.y)).r - SAMPLE_TEXTURE2D(_Extra, sampler_Extra, uv - float2(0, texel.y)).r);
                a = Body(field, slope, 0.012, n, depth) * show;
                if (a > 0)
                {
                    float lit = dot(n, light);
                    float3 clay = c.rgb * (0.62 + 0.48 * saturate(lit));
                    clay += float3(0.20, 0.11, 0.07) * pow(saturate(lit), 6);
                    clay *= 0.97 + 0.06 * Noise(world * 14);
                    col = lerp(col, clay, a);
                }

                // Snow: white with blue shade and a few crystals that twinkle
                a = Body(f.g + (Noise(world * 17) - 0.5) * 0.05, float2(gx.g, gy.g), 0.03, n, depth) * show;
                if (a > 0)
                {
                    float lit = saturate(dot(n, light) * 0.75 + 0.25);
                    float3 snow = lerp(float3(0.56, 0.67, 0.89), float3(0.99, 0.99, 1.0), smoothstep(0.1, 0.8, lit));
                    // Buttons, eyes and nose keep their own colour
                    float dyed = saturate(length(c.rgb - float3(0.93, 0.95, 0.99)) * 2.2);
                    snow = lerp(snow, c.rgb * (0.65 + 0.45 * lit), dyed);
                    snow = lerp(snow, float3(0.72, 0.81, 0.96), extra.g * 0.55 * (1 - dyed));
                    snow *= 0.95 + 0.07 * Noise(world * 11) + 0.03 * Noise(world * 31);
                    float2 cell = floor(world * 16);
                    float chance = Hash(cell);
                    float2 spot = frac(world * 16) - 0.5 - (float2(Hash(cell + 7), Hash(cell + 13)) - 0.5) * 0.5;
                    float star = max(0.0, 1 - length(spot) * 4) + max(0.0, 1 - abs(spot.x) * 16) * max(0.0, 1 - abs(spot.y) * 3) + max(0.0, 1 - abs(spot.y) * 16) * max(0.0, 1 - abs(spot.x) * 3);
                    snow += step(0.87, chance) * star * saturate(sin(_Clock * 2 + chance * 90)) * float3(0.55, 0.65, 0.8);
                    col = lerp(col, snow, a);
                }

                // Jelly: light goes through it, collects at the far side and shines off the top
                a = Body(f.r, float2(gx.r, gy.r), 0.01, n, depth) * show;
                if (a > 0)
                {
                    float3 base = c.rgb;
                    // Thickness seen from further off, for the glow inside
                    float thick = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        float2 d; sincos(k * 0.785398, d.y, d.x);
                        thick += smoothstep(0.1, 0.4, Fields(uv + d * 0.03).r);
                    }
                    thick /= 8;
                    float below = smoothstep(0.1, 0.4, Fields(uv - toLight * 0.035).r);
                    float over = smoothstep(0.1, 0.4, Fields(uv + toLight * 0.035).r);
                    float3 jelly = base * (0.78 + 0.22 * saturate(dot(n, light)));
                    jelly = lerp(jelly, base * base * 0.75, smoothstep(0.75, 1.0, thick) * 0.45);
                    jelly += base * 0.55 * saturate(over - below) * (1 - 0.3 * thick);                  // glow at the side away from the light
                    jelly = lerp(jelly, base * 0.55, (1 - thick) * 0.45);                             // dark rim
                    float shine = saturate(below - over) * smoothstep(0.55, 0.95, thick + 0.25);       // band of light under the top edge
                    float2 up2 = uv + toLight * 0.02;
                    float band = smoothstep(0.55, 0.72, Fields(up2).r) * (1 - smoothstep(0.3, 0.62, Fields(uv + toLight * 0.05).r));
                    jelly += float3(1, 0.97, 0.95) * (band * 0.55 + shine * 0.12);
                    jelly += pow(saturate(dot(n, light)), 30) * 0.3;
                    col = lerp(col, jelly, a * 0.93);
                }

                // Fixed walls: pale painted wood with a bevel
                float wall = Wall(world);
                float wa = smoothstep(0.5 - fwidth(wall), 0.5 + fwidth(wall), wall);
                if (wa > 0)
                {
                    float2 g = float2(Wall(world + float2(0.05, 0)) - Wall(world - float2(0.05, 0)), Wall(world + float2(0, 0.05)) - Wall(world - float2(0, 0.05)));
                    float bevel = 1 - smoothstep(0.55, 0.95, wall);
                    float lit = dot(-g / max(length(g), 1e-4), toLight);
                    float3 wood = float3(0.62, 0.52, 0.45) * (0.94 + 0.1 * Noise(world * float2(4, 26)));
                    wood += bevel * lit * 0.28;
                    col = lerp(col, wood, wa);
                }

                // Moving things: rounded and glossy
                float2 away; float radius;
                float s = Solid(world, away, radius);
                if (s < px)
                {
                    float r = saturate(1 + s / radius);
                    float3 nn = float3(away * r, sqrt(saturate(1 - r * r)));
                    float3 metal = float3(0.93, 0.70, 0.36) * (0.45 + 0.65 * saturate(dot(nn, light)));
                    metal += pow(saturate(dot(nn, light)), 26) * 0.6;
                    col = lerp(col, metal, smoothstep(px, -px, s));
                }

                // The frame of the window
                if (edge < 0)
                {
                    float out2 = -edge;
                    float3 frame = float3(0.33, 0.22, 0.19) * (0.92 + 0.14 * Noise(world * float2(2, 30) * (inside.x < inside.y ? float2(14, 0.07) : float2(1, 1))));
                    frame += 0.16 * smoothstep(0.06, 0.0, out2) + 0.07 * smoothstep(0.03, 0.0, abs(out2 - 0.24));
                    frame *= lerp(1, 0.65, smoothstep(0.2, 0.34, out2));
                    float outer = smoothstep(0.34 + px, 0.34 - px, out2);
                    col = lerp(float3(0.075, 0.066, 0.09), frame, outer);
                }

                col = saturate(col + (Hash(world * 431.7) - 0.5) / 255);
            #ifndef UNITY_COLORSPACE_GAMMA
                col = SRGBToLinear(col);
            #endif
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
