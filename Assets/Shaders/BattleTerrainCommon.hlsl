#ifndef GIC_BATTLE_TERRAIN_COMMON_INCLUDED
#define GIC_BATTLE_TERRAIN_COMMON_INCLUDED

// Board-space macro color; mirrors BattleTerrainSurface.MeadowField for vegetation density.
float GicMeadowField(float2 p)
{
    return saturate(0.53 + 0.25 * sin(p.x * 0.57 + p.y * 0.31 + 0.42 * sin(p.y * 0.7))
        + 0.19 * sin(p.y * 0.78 - p.x * 0.28 + 1.2) + 0.09 * sin(p.x * 1.6 + p.y * 1.15 + 0.8));
}

// Same warm key as the painted faces of the environment, with no extra shadow pass.
static const half3 GicTerrainSun = half3(0.321, 0.766, -0.556);

#endif
