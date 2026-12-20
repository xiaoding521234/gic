# 39 - Buff 配置化（BuffConfig 资产）技术设计

> 现行规则：每个 Buff 类型对应一个独立的 `BuffConfig` 资产，Buff 与技能/单位同等待遇；详细数值真源=docs/20 §5.1。稳定锚点：docs/18 决策五十/五十四/五十六/五十七。

## 0. 业界参照

参照系为 **EGamePlay**（m969/EGamePlay，Unity 开源战斗框架，本项目技能系统的对照基准）。

| EGamePlay 组件 | 形态 | GIC 对应组件 |
|---|---|---|
| `Buff_101.asset` 等（Resources/AbilityObjects/Buff/） | 每个 Buff 一个 ScriptableObject 配置资产（Id/ShowName/触发器/效果列表） | `BuffConfig` 资产（本设计） |
| `AddStatusEffect : Effect`（技能侧效果原子） | `AddStatus: AbilityConfigObject` 资产引用 + `Duration` 覆盖 + `Params` 字典透传 | `ApplyBuffEffect`（paramKey/2/3 通道） |
| `BuffComponent`（实体挂载） | List\<Ability\> + 按类型 id 分组 | `Unit.Buffs` + BuffType 分组 |
| Buff 行为 = 资产内 Effects/TriggerActions | 效果类本身仍是 C# | GIC 分叉点：行为留在 `BaseBuff` 子类（编译期展开定式），配置只装数据、不装过程 |

对齐口径：抽象对齐业界的组件划分与数据所有权，运行时形态沿用本项目既有的编译期展开定式。

## 1. BuffType 与配置资产

- `BuffType` 枚举（`Assets/_Scripts/Data/Battle/Buff/BuffType.cs`）是**族分类与协议标识**：None=0、Burn=1、Freeze=2、AttackUp=3、MoveSpeedUp=4、SongOfLife=5、Icicle=6、DefenseDown=7、VisionExposed=8。
- 具名 Buff 的身份 = `BuffConfig` 资产（buffKey=资产名）：同资产叠层合并，**异资产同族共存**（例如安柏加攻与班尼特加攻可同时存在）；新增同类 Buff = 新建 `Buff_*` 资产，不新增枚举值、不改代码。
- 资产目录 `Assets/Resources/Configs/Buffs/`，现有 9 个资产：`Buff_Burn`、`Buff_Freeze`、`Buff_AttackUp`、`Buff_MoveSpeedUp`、`Buff_SongOfLife`、`Buff_Icicle`、`Buff_DefenseDown`、`Buff_Superconduct`、`Buff_VisionExposure`。
- 资产类：`Assets/_Scripts/Data/Battle/Buff/BuffConfig.cs`（ScriptableObject 基类）及其家族子类 `BurnBuffConfig` / `FreezeBuffConfig` / `SongOfLifeBuffConfig` / `IcicleBuffConfig` / `StatBuffConfig` / `VisionExposureBuffConfig`。**每个子类必须各自同名文件**（Unity 脚本资产关联硬规则，docs/14 §131①）。

### 1.1 基类字段（Inspector 中文序列化名）

| 字段 | 类型 | 说明 |
|---|---|---|
| buffType | BuffType | 协议标识，与 `BuffState.type` 同值域；注册表按族索引；一资产一类型 |
| 专属图标 | Sprite（可空） | 客户端图标解析第一优先；空 = 回落来源技能图标 → 元素图标（决策五十回落链） |
| 关联名 | string | RelatedName 表键（link id），具名 Buff 必填；关联描述占位符反查与关联面板显示名单源 |
| effectIntervalSeconds | int | 周期效果独立间隔秒（0=无周期效果；Burn/SongOfLife/Icicle 当前为 2），不再共用全局效果拍 |

基类不设「默认持续/默认叠层」通用字段：各家族字段精确承载，避免死字段。

### 1.2 家族字段与当前取值

| 资产 | 家族 | 字段与当前值 |
|---|---|---|
| Buff_Burn | BurnBuffConfig | 每拍伤害 10、每级持续秒数 3、effectIntervalSeconds 2（反应类 DoT，无技能语境，资产即真源） |
| Buff_Freeze | FreezeBuffConfig | 每级持续秒数 2（反应类硬控，重复冰冻取时间更长者） |
| Buff_AttackUp | StatBuffConfig | 每层加成 10、叠层上限 5、持续秒数 -1（永久）、关联名「百发百中」 |
| Buff_MoveSpeedUp | StatBuffConfig | 每层加成 10、叠层上限 5、持续秒数 3、关联名「隐藏的实力」 |
| Buff_DefenseDown | StatBuffConfig | 每层加成 5、叠层上限 10、持续秒数 -1、关联名「冰棱减防」、专属图标有配置 |
| Buff_Superconduct | StatBuffConfig | 每层加成 5、叠层上限 20、持续秒数 -1、关联名「超导减防」 |
| Buff_SongOfLife | SongOfLifeBuffConfig | 每拍伤害百分比 10、每拍治疗百分比 5、基础元能获取 5、每拍理智恢复 1、作用半径 100cm、baseStackLimit 1、attachAllies=1、removeOnHolderDeath=1、effectIntervalSeconds 2、专属图标有配置 |
| Buff_Icicle | IcicleBuffConfig | 每拍伤害百分比 20、碎裂治疗百分比 30、碎裂元能阈值百分比 50、作用半径 100cm、基础叠层上限 4、removeOnHolderDeath=0、effectIntervalSeconds 2 |
| Buff_VisionExposure | VisionExposureBuffConfig | 持续秒数 3（标记型状态，行为由迷雾消费方实现） |

## 2. 数值所有权（模板 + 覆盖）

1. **技能语境 Buff**（AttackUp/MoveSpeedUp/DefenseDown/SongOfLife/Icicle）：技能资产 `ApplyBuffEffect` 实参 **>** 资产默认值——同一 Buff 不同技能施放数值可不同（原神口径）。
2. **无技能语境 Buff**（Burn/Freeze 反应类）：`BuffConfig` 即真源。
3. 延奏类技能资产不携带 Buff 数值（每层加成/叠层上限/持续秒数单源归 `StatBuffConfig`）；注入通道非零仍覆写（冰棱 2 命 C2DefenseReduce 参数流同此语义）。
4. Buff 基础值取 `BuffConfig`；命座修正只读取施加者已选 Talent 分支的规则与参数（如 `IcicleBuff.ApplyConstellationSummonBonus`）。

## 3. 运行时链

- **注册表**：`BuffConfig` 静态查表（`Resources.LoadAll<BuffConfig>("Configs/Buffs")` 惰性加载一次，域重载安全）；按资产名排序保证确定性。查询入口：`ByKey(buffKey)`（具名首选）、`OfType(type)`（族回落，取族内首个资产）、`ByRelatedName(关联名)`（关联面板/描述反查）。
- **BuffFactory**：`Create(type, level, source, value, stackLimit, turns, buffKey)` 先按 `buffKey` 查具名资产（命中即以其 buffType 分发），空/未命中回落 `OfType(type)` 的族首资产；缺资产或家族不符 = Warn + null；构造时向 `BaseBuff.Config` 注入资产引用。类型→C# 类的 switch 保留（行为组装不走资产）；新增同类具名 Buff 复用同族分支，零工厂代码。
- **行为族类**：BurnBuff/SongOfLifeBuff/IcicleBuff/FreezeBuff 读所在 `Config` 的字段，不在子类硬编码数值；StatBuff 族与 VisionExposureBuff 读 `StatBuffConfig`/`VisionExposureBuffConfig` 字段。
- **光环半径单源**：`BuffConfig.AuraRadius` 虚属性由光环族子类覆写（歌声之环/寒冰之棱 = 资产 `作用半径`），结算与客户端预估共用，勿加 is-白名单。
- **关联描述占位符**：`ResolveRelatedPlaceholder(key)` / `RelatedPlaceholderBaseType(key)` 由家族子类按资产字段解析（AuraDamagePercent、AuraHealPercent、AuraEnergyGain、AuraSanityGain、AuraRadius、ShatterHealPercent、ShatterEnergyThreshold、BaseStackLimit、BonusPerStack、StackLimit、DurationSeconds、EffectIntervalSeconds），`SkillDescriptionBuilder.BuildRelated` 金色渲染；DurationSeconds<0 渲染为「永久」。
- **协议/快照**：`BuffState.type` 为 int，另带 `buffKey`、`sourceUnitId`、`sourceSkillId`；旧回放 buffKey 缺省空时按 type 回落。`ApplyBuff` 判重身份键 = `Config` 资产引用（同资产合并：叠层/时长按家族 `Merge` 覆写；异资产同族共存）。
- **时长计时**：秒制（`RemainingSeconds`，秒拍递减）；`remainingTurns` 字段沿用旧名承载剩余秒数。

## 4. 数据流与消费方

- 施加来源：`SkillEffectConfig` 的 `buffAsset` 直接引用资产，或经 `BuffKey` 字符串（代码侧仅通过 `BuffKeys` 常量类登记 `Buff_Superconduct`/`Buff_DefenseDown`/`Buff_VisionExposure`）。
- 结算：`BattleSimState` 维护全局 Buff 注册表（按施加序结算）；周期效果按 `effectIntervalSeconds` 触发。
- 客户端：头顶 Buff 徽章行读 `buffKey` 解析专属图标（专属图标 ＞ 来源技能图标 ＞ 元素图标）；关联面板（RuleMode）按关联名反查资产并渲染数值。

## 5. 明确不做

- BuffConfig 不携带文案/名称（展示描述走技能描述模板 → 本地化）。
- 不在资产里配效果列表/触发器（行为=代码）。
- 工厂不扩反射式注册表，维持封闭 switch。
- 不新增「默认持续/默认叠层」通用基类字段。

## 6. 实施约束与排错线索

- 行为族/配置族子类必须各自同名文件；多类共文件会导致 m_Script 丢失（docs/14 §131①）。
- 桥脚本对元组字段循环赋值不落盘，需显式块赋值；`Resources` 清单更新有延迟，检查资产请结合域重载；静态注册表在首次访问后缓存，资产增删需域重载（docs/14 §131②③）。
- 缺资产时工厂 Warn + null 防御（同缺 turns 防御）；新增具名 Buff 必须补 `关联名`、图标（可选）与资产名常量（如需代码引用）。
