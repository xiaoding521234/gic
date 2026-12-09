Shader "GIC/Battle/Landscape Props"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+8" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BattleTerrainCommon.hlsl"

            struct Attributes { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : TEXCOORD0; float3 local : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.local = v.positionOS;
                half3 c = v.color.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    c = c * (c * (c * 0.305306h + 0.682171h) + 0.012523h);
                #endif
                half3 n = TransformObjectToWorldNormal(v.normalOS);
                half sun = saturate(dot(n, GicTerrainSun) * 1.14h + 0.09h);
                half3 sky = lerp(half3(0.53h, 0.68h, 0.80h), half3(0.81h, 0.87h, 0.91h), saturate(n.y));
                o.color = c * lerp(sky, half3(1.20h, 1.16h, 1.03h), sun)
                    * lerp(half3(1, 1, 1), half3(0.38h, 0.62h, 0.82h), v.color.a);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local.xz + i.local.y * float2(0.49, -0.63);
                half brush = sin(p.x * 32.0 + sin(p.y * 67.0) * 1.2) * sin(p.y * 33.0 + p.x * 27.0);
                half detail = 1.0h + brush * (1.0h - smoothstep(0.045, 0.12, length(fwidth(p)))) * 0.085h;
                return half4(GicBattleAmbient(i.color, 1.0h) * detail, 1);
            }
            ENDHLSL
        }
    }
}
