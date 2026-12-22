// Vertex colour lit by one light from both sides, with a soft rim, for the sheet and the ball of demo 10.
// Lives in Resources so it is always included in player builds (WebGL included).
Shader "Hidden/PhysicsSim/Sticky"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Shine ("Shine", Float) = 0.3
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Shine;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normal : TEXCOORD0; float3 world : TEXCOORD1; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color * _Color;
                return output;
            }

            half4 frag (Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(input.normal) * (front ? 1.0 : -1.0);
                float3 view = normalize(GetCameraPositionWS() - input.world);
                if (dot(n, view) < 0.0) n = -n;
                // Mostly from above, a little from where we look, so both faces of the sheet show their shape
                float3 light = normalize(float3(0.0, 0.9, 0.0) + view * 0.55);
                float diffuse = saturate(dot(n, light));
                float3 halfway = normalize(light + view);
                float shine = pow(saturate(dot(n, halfway)), 48.0) * _Shine;
                float rim = pow(1.0 - saturate(dot(n, view)), 3.0) * 0.25;
                half3 c = input.color.rgb * (0.32 + 0.75 * diffuse) + shine + rim * input.color.rgb;
                return half4(c, 1.0);
            }
            ENDHLSL
        }
    }
}
