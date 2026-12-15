// Particles drawn straight from the simulation's GPU buffers: one camera-facing quad per instance, shaded in the
// fragment shader as a sphere (impostor), with depth corrected to the sphere's surface so particles intersect.
Shader "Hidden/PhysicsSim/Particles3D"
{
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite On

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float3> Positions;
            StructuredBuffer<float3> Velocities;
            StructuredBuffer<float2> Densities;
            float Radius;
            float MaxSpeed;
            float RestDensity;
            int ColorMode; // 0 speed, 1 density
            float4 ColorSlow, ColorMid, ColorFast;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 centerVS : TEXCOORD1;
                half3 color : COLOR;
            };

            Varyings vert (uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                // Two triangles: corners in [-1, 1]²
                static const float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
                float2 corner = corners[vertexID];
                float3 centerVS = TransformWorldToView(Positions[instanceID]);
                float3 positionVS = centerVS + float3(corner * Radius, 0);

                float t;
                if (ColorMode == 0) t = saturate(length(Velocities[instanceID]) / MaxSpeed);
                else t = saturate((Densities[instanceID].x / RestDensity - 0.8) / 0.4);
                half3 color = t < 0.5 ? lerp(ColorSlow.rgb, ColorMid.rgb, t * 2) : lerp(ColorMid.rgb, ColorFast.rgb, t * 2 - 1);

                Varyings output;
                output.positionCS = TransformWViewToHClip(positionVS);
                output.uv = corner;
                output.centerVS = centerVS;
                output.color = color;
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

                float3 light = normalize(float3(0.4, 0.7, 0.6));
                float diffuse = saturate(dot(normal, light));
                float rim = pow(1 - normal.z, 3);
                float specular = pow(saturate(dot(normal, normalize(light + float3(0, 0, 1)))), 40);
                half3 color = input.color * (0.35 + 0.65 * diffuse) + specular * 0.35 + rim * 0.15;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
