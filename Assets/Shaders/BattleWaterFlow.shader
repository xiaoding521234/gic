// 战场水面流动 shader（B1 战场格子水面）
// 半透明 + 双层 UV 反向滚动（流动感）+ 顶点起伏波纹；水下深色底面由网格提供（不透明）
// 自包含无场景灯依赖；URP 单 Pass（多 Pass 在 URP 下只执行第一个，docs/19 实证）
Shader "GIC/Battle/WaterFlow"
{
    Properties
    {
        _MainTex ("水面贴图", 2D) = "white" {}
        _BaseColor ("水色", Color) = (0.32, 0.74, 0.82, 0.86)
        _DeepColor ("深水色", Color) = (0.10, 0.32, 0.48, 1)
        _FlowSpeed ("流动速度", Float) = 0.045
        _FlowDirA ("流向A", Vector) = (1, 0.35, 0, 0)
        _FlowDirB ("流向B", Vector) = (-0.55, -1, 0, 0)
        _LayerBStrength ("层B强度", Range(0, 1)) = 0.4
        _WaveAmplitude ("表面起伏", Float) = 0.02
        _WaveSpeed ("起伏速度", Float) = 1.9
        _Highlight ("波峰高光", Range(0, 1)) = 0.3
        _TexColorBlend ("贴图色强度", Range(0, 1)) = 0.6
        [HideInInspector] _LakeIceActive ("Ice active", Float) = 0
        [HideInInspector] _LakeIceGrid ("Ice field reciprocal size", Vector) = (1, 1, 0, 0)
        [HideInInspector] _LakeIceField ("Ice state", 2D) = "black" {}
        [HideInInspector] _LakeIcePattern ("Crystal pattern", 2D) = "gray" {}
        [HideInInspector] _IceColor ("Ice", Color) = (0.76, 0.91, 0.98, 0.73)
        [HideInInspector] _IceDeepColor ("Ice cracks", Color) = (0.29, 0.61, 0.76, 1)
    }

    SubShader
    {
        Tags
        {
            // Transparent-1=2999：整片水面单 Mesh 的透明排序按物体包围盒中心算——远端小贴片（瞄准高亮/
            // 选中标记）比湖心远时被水面后画盖过「贴片到水面下」（2026-09-26 报障实锤，docs/14 §89 第六轮）。
            // 降到标准透明件之下：一切 3000 件（贴片/立牌/箭矢）恒后画于水面；水下无其它透明物（湖床 2000 不透明）。
            "Queue"="Transparent-1"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        // UI 深度测试范式（DeckRowHighlight 同款）：房间地图预览复用本 shader 渲染水面——
        // 非渲染上下文 unity_GUIZTestMode=LEqual（与本行缺省行为一致，战斗水面零变化）；overlay UI=Always
        ZTest [unity_GUIZTestMode]

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _BaseColor;
            fixed4 _DeepColor;
            float _FlowSpeed;
            float4 _FlowDirA;
            float4 _FlowDirB;
            float _LayerBStrength;
            float _WaveAmplitude;
            float _WaveSpeed;
            float _Highlight;
            float _TexColorBlend;
            sampler2D _LakeIceField, _LakeIcePattern;
            float4 _LakeIceGrid;
            half4 _IceColor, _IceDeepColor;
            half _LakeIceActive;
            half3 GicIceField(float2 uv) { return tex2D(_LakeIceField, uv).rgb; }
            half4 GicIcePattern(float2 uv) { return tex2D(_LakeIcePattern, uv); }
            #include "BattleLakeIce.hlsl"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 grid : TEXCOORD3;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uvBase : TEXCOORD0;
                float wave : TEXCOORD1;
                float2 grid : TEXCOORD2;
                float2 metres : TEXCOORD3;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                // 表面起伏（绕 Y 旋转的格子 object.y == world.y，直接偏移安全）
                float wave = sin(_Time.y * _WaveSpeed + worldPos.x * 2.3 + worldPos.z * 1.9)
                           + 0.5 * sin(_Time.y * _WaveSpeed * 1.37 + worldPos.z * 3.1 - worldPos.x * 1.3);
                v.vertex.y += wave * _WaveAmplitude;

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uvBase = TRANSFORM_TEX(v.uv, _MainTex);
                o.wave = wave;
                o.grid = v.grid;
                o.metres = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 双层反向滚动 → 持续流动感（pattern=亮度：AI 水面贴图为蓝调，.r 通道对比不足，2026-09-27 地形批次）
                half4 layerA = tex2D(_MainTex, i.uvBase + _Time.y * _FlowSpeed * _FlowDirA.xy);
                half4 layerB = tex2D(_MainTex, i.uvBase + _Time.y * _FlowSpeed * _FlowDirB.xy);
                half lumaA = dot(layerA.rgb, half3(0.299, 0.587, 0.114));
                half lumaB = dot(layerB.rgb, half3(0.299, 0.587, 0.114));
                half pattern = lerp(lumaA, lumaB, _LayerBStrength);

                // 调色板基色 × 贴图亮度，贴图自身颜色按强度混入（贴图=原神水面截图同源配色）+ 波峰高光
                fixed3 paletteCol = _DeepColor.rgb + (_BaseColor.rgb - _DeepColor.rgb) * (0.35 + 0.65 * pattern);
                fixed3 texCol = lerp(layerA.rgb, layerB.rgb, _LayerBStrength);
                fixed3 col = lerp(paletteCol, texCol, _TexColorBlend);
                col += _Highlight * saturate(i.wave * 0.5 + 0.5) * pattern;

                fixed alpha = _BaseColor.a + pattern * 0.08;
                half4 water = half4(col, saturate(alpha));
                [branch] if (_LakeIceActive > 0.5h)
                    water = GicApplyLakeIce(water, i.grid, i.metres, 1.0h, pattern);
                return water;
            }
            ENDCG
        }
    }
}
