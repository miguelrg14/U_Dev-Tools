// Flat colour lit by one directional light, a sky and ground ambient, and a soft rim, so simple shapes read
// well in small GIFs. An optional checker in world space shows motion on the floor
Shader "Hidden/DevTools/CaptureLit"
{
    Properties
    {
        _Color ("Colour", Color) = (0.7, 0.72, 0.75, 1)
        _LightDirection ("Light direction", Vector) = (0.4, 0.8, -0.45, 0)
        _Checker ("Checker strength", Range(0, 1)) = 0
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

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float4 _LightDirection;
            half _Checker;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 l = normalize(_LightDirection.xyz);
                float3 v = normalize(GetCameraPositionWS() - input.positionWS);
                float diffuse = saturate(dot(n, l));
                float3 ambient = lerp(float3(0.10, 0.09, 0.08), float3(0.20, 0.24, 0.32), n.y * 0.5 + 0.5);
                float rim = pow(1.0 - saturate(dot(n, v)), 3.0) * 0.25;

                float2 cell = floor(input.positionWS.xz * 2.0);
                float checker = fmod(abs(cell.x + cell.y), 2.0);
                half3 albedo = _Color.rgb * (1.0 - checker * _Checker);
                return half4(albedo * (ambient + 0.85 * diffuse) + rim, 1);
            }
            ENDHLSL
        }
    }
}
