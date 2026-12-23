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
            #include "PhysicsSim-Particles3D.hlsl"

            StructuredBuffer<float3> Positions;
            StructuredBuffer<float3> Velocities;
            StructuredBuffer<float2> Densities;
            float MaxSpeed;
            float RestDensity;
            int ColorMode; // 0 speed, 1 density

            Varyings vert (uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                // Two triangles: corners in [-1, 1]²
                static const float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };

                float t;
                if (ColorMode == 0) t = saturate(length(Velocities[instanceID]) / MaxSpeed);
                else t = saturate((Densities[instanceID].x / RestDensity - 0.8) / 0.4);
                return Impostor(Positions[instanceID], corners[vertexID], t);
            }
            ENDHLSL
        }
    }
}
