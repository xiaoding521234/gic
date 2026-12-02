Shader "UI/CardSurfaceSheen"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Surface ("Light XY, Aspect, Width", Vector) = (0.5, 0.5, 0.667, 0.18)
        _SheenColor ("Coating Tint and Strength", Color) = (1, 0.97, 0.82, 0)
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                half opacity : COLOR;
                float2 uv : TEXCOORD0;
                #ifdef UNITY_UI_CLIP_RECT
                float4 mask : TEXCOORD1;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            float4 _Surface;
            half4 _SheenColor;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.opacity = v.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                float2 pixelSize = o.vertex.w / mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy);
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = float4(v.vertex.xy * 2 - rect.xy - rect.zw,
                    0.25 / (0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                #endif
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 aspect = float2(_Surface.z, 1);
                float2 offset = (i.uv - _Surface.xy) * aspect;
                float2 tilt = _Surface.xy - 0.5;
                float2 tangent = normalize(float2(0.84, -0.54 + tilt.y * 0.65 - tilt.x * 0.25));
                float along = dot(offset, tangent);
                float across = dot(offset, float2(-tangent.y, tangent.x)) + along * along * 0.20;

                // A soft reflection and a shorter specular lobe share the same local light position.
                float2 broad = float2(along * 2.35, across / _Surface.w);
                float wash = exp2(-3.0 * dot(broad, broad));
                float2 tight = float2((along + 0.018) * 4.0, (across - 0.010) / (_Surface.w * 0.29));
                float pearl = exp2(-2.2 * dot(tight, tight));

                // A bevel catches light only near the lit side; stencil supplies the real card silhouette.
                float radius = min(0.023, _Surface.z * 0.25);
                float2 corner = abs((i.uv - 0.5) * aspect) - (aspect * 0.5 - radius);
                float edge = length(max(corner, 0)) + min(max(corner.x, corner.y), 0) - radius;
                float rim = smoothstep(-0.027, -0.006, edge) * (1 - smoothstep(-0.004, 0.005, edge));
                rim *= wash * 0.65;

                float coolShoulder = smoothstep(-_Surface.w, 0.025, -across) * 0.35;
                half3 tint = lerp(_SheenColor.rgb, half3(0.74, 0.88, 1.0), coolShoulder);
                tint = lerp(tint, half3(1, 1, 1), pearl * 0.65 + rim * 0.32);
                half alpha = saturate(wash * 0.43 + pearl * 0.48 + rim * 0.14) * _SheenColor.a * i.opacity;
                #ifdef UNITY_UI_CLIP_RECT
                half2 clipMask = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                alpha *= clipMask.x * clipMask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001);
                #endif
                return half4(tint * alpha, alpha);
            }
            ENDCG
        }
    }
}
