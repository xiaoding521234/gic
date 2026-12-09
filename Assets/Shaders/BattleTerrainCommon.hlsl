#ifndef GIC_BATTLE_TERRAIN_COMMON_INCLUDED
#define GIC_BATTLE_TERRAIN_COMMON_INCLUDED

#include "BattleDaylight.hlsl"

// Board-space macro color; mirrors BattleTerrainSurface.MeadowField for vegetation density.
float GicMeadowField(float2 p)
{
    return saturate(0.53 + 0.25 * sin(p.x * 0.57 + p.y * 0.31 + 0.42 * sin(p.y * 0.7))
        + 0.19 * sin(p.y * 0.78 - p.x * 0.28 + 1.2) + 0.09 * sin(p.x * 1.6 + p.y * 1.15 + 0.8));
}

// Same warm key as the painted faces of the environment, with no extra shadow pass.
#define GicTerrainSun GicBattleLightDirection()

// Linear colors shared by the meadow floor and the foot of every blade.
half3 GicMeadowBase(half field)
{
    return lerp(half3(0.198h, 0.425h, 0.022h), half3(0.323h, 0.562h, 0.009h), field);
}

half GicGroundLight(half sun)
{
    return lerp(0.64h, 1.09h, saturate(sun * 0.72h + 0.39h));
}

half3 GicTerrainShade(half shadow)
{
    return lerp(half3(1, 1, 1), half3(0.34h, 0.58h, 0.76h), shadow);
}

half3 GicGradeGround(half3 source, half4 paint)
{
    half luma = saturate(dot(source, half3(0.2126h, 0.7152h, 0.0722h)));
    return source * (1.0h - paint.a) + paint.rgb * (0.56h + 0.72h * luma);
}

#endif
