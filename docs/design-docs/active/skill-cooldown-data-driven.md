# 技能冷却数据驱动与安柏战技 4 秒

> 范围：Normal/Burst 技能资产级冷却覆盖；安柏「一箭双丘丘」冷却为 4 秒。
> 关联：穿友军文本见 `amber-double-shot-through-allies.md`。

## 1. 解析规则

冷却入口统一为：

```csharp
BattleMetrics.SkillCooldownTicks(SkillType skillType, SkillConfig.SkillData skill)
```

解析顺序：

1. 非 Normal/Burst 返回 0。
2. `skill.cooldownSeconds > 0` 时返回其秒数 × 20 tick。
3. 否则回落到 `CasterCooldownTicks` / `BurstCooldownTicks`：战技默认 3 秒（60 tick）、爆发默认 6 秒（120 tick）。

可保留仅按技能类型的兼容重载，正式 Host/HUD 消费方传技能数据。

`SkillConfig.SkillData` 的序列化字段：

```csharp
public int cooldownSeconds = 0;
```

字段语义：

- 仅 Normal/Burst 消费；其他技能类型无 CD。
- `0` 或缺省：沿用技能类型默认值。
- 大于 `0`：该技能的完整冷却秒数，不做增量相加。
- 小于 `0`：不按合法配置使用，解析时等同缺省，避免负冷却写入就绪 tick。

`Amber_DoubleShot.asset` 配置 `cooldownSeconds: 4`；其他技能资产不写零值，依赖缺省回落。

## 2. Host 与 HUD 同源

- `SkillExecutor` 在 CD 消耗点把 `skill.RawData` 传给 `BattleSimState.ConsumeSkillCooldown`。
- `ConsumeSkillCooldown` 使用统一解析结果写 `readyTick = CurrentTick + cdTicks`；既有门槛、同拍扣费、快照剩余 tick 和 hash 路径不变。
- HUD 技能键通过 `GetSelectedSkillData(def)` 传当前技能数据；快捷面板爆发键使用既有 `QuickRow.burstSkill`。
- HUD 总时长与事件中的实际 `cdTicks` 使用同一资产口径；快照仍负责权威剩余 tick 校准。
- AI 读取 `IsSkillOnCooldown`，自动遵守 Host 写入的冷却，不维护第二份冷却数值。

## 3. 文档口径

- `docs/units/蒙德/安柏.md`：战技开发规格 4 秒，数值来自 `SkillData.cooldownSeconds = 4`。
- `docs/00-概述.md`、`docs/04-战斗流程.md`：战技“默认 3 秒，技能资产可覆盖；安柏战技 4 秒”；爆发默认 6 秒。
- `docs/05-行动系统.md`：经济测算以默认 3 秒战技为假设，不表示所有战技恒为 3 秒。

## 4. 验证与兼容

1. 安柏战技施放后 Normal 剩余 CD = 80 tick，第 79 tick 不可重施，第 80 tick 就绪。
2. 未配置覆盖的 Normal 为 60 tick，Burst 为 120 tick；Move/Enso 等其他类型为 0。
3. HUD 安柏战技转圈总时长与剩余秒数为 4 秒，快捷面板和其他单位保持现状。
4. 同一施放在 Host、客机与回放中写相同 `readyTick`；逐秒 hash 一致。
5. `Tools/TG/安柏走位判定自检` 覆盖资产驱动的 4 秒断言与默认类型回落。
6. 不新增命令字段、快照字段或回放版本；`readyTick/remainingTicks` 承载 80 tick。冷却变化影响后续战斗行为，涉及安柏连续施放的录制基线按现行规则重录。
