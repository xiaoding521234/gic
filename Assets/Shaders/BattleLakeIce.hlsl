#ifndef GIC_BATTLE_LAKE_ICE_INCLUDED
#define GIC_BATTLE_LAKE_ICE_INCLUDED

// Shared by the painted lake and the legacy water rendering path. The grid is a state texture, not the shape of the ice.
half3 GicIceSample(float2 cell)
{
    float2 uv = (cell + 1.0) * _LakeIceGrid.xy;
    float2 r = 0.28 * _LakeIceGrid.xy;
    return (GicIceField(uv + r) + GicIceField(uv - r)
        + GicIceField(uv + float2(r.x, -r.y)) + GicIceField(uv + float2(-r.x, r.y))) * 0.25h;
}

half4 GicApplyLakeIce(half4 water, float2 cell, float2 p, half wetEdge, half glint)
{
    // Depend on both axes, at two wavelengths unrelated to the grid. Smooth, continuous across adjoining cells.
    float2 q = cell + 0.245 * sin(float2(dot(cell, float2(1.58, 1.27)), dot(cell, float2(-1.15, 1.85)))
        + 0.65 * sin(float2(cell.y, cell.x) * 0.91))
        + 0.095 * sin(float2(dot(cell, float2(3.7, -4.6)), dot(cell, float2(3.1, 4.9))));
    half3 state = GicIceSample(q);
    if (state.r + state.g + state.b <= 0.005h) return water;

    half4 ink = GicIcePattern(p * 0.79 + float2(0.13, 0.21));
    half4 fine = GicIcePattern(float2(dot(p, float2(0.86, 0.43)), dot(p, float2(-0.62, 1.09))) * 1.47);
    half crack = smoothstep(0.22h, 0.69h, ink.a) * (1.0h - smoothstep(0.79h, 0.99h, ink.a));
    half fork = smoothstep(0.22h, 0.76h, fine.a) * (1.0h - smoothstep(0.81h, 0.99h, fine.a));
    half vein = saturate(crack * (0.24h + ink.b * 0.72h) + fork * 0.30h);
    half h = state.r + (ink.b - 0.5h) * 0.080h - state.b * (vein * 0.19h + fine.b * 0.035h);
    half aa = clamp(fwidth(h) * 0.78h, 0.028h, 0.19h);
    half cover = smoothstep(0.44h - aa, 0.44h + aa, h);
    half bevel = (1.0h - smoothstep(0.46h, 0.73h, h)) * cover;
    half outer = smoothstep(0.25h, 0.45h, h) * (1.0h - cover);
    half branch = vein * state.g * smoothstep(0.15h, 0.43h, state.r) * (1.0h - cover);

    half3 hoar = half3(0.89h, 0.98h, 1.0h);
    half microIce = smoothstep(0.29h, 0.73h, ink.b * 0.69h + fine.b * 0.31h);
    half3 glass = lerp(_IceDeepColor.rgb, _IceColor.rgb, 0.36h + microIce * 0.47h);
    glass = lerp(glass, water.rgb, 0.28h - 0.16h * microIce);
    half flare = (0.26h + state.g * 0.39h) * bevel + vein * (0.21h + state.b * 0.44h)
        + smoothstep(0.50h, 0.76h, fine.g) * (0.10h + glint * 0.13h);
    glass = lerp(glass, hoar, saturate(flare));

    // Melt has its own brief fracture flash and broken glints before the clear water reappears.
    half pop = smoothstep(0.54h, 0.77h, fine.g) * state.b * (1.0h - cover) * (1.0h - cover);
    half frost = saturate(outer * (0.18h + state.g * 0.40h) + branch * 0.61h + pop * 0.30h);
    half iceAlpha = saturate(cover * _IceColor.a * (0.61h + bevel * 0.33h + microIce * 0.21h) + frost) * wetEdge;
    half3 iceRgb = lerp(glass, hoar, saturate(frost * 2.4h + pop));
    half baseAlpha = water.a * (1.0h - iceAlpha);
    half alpha = iceAlpha + baseAlpha;
    return half4((water.rgb * baseAlpha + iceRgb * iceAlpha) / max(0.001h, alpha), alpha);
}

#endif
