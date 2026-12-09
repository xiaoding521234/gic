Shader "GIC/Battle/Painted Lake"
{
    Properties
    {
        [MainTexture] _BaseMap ("Caustic, glint, flow, ice crack", 2D) = "gray" {}
        _ShallowColor ("Shoal", Color) = (0.44, 0.76, 0.67, 0.65)
        _MidColor ("Lake turquoise", Color) = (0.22, 0.58, 0.64, 0.87)
        _DeepColor ("Lake blue", Color) = (0.15, 0.36, 0.54, 0.97)
        _SwampColor ("Marsh tint", Color) = (0.33, 0.52, 0.43, 1)
        _FoamColor ("Foam and sun glints", Color) = (0.86, 0.96, 0.92, 1)
        _SkyZenith ("Reflected blue sky", Color) = (0.31, 0.62, 0.86, 1)
        _SkyHorizon ("Reflected horizon and cloud", Color) = (0.82, 0.91, 0.98, 1)
        _IceColor ("Ice", Color) = (0.78, 0.90, 0.96, 0.78)
        _IceDeepColor ("Ice cracks", Color) = (0.30, 0.44, 0.55, 1)
        _FlowSpeed ("Surface current", Float) = 0.07
        _WaveSpeed ("Wave speed", Float) = 1.55
        _WaveAmplitude ("Wave amplitude", Float) = 0.02
        _Highlight ("Glint intensity", Range(0, 1)) = 0.40
        _Reflection ("Sky reflection", Range(0, 1)) = 0.55
        _Caustics ("Shallow-water light", Range(0, 1)) = 0.62
        _Foam ("Shore foam", Range(0, 1)) = 0.64
        _WaterClarity ("Water clarity", Range(0, 1)) = 0.68
        [HideInInspector] _LakeIceActive ("Ice active", Float) = 0
        [HideInInspector] _LakeIceGrid ("Ice field reciprocal size", Vector) = (1, 1, 0, 0)
        [HideInInspector] _LakeIceField ("Ice state", 2D) = "black" {}
        [HideInInspector] _LakeIcePattern ("Crystal pattern", 2D) = "gray" {}
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-1" }
        ZWrite Off
        ZTest LEqual
        Cull Back
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "Lake Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BattleTerrainCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_LakeIceField); SAMPLER(sampler_LakeIceField);
            TEXTURE2D(_LakeIcePattern); SAMPLER(sampler_LakeIcePattern);
            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _MidColor, _DeepColor, _SwampColor, _FoamColor;
                half4 _SkyZenith, _SkyHorizon, _IceColor, _IceDeepColor;
                float _FlowSpeed, _WaveSpeed, _WaveAmplitude;
                half _Highlight, _Reflection, _Caustics, _Foam, _LakeIceActive, _WaterClarity;
                float4 _LakeIceGrid;
            CBUFFER_END

            half3 GicIceField(float2 uv) { return SAMPLE_TEXTURE2D(_LakeIceField, sampler_LakeIceField, uv).rgb; }
            half4 GicIcePattern(float2 uv) { return SAMPLE_TEXTURE2D(_LakeIcePattern, sampler_LakeIcePattern, uv); }
            #include "BattleLakeIce.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 paint : TEXCOORD1;
                half4 tint : TEXCOORD2;
                float2 grid : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 paint : TEXCOORD1;
                half3 normal : TEXCOORD2;
                float3 viewDir : TEXCOORD3;
                half4 tint : TEXCOORD4;
                float2 grid : TEXCOORD5;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float t = _Time.y * _WaveSpeed;
                float a = t + dot(v.uv, float2(2.3, 1.9));
                float b = t * 1.37 + dot(v.uv, float2(-1.3, 3.1));
                // Ground and water share the shoreline vertices. Fade displacement to zero there.
                // Keep the optical waves moving on the shoal even where the mesh stops moving.
                float shoreFade = smoothstep(0.0, 0.62, v.paint.x);
                float wave = (sin(a) + 0.5 * sin(b)) * _WaveAmplitude;
                float3 p = v.positionOS + float3(0, wave * shoreFade, 0);
                float2 grad = (float2(2.3, 1.9) * cos(a) + float2(-0.65, 1.55) * cos(b))
                    * _WaveAmplitude * lerp(0.30, 1.0, shoreFade);
                o.positionCS = TransformObjectToHClip(p);
                o.uv = v.uv;
                o.paint = v.paint;
                o.tint = v.tint;
                o.grid = v.grid;
                o.normal = TransformObjectToWorldNormal(float3(-grad.x, 1, -grad.y));
                o.viewDir = GetWorldSpaceViewDir(TransformObjectToWorld(p));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float current = _Time.y * _FlowSpeed;
                half metres = i.paint.w;
                half3 view = normalize(i.viewDir);
                float2 apparentBed = i.uv - view.xz * metres * (0.42 / max(0.45h, view.y));
                float2 uvA = apparentBed * 0.44 + current * float2(0.47, 0.24);
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvA);
                float bend = (a.b - 0.5) * 0.058;
                float2 uvB = float2(i.uv.x * 0.22 - i.uv.y * 0.11, i.uv.x * 0.09 + i.uv.y * 0.34)
                    + current * float2(-0.26, 0.36) + bend * float2(-0.72, 1.0);
                half4 b = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvB);
                half shore = i.paint.x;
                half depth = saturate(metres * 1.20h + smoothstep(0.06h, 0.85h, shore) * (b.b - 0.5h) * 0.068h);
                half marsh = i.paint.y;
                half4 water = lerp(_ShallowColor, _MidColor, smoothstep(0.03h, 0.50h, depth));
                water = lerp(water, _DeepColor, smoothstep(0.49h, 1.0h, depth));
                water.rgb = lerp(water.rgb, _SwampColor.rgb, marsh * 0.70h);
                water.rgb = GicGradeGround(water.rgb, i.tint);
                water.rgb *= (0.96h + a.b * 0.05h + b.b * 0.06h)
                    * lerp(half3(1, 1, 1), half3(0.52h, 0.75h, 0.82h), i.paint.z);
                water.a *= lerp(1.10h, lerp(0.55h, 0.91h, depth), _WaterClarity * (1.0h - marsh * 0.65h));

                // Two samples of one packed texture drive the water. No opaque/depth copy or reflection camera.
                half shoal = smoothstep(0.018h, 0.15h, shore) * (1.0h - smoothstep(0.25h, 1.00h, depth));
                half caustic = max(a.r * (0.48h + b.r * 0.52h), b.r * (0.38h + a.b * 0.54h));
                half causticLight = smoothstep(0.16h, 0.68h, caustic) * shoal * (1.0h - 0.57h * marsh) * _Caustics;
                water.rgb += causticLight * _FoamColor.rgb * half3(0.23h, 0.35h, 0.29h);
                water.a += causticLight * 0.058h;

                half3 normal = normalize(i.normal + half3(a.b - b.b, 0.0h, a.b + b.b - 1.0h) * 0.14h);
                half3 reflected = reflect(-view, normal);
                half grazing = 1.0h - saturate(dot(normal, view));
                half fresnel = grazing * grazing; fresnel *= fresnel;
                half horizon = 1.0h - smoothstep(0.37h, 0.96h, reflected.y);
                half clouds = smoothstep(0.43h, 0.76h, b.b * 0.73h + a.b * 0.27h);
                half3 sky = lerp(_SkyZenith.rgb, _SkyHorizon.rgb, saturate(horizon * 0.57h + clouds * 0.44h));
                half mirror = (0.05h + clouds * 0.16h + 0.70h * fresnel) * _Reflection * (0.70h + depth * 0.30h);
                water.rgb = lerp(water.rgb, sky, mirror);

                half sunward = saturate(dot(reflected, GicTerrainSun));
                half ripple = max(a.g * (0.38h + b.b * 0.62h), b.g * (0.40h + a.b * 0.48h));
                half silver = smoothstep(0.17h, 0.72h, ripple);
                half glint = silver * (0.15h + clouds * 0.15h + smoothstep(0.46h, 0.96h, sunward) * 0.55h);
                water.rgb = lerp(water.rgb, lerp(_SkyHorizon.rgb, _FoamColor.rgb, glint),
                    glint * _Highlight * (1.0h - marsh * 0.6h));

                // Break the shoreline into a narrow intermittent crest and a softer wash, not a white grid border.
                half front = 0.052h + 0.114h * (a.b * b.b);
                half aa = max(0.009h, fwidth(shore) * 0.75h);
                half crest = 1.0h - smoothstep(0.010h, 0.037h + aa, abs(shore - front));
                crest *= smoothstep(0.28h, 0.68h, b.b * 0.86h + a.g * 0.47h);
                half wash = (1.0h - smoothstep(0.025h, 0.086h + aa, abs(shore - front - 0.135h)))
                    * smoothstep(0.27h, 0.63h, a.b * b.b + a.g * 0.42h);
                half foam = (crest * 0.75h + wash * 0.21h) * _Foam * (1.0h - marsh * 0.55h);
                water.rgb = lerp(water.rgb, _FoamColor.rgb, saturate(foam));
                // Let the sand show through the film at the waterline. No abrupt alpha/rock-wall seam.
                half wetEdge = smoothstep(0.0h, 0.115h, shore);
                water.a = saturate(water.a + foam * 0.30h + mirror * 0.23h) * wetEdge;
                [branch] if (_LakeIceActive > 0.5h)
                    water = GicApplyLakeIce(water, i.grid, i.uv, smoothstep(0.005h, 0.047h, shore), glint);
                water.rgb = GicBattleAmbient(water.rgb, 1.0h);
                return water;
            }
            ENDHLSL
        }
    }
}
