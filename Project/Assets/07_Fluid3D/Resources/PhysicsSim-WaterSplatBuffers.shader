// The water's splats drawn straight from the simulation's GPU buffers
Shader "Hidden/PhysicsSim/WaterSplatBuffers"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        Pass
        {
            Name "Depth"
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment DepthFragment
            #pragma target 4.5
            #include "PhysicsSim-WaterSplat.hlsl"

            StructuredBuffer<float3> Positions;
            StructuredBuffer<float3> Velocities;
            StructuredBuffer<float2> Densities;
            float RestDensity;

            Varyings vert (uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                static const float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
                float2 look = SizeAndFoam(length(Velocities[instanceID]), Densities[instanceID].x / RestDensity);
                return Splat(Positions[instanceID], corners[vertexID], _Radius * look.x, look.y);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Thickness"
            ZWrite Off ZTest Always Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment ThicknessFragment
            #pragma target 4.5
            #include "PhysicsSim-WaterSplat.hlsl"

            StructuredBuffer<float3> Positions;
            StructuredBuffer<float3> Velocities;
            StructuredBuffer<float2> Densities;
            float RestDensity;

            Varyings vert (uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                static const float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
                float2 look = SizeAndFoam(length(Velocities[instanceID]), Densities[instanceID].x / RestDensity);
                return Splat(Positions[instanceID], corners[vertexID], _ThickRadius * look.x, look.y);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Column"
            ZWrite Off ZTest Always Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment ColumnFragment
            #pragma target 4.5
            #include "PhysicsSim-WaterSplat.hlsl"

            StructuredBuffer<float3> Positions;
            StructuredBuffer<float3> Velocities;
            StructuredBuffer<float2> Densities;
            float RestDensity;

            Varyings vert (uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                static const float2 corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
                float2 look = SizeAndFoam(length(Velocities[instanceID]), Densities[instanceID].x / RestDensity);
                return Splat(Positions[instanceID], corners[vertexID], _ThickRadius * look.x, look.y);
            }
            ENDHLSL
        }
    }
}
