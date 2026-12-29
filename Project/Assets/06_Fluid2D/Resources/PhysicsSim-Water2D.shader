// The screen-space idea of demo 07 in 2D, where it is a field: every particle adds a soft blob, the sum is blurred,
// a threshold says where water is, and its slope gives a normal to light it and to bend the wall behind.
Shader "Hidden/PhysicsSim/Water2D"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        HLSLINCLUDE
        #pragma target 3.0
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);    
        TEXTURE2D(_FieldTex);   // r: water, g: the same weighted by foam
        TEXTURE2D(_SmoothTex);
        TEXTURE2D(_WideTex);    // a much wider blur: how far inside the water a point is

        float4 _Texel, _Axis, _View2, _Tank; // _View2: centre and half size of what the camera sees
        float _Norm, _Absorption, _Tile, _Step;

        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float foam : TEXCOORD1; };

        Varyings vert (float4 position : POSITION, float2 uv : TEXCOORD0, float2 foam : TEXCOORD1)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(position.xyz);
            o.uv = uv;
            o.foam = foam.x;
            return o;
        }
        ENDHLSL

        // 0: one soft blob per particle, added up
        Pass
        {
            Name "Splat"
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag (Varyings i) : SV_Target
            {
                float k = saturate(1 - dot(i.uv, i.uv));
                float w = k * k * k * _Norm;
                return float4(w, w * i.foam, 0, 0);
            }
            ENDHLSL
        }

        // 1: one direction of a blur
        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag (Varyings i) : SV_Target
            {
                float2 step1 = _Axis.xy * _Texel.xy * _Step;
                float4 c = 0;
                float total = 0;
                for (int k = -4; k <= 4; k++)
                {
                    float w = exp(-k * k * 0.18);
                    c += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv + step1 * k, 0) * w;
                    total += w;
                }
                return c / total;
            }
            ENDHLSL
        }

        // 2: the water, or one of the steps on the way to it
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            int _Look;

            float Hash (float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float Noise (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            // A tiled wall behind the tank: something for the water to bend
            float3 Wall (float2 p)
            {
                float2 q = p / _Tile, edge = abs(frac(q) - 0.5);
                float joint = smoothstep(0.455, 0.48, max(edge.x, edge.y));
                float inside = step(_Tank.x, p.x) * step(p.x, _Tank.z) * step(_Tank.y, p.y) * step(p.y, _Tank.w);
                float3 tile = lerp(float3(0.36, 0.44, 0.46), float3(0.48, 0.54, 0.54), Hash(floor(q)));
                tile = lerp(tile, float3(0.2, 0.27, 0.3), joint) * (0.75 + 0.25 * saturate((p.y - _Tank.y) / (_Tank.w - _Tank.y)));
                return lerp(float3(0.022, 0.027, 0.038), tile, inside);
            }

            float Field (float2 uv) { return SAMPLE_TEXTURE2D_LOD(_SmoothTex, sampler_LinearClamp, uv, 0).r; }

            // The surface as a height: it rises steeply from the edge, like the side of a drop
            float Height (float2 uv) { return sqrt(saturate((Field(uv) - 0.2) / 0.75)); }

            float4 frag (Varyings i) : SV_Target
            {
                float2 p = _View2.xy + (i.uv * 2 - 1) * _View2.zw;
                float3 none = float3(0.004, 0.005, 0.008);
                float2 raw = SAMPLE_TEXTURE2D_LOD(_FieldTex, sampler_LinearClamp, i.uv, 0).rg;
                float4 smooth = SAMPLE_TEXTURE2D_LOD(_SmoothTex, sampler_LinearClamp, i.uv, 0);
                float deep = SAMPLE_TEXTURE2D_LOD(_WideTex, sampler_LinearClamp, i.uv, 0).r;
                float f = smooth.r, soft = max(fwidth(f), 0.02);
                // The water ends at the glass, however far the blur reaches
                float2 inner = min(p - _Tank.xy, _Tank.zw - p);
                float water = smoothstep(0.3 - soft, 0.3 + soft, f) * saturate(min(inner.x, inner.y) / fwidth(p.x) + 0.5);

                float2 t = _Texel.xy * 2;
                float2 slope = float2(Height(i.uv + float2(t.x, 0)) - Height(i.uv - float2(t.x, 0)),
                                      Height(i.uv + float2(0, t.y)) - Height(i.uv - float2(0, t.y))) / (2 * t * 2 * _View2.zw);
                float3 n = normalize(float3(-slope * 0.3, 1));

                if (_Look == 1) return float4(lerp(none, 1, saturate(raw.r * 0.8)), 1);
                if (_Look == 2) return float4(lerp(none, 1, saturate(f * 0.8)), 1);
                if (_Look == 3) return float4(water > 0.5 ? pow(saturate(n * 0.5 + 0.5), 2.2) : none, 1);
                if (_Look == 4) return float4(lerp(none, float3(0.55, 0.85, 1), water * (0.2 + 0.8 * saturate(deep))), 1);

                float3 behind = Wall(p);
                if (water <= 0) return float4(behind, 1);
                float thick = 0.1 + pow(saturate(deep), 1.5) * 1.9;
                float3 through = exp(-thick * _Absorption * float3(2.2, 0.6, 0.38));
                // The wall bends with the slope of the wide blur only, so its lines curve instead of jittering
                float2 far = _Texel.xy * 10;
                float2 bend = float2(SAMPLE_TEXTURE2D_LOD(_WideTex, sampler_LinearClamp, i.uv + float2(far.x, 0), 0).r -
                                     SAMPLE_TEXTURE2D_LOD(_WideTex, sampler_LinearClamp, i.uv - float2(far.x, 0), 0).r,
                                     SAMPLE_TEXTURE2D_LOD(_WideTex, sampler_LinearClamp, i.uv + float2(0, far.y), 0).r -
                                     SAMPLE_TEXTURE2D_LOD(_WideTex, sampler_LinearClamp, i.uv - float2(0, far.y), 0).r);
                float3 colour = Wall(p + bend * 0.45) * through + float3(0.006, 0.12, 0.19) * (1 - through.g);

                float3 light = normalize(float3(-0.45, 0.7, 0.55));
                float rim = pow(1 - n.z, 2);
                colour = lerp(colour, float3(0.35, 0.6, 0.82) * (0.6 + 0.6 * saturate(n.y)), saturate(rim * 0.9));
                colour += pow(saturate(dot(n, normalize(light + float3(0, 0, 1)))), 60) * 0.8;
                // The free surface: a bright line where the field ends and looks up
                colour += float3(0.45, 0.65, 0.75) * saturate(1 - abs(f - 0.34) * 12) * saturate(n.y * 2);

                float amount = smooth.g / max(f, 1e-3);
                // Streaks lying along the water and small round bubbles, thickest near the surface: the water shows between
                float streak = Noise(p * float2(5, 9) + Noise(p * 2.5) * 3) * 0.7 + Noise(p * 17) * 0.3;
                float2 cell = floor(p * 10), inside = frac(p * 10) - 0.5 - (float2(Hash(cell), Hash(cell + 7.3)) - 0.5) * 0.9;
                float size = 0.08 + 0.2 * Hash(cell + 5.7);
                float bubble = smoothstep(size, size - 0.08, length(inside)) * (0.4 + 0.6 * smoothstep(size * 0.3, size * 0.8, length(inside)))
                             * step(1 - 0.45 * amount, Hash(cell + 3.1));
                float foam = smoothstep(0.08, 0.6, amount) * saturate(smoothstep(0.45, 0.85, streak) * 0.65 + bubble);
                foam *= 1 - 0.75 * smoothstep(0.55, 1, deep);
                colour = lerp(colour, float3(0.8, 0.9, 0.93), foam * 0.75);
                return float4(lerp(behind, colour, water), 1);
            }
            ENDHLSL
        }
    }
}
