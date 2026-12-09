Shader "GIC/Battle/Painted Ground"
{
    Properties
    {
        [MainTexture] _BaseMap ("Surface color or packed paint mask", 2D) = "gray" {}
        [ToggleUI] _SourceTop ("Use source RGB for the top face", Float) = 0
        _MeadowMap ("Grass color for road shoulders", 2D) = "gray" {}
        _MeadowScale ("Grass repetitions per unit", Float) = 0.62
        _Verge ("Blend grass into the road shoulder", Range(0, 1)) = 0
        _DirtMap ("Soil color for worn tracks", 2D) = "gray" {}
        _DirtScale ("Soil repetitions per unit", Float) = 0.74
        [ToggleUI] _DirtShoulder ("Blend stones into adjacent dirt", Float) = 0
        [MainColor] _BaseColor ("Paint midtone", Color) = (0.48, 0.64, 0.36, 1)
        _ShadeColor ("Paint shadow", Color) = (0.33, 0.51, 0.32, 1)
        _SunColor ("Paint light", Color) = (0.64, 0.72, 0.42, 1)
        _JointColor ("Joints / soft brush", Color) = (0.34, 0.46, 0.27, 1)
        _MossColor ("Moss at meadow edge", Color) = (0.48, 0.60, 0.35, 1)
        _WetColor ("Wet rock and silt", Color) = (0.34, 0.47, 0.37, 1)
        _PaintScale ("Pattern repetitions per unit", Float) = 0.52
        _Macro ("Large color variations", Range(0, 1)) = 0.6
        _Joint ("Joint and fleck strength", Range(0, 1)) = 0.65
        _Fleck ("Warm paint flecks", Range(0, 1)) = 0.26
        _Moss ("Moss strength", Range(0, 1)) = 0.76
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "Terrain Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BattleTerrainCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MeadowMap);
            SAMPLER(sampler_MeadowMap);
            TEXTURE2D(_DirtMap);
            SAMPLER(sampler_DirtMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _ShadeColor, _SunColor, _JointColor, _MossColor, _WetColor;
                float _PaintScale;
                half _Macro, _Joint, _Fleck, _Moss;
                half _SourceTop, _Verge, _DirtShoulder;
                float _MeadowScale, _DirtScale;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 paint : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 paint : TEXCOORD1;
                half2 light : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                // Fixed oblique projection, continuous across all rock faces as the shoreline turns.
                float2 sideUV = float2(dot(v.positionOS.xz, float2(0.76, 0.65)), v.positionOS.y * 2.7);
                o.uv.xy = lerp(v.positionOS.xz, sideUV, saturate(v.paint.w)) * _PaintScale;
                o.uv.zw = v.positionOS.xz;
                o.paint = v.paint;
                o.light.x = GicMeadowField(v.positionOS.xz);
                o.light.y = dot(TransformObjectToWorldNormal(v.normalOS), GicTerrainSun);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 stamp = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).rgb;
                half wet = smoothstep(0.14h, 0.96h, i.paint.x);
                half slopeLight = lerp(0.72h, 1.07h, saturate(0.53h + i.light.y * 0.53h));
                half tone = saturate(stamp.r + (i.light.x - 0.52h) * _Macro);
                half3 color;
                if (_SourceTop > 0.5h)
                    color = stamp * (1.0h + (i.light.x - 0.5h) * _Macro);
                else
                {
                    color = lerp(_ShadeColor.rgb, _BaseColor.rgb, smoothstep(0.05h, 0.64h, tone));
                    color = lerp(color, _SunColor.rgb, smoothstep(0.52h, 0.98h, tone) * 0.78h);
                    color = lerp(color, _JointColor.rgb, stamp.g * _Joint);
                    color = lerp(color, _SunColor.rgb, stamp.b * _Fleck);
                    half moss = smoothstep(0.03h, 1.0h, i.paint.y * (0.55h + stamp.g * 0.56h + stamp.b * 0.4h));
                    color = lerp(color, _MossColor.rgb * (0.85h + 0.24h * tone), _Moss * moss);
                }

                if (_DirtShoulder > 0.5h)
                {
                    half3 soil = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, i.uv.zw * _DirtScale).rgb;
                    half track = saturate(-i.paint.w);
                    track = smoothstep(0.10h, 0.94h, track + (soil.r - 0.60h) * track * (1.0h - track));
                    color = lerp(color, soil * (1.0h + (i.light.x - 0.5h) * 0.19h), track);
                }
                if (_Verge > 0.0h)
                {
                    half3 grass = SAMPLE_TEXTURE2D(_MeadowMap, sampler_MeadowMap, i.uv.zw * _MeadowScale).rgb;
                    half coverage = i.paint.y;
                    half shoulder = smoothstep(0.12h, 0.94h, coverage + (grass.g - 0.58h) * coverage * (1.0h - coverage) * 2.4h);
                    color = lerp(color, grass * (1.0h + (i.light.x - 0.5h) * 0.28h), shoulder * _Verge);
                }

                if (_SourceTop > 0.5h || _DirtShoulder > 0.5h || _Verge > 0.0h)
                {
                    // The same grade on both sides makes a fully worn shoulder match its neighbor.
                    color = lerp(color, color * _WetColor.rgb, wet * 0.38h);
                    return half4(GicBattleAmbient(color, 1.0h) * (slopeLight / 1.047h) * (1.0h - i.paint.z * 0.10h), 1);
                }
                color = lerp(color, _WetColor.rgb * (0.76h + tone * 0.38h), wet * (0.31h + stamp.g * 0.19h));
                return half4(GicBattleAmbient(color, 1.0h) * slopeLight
                    * (1.0h - i.paint.z * lerp(0.09h, 0.23h, saturate(i.paint.w))), 1);
            }
            ENDHLSL
        }
    }
}
