// Vertex colour lit by a sun and a sky, drawn instanced: the ground and the thousands of things painted on it in demo 10.
// Lives in Resources so it is always included in player builds (WebGL included).
Shader "Hidden/DevTools/Faceted"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings vert (Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color * _Color;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 n = normalize(input.normal);
                float3 sun = normalize(float3(0.45, 0.8, 0.3));
                float diffuse = saturate(dot(n, sun));
                // Sky from above, a little bounce from below, and haze with distance
                half3 ambient = lerp(half3(0.22, 0.2, 0.18), half3(0.42, 0.47, 0.56), n.y * 0.5 + 0.5);
                half3 c = input.color.rgb * (ambient + half3(1.0, 0.95, 0.85) * diffuse * 0.85);
                float far = saturate((length(GetCameraPositionWS() - input.world) - 40.0) / 120.0);
                c = lerp(c, half3(0.08, 0.09, 0.13), far * 0.6);
                return half4(c, 1.0);
            }
            ENDHLSL
        }
    }
}
