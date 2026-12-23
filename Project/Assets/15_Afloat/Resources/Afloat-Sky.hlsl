// The sky of demo 15, shared by the dome that draws it and by the water that mirrors it
#ifndef AFLOAT_SKY
#define AFLOAT_SKY
float4 _SunDirection;
float _Overcast, _Clock;

float hash21 (float2 p) { float3 q = frac(p.xyx * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float noise2 (float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + 1), f.x), f.y);
}

float3 horizonColour () { return lerp(float3(0.47, 0.62, 0.76), float3(0.23, 0.26, 0.29), _Overcast); }

float3 sunColour () { return float3(1.0, 0.86, 0.62) * (1 - 0.85 * _Overcast); }

float3 sky (float3 d, float disc)
{
    float up = saturate(d.y), toSun = saturate(dot(d, _SunDirection.xyz));
    float3 blue = lerp(horizonColour(), float3(0.045, 0.17, 0.47), pow(up, 0.55));
    float3 grey = lerp(horizonColour(), float3(0.075, 0.09, 0.12), pow(up, 0.5));
    float3 c = lerp(blue, grey, _Overcast);
    c += sunColour() * (pow(toSun, 8) * 0.12 + pow(toSun, 80) * 0.25);
    // Clouds on a flat ceiling
    if (d.y > 0.005)
    {
        float2 p = d.xz / (d.y + 0.12) * 1.3 + _Clock * float2(0.008, 0.004);
        float n = 0, a = 0.5;
        for (int i = 0; i < 5; i++) { n += a * noise2(p); p = p * 2.13 + 7.1; a *= 0.5; }
        float cover = smoothstep(lerp(0.52, 0.28, _Overcast), lerp(0.8, 0.75, _Overcast), n) * smoothstep(0.0, 0.16, d.y);
        float3 cloud = lerp(float3(0.78, 0.8, 0.84) + sunColour() * pow(toSun, 3) * 0.3, float3(0.14, 0.155, 0.18) * (1.6 - n), _Overcast);
        c = lerp(c, cloud, cover * 0.85);
    }
    c += sunColour() * disc * smoothstep(0.99955, 0.9998, dot(d, _SunDirection.xyz)) * 6;
    return c;
}
#endif
