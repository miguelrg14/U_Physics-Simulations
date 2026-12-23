// The sphere impostor shared by both particle shaders: what a camera-facing quad looks like
#ifndef PHYSICSSIM_PARTICLES3D_INCLUDED
#define PHYSICSSIM_PARTICLES3D_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float Radius;
float4 ColorSlow, ColorMid, ColorFast;

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 centerVS : TEXCOORD1;
    half3 color : COLOR;
};

// corner in [-1, 1]², t in [0, 1] along the colour ramp
Varyings Impostor (float3 positionWS, float2 corner, float t)
{
    float3 centerVS = TransformWorldToView(positionWS);
    float3 positionVS = centerVS + float3(corner * Radius, 0);

    Varyings output;
    output.positionCS = TransformWViewToHClip(positionVS);
    output.uv = corner;
    output.centerVS = centerVS;
    output.color = t < 0.5 ? lerp(ColorSlow.rgb, ColorMid.rgb, t * 2) : lerp(ColorMid.rgb, ColorFast.rgb, t * 2 - 1);
    return output;
}

half4 frag (Varyings input, out float depth : SV_Depth) : SV_Target
{
    float r2 = dot(input.uv, input.uv);
    clip(1 - r2);
    // Unity's view space looks down −z, so the visible half of the sphere has +z toward the camera
    float3 normal = float3(input.uv, sqrt(1 - r2));
    float3 surfaceVS = input.centerVS + normal * Radius;
    float4 clip = TransformWViewToHClip(surfaceVS);
    depth = clip.z / clip.w;
#if defined(SHADER_API_GLES3) || defined(SHADER_API_GLCORE)
    // OpenGL's clip space goes from −1 to 1 in depth, the depth buffer from 0 to 1
    depth = depth * 0.5 + 0.5;
#endif

    float3 light = normalize(float3(0.4, 0.7, 0.6));
    float diffuse = saturate(dot(normal, light));
    float rim = pow(1 - normal.z, 3);
    float specular = pow(saturate(dot(normal, normalize(light + float3(0, 0, 1)))), 40);
    half3 color = input.color * (0.35 + 0.65 * diffuse) + specular * 0.35 + rim * 0.15;
    return half4(color, 1);
}
#endif
