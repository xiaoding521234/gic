# 技能冷却数据驱动与安柏战技 4 秒调整

> 状态：已实施（2026-12-01）；静态验证通过，Tuanjie 编译与运行验收待可用环境。
> 范围：为 Normal/Burst 技能增加资产级冷却覆盖；安柏「一箭双丘丘」由默认 3 秒改为 4 秒。
> 关联：`2026-12-01-amber-double-shot-through-allies.md` 的穿友军文案工作继续保留，其中“冷却不变”的原范围由本需求补充取代。

## 1. 现状与目标

当前 `BattleMetrics.SkillCooldownTicks(SkillType)` 只按技能类型返回全局常量：Normal=3 秒、Burst=6 秒，技能资产没有冷却字段。Host 写就绪 tick 与 HUD 转圈都依赖该类型级入口。

本次建立通用的技能资产级配置，不写 `Amber_DoubleShot` 条件分支，也不直接修改全局常量。安柏只在自身战技资产中配置 4 秒，其他技能保持原值。

## 2. 数据结构与解析规则

在 `SkillConfig.SkillData` 新增序列化字段：

```csharp
public int cooldownSeconds = 0;
```

Inspector 提示明确：

- 仅 Normal/Burst 消费；其他技能类型仍无 CD。
- `0` 或缺省=沿用技能类型默认值。
- 大于 `0`=该技能的完整冷却秒数，不做增量相加。
- 小于 `0` 不按合法配置使用；解析时等同缺省，避免负冷却写入就绪 tick。

冷却解析统一收口为：

```csharp
BattleMetrics.SkillCooldownTicks(SkillType skillType, SkillConfig.SkillData skill)
```

解析顺序：非 Normal/Burst 返回 0；`skill.cooldownSeconds > 0` 时返回其秒数×20；否则回落现有 `CasterCooldownTicks/BurstCooldownTicks`。可保留原类型参数的可选兼容形式，但正式 Host/HUD 消费方必须传技能数据。

`Amber_DoubleShot.asset` 配置 `cooldownSeconds: 4`。其他资产不批量写零值，依赖缺省回落。

## 3. Host 与 HUD 同源

- `SkillExecutor` 在现有 CD 消耗点把 `skill.RawData` 传给 `BattleSimState.ConsumeSkillCooldown`。
- `ConsumeSkillCooldown` 使用上述统一解析结果写 `readyTick=CurrentTick+cdTicks`；既有门槛、同拍扣费、快照剩余 tick 和 hash 路径不变。
- HUD 的技能键通过 `GetSelectedSkillData(def)` 传当前技能数据；快捷面板爆发键使用既有 `QuickRow.burstSkill`。
- HUD 总时长与事件中的实际 `cdTicks` 使用同一资产口径；快照仍负责权威剩余 tick 校准。
- AI 继续读取 `IsSkillOnCooldown`，自动遵守 Host 已写入的 4 秒，不新增第二份冷却数值。

## 4. 文档同步

- `docs/units/蒙德/安柏.md`：战技开发规格改为 4 秒，并注明数值来自 `SkillData.cooldownSeconds=4`；历史演进记录本次调整。
- `docs/00-概述.md`、`docs/04-战斗流程.md`：把“战技 3 秒”勘正为“默认 3 秒，技能资产可覆盖；安柏战技 4 秒”。
- `docs/05-行动系统.md`：经济测算注明使用默认 3 秒技能作为假设，不再暗示所有战技恒为 3 秒。
- 历史决策记录保留当时数值，不改写历史。

## 5. 验证与兼容

1. 安柏战技施放后 Normal 剩余 CD=80 tick，第 79 tick 仍不可重施，第 80 tick 就绪。
2. 未配置覆盖的 Normal 仍为 60 tick，Burst 仍为 120 tick；Move/Enso 等其他类型仍为 0。
3. HUD 安柏战技转圈总时长与剩余秒数为 4 秒，快捷面板和其他单位不发生回归。
4. 同一施放在 Host、客机与回放中写相同 readyTick；逐秒 hash 保持一致。
5. 运行 `Tools/TG/安柏走位判定自检`，将原有 3 秒断言更新为资产驱动的 4 秒断言，并保留默认类型回落检查。
6. 执行静态 diff 检查与 Tuanjie 编译；引擎不可用时明确标记实机待验，不以静态检查替代运行结论。

本次不新增命令字段、快照字段或回放版本；既有 readyTick/remainingTicks 已能承载 80 tick。冷却数值变化会影响后续战斗行为，现有涉及安柏连续施放的旧基线应按既有纪律重录，不宣称旧基线仍可原样通过。

## 6. 实施记录（2026-12-01）

- 已新增 `SkillData.cooldownSeconds`，`Amber_DoubleShot.asset=4`；Host 消耗入口、选中单位 HUD、快捷面板和编辑器终局自测均传入技能数据。
- 安柏自检新增资产覆盖、负值回落、Normal/Burst 默认值及 80 tick 到期边界断言；原施放拍断言同步改为 4 秒。
- 已同步安柏角色文档与 00/04/05 的现行口径，历史决策未改写。
- 通过：IDE 无诊断、`git diff --check`、确定性审计无硬违规、资产与 Host/HUD 接线静态断言。
- 未执行：Tuanjie 编译、编辑器安柏自检、实机 HUD 与新基线回放。`tools/project-preflight.py` 因本机缺少 Tuanjie 本地扩展包及 Mirror/Addressables 依赖而失败，因此不宣称运行验收通过。
