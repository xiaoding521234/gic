Shader "GIC/Battle/Exploration Fog"
{
    Properties
    {
        [MainColor] _Color ("Fog tint", Color) = (0.03, 0.055, 0.11, 0.52)
        [MainTexture] _MainTex ("Mission cloud texture", 2D) = "gray" {}
        [HideInInspector] _Mode ("Field / lid / marker", Float) = 0
        [HideInInspector] _FogTime ("Presentation time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "Exploration Fog Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Mode, _FogTime;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; half4 color : COLOR; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = v.uv;
                o.world = TransformObjectToWorld(v.positionOS).xz;
                o.color = v.color;
                return o;
            }

            float Stroke(float distance, float thickness, float aa)
            {
                return 1.0 - smoothstep(thickness - aa, thickness + aa, distance);
            }

            half4 ScanMarker(Varyings i)
            {
                float2 p = i.uv * 2.0 - 1.0;
                float aa = max(fwidth(p.x), fwidth(p.y)) * 0.65 + 0.002;
                float phase = _FogTime * 4.7 + i.color.g * 6.283185;
                float2 lens = p - float2(cos(phase), sin(phase)) * 0.20;
                float lensR = length(lens);
                float2 handleDir = float2(0.69, -0.724);
                float alongHandle = clamp(dot(lens, handleDir), 0.29, 0.59);
                float handle = Stroke(length(lens - handleDir * alongHandle), 0.055, aa);
                float rim = Stroke(abs(lensR - 0.30), 0.055, aa);
                float glass = 1.0 - smoothstep(0.17, 0.29, lensR);
                float glint = Stroke(length(lens - float2(-0.10, 0.09)), 0.042, aa) * 0.70;

                half shape = max(max(rim, handle), glint);
                half3 col = lerp(half3(0.27, 0.47, 0.54), half3(0.80, 0.90, 0.91), shape);
                return half4(col, max(shape * 0.84, glass * 0.20));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_Mode > 1.5) return ScanMarker(i);
                float thinning = smoothstep(0.05, 0.97, i.color.r);
                float cleared = 1.0 - i.color.a;
                float2 p = i.world - float2(0.23, -0.12) * (_FogTime + cleared * 1.4);
                float roll = sin(dot(p, float2(2.1, 1.34)) + sin(p.y * 1.55 + _FogTime * 0.26));
                float curl = sin(dot(p, float2(-3.7, 2.95)) + roll * 1.6);
                float strand = sin(dot(p, float2(6.8, 8.6)) + roll * 1.3 - curl * 1.2);
                float billows = saturate(0.5 + 0.25 * roll + 0.17 * curl + 0.08 * strand);
                // Narrow the cloud bands instead of only lowering the alpha of the whole chunk.
                half wisps = smoothstep(lerp(0.09, 0.65, thinning), lerp(0.72, 0.88, thinning), billows);
                float clearingFront = cleared * 1.10 - 0.16;
                half cover = i.color.a * smoothstep(clearingFront - 0.13, clearingFront + 0.13, billows);
                if (_Mode > 0.5)
                {
                    half3 detail = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                    // The underlying dark bed stays opaque until the chunk is actually unlocked.
                    half3 bed = _Color.rgb * (0.40 + 0.13 * billows) + detail * 0.065;
                    half3 cloud = _Color.rgb * (0.91 + 0.45 * billows) + detail * 0.15;
                    return half4(lerp(bed, cloud, wisps), cover);
                }
                half3 mist = _Color.rgb * (0.63 + 0.32 * billows) + half3(0.051, 0.086, 0.112) * wisps;
                return half4(mist, saturate(_Color.a * (i.color.g + 0.19 * wisps)) * cover);
            }
            ENDHLSL
        }
    }
}
