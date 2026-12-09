#ifndef GIC_BATTLE_DAYLIGHT_INCLUDED
#define GIC_BATTLE_DAYLIGHT_INCLUDED

// Defaults are neutral for tools/scenes without an active battle clock.
float4 _GicBattleAmbientDelta;
float4 _GicBattleKey;

half3 GicBattleLightDirection()
{
    return lerp(half3(0.321h, 0.766h, -0.556h), (half3)_GicBattleKey.xyz, (half)_GicBattleKey.w);
}

half3 GicBattleAmbient(half3 color, half influence)
{
    return color * (1.0h + (half3)_GicBattleAmbientDelta.rgb * influence);
}

#endif
