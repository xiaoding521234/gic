#ifndef GIC_PAPERDOLL_OUTLINE_INCLUDED
#define GIC_PAPERDOLL_OUTLINE_INCLUDED

float4 _PaperdollWidths;      // XYZ: ink, paper, and reserved padding, in standee heights.
float4 _PaperdollUvPerHeight; // XY: one standee height expressed in logical canvas UVs.
half4 _InkOutlineColor;
half4 _PaperOutlineColor;

float2 PaperdollCanvasUv(float2 uv)
{
    return uv + (uv - 0.5) * (2.0 * _PaperdollWidths.z * _PaperdollUvPerHeight.xy);
}

half PaperdollInCanvas(float2 uv)
{
    return (all(uv >= 0.0) && all(uv <= 1.0)) ? 1.0 : 0.0;
}

// Both the sprite and video shaders supply their own alpha-mask sampler in logical canvas UVs.
half PaperdollShape(float2 uv);

half PaperdollPair(float2 uv, float2 offset)
{
    return max(PaperdollShape(uv + offset), PaperdollShape(uv - offset));
}

half PaperdollCoverage(float2 uv, float radius)
{
    float2 stepUv = radius * _PaperdollUvPerHeight.xy;
    half4 axes = half4(PaperdollPair(uv, stepUv * float2(1.0, 0.0)),
                      PaperdollPair(uv, stepUv * float2(0.7071068, 0.7071068)),
                      PaperdollPair(uv, stepUv * float2(0.0, 1.0)),
                      PaperdollPair(uv, stepUv * float2(-0.7071068, 0.7071068)));
    half4 mids = half4(PaperdollPair(uv, stepUv * float2(0.9238795, 0.3826834)),
                      PaperdollPair(uv, stepUv * float2(0.3826834, 0.9238795)),
                      PaperdollPair(uv, stepUv * float2(-0.3826834, 0.9238795)),
                      PaperdollPair(uv, stepUv * float2(-0.9238795, 0.3826834)));
    // A single direction can stamp a loose hair or a video speck into a separate paper fleck.
    // Prefer the second strongest axis so only a supported silhouette grows a solid edge.
    half4 hi = max(axes, mids);
    half4 lo = min(axes, mids);
    half2 strongest = max(hi.xy, hi.zw);
    half2 runnersUp = max(max(lo.xy, lo.zw), min(hi.xy, hi.zw));
    half first = max(strongest.x, strongest.y);
    half second = max(max(runnersUp.x, runnersUp.y), min(strongest.x, strongest.y));
    half ring = lerp(first, second, 0.70);
    return smoothstep(0.28, 0.82, ring);
}

void PaperdollApplyOutline(inout half4 body, float2 uv, half shape)
{
    [branch] if (_PaperdollUvPerHeight.y <= 0.0 || shape >= 0.995) return;

    float inkRadius = _PaperdollWidths.x;
    half ink = PaperdollCoverage(uv, inkRadius);
    half paper = ink;
    [branch] if (ink < 1.0)
        paper = max(ink, PaperdollCoverage(uv, inkRadius + _PaperdollWidths.y));
    [branch] if (paper <= 0.0) return;

    half inkWeight = ink * _InkOutlineColor.a;
    half paperWeight = (paper - ink) * _PaperOutlineColor.a;
    half behind = 1.0 - max(body.a, shape);
    half3 edgeRgb = inkWeight * _InkOutlineColor.rgb + paperWeight * _PaperOutlineColor.rgb;
    half alpha = body.a + behind * (inkWeight + paperWeight);
    body.rgb = (body.rgb * body.a + edgeRgb * behind) / max(alpha, 0.0001);
    body.a = alpha;
}

#endif
