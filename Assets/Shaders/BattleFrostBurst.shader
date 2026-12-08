Shader "GIC/Battle/Frost Burst"
{
    Properties { [HideInInspector] _Burst ("Age, thaw", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            float4 _Burst;
            struct Attributes { float4 vertex : POSITION; float4 motion : TEXCOORD0; float2 shard : TEXCOORD1; fixed4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; fixed4 color : COLOR; half mist : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float mist = v.motion.w;
                float t = saturate((_Burst.x - v.motion.z) / (1.0 - v.motion.z));
                float pop = 1.0 - (1.0 - t) * (1.0 - t);
                float2 center = v.vertex.xy + v.motion.xy * pop * lerp(0.64, 1.08, _Burst.y);
                center.y -= (1.0 - mist) * t * t * lerp(0.19, 0.44, _Burst.y);
                float angle = t * lerp(0.55, 2.6, _Burst.y) * sign(v.motion.x);
                float2 p = float2(v.shard.x * cos(angle) - v.shard.y * sin(angle), v.shard.x * sin(angle) + v.shard.y * cos(angle));
                p *= lerp(0.93 - t * 0.66, 0.65 + t * 1.02, mist);
                o.pos = UnityObjectToClipPos(float4(center + p, v.vertex.z, 1.0));
                float alpha = smoothstep(0.0, lerp(0.12, 0.18, mist), t) * (1.0 - smoothstep(0.23, 1.0, t));
                o.color = fixed4(lerp(fixed3(0.36, 0.69, 0.93), fixed3(0.94, 0.99, 1), v.color.r), v.color.a * alpha);
                o.mist = mist;
                return o;
            }
            fixed4 Frag(Varyings i) : SV_Target
            {
                i.color.a *= lerp(1.0h, saturate(i.color.a * 2.9h), i.mist);
                return i.color;
            }
            ENDCG
        }
    }
}
