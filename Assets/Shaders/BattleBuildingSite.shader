Shader "GIC/Battle/Building Site"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct Attributes { float4 vertex : POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv.xy;
                half4 color = i.color;
                if (i.uv.z < 0.5)
                {
                    // Several soft lobes keep the dust from reading as a perfectly round smoke sprite.
                    float d = dot(p, p);
                    float lobes = sin(9.0 * p.x + i.uv.w) * sin(7.0 * p.y - i.uv.w * 1.7);
                    color.a *= (1.0 - smoothstep(0.025, 0.99, d)) * (0.76 + lobes * 0.23);
                    color.rgb *= 0.87 + 0.13 * saturate(p.y + 0.4);
                }
                else if (i.uv.z < 1.5)
                {
                    // Uneven mineral/wood chips, with a lit bevel and a darker underside.
                    float d = max(abs(p.x + p.y * 0.24), max(abs(p.y - p.x * 0.18), abs(p.x - p.y) * 0.67));
                    color.a *= 1.0 - smoothstep(0.71, 0.84, d);
                    color.rgb *= p.y > p.x * 0.3 ? 1.09 : 0.59;
                }
                else if (i.uv.z < 2.5)
                {
                    float d = abs(p.x) + abs(p.y);
                    color.a *= 1.0 - smoothstep(0.09, 0.95, d);
                    color.rgb = lerp(color.rgb, half3(1.0, 0.97, 0.78), 1.0 - smoothstep(0.1, 0.5, d));
                }
                else if (i.uv.z > 3.5)
                {
                    // Broken brass survey marks rather than a filled selection disc.
                    float radius = length(p);
                    float angle = atan2(p.y, p.x);
                    float outer = (1.0 - smoothstep(0.009, 0.024, abs(radius - 0.82))) * step(0.16, abs(cos(angle * 4.0)));
                    float inner = (1.0 - smoothstep(0.006, 0.017, abs(radius - 0.72))) * step(0.78, abs(cos(angle * 4.0)));
                    color.a *= max(outer, inner * 0.68);
                }
                return color;
            }
            ENDCG
        }
    }
}
