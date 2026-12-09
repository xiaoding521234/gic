Shader "GIC/Battle/Blend Ground"
{
    Properties
    {
        [MainTexture] _MeadowMap ("Meadow", 2D) = "white" {}
        _EarthMap ("Earth", 2D) = "white" {}
        _SandMap ("Sand / snow detail", 2D) = "gray" {}
        _FlagstoneMap ("Flagstone", 2D) = "white" {}
        _CobbleMap ("River stone / frost detail", 2D) = "gray" {}
        _GeologyMap ("Slate, gravel and moss brushwork", 2D) = "gray" {}
        _MeadowScale ("Meadow repeats per metre", Float) = 0.62
        _EarthScale ("Earth repeats per metre", Float) = 0.74
        _SandScale ("Sand repeats per metre", Float) = 0.56
        _FlagstoneScale ("Flagstone repeats per metre", Float) = 0.69
        _CobbleScale ("River stone repeats per metre", Float) = 0.46
        _GeologyScale ("Geology repeats per metre", Float) = 0.57
        _FlagstoneWear ("Weathered flagstone shoulders", Range(0, 1)) = 0.30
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
            TEXTURE2D(_GeologyMap);   SAMPLER(sampler_GeologyMap);
            CBUFFER_START(UnityPerMaterial)
                float _MeadowScale, _EarthScale, _SandScale, _FlagstoneScale, _CobbleScale, _GeologyScale;
                half4 _SandShade, _SandSun, _WetTint;
                half _FlagstoneWear;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 low : TEXCOORD1;
                half4 high : TEXCOORD2;
                half4 finishes : TEXCOORD3;
                half4 tint : TEXCOORD4;
                half4 landscape : TEXCOORD5;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 metres : TEXCOORD0;
                half4 low : TEXCOORD1;
                half4 high : TEXCOORD2;
                half2 light : TEXCOORD3;
                half4 finishes : TEXCOORD4;
                half4 tint : TEXCOORD5;
                half4 landscape : TEXCOORD6;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.metres = v.positionOS.xz;
                o.low = v.low;
                o.high = v.high;
                o.finishes = v.finishes;
                o.tint = v.tint;
                o.landscape = v.landscape;
                o.light = half2(GicMeadowField(o.metres), dot(TransformObjectToWorldNormal(v.normalOS), GicTerrainSun));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Use the same coordinates across the mesh; the brush weights never reset a layer's UVs.
                half3 meadowDetail = SAMPLE_TEXTURE2D(_MeadowMap, sampler_MeadowMap, i.metres * _MeadowScale).rgb;
                half3 earth = SAMPLE_TEXTURE2D(_EarthMap, sampler_EarthMap, i.metres * _EarthScale).rgb;
                half3 silt = SAMPLE_TEXTURE2D(_SandMap, sampler_SandMap, i.metres * _SandScale).rgb;
                half3 flagstone = SAMPLE_TEXTURE2D(_FlagstoneMap, sampler_FlagstoneMap, i.metres * _FlagstoneScale).rgb;
                half3 cobble = SAMPLE_TEXTURE2D(_CobbleMap, sampler_CobbleMap, i.metres * _CobbleScale).rgb;
                half4 geology = SAMPLE_TEXTURE2D(_GeologyMap, sampler_GeologyMap, i.metres * _GeologyScale);

                half field = i.light.x;
                // Keep the painted blade detail but let the large color patches flow through the real blades.
                half textureGain = 1.0h + clamp((dot(meadowDetail, half3(0.2126h, 0.7152h, 0.0722h)) - 0.465h) * 0.88h, -0.12h, 0.12h);
                half3 meadow = GicMeadowBase(field) * textureGain;
                earth = earth * lerp(0.91h, 1.05h, field) * half3(1.09h, 1.05h, 0.93h);
                half sandTone = saturate(0.28h + silt.r * 0.49h + field * 0.28h - silt.g * 0.24h);
                half3 sand = lerp(_SandShade.rgb, _SandSun.rgb, sandTone + (1.0h - sandTone) * silt.b * 0.3h);
                half worn = smoothstep(0.33h, 0.77h, geology.a * 0.69h + field * 0.47h) * _FlagstoneWear;
                flagstone = lerp(flagstone, lerp(sand, meadow, 0.48h + 0.35h * geology.b), worn);
                half3 riverstone = lerp(half3(0.45h, 0.55h, 0.54h), half3(0.82h, 0.84h, 0.77h), cobble.r);
                riverstone = lerp(riverstone, half3(0.36h, 0.43h, 0.40h), cobble.g * 0.72h);
                half3 snow = lerp(half3(0.71h, 0.82h, 0.88h), half3(0.96h, 0.98h, 1.0h), sandTone);
                half3 frost = lerp(half3(0.57h, 0.72h, 0.83h), half3(0.86h, 0.94h, 0.98h), cobble.r);
                frost = lerp(frost, half3(0.47h, 0.64h, 0.73h), cobble.g * 0.56h);

                half rockTone = saturate(geology.r + (field - 0.5h) * 0.22h);
                half3 granite = lerp(half3(0.40h, 0.48h, 0.53h), half3(0.79h, 0.80h, 0.75h), rockTone);
                granite *= 1.0h - geology.g * 0.26h;
                half3 shingle = lerp(sand * half3(0.85h, 0.83h, 0.80h),
                    lerp(half3(0.42h, 0.49h, 0.49h), half3(0.79h, 0.78h, 0.70h), geology.b), smoothstep(0.07h, 0.40h, geology.b) * 0.84h);
                half3 moss = lerp(granite, lerp(half3(0.31h, 0.45h, 0.27h), half3(0.55h, 0.66h, 0.34h), rockTone),
                    smoothstep(0.14h, 0.69h, geology.a) * 0.91h);
                half3 dryMeadow = lerp(meadow * half3(1.17h, 0.99h, 0.72h), sand * half3(0.96h, 0.96h, 0.79h),
                    0.13h + geology.a * 0.32h);

                // Fine texture breaks up only the transition, without moving its metre-scale coverage.
                half breakup = (silt.r - 0.55h) * 0.78h + (silt.g - silt.b) * 0.35h;
                half grass = i.low.x;
                half coverage = grass * (1.0h + (1.0h - grass) * breakup);
                half3 bare = earth * i.low.y + sand * i.low.z + flagstone * i.low.w
                           + riverstone * i.high.x + snow * i.high.y + frost * i.high.z
                           + granite * i.finishes.x + shingle * i.finishes.y + moss * i.finishes.z + dryMeadow * i.finishes.w;
                half3 color = meadow * coverage + bare * (1.0h - grass * breakup);
                color = GicGradeGround(color, i.tint);
                half trail = smoothstep(0.16h, 0.88h, i.landscape.y + (geology.b - 0.23h) * i.landscape.y * 0.53h);
                color = lerp(color, lerp(sand, earth, 0.28h), trail * 0.85h);
                half3 cliff = lerp(granite, half3(0.31h, 0.44h, 0.58h), saturate(0.68h - i.light.y) * 0.73h);
                color = lerp(color, cliff, saturate(i.landscape.x * (0.85h + geology.b * 0.37h)));
                // A shared wet-sand band crosses the actual waterline. Depth is mostly a change in the water's color.
                half wet = 1.0h - smoothstep(0.025h, 0.36h, i.high.w + (silt.r - 0.5h) * 0.065h);
                color *= lerp(half3(1.0h, 1.0h, 1.0h), _WetTint.rgb, wet * 0.71h);
                half bed = smoothstep(0.012h, 0.67h, i.landscape.w);
                half3 submergedSand = sand * lerp(half3(0.77h, 1.00h, 0.92h), half3(0.34h, 0.82h, 0.81h),
                    smoothstep(0.03h, 0.83h, -i.high.w));
                submergedSand *= 0.93h + 0.18h * silt.b - 0.12h * silt.g;
                color = lerp(color, submergedSand, bed);
                return half4(GicBattleAmbient(color, 1.0h) * GicGroundLight(i.light.y) * GicTerrainShade(i.landscape.z), 1.0h);
            }
            ENDHLSL
        }
    }
}
