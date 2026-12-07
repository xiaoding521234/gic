Shader "GIC/Battle/Blend Ground"
{
    Properties
    {
        [MainTexture] _MeadowMap ("Meadow", 2D) = "white" {}
        _EarthMap ("Earth", 2D) = "white" {}
        _SandMap ("Sand / snow detail", 2D) = "gray" {}
        _FlagstoneMap ("Flagstone", 2D) = "white" {}
        _CobbleMap ("River stone / frost detail", 2D) = "gray" {}
        _MeadowScale ("Meadow repeats per metre", Float) = 0.62
        _EarthScale ("Earth repeats per metre", Float) = 0.74
        _SandScale ("Sand repeats per metre", Float) = 0.56
        _FlagstoneScale ("Flagstone repeats per metre", Float) = 0.69
        _CobbleScale ("River stone repeats per metre", Float) = 0.46
        _SandShade ("Sand shade", Color) = (0.72, 0.66, 0.47, 1)
        _SandSun ("Sand sunlight", Color) = (0.91, 0.86, 0.67, 1)
        _WetTint ("Damp shore", Color) = (0.70, 0.78, 0.75, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Blended Terrain Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BattleTerrainCommon.hlsl"

            TEXTURE2D(_MeadowMap);    SAMPLER(sampler_MeadowMap);
            TEXTURE2D(_EarthMap);     SAMPLER(sampler_EarthMap);
            TEXTURE2D(_SandMap);      SAMPLER(sampler_SandMap);
            TEXTURE2D(_FlagstoneMap); SAMPLER(sampler_FlagstoneMap);
            TEXTURE2D(_CobbleMap);    SAMPLER(sampler_CobbleMap);
            CBUFFER_START(UnityPerMaterial)
                float _MeadowScale, _EarthScale, _SandScale, _FlagstoneScale, _CobbleScale;
                half4 _SandShade, _SandSun, _WetTint;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 low : TEXCOORD1;
                half4 high : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 metres : TEXCOORD0;
                half4 low : TEXCOORD1;
                half4 high : TEXCOORD2;
                half2 light : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.metres = v.positionOS.xz;
                o.low = v.low;
                o.high = v.high;
                o.light = half2(GicMeadowField(o.metres), dot(TransformObjectToWorldNormal(v.normalOS), GicTerrainSun));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Use the same coordinates across the mesh; the brush weights never reset a layer's UVs.
                half3 meadow = SAMPLE_TEXTURE2D(_MeadowMap, sampler_MeadowMap, i.metres * _MeadowScale).rgb;
                half3 earth = SAMPLE_TEXTURE2D(_EarthMap, sampler_EarthMap, i.metres * _EarthScale).rgb;
                half3 silt = SAMPLE_TEXTURE2D(_SandMap, sampler_SandMap, i.metres * _SandScale).rgb;
                half3 flagstone = SAMPLE_TEXTURE2D(_FlagstoneMap, sampler_FlagstoneMap, i.metres * _FlagstoneScale).rgb;
                half3 cobble = SAMPLE_TEXTURE2D(_CobbleMap, sampler_CobbleMap, i.metres * _CobbleScale).rgb;

                half field = i.light.x;
                meadow *= lerp(half3(0.80h, 0.89h, 0.89h), half3(1.09h, 1.05h, 0.96h), field);
                earth = earth * lerp(0.91h, 1.05h, field) * half3(1.09h, 1.05h, 0.93h);
                half sandTone = saturate(0.28h + silt.r * 0.49h + field * 0.28h - silt.g * 0.24h);
                half3 sand = lerp(_SandShade.rgb, _SandSun.rgb, sandTone + (1.0h - sandTone) * silt.b * 0.3h);
                half3 riverstone = lerp(half3(0.45h, 0.55h, 0.54h), half3(0.82h, 0.84h, 0.77h), cobble.r);
                riverstone = lerp(riverstone, half3(0.36h, 0.43h, 0.40h), cobble.g * 0.72h);
                half3 snow = lerp(half3(0.71h, 0.82h, 0.88h), half3(0.96h, 0.98h, 1.0h), sandTone);
                half3 frost = lerp(half3(0.57h, 0.72h, 0.83h), half3(0.86h, 0.94h, 0.98h), cobble.r);
                frost = lerp(frost, half3(0.47h, 0.64h, 0.73h), cobble.g * 0.56h);

                // Fine texture breaks up only the transition, without moving its metre-scale coverage.
                half breakup = (silt.r - 0.55h) * 0.78h + (silt.g - silt.b) * 0.35h;
                half grass = i.low.x;
                half coverage = grass * (1.0h + (1.0h - grass) * breakup);
                half3 bare = earth * i.low.y + sand * i.low.z + flagstone * i.low.w
                           + riverstone * i.high.x + snow * i.high.y + frost * i.high.z;
                half3 color = meadow * coverage + bare * (1.0h - grass * breakup);
                // A shared wet-sand band crosses the actual waterline. Depth is mostly a change in the water's color.
                half wet = 1.0h - smoothstep(0.025h, 0.36h, i.high.w + (silt.r - 0.5h) * 0.065h);
                color *= lerp(half3(1.0h, 1.0h, 1.0h), _WetTint.rgb, wet * 0.71h);
                half hillLight = lerp(0.82h, 1.08h, saturate(i.light.y * 0.75h + 0.25h));
                return half4(color * hillLight, 1.0h);
            }
            ENDHLSL
        }
    }
}
