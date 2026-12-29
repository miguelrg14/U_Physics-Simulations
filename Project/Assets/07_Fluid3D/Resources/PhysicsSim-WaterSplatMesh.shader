// The water's splats from the mesh the CPU writes (WebGL 2): centre, corner, and size and foam per particle
Shader "Hidden/PhysicsSim/WaterSplatMesh"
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
            #pragma target 3.0
            #include "PhysicsSim-WaterSplat.hlsl"

            struct Attributes { float3 center : POSITION; float3 cornerAndColour : TEXCOORD0; float2 look : TEXCOORD1; };

            Varyings vert (Attributes input)
            {
                return Splat(input.center, input.cornerAndColour.xy, _Radius * input.look.x, input.look.y);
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
            #pragma target 3.0
            #include "PhysicsSim-WaterSplat.hlsl"

            struct Attributes { float3 center : POSITION; float3 cornerAndColour : TEXCOORD0; float2 look : TEXCOORD1; };

            Varyings vert (Attributes input)
            {
                return Splat(input.center, input.cornerAndColour.xy, _ThickRadius * input.look.x, input.look.y);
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
            #pragma target 3.0
            #include "PhysicsSim-WaterSplat.hlsl"

            struct Attributes { float3 center : POSITION; float3 cornerAndColour : TEXCOORD0; float2 look : TEXCOORD1; };

            Varyings vert (Attributes input)
            {
                return Splat(input.center, input.cornerAndColour.xy, _ThickRadius * input.look.x, input.look.y);
            }
            ENDHLSL
        }
    }
}
