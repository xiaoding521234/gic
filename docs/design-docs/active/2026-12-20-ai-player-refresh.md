# AI 玩家翻新（2026-12-20）

> 状态：已实现，编译 0 错；编辑器域自检 `AiDeckActionSelfTest.Run()` PASS、`Tools/TG/循环牌库自检` PASS；
> 离线观察 6 个 seed（300 秒上限）：5 局终局（62~237 秒）、1 局 300 秒超时（P1 核心 343、P2 638 进行中）；Skirmish 迷雾 1 局 210 秒终局。
> 关联：[手牌与牌库细化](2026-12-13-deck-hand-refinement.md)、[建筑产卡商店区规则](2026-12-19-produced-hand-zone.md)、[物品堆叠与炼金充能](2026-12-15-item-stacking-alchemy-charges.md)、[建筑随机产线](2026-12-15-building-production-random-lines.md)。

## 1. 背景

2026-12 的游戏大改（循环牌库按组轮换、商店区产卡、建筑产线、物品堆叠/炼金充能、角色切换延奏、角色卡共享 CD）
之后，`PlayerQuotaBrain`（AI 玩家配额脑）仍停留在旧机制：
- 不买商店区待购卡（展示过期即作废）；
- 不使用/装备手牌物品；
- 炼金只有「3 秒停滞 + 非角色卡 CD + 无部署候选」旧兜底，且会误烧初始无限角色卡；
- `SwitchOutroEnabled` 下旧 `EvaluateEnsoSkills` 整段 return（Enso 改为切换触发），AI 完全不使用延奏；
- 开局把摩拉花光导致角色迟迟上不了场；
- 无法在编辑器域（无 Play）快速观察 AI 行为，只能依赖 Play Mode。

本批「重新翻新 AI」：把 AI 玩家完整接入当前卡牌/经济/角色切换系统，并补一个无 Play 的离线观察工具驱动迭代。

## 2. 改动清单

### 2.1 可测性（`PlayerQuotaBrain.cs`）
- 新增 `_sim` 字段（`Bind` 时设值，`MyTeam` 改读 `_sim`）；`Decide` / `BindOffline` 改 internal；
  `Bind` 容忍 `session==null`（离线观察只需模拟与玩家）。
- `PrepareAutoSwitch(sim, action)`：把原先 `SubmitActionRoutine` 内联的「操控伙伴前自动切入该伙伴（退场者触发延奏）」
  收口为实时/离线共用方法，并加入玩家级延奏节流（`切换延奏最短间隔秒`）。
- `Decide` 中选中 `SwitchCharacter` 时记录 `_lastSwitchOutroTick`。

### 2.2 商店区购买（`PlayerQuotaBrain.DeckActions.cs`）
- `TryPurchaseFromShop`：在决策最前（优先于会触发换组的行动）评估商店展示的前 `ProducedHandShowLimit=2` 项；
  买得起且过 `DeployableRoleReserve` 预留则提交 `ActionType.PurchaseProducedCard`（`buyCardType/buyCardValue`）。
- `EvaluateShopPurchase`：
  - 角色：未实装技能（琴/诺艾尔，所有非 Talent 技能无 effects）→ 0；同名在场且可升命 → `购买角色分-10`；满命/尸体 → 0；不在场 → `购买角色分(+4★+10)`；
  - 建筑：持有数 + 牌库计数 ≥2 → 0；效果调整（炼金工坊 +25、旗帜 +30/已有+12、总部 +25、教堂按是否有伤员 ±、餐馆按体力是否偏低 ±）；
  - 物品：装备类按词条/配件；食物按当前最大治疗缺口，且手牌已有治疗物品时不重复买（`HandContainsHealItem`）。
- 购买后卡进标准手牌末尾（Host 既有链），下一次 `Decide` 的部署/物品/装备候选自然接上。

### 2.3 手牌物品：使用与装备
- `TryUseHandItem`：遍历当前手牌组的可饮用物品（`ItemData.HasEffects`），解析物品原子的 `HealAmount/SanityCost`
  （与 `EffectCompiler.ResolveItemAtom` 同口径的 `ResolveItemValue`），选有效治疗 ≥ `物品治疗门槛` 且评分最高的
  己方存活非建筑角色；负理智物品要求目标 `Sanity>=50` 并扣分。提交 `UseItem`（`cardInstanceId/cardGroup/itemCardSource`）。
- `TryEquipHandItem`：武器/配件 → 为空闲槽或可补耐久的己方非建筑角色（按攻击力选目标），提交 `EquipItem`（带 `equipDurability`）。

### 2.4 炼金重做（替换旧 `TryAlchemizeStalledGroup`）
- `TryAlchemize(sim, turn, fallbackOnly, ...)` + `AlchemyPriority`：
  - 货币卡 100、无功能物品 70、无治疗需求的食物 55（均可直接烧）；
  - **初始无限角色卡永不烧**（除非同名存活且已满命=成了无法再用/无须复苏的废卡，90）；
    尸体挡路的无限卡保留（等复苏技能）；
  - 可再生产建筑（同名 ≥2 座）35，一般建筑/角色卡 5~15；
  - 主动候选只烧废卡（分 = `炼金清理分` 22）；非废卡仅在「无其他候选 + 手牌组停滞 ≥ `炼金滞止秒数` 8 秒」兜底；
  - 不再以「角色卡共享 CD」阻塞炼金（旧逻辑根因之一）。
- 删除旧 `TryAlchemizeStalledGroup` 与 `_lastDealGroup/_dealObservedTick`（由 `_lastAlchemyGroup/_alchemyGroupObservedTick` 取代）。

### 2.5 角色切换延奏（`SwitchOutroEnabled` 新路径）
- `EvaluateCharacterSwitches`（`sim.SwitchOutroEnabled` 时替代旧 `EvaluateEnsoSkills`）：
  - 枚举 `CharacterSwitchSystem.CanSwitchTo` 的己方 3★+ 角色（unitId 升序）；
  - 有活跃角色：找其 Enso 槽（`TryGetReadyEnso`：CanCast/资源/通用节流/**同角色间隔 `切换延奏同角色间隔秒`=6 秒**），
    对每个可切入目标按 `EvaluateEnsoTarget(..., mondOrSelf = IsMondstadtUnitName(target))` 评分，`≥ 切换延奏最低分 25` 才入池；
    行动 = `SwitchCharacter { targetUnitId = 目标 }`（Host 会由退场者触发延奏）；
  - 无活跃角色：选「Enso 对另一人潜在收益最高」的角色，低分（`切换建立活跃分` 10 或潜在收益/3）建立 active；
  - 玩家级节流 `_lastSwitchOutroTick`（`切换延奏最短间隔秒`=2）与 `PrepareAutoSwitch` 共用。
- `EvaluateEnsoTarget`：目标已持有该 buff 但未满层时，续层价值按 `延奏续层折减百分比`（50%）折减
  （防切换延奏每 2 秒刷满层/互切环；满层/续期逻辑不变）。
- 离线观察同步：`AiObservationRunner` 复刻自动切换 + 每逻辑秒一次决策（对齐 `_lastSubmittedSecond`）。

### 2.6 经济与部署适配
- `DeployableRoleReserve`：手牌里有可出战角色（未在场/非冷却）时，建筑部署与商店购买必须保留其最低部署费（`UnitCardCost`）。
- `TryBuildDeploy`：建筑桶检查预留；`StanceTier` 的 Develop 档补 `StaminaIncome`（猎鹿人餐馆）。
- `AITuningConfig` 新字段（资产缺省走 C# 默认值，Inspector 可调）：
  `购买角色分 70 / 购买建筑分 45 / 购买物品分 20 / 商店购买保留摩拉 0 / 物品治疗门槛 8 / 炼金清理分 22 /
  炼金溢出预警次数 1（保留）/ 炼金滞止秒数 8 / 切换建立活跃分 10 / 切换延奏最低分 25 / 切换延奏最短间隔秒 2 /
  切换延奏同角色间隔秒 6 / 延奏续层折减百分比 50`。

### 2.7 离线观察工具（`Assets/_Scripts/Editor/Tool/AiObservationRunner.cs`）
- 编辑器域无 Play 运行真实 `BattleSimState + RTSFlowController + PlayerQuotaBrain(BindOffline)`；
- 1v1 双 AI（默认 Grandmaster/经济家）、AI 默认卡组、初始 200/60、协议核心，可配 seed/Fog/难度/人格/时长；
- 每逻辑秒对齐真实协程节奏调用一次 `Decide` 并 `OnSubmitAction`（含 `PrepareAutoSwitch` 自动切换同源）；
- 输出：终局/时长、各玩家行动类型统计、被拒行动（含 Skill 槽位/目标诊断）、空过秒数/最长空窗、
  每 10 秒时间线（摩拉/体力/核心 HP/组号/手牌/牌库/商店/单位数/建筑）、可选逐动作轨迹。
- 菜单：Tools/TG/AI 对局观察（离线·1v1 双 AI）。

### 2.8 自检（`Assets/_Scripts/Editor/Tool/AiDeckActionSelfTest.cs`）
菜单 Tools/TG/AI 牌库经济自检（2026-12-20 翻新），7 项断言：
商店购买优先（旗帜）/购买执行（扣 50、入组末 PurchasedFreeDeploy）/角色预留阻止抢钱购买/
食物用于受伤角色/主动炼金焚烧货币卡（2 星=2 摩拉）/初始无限角色卡不被炼金/`SwitchOutroEnabled` 下不生成 Enso Skill 行动。

## 3. 验证

- `tuanjie command editor refresh`：0 error；编译 warning 仅既有 `PetTtsClient CS0414`（无报错时 console 清空）。
- `AiDeckActionSelfTest.Run()`：PASS（7/7）。
- `ReplayRunner.CheckDeckRotation()`（Tools/TG/循环牌库自检）：PASS（无回归）。
- 离线观察（None 迷雾，300s 上限，seed 20261220/1/2/3/4/5）：
  - 5/6 终局：142s / 237s / 142s / 184s / 62s；1/6 超时（seed5 300s，P1 核心 343 vs P2 638）；
  - 各局均出现 DeployUnit / PurchaseProducedCard / UseItem / AlchemizeCard / SwitchCharacter（部分局 EquipItem 出现）；
  - 被拒行动仅在终局后/极少数瞬间出现（harness 已加 Phase 守卫避免终局后决策）。
- 离线观察（Skirmish 迷雾，seed 20261220）：210s 终局，A 胜；行动类型齐全。
- **既有遗留（与本批无关）**：`ReplayRunner.SelfTest()` 报「录制自测未实际到账」4 条、`ReplayRunner.FrameSyncPipelineSelfTest()` 10 项失败
  —— 均为 12 月循环牌库/建筑改造后测试夹具未同步（本批未改这些测试与相关规则）；待后续批次修复。 

## 4. 已知限制与后续

- 契约（Contract）号令 AI 档仍未实现（行秋/璃月实装批统一接）。
- 空过率偏高（约 50%~75% 秒数）：1 行动/秒 + 角色卡共享 CD（3★ 15 秒）+ 经济瓶颈（落后方被掠夺至无钱）；
  这是当前规则的真实节奏，不是 AI 停止工作；观察工具已输出空过/最长空窗便于后续评估。
- 镜像/对等策略 + 穷经济时可能持续较久（如 seed5 超时），属对局平衡/推进问题（三脑既有领域）。
- AI 不购买未实装角色（琴/诺艾尔）；不主动买卖/升级建筑（建筑升级入口当前对局未开放）。
- 炼金会把牌库烧到 0（只剩角色卡后再满命/消耗），此后手牌清空，只能靠建筑产线与商店；属循环牌库设计边缘态，观察中仍可终局。
- 离线观察以编辑器域同步推进，不渲染；画面/表现层仍由用户实机验证。
