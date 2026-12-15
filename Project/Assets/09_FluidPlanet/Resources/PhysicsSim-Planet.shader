// Planet ground: vertex colours from the terrain height, one directional light plus a soft ambient.
Shader "Hidden/PhysicsSim/Planet"
{
    Properties
    {
        _LightDirection ("Light direction", Vector) = (0.5, 0.6, -0.6, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float diffuse = saturate(dot(n, normalize(_LightDirection.xyz)));
                return half4(input.color.rgb * (0.25 + 0.75 * diffuse), 1);
            }
            ENDHLSL
        }
    }
}
