// The stage of demo 12: an island, the sea and the sky, at any hour. Lives in Resources so it is always in player builds.
Shader "Hidden/DevTools/Stage"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Kind ("0 solid, 1 sea, 2 sky", Float) = 0
        _Glow ("Light of its own", Float) = 0
        _Sun ("Towards the sun", Vector) = (0, 1, 0, 0)
        _SunColor ("Sunlight", Color) = (1, 1, 1, 1)
        _High ("Sky above", Color) = (0.3, 0.4, 0.6, 1)
        _Low ("Sky at the horizon", Color) = (0.8, 0.6, 0.5, 1)
        _Night ("Night", Float) = 0
        _Moment ("Seconds", Float) = 0
        _LampAt ("Lamp", Vector) = (0, 0, 0, 0)
        _Lamp ("Lamp light", Float) = 0
        _BoatAt ("Lantern of the boat", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Color, _SunColor, _High, _Low;
        float4 _Sun, _LampAt, _BoatAt;
        float _Kind, _Glow, _Night, _Moment, _Lamp;
        CBUFFER_END

        float waves (float2 p, float t)
        {
            return 0.16 * sin(p.x * 0.55 + t * 1.1) + 0.12 * sin(p.y * 0.7 - t * 0.9 + p.x * 0.2) + 0.07 * sin(dot(p, float2(1.3, -0.9)) + t * 1.7);
        }
        ENDHLSL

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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; half4 color : COLOR; };

            Varyings vert (Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                if (_Kind > 0.5 && _Kind < 1.5) o.world.y += waves(o.world.xz, _Moment);
                if (_Kind > 1.5) o.world += _WorldSpaceCameraPos;
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.color = half4(input.color.rgb * _Color.rgb, input.color.a);
                return o;
            }

            float hash (float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            half3 sky (float3 d)
            {
                float up = saturate(d.y), toward = saturate(dot(normalize(d.xz + 1e-5), normalize(_Sun.xz + 1e-5)) * 0.5 + 0.5);
                half3 c = lerp(_Low.rgb * lerp(0.62, 1.15, toward * toward), _High.rgb, 1 - pow(1 - up, 2.6));
                return c + _SunColor.rgb * pow(saturate(dot(d, _Sun.xyz)), 24) * 0.35 * step(-0.2, _Sun.y);
            }

            half4 frag (Varyings input) : SV_Target
            {
                float3 away = _WorldSpaceCameraPos - input.world, view = normalize(away);
                if (_Kind > 1.5)
                {
                    float3 d = -view;
                    half3 c = sky(d);
                    c += _SunColor.rgb * smoothstep(0.9993, 0.9996, dot(d, _Sun.xyz)) * 3;
                    float3 cell = floor(d * 95), at = frac(d * 95) - 0.5;
                    float h = hash(cell + 7);
                    c += _Night * step(0.988, h) * smoothstep(0.28, 0.05, length(at)) * saturate(d.y * 5) * frac(h * 913.7) * 0.9;
                    float3 moon = normalize(float3(0.62, 0.34, 0.7));
                    c += _Night * (half3(0.9, 0.93, 1) * smoothstep(0.99925, 0.9995, dot(d, moon)) * step(dot(d, normalize(moon + float3(-0.012, 0.012, 0))), 0.99955) + half3(0.2, 0.24, 0.35) * pow(saturate(dot(d, moon)), 60) * 0.4);
                    return half4(c, 1);
                }
                float3 n = normalize(input.normal);
                half3 albedo = input.color.rgb;
                float shade = 1;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                shade = MainLightRealtimeShadow(TransformWorldToShadowCoord(input.world));
                #endif
                half3 c;
                if (_Kind > 0.5)
                {
                    // Flat facets, like the rest
                    n = normalize(cross(ddy(input.world), ddx(input.world)));
                    if (n.y < 0) n = -n;
                    n = normalize(lerp(n, float3(0, 1, 0), saturate(length(away) / 260)));
                    float edge = 0.03 + 0.97 * pow(1 - saturate(dot(n, view)), 5);
                    float3 r = reflect(-view, n); r.y = abs(r.y);
                    c = lerp(half3(0.02, 0.07, 0.09) * (0.35 + _High.rgb * 1.5), sky(r), saturate(edge));
                    c += _SunColor.rgb * pow(saturate(dot(r, _Sun.xyz)), 180) * 1.4 * shade;
                    // Foam where the shore is
                    float shore = length(input.world.xz - float2(1, 1)) - 17.4 + sin(atan2(input.world.z - 1, input.world.x - 1) * 5) * 1.3;
                    c += smoothstep(1.4, 0, abs(shore - 0.7 * sin(_Moment * 0.8))) * 0.16 * (_High.rgb + _SunColor.rgb * 0.5);
                }
                else
                {
                    half3 ambient = lerp(_Low.rgb * 0.3, _High.rgb * 0.75 + _Low.rgb * 0.25, n.y * 0.5 + 0.5);
                    c = albedo * (ambient + _SunColor.rgb * saturate(dot(n, _Sun.xyz)) * shade * 1.25);
                }
                float3 toLamp = _LampAt.xyz - input.world, toBoat = _BoatAt.xyz - input.world;
                half3 warm = half3(1, 0.72, 0.36);
                c += (_Kind > 0.5 ? half3(0.05, 0.05, 0.05) : albedo) * warm * (_Lamp * 26 * (0.3 + 0.7 * saturate(dot(n, normalize(toLamp)))) / (6 + dot(toLamp, toLamp)) + _Night * _BoatAt.w * 5 * (0.3 + 0.7 * saturate(dot(n, normalize(toBoat)))) / (1.5 + dot(toBoat, toBoat)));
                c += (1 - input.color.a) * albedo * _Glow;
                c = lerp(c, sky(-view * float3(1, 0.2, 1)), 1 - exp(-pow(length(away) / 190, 2)));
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
