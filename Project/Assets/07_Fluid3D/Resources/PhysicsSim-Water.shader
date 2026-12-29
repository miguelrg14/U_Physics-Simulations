// Screen-space fluid rendering, the passes that work on the picture (van der Laan, Green and Sainz 2009):
// the room behind, the smoothing of the depth (narrow-range filter, Truong and Yuksel 2018), the normals taken
// from it, a blur of the thickness, and the shading of the water. Documentacion/Agua_con_shaders.md explains it.
Shader "Hidden/PhysicsSim/Water"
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

        TEXTURE2D_FLOAT(_SceneTex);         // rgb: what is behind, a: its distance along the view axis
        TEXTURE2D_FLOAT(_DepthTex);         // the water's distance minus _DepthRef
        TEXTURE2D(_NormalTex);
        TEXTURE2D(_ThickTex);               // r: water along the ray, g: the same weighted by foam
        TEXTURE2D(_ColumnTex);              // water over each point of the tank's floor
        float4 _DepthTexel;
        float _ThinBoost;

        float4 _Tan, _Texel, _Axis, _BoxMin, _BoxMax, _Sun;
        float4x4 _ViewToWorld;
        float _DepthRef, _PixelsPerUnit, _FilterRadius, _Delta, _Mu, _Absorption, _Time2, _Planet, _PlanetRadius, _View, _DepthSpan, _Tile;
        int _Taps;

        #define NOTHING 5000.0

        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

        Varyings vert (float4 position : POSITION, float2 uv : TEXCOORD0)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(position.xyz);
            o.uv = uv;
            return o;
        }

        float Depth (float2 uv) { return SAMPLE_TEXTURE2D_LOD(_DepthTex, sampler_PointClamp, uv, 0).r + _DepthRef; }

        // The point of view space that the pixel sees at that distance along the view axis
        float3 ViewPoint (float2 uv, float z) { return float3((uv * 2 - 1) * _Tan.xy, -1) * z; }

        float Hash (float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
        float Noise (float2 p)
        {
            float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
        }

        // The sky the water mirrors and the background shows: a bright studio for the tank, day over the planet
        float3 Sky (float3 d, float3 up)
        {
            float h = dot(d, up), toSun = saturate(dot(d, _Sun.xyz));
            float3 c;
            if (_Planet > 0.5)
                c = lerp(float3(0.45, 0.62, 0.8), float3(0.04, 0.14, 0.4), saturate(h * 1.4));
            else
            {
                c = lerp(float3(0.42, 0.55, 0.68), float3(0.06, 0.16, 0.36), saturate(h * 2.2));
                c = lerp(c, float3(0.22, 0.2, 0.18), saturate(-h * 4));
                // A bright band over the horizon and tall soft windows above it: flat water has something to show
                float a = atan2(d.x, d.z);
                c += smoothstep(0.03, 0.1, h) * smoothstep(0.22, 0.13, h) * 0.25;
                float window = smoothstep(0.2, 0.15, abs(frac(a * 1.1141 + 0.15) - 0.5)) * smoothstep(0.2, 0.26, h) * smoothstep(0.8, 0.65, h);
                c = lerp(c, float3(1, 1.06, 1.12), window * 0.75);
            }
            return c + float3(1, 0.9, 0.72) * (pow(toSun, 12) * 0.12 + pow(toSun, 600) * 4);
        }

        // Ray against the container, for its glass
        bool Box (float3 from, float3 d, out float t0, out float t1)
        {
            float3 inv = 1 / (abs(d) < 1e-5 ? 1e-5 : d);
            float3 a = (_BoxMin.xyz - from) * inv, b = (_BoxMax.xyz - from) * inv;
            float3 lo = min(a, b), hi = max(a, b);
            t0 = max(lo.x, max(lo.y, lo.z));
            t1 = min(hi.x, min(hi.y, hi.z));
            return t1 > max(t0, 0);
        }
        ENDHLSL

        // 0: the room or the sky behind the water, with its distance in alpha
        Pass
        {
            Name "Background"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // Share of a pixel that falls on a joint, integrated over the pixel: thin lines that do not shimmer
            float2 Joints (float2 q, float2 width, float joint)
            {
                float2 a = q - width * 0.5 + joint * 0.5, b = q + width * 0.5 + joint * 0.5;
                return (floor(b) * joint + min(frac(b), joint) - floor(a) * joint - min(frac(a), joint)) / width;
            }

            float3 Tiles (float2 p, float size, float3 a, float3 b, float3 grout)
            {
                float2 q = p / size, width = max(fwidth(q), 1e-4);
                float2 line2 = Joints(q, width, 0.035);
                float detail = saturate(1.3 - max(width.x, width.y) * 2.5);
                float3 tile = lerp(a, b, lerp(0.5, Hash(floor(q)), detail));
                return lerp(tile, grout, 1 - (1 - line2.x) * (1 - line2.y));
            }

            float4 frag (Varyings i) : SV_Target
            {
                float3 ray = mul((float3x3)_ViewToWorld, float3((i.uv * 2 - 1) * _Tan.xy, -1));
                float3 from = _ViewToWorld._m03_m13_m23, d = normalize(ray);

                if (_Planet > 0.5)
                {
                    float3 c = lerp(float3(0.004, 0.008, 0.022), float3(0.012, 0.02, 0.05), saturate(d.y * 0.5 + 0.5));
                    float3 cell = floor(d * 130);
                    float3 chance = frac(sin(float3(dot(cell, float3(127.1, 311.7, 74.7)), dot(cell, float3(269.5, 183.3, 246.1)),
                                                    dot(cell, float3(113.5, 271.9, 124.6)))) * 43758.5453);
                    float away = length(d * 130 - normalize(cell + 0.25 + chance * 0.5) * 130);
                    float size = max(0.12 + 0.16 * chance.z, 130 * _Tan.y * _Texel.y * 1.2);
                    c += step(0.9, frac(chance.x * 7.31 + chance.y)) * smoothstep(size, size * 0.35, away) * (0.08 + chance.y * chance.y * chance.y);
                    // Air round the planet: brightest just above the ground, on the day side
                    float along = dot(-from, d);
                    float3 nearest = from + d * along;
                    float height = length(nearest) - _PlanetRadius;
                    float day = saturate(dot(normalize(nearest), _Sun.xyz) * 0.7 + 0.45);
                    c += float3(0.16, 0.42, 0.95) * exp(-max(height, 0) / (_PlanetRadius * 0.13)) * day;
                    c += float3(1, 0.9, 0.7) * (pow(saturate(dot(d, _Sun.xyz)), 900) * 3);
                    return float4(c, 1e4);
                }

                float3 horizon = Sky(normalize(float3(d.x, 0, d.z)), float3(0, 1, 0));
                if (ray.y > -1e-4) return float4(Sky(d, float3(0, 1, 0)), 1e4);
                // Distance along the view axis, because the ray's view-space z is -1
                float t = (_BoxMin.y - from.y) / ray.y;
                float3 p = from + ray * t;

                float2 half = _BoxMax.xz;
                float2 outside = max(abs(p.xz) - half, 0);
                float3 colour;
                if (outside.x + outside.y <= 0)
                {
                    // Pool tiles inside the tank, shaded by the water above, with a hint of caustics
                    colour = Tiles(p.xz, _Tile, float3(0.44, 0.57, 0.6), float3(0.6, 0.7, 0.7), float3(0.18, 0.28, 0.32));
                    float2 m = (p.xz + half) / (2 * half);
                    float water = SAMPLE_TEXTURE2D_LOD(_ColumnTex, sampler_LinearClamp, m, 0).r;
                    colour *= exp(-water * float3(0.45, 0.14, 0.1) * _Absorption) * (1 - 0.15 * saturate(water * 4));
                    float2 q = p.xz / _Tile * 2.2;
                    float a = Noise(q + float2(_Time2 * 0.6, _Time2 * 0.35) + water * 3), b = Noise(q * 1.3 - float2(_Time2 * 0.45, _Time2 * 0.55) - water * 2);
                    float caustic = pow(saturate(1 - abs(a - b) * 1.5), 3) * Noise(q * 0.6 + _Time2 * 0.3 + a) * 1.6;
                    colour += caustic * saturate(water * 4) * exp(-water * 0.7) * 0.16;
                }
                else
                {
                    colour = Tiles(p.xz, _Tile * 2, float3(0.4, 0.42, 0.41), float3(0.47, 0.49, 0.47), float3(0.24, 0.26, 0.27));
                    colour *= 0.82 + 0.18 * saturate(length(outside) / (_Tile * 1.6));
                }
                float mist = saturate((length(p.xz) - half.x * 2.2) / (half.x * 5));
                return float4(lerp(colour, horizon, mist), t);
            }
            ENDHLSL
        }

        // 1: one direction of the narrow-range filter
        Pass
        {
            Name "Smooth"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag (Varyings i) : SV_Target
            {
                float z = Depth(i.uv);
                if (z > NOTHING) return z - _DepthRef;
                // The filter has one size in the world: fewer pixels the farther the water is
                float pixels = _FilterRadius * _PixelsPerUnit / z;
                if (_ThinBoost > 0) pixels *= 1 + _ThinBoost * saturate(1 - SAMPLE_TEXTURE2D_LOD(_ThickTex, sampler_LinearClamp, i.uv, 0).r * 4);
                pixels = min(pixels, 2.0 * _Taps);
                float stride = max(pixels / _Taps, 1);
                int taps = (int)ceil(pixels / stride);
                float sum = z, weights = 1;
                [loop] for (int j = 1; j <= taps; j++)
                {
                    float2 off = _Axis.xy * _Texel.xy * round(j * stride);
                    float a = Depth(i.uv + off), b = Depth(i.uv - off);
                    // Water in front of the range is another surface: leave both sides out, so slopes stay unbiased
                    if (a < z - _Delta || b < z - _Delta) continue;
                    // Water behind the range counts as just a little behind
                    if (a > z + _Delta) a = z + _Mu;
                    if (b > z + _Delta) b = z + _Mu;
                    float x = j * stride / pixels, w = exp(-x * x * 2.5);
                    sum += (a + b) * w;
                    weights += 2 * w;
                }
                return sum / weights - _DepthRef;
            }
            ENDHLSL
        }

        // 2: a small round pass that removes the stripes of filtering in two directions
        Pass
        {
            Name "Cleanup"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag (Varyings i) : SV_Target
            {
                float z = Depth(i.uv);
                if (z > NOTHING) return z - _DepthRef;
                float sum = 0, weights = 0;
                for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                {
                    float2 off = float2(x, y) * _Texel.xy;
                    float a = Depth(i.uv + off), b = Depth(i.uv - off);
                    if (a < z - _Delta || b < z - _Delta) continue;
                    if (a > z + _Delta) a = z + _Mu;
                    float w = exp(-(x * x + y * y) * 0.3);
                    sum += a * w;
                    weights += w;
                }
                return (weights > 0 ? sum / weights : z) - _DepthRef;
            }
            ENDHLSL
        }

        // 3: normals from the depth, taking on each axis the neighbour that differs less
        Pass
        {
            Name "Normals"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag (Varyings i) : SV_Target
            {
                float z = Depth(i.uv);
                if (z > NOTHING) return float4(0.5, 0.5, 1, 1);
                float2 tx = float2(_Texel.x, 0), ty = float2(0, _Texel.y);
                float right = Depth(i.uv + tx), left = Depth(i.uv - tx), up = Depth(i.uv + ty), down = Depth(i.uv - ty);
                float3 here = ViewPoint(i.uv, z);
                float3 dx = abs(right - z) < abs(z - left) ? ViewPoint(i.uv + tx, right) - here : here - ViewPoint(i.uv - tx, left);
                float3 dy = abs(up - z) < abs(z - down) ? ViewPoint(i.uv + ty, up) - here : here - ViewPoint(i.uv - ty, down);
                return float4(normalize(cross(dx, dy)) * 0.5 + 0.5, 1);
            }
            ENDHLSL
        }

        // 4: one direction of a plain blur, for the thickness
        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag (Varyings i) : SV_Target
            {
                float2 step1 = _Axis.xy * _Texel.xy;
                float4 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv, 0) * 0.227;
                c += (SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv + step1 * 1.385, 0) +
                      SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv - step1 * 1.385, 0)) * 0.316;
                c += (SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv + step1 * 3.231, 0) +
                      SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_LinearClamp, i.uv - step1 * 3.231, 0)) * 0.07;
                return c;
            }
            ENDHLSL
        }

        // 5: the water, or one of the steps on the way to it
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            // The panes and edges of the tank, over everything
            float3 Glass (float3 colour, float3 from, float3 d, float seen)
            {
                float t0, t1;
                if (_Planet > 0.5 || !Box(from, d, t0, t1)) return colour;
                float3 half = (_BoxMax.xyz - _BoxMin.xyz) * 0.5, middle = (_BoxMax.xyz + _BoxMin.xyz) * 0.5;
                for (int k = 0; k < 2; k++)
                {
                    float t = k == 0 ? t0 : t1;
                    if (t <= 0 || (k == 1 && seen < t - 0.02)) continue;
                    float3 p = from + d * t, q = half - abs(p - middle);
                    // Distance to the nearest edge: the middle one of the three distances to the faces
                    float edge = max(min(q.x, q.y), min(max(q.x, q.y), q.z));
                    float pixel = t * _Tan.y * _Texel.y * 2, wide = 0.035 + pixel;
                    float side = step(half.y * 2 - 0.05, p.y - _BoxMin.y);
                    // The thickness of the pane seen at its edge: greenish glass with a bright line down its middle
                    float band = smoothstep(wide, wide - pixel * 1.5, edge);
                    float shine = saturate(1 - abs(edge - wide * 0.35) / (pixel * 1.2 + 0.006));
                    float strength = k == 0 ? 1 : 0.45;
                    colour = lerp(colour, colour * float3(0.72, 0.93, 0.9) + float3(0.04, 0.1, 0.1), band * 0.85 * strength);
                    colour += shine * 0.3 * strength;
                    if (k == 0 && side < 0.5)
                    {
                        float3 n = q.x < q.z ? float3(sign(p.x - middle.x), 0, 0) : float3(0, 0, sign(p.z - middle.z));
                        float f = pow(1 - saturate(abs(dot(n, d))), 5);
                        colour = lerp(colour, Sky(reflect(d, n), float3(0, 1, 0)), 0.02 + f * 0.6);
                    }
                }
                return colour;
            }

            float4 frag (Varyings i) : SV_Target
            {
                float4 behind = SAMPLE_TEXTURE2D_LOD(_SceneTex, sampler_PointClamp, i.uv, 0);
                float z = Depth(i.uv);
                float3 ray = mul((float3x3)_ViewToWorld, float3((i.uv * 2 - 1) * _Tan.xy, -1));
                float3 from = _ViewToWorld._m03_m13_m23, d = normalize(ray);
                float3 sums = SAMPLE_TEXTURE2D_LOD(_ThickTex, sampler_LinearClamp, i.uv, 0).rgb;
                float2 thick = sums.rg;
                float thick2 = sums.b;
                float3 n = SAMPLE_TEXTURE2D_LOD(_NormalTex, sampler_LinearClamp, i.uv, 0).xyz * 2 - 1;

                // How much of the pixel the water covers, from the four depths around it: a soft outline
                float2 corner = floor(i.uv / _DepthTexel.xy - 0.5), part = i.uv / _DepthTexel.xy - 0.5 - corner;
                float cover = 0, near4 = 0, lowest = 1e5, highest = 0;
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2(k & 1, k >> 1);
                    float zk = Depth((corner + o + 0.5) * _DepthTexel.xy);
                    float wk = (zk < NOTHING ? 1 : 0) * (o.x > 0.5 ? part.x : 1 - part.x) * (o.y > 0.5 ? part.y : 1 - part.y);
                    if (zk < NOTHING) { lowest = min(lowest, zk); highest = max(highest, zk); }
                    cover += wk;
                    near4 += wk * zk;
                }

                // The steps, shown as they are
                if (_View > 0.5 && _View < 4.5)
                {
                    float3 none = float3(0.004, 0.005, 0.008);
                    if (_View > 3.5) return float4(lerp(none, float3(0.55, 0.85, 1), 1 - exp(-thick.r * 0.8)) + float3(0.5, 0.2, 0) * saturate(thick.g / max(thick.r, 1e-3)), 1);
                    if (z > NOTHING) return float4(none, 1);
                    if (_View > 2.5) return float4(pow(saturate(normalize(n) * 0.5 + 0.5), 2.2), 1);
                    float near = saturate(0.5 - (z - _DepthRef) / (2 * _DepthSpan));
                    // Contour lines every few centimetres: they show the bumps that plain grey hides
                    return float4((0.02 + near * near * (0.75 + 0.25 * frac(z * 7))).xxx, 1);
                }

                float3 colour = behind.rgb;
                float seen = behind.a / length(float3((i.uv * 2 - 1) * _Tan.xy, -1)) * length(ray);
                if (z > NOTHING && cover > 0) z = near4 / cover;
                if (z < NOTHING && z < behind.a + 0.05 && _View > 4.5)
                {
                    n = normalize(mul((float3x3)_ViewToWorld, normalize(n)));
                    float3 v = -d, p = from + ray * z;
                    if (dot(n, v) < 0.05) n = normalize(n + v * (0.05 - dot(n, v)));
                    float3 up = _Planet > 0.5 ? normalize(p) : float3(0, 1, 0);

                    // Refraction: what is behind, moved by the slope of the surface, more the more water there is
                    // (the normal averaged over a few texels, so the joints behind bend in curves instead of trembling)
                    float3 slope = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float2 off = float2(k < 2 ? (k * 2 - 1) : 0, k < 2 ? 0 : (k * 2 - 5)) * _DepthTexel.xy * 9;
                        slope += (SAMPLE_TEXTURE2D_LOD(_NormalTex, sampler_LinearClamp, i.uv + off, 0).xyz * 2 - 1) * 0.25;
                    }
                    // (not near a pane of the tank: a moved sample would come from the other side of the wall)
                    float2 gap = (_BoxMax.xz - _BoxMin.xz) * 0.5 - abs(p.xz - (_BoxMax.xz + _BoxMin.xz) * 0.5);
                    float pane = _Planet > 0.5 ? 0 : smoothstep(0.7, 0.15, min(gap.x, gap.y));
                    float2 moved = i.uv - slope.xy * min(thick.r, 0.8) * 0.035 * (1 - pane);
                    float4 bent = SAMPLE_TEXTURE2D_LOD(_SceneTex, sampler_PointClamp, moved, 0);
                    if (bent.a < z) bent = behind;

                    // 1 where the water touches a pane of the tank
                    float wet = _Planet > 0.5 ? 0 : smoothstep(0.07, 0.02, min(gap.x, gap.y));

                    // Beer-Lambert: red dies first, so deep water is blue-green
                    float3 through = exp(-thick.r * _Absorption * float3(2.4, 0.65, 0.42));
                    float light = saturate(dot(up, _Sun.xyz) * 0.6 + 0.55);
                    // Over the planet, thin water glows clear against the dark and only deep water turns navy
                    float3 body = (_Planet > 0.5 ? lerp(float3(0.3, 0.72, 0.9), float3(0.004, 0.06, 0.2), saturate(thick.r * 3.5))
                                                 : lerp(float3(0.03, 0.3, 0.33), float3(0.003, 0.08, 0.18), saturate(thick.r * 0.9))) * light;
                    float3 water = bent.rgb * through + body * (1 - through.g);

                    // Against black space clear water would be grey: give it a colour of its own
                    float space = _Planet > 0.5 ? step(z * length(ray) + 2, seen) : 0;
                    water = lerp(water, float3(0.36, 0.76, 1) * max(light, 0.85) * (0.5 + 0.6 * saturate(dot(n, v))), space * 0.65 * saturate(1 - thick.r * 0.6));

                    // Small ripples on the surface, sharper where the water runs
                    float speed = saturate(thick2 / max(thick.r, 1e-3));
                    // Three crossing trains of waves, bent by noise so that no pattern repeats
                    float2 q = p.xz + p.y * 0.3 + (float2(Noise(p.xz * 1.7), Noise(p.xz * 1.7 + 9.3)) - 0.5) * 0.7;
                    float2 rip = float2(0.91, 0.42) * cos(dot(q, float2(0.91, 0.42)) * 13 + _Time2 * 5)
                               + float2(-0.54, 0.84) * cos(dot(q, float2(-0.54, 0.84)) * 19 + _Time2 * 6.5) * 0.7
                               + float2(0.2, -0.98) * cos(dot(q, float2(0.2, -0.98)) * 29 + _Time2 * 8) * 0.45;
                    float3 rippled = normalize(n + float3(rip.x, 0, rip.y) * (0.025 + 0.08 * speed) * (_Planet > 0.5 ? 0 : saturate(n.y)));

                    // Fresnel: a mirror at grazing angles, a window seen from above
                    // 1 on a step between two layers, inside the water (the outline against the background keeps its rim)
                    float layers = cover > 0.99 ? saturate((highest - lowest) / _Delta - 0.3) : 0;
                    float facing = max(saturate(dot(n, v)), layers * 0.75);
                    // Against glass there is no air to mirror at: the pane's own reflection is drawn with the tank
                    facing = max(facing, wet);
                    // (in the tank a little stronger than true water, or a calm surface seen from above mirrors nothing)
                    float fresnel = _Planet > 0.5 ? 0.02 + 0.98 * pow(1 - facing, 5)
                                  : wet > 0.5 ? 0.02 : 0.06 + 0.94 * pow(1 - max(dot(rippled, v), layers * 0.75), 3);
                    float3 r = reflect(-v, rippled);
                    r = normalize(r + up * max(0, 0.05 - dot(r, up)));
                    water = lerp(water, Sky(r, up), fresnel * (1 - 0.7 * space));
                    water += float3(1, 0.93, 0.8) * (pow(saturate(dot(r, _Sun.xyz)), 250) * 2.5 + pow(saturate(dot(r, _Sun.xyz)), 30) * 0.08);

                    // A bright rim where the surface turns away: it draws thin streams against the dark
                    water += (_Planet > 0.5 ? float3(0.3, 0.6, 0.85) * 0.5 : Sky(up, up) * 0.15) * pow(1 - facing, 2.5);
                    // A thin bright line along the outline
                    water += float3(0.45, 0.75, 0.85) * saturate(1 - abs(cover - 0.75) * 3) * (1 - wet) * 0.35;

                    // Foam where the water is fast and broken, grainy, fixed to the water's surface
                    float amount = thick.g / max(thick.r, 1e-3);
                    float grain = Noise(p.xz * 22 + p.y * 9) * 0.6 + Noise(p.xy * 47 - p.z * 13) * 0.4;
                    // Thin streams are never white: broken water has some body
                    float foam = saturate(smoothstep(0.15, 0.85, amount) * (0.4 + grain)) * saturate(thick.r * 6);
                    water = lerp(water, float3(0.86, 0.93, 0.96) * (0.72 + 0.28 * saturate(dot(n, _Sun.xyz))), foam * 0.9);

                    // Thin edges fade into what is behind instead of ending in a hard outline
                    colour = lerp(behind.rgb, water, saturate(thick.r / (_Planet > 0.5 ? 0.1 : 0.03)) * smoothstep(0.05, 0.85, cover));
                    seen = z * length(ray);
                }
                return float4(Glass(colour, from, d, seen), 1);
            }
            ENDHLSL
        }
    }
}
