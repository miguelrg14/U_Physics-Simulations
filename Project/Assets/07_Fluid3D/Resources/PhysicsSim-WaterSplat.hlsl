// Particles as spheres seen by the camera: their nearest distance (depth), and how much water each ray crosses
// (thickness). Everything is computed along the ray in view space, so it can be cut by the tank and by the ground.
#ifndef PHYSICSSIM_WATERSPLAT
#define PHYSICSSIM_WATERSPLAT

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float _Radius, _ThickRadius, _ThickNorm, _DepthRef, _MinSize;
float4 _Tan;                    // tangent of half the field of view, x and y
float4 _BoxMin, _BoxMax;        // the container, in world space
float4x4 _ViewToWorld;
TEXTURE2D_FLOAT(_SceneTex);     // alpha: distance of the solid scene along the view axis


struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 viewPos : TEXCOORD1;
    float3 center : TEXCOORD2;
    float3 radiusFoam : TEXCOORD3;   // radius, foam, speed
    float4 axis : TEXCOORD4;         // direction of the stretch in view space, and how much (1: a sphere)
};

// look: size, foam, speed (0 to 1), stretch (0: a sphere)
Varyings Splat (float3 positionWS, float2 corner, float radius, float4 look, float3 along)
{
    Varyings o;
    o.center = TransformWorldToView(positionWS);
    // A little larger than the sphere: in perspective its outline reaches further than its radius
    radius *= max(look.x, _MinSize);
    float3 axis = mul((float3x3)UNITY_MATRIX_V, along);
    o.axis = float4(axis / max(length(axis), 1e-4), 1 + look.w);
    o.uv = corner * 1.2;
    o.viewPos = o.center + float3(o.uv * radius * o.axis.w, 0);
    o.positionCS = TransformWViewToHClip(o.viewPos);
    o.radiusFoam = float3(radius, look.y, look.z);
    return o;
}

// Where the ray of this pixel is inside both the sphere and the water's container, and in front of the scene
void Cross (Varyings i, out float3 dir, out float tIn, out float tOut)
{
    dir = normalize(i.viewPos);
    // A sphere stretched along its axis: squeeze the space along it back and cross a sphere
    float squeeze = 1 / i.axis.w - 1;
    float3 o = -i.center, e = dir;
    o += i.axis.xyz * (dot(i.axis.xyz, o) * squeeze);
    e += i.axis.xyz * (dot(i.axis.xyz, e) * squeeze);
    float a = dot(e, e), b = dot(o, e), h = b * b - a * (dot(o, o) - i.radiusFoam.x * i.radiusFoam.x);
    clip(h);
    float s = sqrt(max(h, 0));
    tIn = (-b - s) / a; tOut = (-b + s) / a;

    float3 d = mul((float3x3)_ViewToWorld, dir), from = _ViewToWorld._m03_m13_m23;
    float3 inv = 1 / (abs(d) < 1e-5 ? 1e-5 : d);
    float3 a0 = (_BoxMin.xyz - from) * inv, a1 = (_BoxMax.xyz - from) * inv;
    float3 lo = min(a0, a1), hi = max(a0, a1);
    tIn = max(tIn, max(lo.x, max(lo.y, lo.z)));
    tOut = min(tOut, min(hi.x, min(hi.y, hi.z)));

    float2 screen = i.viewPos.xy / -i.viewPos.z / _Tan.xy * 0.5 + 0.5;
    float scene = SAMPLE_TEXTURE2D_LOD(_SceneTex, sampler_PointClamp, screen, 0).a;
    tOut = min(tOut, scene / -dir.z);
    clip(tOut - tIn);
}

// Pass 1: the distance to the water, the nearest sphere winning by the depth test
float4 DepthFragment (Varyings i, out float depth : SV_Depth) : SV_Target
{
    float3 dir; float tIn, tOut;
    Cross(i, dir, tIn, tOut);
    float3 surface = dir * tIn;
    float4 h = TransformWViewToHClip(surface);
    depth = h.z / h.w;
#if defined(SHADER_API_GLES3) || defined(SHADER_API_GLCORE)
    depth = depth * 0.5 + 0.5; // OpenGL's clip space goes from -1 to 1, its depth buffer from 0 to 1
#endif
    return float4(-surface.z - _DepthRef, 0, 0, 1);
}

// Pass 2: every sphere adds the length of the ray inside it (r), and the same weighted by its foam (g)
float4 ThicknessFragment (Varyings i) : SV_Target
{
    float3 dir; float tIn, tOut;
    Cross(i, dir, tIn, tOut);
    float water = (tOut - tIn) * _ThickNorm / i.axis.w;
    return float4(water, water * i.radiusFoam.y, water * i.radiusFoam.z, 0);
}

// Pass 3: the water standing over each point of the floor, seen from above
float4 ColumnFragment (Varyings i) : SV_Target
{
    float r2 = dot(i.uv, i.uv);
    clip(1 - r2);
    return float4(2 * i.radiusFoam.x * sqrt(1 - r2) * _ThickNorm, 0, 0, 0);
}

// Size (smaller where the particle is alone: spray looks like drops), foam, speed and stretch of a particle
float4 Look (float speed, float crowd)
{
    float size = lerp(0.6, 1, saturate((crowd - 0.35) / 0.45));
    // Thin coherent streams stay clear: only water that is fast and partly crowded counts as breaking
    float foam = saturate((speed - 2.5) / 2) * saturate((1.05 - crowd) * 3) * saturate((crowd - 0.55) * 4);
    float stretch = 1.6 * saturate((speed - 2) / 3) * saturate((0.9 - crowd) * 3);
    return float4(size, foam, saturate((speed - 0.5) / 3), stretch);
}
#endif
