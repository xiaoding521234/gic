Shader "GIC/Battle/Skill Line Warning"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 0.2, 0.1, 1)
        _Metrics ("Length / Half Width / Border Pixels / Unused", Vector) = (6, 0.5, 2, 0)
        _Timing ("Charge / Urgency / Pulse / Active", Vector) = (0, 0, 0, 0)
        _Style ("Fill / Border / Dashed / Unused", Vector) = (0.22, 0.86, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Metrics;
                float4 _Timing;
                float4 _Style;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                half4 weights : COLOR;
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half2 weights : TEXCOORD1;
            };
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                output.weights = input.weights.rg;
                return output;
            }
            half4 Over(half4 under, half3 tint, half alpha)
            {
                alpha = saturate(alpha);
                return half4(tint * alpha, alpha) + under * (1.0h - alpha);
            }
            half4 frag(Varyings input) : SV_Target
            {
                float along = input.uv.x;
                float across = abs(input.uv.y);
                float endDistance = min(along, _Metrics.x - along);
                float sideDistance = _Metrics.y - across;
                float inside = min(endDistance, sideDistance);
                float pixel = max(fwidth(inside), 0.0001);
                float borderWidth = _Metrics.z * pixel;
                half border = 1.0 - smoothstep(borderWidth, borderWidth + pixel, inside);
                float edgeRun = endDistance < sideDistance ? input.uv.y + _Metrics.y : along;
                half dash = lerp(1.0h, step(0.32, frac(edgeRun / 0.28)), _Style.z);
                half corner = (1.0 - smoothstep(0.12, 0.19, endDistance))
                    * (1.0 - smoothstep(borderWidth * 1.5, borderWidth * 1.5 + pixel, sideDistance));
                corner = max(corner, (1.0 - smoothstep(0.11, 0.18, sideDistance))
                    * (1.0 - smoothstep(borderWidth * 1.5, borderWidth * 1.5 + pixel, endDistance)));

                float fillEdge = _Metrics.y * (1.0 - _Timing.x);
                float fillPixel = max(fwidth(input.uv.y), 0.0001);
                half fill = lerp(smoothstep(fillEdge - fillPixel, fillEdge + fillPixel, across), 1.0h, _Timing.w);
                half fillAlpha = (0.04h + fill * _Style.x + _Timing.z * 0.055h) * input.weights.x;
                half4 color = half4(_Tint.rgb * fillAlpha, fillAlpha);
                half contrast = (1.0 - smoothstep(borderWidth + pixel, borderWidth + pixel * 2.0, inside)) * dash;
                color = Over(color, half3(0.04h, 0.025h, 0.015h), contrast * 0.32h * input.weights.y);
                half3 edgeColor = lerp(_Tint.rgb, half3(1.0h, 0.86h, 0.62h), _Timing.y * 0.25h + _Timing.z * 0.18h);
                color = Over(color, edgeColor, max(border * dash, corner) * _Style.y * input.weights.y);

                return color;
            }
            ENDHLSL
        }
    }
}
