// The yard of demo 13: things, floor and sky, and the light of up to eight explosions. Lives in Resources so it is always in player builds.
Shader "Hidden/DevTools/Yard"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Rim ("Under the mouse", Float) = 0
        _Kind ("0 thing, 1 floor, 2 sky", Float) = 0
        _Sun ("Towards the sun", Vector) = (0, 1, 0, 0)
        _SunColor ("Sunlight", Color) = (1, 1, 1, 1)
        _High ("Sky above", Color) = (0.3, 0.4, 0.6, 1)
        _Low ("Sky at the horizon", Color) = (0.8, 0.6, 0.5, 1)
        _Night ("Night", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 _Color, _SunColor, _High, _Low;
            float4 _Sun, _Blasts[8], _Ages[8]; // place and radius; seconds since, and power
            float _Kind, _Night, _Rim;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                if (_Kind > 1.5) o.world += _WorldSpaceCameraPos;
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                return o;
            }

            float hash (float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            half3 sky (float3 d)
            {
                half3 c = lerp(_Low.rgb, _High.rgb, 1 - pow(1 - saturate(d.y), 2.6));
                return c + _SunColor.rgb * pow(saturate(dot(d, _Sun.xyz)), 20) * 0.3 * (1 - _Night);
            }

            // Lines every so many metres, as wide as asked and never thinner than a pixel
            float rule (float2 p, float every, float wide)
            {
                float2 q = p / every, w = fwidth(q), away = abs(frac(q - 0.5) - 0.5);
                float2 l = saturate((wide / every + w - away) / max(w, 1e-5)) * saturate(wide / every / max(w, 1e-5) + 0.25);
                return max(l.x, l.y);
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 away = _WorldSpaceCameraPos - input.world, view = normalize(away);
                if (_Kind > 1.5)
                {
                    float3 d = -view;
                    half3 c = sky(d) + _SunColor.rgb * smoothstep(0.9988, 0.9993, dot(d, _Sun.xyz)) * lerp(2.5, 1.5, _Night);
                    float3 cell = floor(d * 95);
                    float h = hash(cell + 7);
                    c += _Night * step(0.988, h) * smoothstep(0.28, 0.05, length(frac(d * 95) - 0.5)) * saturate(d.y * 5) * frac(h * 913.7) * 0.9;
                    return half4(c, 1);
                }
                float3 n = normalize(input.normal);
                half3 albedo = input.color.rgb * lerp(half3(1, 1, 1), _Color.rgb, input.color.a);
                float shine = 0.25;
                if (_Kind > 0.5)
                {
                    float far = length(input.world.xz), ring = abs(far - 12);
                    albedo = lerp(half3(0.27, 0.32, 0.33), half3(0.33, 0.385, 0.38), smoothstep(12.1, 11.9, far));
                    albedo += rule(input.world.xz, 1, 0.012) * 0.035 + rule(input.world.xz, 5, 0.03) * 0.06;
                    albedo = lerp(albedo, half3(0.8, 0.78, 0.7), smoothstep(0.1 + fwidth(far), 0.1, ring) * 0.7);
                    // The axes: x in red, z in blue
                    albedo = lerp(albedo, half3(0.75, 0.2, 0.17), smoothstep(0.05 + fwidth(input.world.z), 0.05, abs(input.world.z)) * step(0, input.world.x) * step(far, 12) * 0.8);
                    albedo = lerp(albedo, half3(0.16, 0.32, 0.75), smoothstep(0.05 + fwidth(input.world.x), 0.05, abs(input.world.x)) * step(0, input.world.z) * step(far, 12) * 0.8);
                    shine = 0.08;
                }
                float shade = 1;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                shade = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                #endif
                half3 ambient = lerp(_Low.rgb * half3(0.5, 0.5, 0.48), _High.rgb * 0.7 + _Low.rgb * 0.42, n.y * 0.5 + 0.5);
                float lit = saturate(dot(n, _Sun.xyz)) * shade;
                half3 c = albedo * (ambient + _SunColor.rgb * lit * 1.7);
                c += _SunColor.rgb * pow(saturate(dot(n, normalize(view + _Sun.xyz))), 60) * shine * lit * 2;
                c += sky(reflect(-view, n)) * shine * (0.05 + 0.95 * pow(1 - saturate(dot(n, view)), 5)) * 0.8;
                for (int i = 0; i < 8; i++)
                {
                    float age = _Ages[i].x, r = _Blasts[i].w;
                    if (r <= 0 || age > 1.6) continue;
                    float3 to = _Blasts[i].xyz - input.world;
                    float d = length(to);
                    c += albedo * half3(1, 0.52, 0.18) * _Ages[i].y * 9 * exp(-age * 5) * (0.35 + 0.65 * saturate(dot(n, to / max(d, 0.01)))) / (0.6 + d * d * 6 / r);
                    if (_Kind > 0.5)
                    {
                        float g = length(to.xz), at = r * (1 - exp(-age * 4));
                        c += half3(1, 0.62, 0.28) * exp(-pow((g - at) / 0.22, 2)) * exp(-age * 3.2) * 0.9;
                    }
                }
                c = lerp(c, half3(1, 0.85, 0.4), _Rim * (0.18 + 0.7 * pow(1 - saturate(dot(n, view)), 2)));
                c = lerp(c, sky(-view * float3(1, 0, 1)), 1 - exp(-pow(max(0, length(away) - 12) / 42, 2)));
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            float4 vert (float4 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float4 clip = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(position.xyz), TransformObjectToWorldNormal(normal), _LightDirection));
                #if UNITY_REVERSED_Z
                clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
                #else
                clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }

            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
