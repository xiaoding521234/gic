Shader "GIC/Battle/Curved Meadow"
{
    Properties
    {
        _RootColor ("Root / leaf occlusion", Color) = (0.31, 0.46, 0.29, 1)
        _LeafColor ("Leaf green", Color) = (0.46, 0.65, 0.34, 1)
        _TipColor ("Backlit jade", Color) = (0.57, 0.74, 0.43, 1)
        _SunTipColor ("Sunlit leaf tip", Color) = (0.74, 0.80, 0.48, 1)
        _PetalColor ("Ivory petals", Color) = (0.97, 0.92, 0.76, 1)
        _LilacColor ("Lilac petals", Color) = (0.72, 0.67, 0.86, 1)
        _PollenColor ("Flower center", Color) = (0.94, 0.73, 0.32, 1)
        _Wind ("Wind amplitude", Range(0, 0.13)) = 0.088
        _WindSpeed ("Wind speed", Range(0, 4)) = 1.35
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }

        Pass
        {
            Name "Meadow Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BattleTerrainCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor, _LeafColor, _TipColor, _SunTipColor, _PetalColor, _LilacColor, _PollenColor;
                float _Wind, _WindSpeed;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float4 wind : TEXCOORD0;
                half4 tint : TEXCOORD1;
                half4 paint : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float t = _Time.y * _WindSpeed;
                float along = dot(v.wind.xy, float2(0.79, 0.61));
                float across = dot(v.wind.xy, float2(-0.61, 0.79));
                float gust = saturate(0.45 + sin(t - along * 1.38 + sin(across * 0.8) * 0.78) * 0.48);
                float flutter = sin(t * 2.7 - along * 2.3 + v.wind.w * 6.28) * 0.09;
                half detail = 1.0h - 0.5h * (step(0.002h, v.paint.a) - step(0.01h, v.paint.a));
                float bend = v.wind.z * v.wind.z * _Wind * (0.16 + gust * 0.68 + flutter) * detail;
                float3 p = v.positionOS + float3(0.87 * bend, -0.24 * bend, 0.50 * bend);
                o.positionCS = TransformObjectToHClip(p);

                half sun = saturate(dot(TransformObjectToWorldNormal(v.normalOS), GicTerrainSun) * 0.55h + 0.4h);
                half warm = saturate(v.paint.r * 0.69h + v.paint.g * 0.42h + gust * 0.12h);
                half3 tip = lerp(_TipColor.rgb, _SunTipColor.rgb, warm * (0.45h + sun * 0.55h));
                half flex = (half)v.wind.z;
                half3 reed = lerp(_RootColor.rgb, _LeafColor.rgb, smoothstep(0.0h, 0.64h, flex));
                reed = lerp(reed, tip, smoothstep(0.36h, 1.0h, flex)) * lerp(0.86h, 1.06h, sun * 0.67h + v.paint.g * 0.33h);
                reed = GicGradeGround(reed, v.tint);
                // R: shared ground field, G: blade variation, B: the same baked shade as the floor.
                half glow = smoothstep(0.20h, 0.95h, flex) * (0.25h + v.paint.g * 0.42h + sun * 0.24h + gust * 0.09h) * detail;
                half body = smoothstep(0.0h, 0.37h, flex) * (1.0h - smoothstep(0.44h, 0.93h, flex));
                half tone = 1.0h + (v.paint.g - 0.5h) * 0.21h * body * detail;
                half3 meadow = GicMeadowBase(v.paint.r) * lerp(half3(1, 1, 1), half3(1.28h, 1.18h, 0.83h), glow) * tone;
                meadow = GicGradeGround(meadow, v.tint) * GicGroundLight(GicTerrainSun.y) * GicTerrainShade(v.paint.b);
                half3 leaf = lerp(meadow, reed, step(0.01h, v.paint.a));
                half3 petal = lerp(_PetalColor.rgb, _LilacColor.rgb, step(0.64h, v.paint.a));
                petal = lerp(petal, _PollenColor.rgb, step(0.89h, v.paint.a));
                half3 reedSeed = lerp(half3(0.74h, 0.63h, 0.36h), half3(0.99h, 0.91h, 0.67h),
                    saturate(v.wind.z * 0.67h + sun * 0.37h));
                petal = lerp(petal, reedSeed, step(0.99h, v.paint.b));
                half stone = step(0.06h, v.paint.a) * (1.0h - step(0.15h, v.paint.a));
                half stoneTone = saturate(sun * 0.91h + v.paint.g * 0.16h);
                half3 granite = GicGradeGround(lerp(half3(0.48h, 0.53h, 0.56h), half3(0.85h, 0.84h, 0.77h), stoneTone), v.tint);
                o.color = lerp(lerp(leaf, petal, step(0.2h, v.paint.a)), granite, stone);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(GicBattleAmbient(i.color, 1.0h), 1); }
            ENDHLSL
        }
    }
}
