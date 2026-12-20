// Text from a glyph atlas. _Mode 0 reads it as a signed distance field (0.5 = the edge) and cuts it with a
// smoothstep one screen pixel wide, so edges stay sharp at any zoom. _Mode 1 reads plain coverage, for comparison.
Shader "Hidden/DevTools/SdfText"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "black" {}
        _Mode ("Mode", Float) = 0
        _Weight ("Weight", Float) = 0
        _Outline ("Outline", Float) = 0
        _OutlineColor ("Outline colour", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float _Mode, _Weight, _Outline;
            half4 _OutlineColor;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                float d = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).r;
                if (_Mode > 0.5) return half4(input.color.rgb, input.color.a * d);

                // How much d changes across one screen pixel: the width of the anti-aliased edge
                float w = max(fwidth(d) * 0.7, 1e-4);
                float edge = 0.5 - _Weight;
                float fill = smoothstep(edge - w, edge + w, d);
                float outer = edge - _Outline;
                float shape = smoothstep(outer - w, outer + w, d);
                half3 rgb = _Outline > 0 ? lerp(_OutlineColor.rgb, input.color.rgb, fill) : input.color.rgb;
                return half4(rgb, input.color.a * (_Outline > 0 ? shape : fill));
            }
            ENDHLSL
        }
    }
}
