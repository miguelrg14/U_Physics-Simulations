// The same spheres for devices that cannot read buffers in the vertex shader (WebGL 2): the CPU writes a mesh with
// four vertices per particle, each holding the centre, its corner of the quad and the colour ramp's parameter.
Shader "Hidden/PhysicsSim/Particles3DMesh"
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
            #pragma target 3.0
            #include "PhysicsSim-Particles3D.hlsl"

            struct Attributes { float3 center : POSITION; float3 cornerAndColour : TEXCOORD0; };

            Varyings vert (Attributes input)
            {
                return Impostor(input.center, input.cornerAndColour.xy, input.cornerAndColour.z);
            }
            ENDHLSL
        }
    }
}
