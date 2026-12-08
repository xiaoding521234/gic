#ifndef GIC_FROZEN_FROST_INCLUDED
#define GIC_FROZEN_FROST_INCLUDED

// Shared between the packed video, chroma video and static standee paths.
float _FrozenAmount;
float _FreezeFootY;
float _FreezeTopY;
float4 _FrostEvent; // x: flash, y: thaw breakup envelope
half4 _FrostDeepColor, _FrostBrightColor, _MistColor;
half _FrostDesat, _FrostLift, _FrostPatchStrength;
half _MistAlpha, _MistHeight, _FrostAlpha, _FrostFringeAlpha;

float FrostHash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float FrostNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(FrostHash(i), FrostHash(i + float2(1, 0)), f.x),
                lerp(FrostHash(i + float2(0, 1)), FrostHash(i + 1.0), f.x), f.y);
}

float FrostCrystal(float2 p, out float vein)
{
    float2 q = float2(dot(p, float2(0.88, 0.47)), dot(p, float2(-0.58, 0.81))) * float2(9.2, 7.4);
    q.x += 0.32 * sin(q.y * 1.81 + q.x * 0.86);
    float2 f = abs(frac(q) - 0.5);
    float edge = min(f.x * 0.83 + f.y, f.y * 0.63 + f.x);
    vein = 1.0 - smoothstep(0.012, 0.058 + min(0.14, fwidth(edge)), abs(edge - 0.36));
    return FrostHash(floor(q) + 9.4);
}

void FrostApply(inout half4 col, float worldY, float2 uv, float aspect, half baseAlpha, half neighborAlpha)
{
    // Neither the mist nor the rim may frost the transparent canvas or video green screen.
    if (max(baseAlpha, neighborAlpha) < 0.004h) return;
    float y = saturate((worldY - _FreezeFootY) / max(0.0001, _FreezeTopY - _FreezeFootY));
    float2 p = float2((uv.x - 0.5) * aspect, y);
    float n = FrostNoise(p * 11.0 + 3.1);
    float centre = length((p - float2(-0.07, 0.59)) * float2(1.12, 1.15)) * 1.48;
    float shoulder = length((p - float2(0.26, 0.77)) * float2(1.23, 1.15)) * 1.66 + 0.14;
    float feet = length((p - float2(0.10, 0.11)) * float2(1.02, 1.02)) * 1.58 + 0.13;
    float threshold = 0.075 + saturate(min(centre, min(shoulder, feet)) + (n - 0.5) * 0.34) * 0.83;
    float crystalLine;
    float facet = FrostCrystal(p, crystalLine);
    // Fractured panels and cuffs lose coverage in a different order; they are not a reverse vertical wipe.
    float fracture = lerp(FrostNoise(p * 6.6 - 9.2), facet, 0.63);
    threshold = lerp(threshold, 0.11 + 0.76 * fracture + crystalLine * 0.06, _FrostEvent.y);
    float mask = smoothstep(threshold - 0.075, threshold + 0.075, _FrozenAmount);
    mask = lerp(mask, 1.0, smoothstep(0.87, 1.0, _FrozenAmount));
    if (mask <= 0.002) return;

    half lum = dot(col.rgb, half3(0.299, 0.587, 0.114));
    half3 milky = lerp(col.rgb, lum.xxx, _FrostDesat) * (1.0h + _FrostLift) + _FrostLift * 0.22h;
    half3 ice = lerp(_FrostDeepColor.rgb, _FrostBrightColor.rgb, pow(saturate(lum * 1.33h), 0.62h));
    half hoar = smoothstep(0.46h, 0.83h, n * 0.72h + facet * 0.28h);
    half rim = (1.0h - smoothstep(0.38h, 0.94h, baseAlpha)) * step(0.004h, baseAlpha);
    half fringe = saturate(neighborAlpha - baseAlpha) * lerp(0.42h, 0.93h, n);
    half front = (1.0h - smoothstep(0.02h, 0.125h, abs(threshold - _FrozenAmount))) * _FrostEvent.x;
    half fractures = crystalLine * (0.17h + _FrostEvent.y * 0.59h) * (0.52h + facet * 0.48h);
    half3 frosted = lerp(milky, ice, 0.58h);
    float fogY = 1.0 - smoothstep(0.0, max(0.05, _MistHeight), y);
    frosted = lerp(frosted, _MistColor.rgb, fogY * fogY * (0.43 + n * 0.57) * _MistAlpha);
    frosted = lerp(frosted, _FrostBrightColor.rgb,
        saturate(hoar * _FrostPatchStrength + rim * 0.57h + fringe + fractures + front * 0.69h));
    col.rgb = lerp(col.rgb, frosted, mask * (0.87h + rim * 0.13h));
    col.a = max(lerp(col.a, col.a * _FrostAlpha, mask * (1.0h - rim) * (0.52h + facet * 0.48h)),
        fringe * _FrostFringeAlpha * mask);
    // The green-screen canvas has no source color at these pixels.
    col.rgb = lerp(col.rgb, _FrostBrightColor.rgb, mask * fringe * (1.0h - baseAlpha));
}

#endif
