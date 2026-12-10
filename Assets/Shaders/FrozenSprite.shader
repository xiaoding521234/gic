// 静态立牌共享材质：战斗用带留边的 quad（图集子矩形、色调、霜化、描边由 MPB 指定）。
// 保留普通 SpriteRenderer 的顶点色/原始 UV 模式供霜化测试材质使用。
// GraphicsSettings Always Included；Cull Off 保留负 X 朝向镜像。
Shader "GIC/Battle/FrozenSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _SpriteUvRect ("Sprite UV Rect", Vector) = (0, 0, 1, 1)
        [HideInInspector] _FrostEvent ("Frozen flash and breakup", Vector) = (0, 0, 0, 0)
        _FrozenAmount ("结冰进度", Range(0, 1)) = 0
        _FreezeFootY ("脚部世界Y", Float) = 0
        _FreezeTopY ("头顶世界Y", Float) = 1
        _FrostDeepColor ("暗部霜色", Color) = (0.58, 0.68, 0.76, 1)
        _FrostBrightColor ("霜白", Color) = (0.85, 0.95, 1.00, 1)
        _FrostDesat ("去饱和强度", Range(0, 1)) = 0.8
        _FrostLift ("霜化提亮", Range(0, 0.5)) = 0.3
        _FrostPatchStrength ("白霜斑强度", Range(0, 1)) = 0.55
        _MistColor ("冰雾色", Color) = (0.71, 0.83, 0.95, 1)
        _MistAlpha ("冰雾浓度", Range(0, 1)) = 0.3
        _MistHeight ("冰雾高度占比", Range(0.05, 1)) = 0.3
        _FrostAlpha ("冰体不透明度", Range(0.05, 1)) = 0.78
        _FrostFringeAlpha ("轮廓外冰缘不透明度", Range(0, 1)) = 0.38

        _PaperdollWidths ("立牌边缘宽度", Vector) = (0, 0, 0, 0)
        _PaperdollUvPerHeight ("轮廓采样比例", Vector) = (0, 0, 0, 0)
        _InkOutlineColor ("立牌内墨线", Color) = (0.075, 0.071, 0.089, 1)
        _PaperOutlineColor ("立牌外纸边", Color) = (1, 0.99, 0.966, 1)
        [HideInInspector] _BuildingSurface ("Construction, damage and repair", Vector) = (1, 0, 0, 0)
        [HideInInspector] _BuildingSpriteCanvas ("SpriteRenderer canvas", Vector) = (0, 0, 0, 0)
        _BuildingCornerMask ("建筑缺角掩码", Vector) = (0, 0, 0, 0)
        _BuildingCornerSize ("建筑缺角尺寸", Float) = 0.22
        _BuildingFragmentMode ("建筑碎片模式", Float) = 0
        [PerRendererData] _BuildingEmissionMap ("Building emission", 2D) = "black" {}
        [HideInInspector] _BuildingLampPower ("Building lamp power", Range(0, 1)) = 0
        [HideInInspector] _BuildingLayered ("Articulated building batch", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "FrozenFrost.cginc"
            #include "PaperdollOutline.cginc"
            #include "BuildingPaperdoll.cginc"
            #include "BattleDaylight.hlsl"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _SpriteUvRect;
            fixed4 _Color;
            float4 _BuildingSpriteCanvas;
            sampler2D _BuildingEmissionMap;
            half _BuildingLampPower;
            half _BuildingLayered;

            half4 SampleSprite(float2 uv)
            {
                if (_PaperdollUvPerHeight.y <= 0.0) return tex2D(_MainTex, uv);
                float2 h = 0.5 * abs(_MainTex_TexelSize.xy);
                float2 atlasUv = _SpriteUvRect.xy + uv * _SpriteUvRect.zw;
                half4 c = tex2D(_MainTex, clamp(atlasUv, _SpriteUvRect.xy + h, _SpriteUvRect.xy + _SpriteUvRect.zw - h));
                c.a *= PaperdollInCanvas(uv);
                return c;
            }

            half PaperdollShape(float2 uv) { return SampleSprite(uv).a * BuildingNeighborMask(uv); }

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 part : TEXCOORD1; // local UV, lamp intensity, damage
                fixed4 color : COLOR; // SpriteRenderer 把 renderer.color 烘进 mesh 顶点色
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR0;
                float3 worldPos : TEXCOORD1;
                float2 buildUv : TEXCOORD2;
                float4 part : TEXCOORD3;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = PaperdollCanvasUv(v.uv);
                o.color = _BuildingFragmentMode > 0.5 ? _Color * v.color : (_PaperdollUvPerHeight.y > 0.0 ? _Color : v.color);
                o.part = v.part;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.buildUv = _BuildingSpriteCanvas.z > 0.0
                    ? (v.vertex.xy - _BuildingSpriteCanvas.xy) * _BuildingSpriteCanvas.zw : o.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                [branch] if (_BuildingLayered > 0.5h)
                {
                    if (i.part.w < 0.0) return half4(GicBattleAmbient(i.color.rgb, 0.72h), i.color.a);
                    half4 paint = tex2D(_MainTex, i.uv);
                    paint.rgb *= i.color.rgb;
                    [branch] if (i.part.w > 0.004 && paint.a > 0.02h)
                    {
                        float2 p = i.part.xy;
                        float y = 1.0 - p.y;
                        float edge = p.x - 0.46 - y * 0.29 + abs(frac(y * 5.4 + 0.31) - 0.5) * 0.085;
                        float depth = i.part.w * 1.78 - y;
                        float split = (1.0 - smoothstep(0.004, 0.028, abs(edge))) * smoothstep(-0.07, 0.08, depth);
                        float fork = (1.0 - smoothstep(0.006, 0.020, abs(edge + (y - 0.31) * 0.82)))
                            * smoothstep(0.28, 0.40, y) * smoothstep(-0.16, 0.09, depth - 0.19);
                        paint.rgb *= 1.0h - 0.62h * max(split, fork * 0.73) * smoothstep(0.03, 0.21, i.part.w);
                        paint.rgb += half3(0.17, 0.12, 0.075) * (1.0 - smoothstep(0.006, 0.020, abs(edge - 0.027))) * split;
                        // Knock away just the edge of a constructed surface, not a corner of the entire drawing.
                        if (i.part.w > 0.38 && p.x + (1.0 - p.y) * 1.46 < (i.part.w - 0.37) * 0.34) discard;
                    }
                    paint.rgb = GicBattleAmbient(paint.rgb, 0.84h);
                    [branch] if (i.part.z > 0.002 && paint.a > 0.006h)
                        paint.rgb += tex2D(_BuildingEmissionMap, i.uv).rgb * i.part.z * 0.94h;
                    paint.a *= i.color.a;
                    return paint;
                }
                BuildingClip(i.buildUv);
                half4 c = SampleSprite(i.uv);
                half shapeAlpha = c.a;
                c.rgb *= i.color.rgb;
                BuildingFinishSurface(c.rgb, i.buildUv, shapeAlpha);
                c.rgb = GicBattleAmbient(c.rgb, 0.84h);
                [branch] if (_BuildingLampPower > 0.0h && shapeAlpha > 0.003h && _BuildingFragmentMode <= 0.5)
                    c.rgb += tex2D(_BuildingEmissionMap, saturate(i.buildUv)).rgb * _BuildingLampPower * 0.94h;

                [branch] if (_FrozenAmount > 0.0)
                {
                    float2 o = abs(_MainTex_TexelSize.xy) * 4.0 / _SpriteUvRect.zw;
                    half neighbor = max(PaperdollPair(i.uv, float2(o.x, 0.0)), PaperdollPair(i.uv, float2(0.0, o.y)));
                    float aspect = _PaperdollUvPerHeight.x > 0.0 ? clamp(1.0 / _PaperdollUvPerHeight.x, 0.28, 1.6) : 0.62;
                    FrostApply(c, i.worldPos.y, i.uv, aspect, shapeAlpha, neighbor);
                }

                if (_BuildingFragmentMode <= 0.5) PaperdollApplyOutline(c, i.uv, shapeAlpha);
                c.a *= i.color.a;
                return c;
            }
            ENDCG
        }
    }
}
