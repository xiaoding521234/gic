# 安柏战技箭矢穿友军描述同步

> 范围：安柏角色文档玩家版与 `SkillDescription` 五语言文本；不修改战斗判定、协议、资产参数或回放格式。

## 1. 规则

安柏战技「一箭双丘丘」的箭矢穿过友军：

- 箭矢穿过所有同队单位，包括 2v2 队友；首个接触的敌方单位仍截停箭矢。
- 命中点溅射只影响敌方。
- 可见尸体仍可挡箭；迷雾不改变权威碰撞体。
- 逐 tick 正式判定在首碰扫描与命中点溅射中跳过同队单位：`TickSkillResolver.cs`。
- 兼容判定路径只枚举敌方单位：`ProjectileResolver.cs`。
- 自检覆盖“友军不挡、首个敌方截停、50cm 溅射保留”：`ReplayRunner.TickSkills.cs`。
- 伤害、元能、时轮、弹道表现和回放兼容逻辑保持现状；冷却规则见 `skill-cooldown-data-driven.md`。

## 2. 文档文本

`docs/units/蒙德/安柏.md` 的战技玩家版描述包含：

```text
·箭矢可穿过友军
```

开发版说明“穿友军、遇虚空截断”。

## 3. 五语言文本

各 `Assets/Localization/SkillDescription_<locale>.asset` 中 `m_Id: 3001002`（`Amber_DoubleShot`）的 `m_Localized`，在发射描述与伤害描述之间加入对应一行：

| 语言 | 文本 |
|---|---|
| zh-Hans | `·箭矢可穿过友军` |
| zh-TW | `·箭矢可穿過友軍` |
| en | `·Arrows pass through allies` |
| ja | `·矢は味方をすり抜ける` |
| ru | `·Стрелы проходят сквозь союзников` |

保留 `{DamageCount}`、`{Damage}` 占位符及转义格式，不新增本地化键，不改 Shared Data 的 ID。

## 4. 验证要点

1. 五语言 `3001002` 条目各只有一处穿友军描述，文本与参数占位符完整。
2. 角色文档玩家版与游戏内 zh-Hans 文本一致，开发版规则无漂移。
3. 穿友军、敌方首碰截停和 50cm 溅射自检通过。
