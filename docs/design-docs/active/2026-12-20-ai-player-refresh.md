# AI 玩家翻新（2026-12-20）

> 状态：已实现，编译 0 错；编辑器域自检 `AiDeckActionSelfTest.Run()` PASS、`Tools/TG/循环牌库自检` PASS；
> 离线观察 6 个 seed（300 秒上限）：5 局终局（62~237 秒）、1 局 300 秒超时（P1 核心 343、P2 638 进行中）；Skirmish 迷雾 1 局 210 秒终局。
> 实机（Play Mode）验收：4 局全 AI 对战（1v1×3、2v2×1）全部正常终局；首局暴露 2 个 AI 执行器落空缺陷并修复，
> 修复后 3 局 0 执行器落空、0 异常（仅表现层 `UnitView.Video` 重试警告）。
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

### 2.9 实机验收修复（2026-12-20 晚，Play Mode 首局暴露）
首局实机（1v1 seed 20261220，175s P1 胜）在回放/日志中发现 2 个**只在实机出现**的 AI 落空：
1. `CompanionBrain.ScoreAttackCandidates` 在 `CombatRevisionEnabled` 下仍把 `SkillType.Henka` 当主动施放候选，
   被 `SkillExecutor.IsActiveCast` 拒绝 → 5 次 `Barbara_VitalityBurst 不可施放，行动落空`（AI beat）。
   **修**：`if (data.skillType == SkillType.Henka && sim.CombatRevisionEnabled) continue;`
   （Henka 只由延奏 `TriggerSkill` 自动触发，不再是主动槽位）。
2. `PlayerQuotaBrain.PrepareAutoSwitch` 只校验切入目标可切换，不校验退场者（当前活跃角色）的延奏是否就绪，
   T114 自动切芭芭拉时安柏延奏元能不足 → `Amber_Sharpshooter 消耗不足（Energy×20），行动落空`，还白占玩家级切换节流。
   **修**：`PrepareAutoSwitch` 先取 `sim.CharacterSwitch.ActiveFor(_playerId)`，空/等于目标则返回 null；
   再用 `TryGetReadyEnso(sim, active, out _)` 校验退场者延奏就绪，才记录 `_lastSwitchOutroTick` 并返回 `SwitchCharacter`。

## 3. 验证

- `tuanjie command editor refresh`：0 error；编译 warning 仅既有 `PetTtsClient CS0414`（无报错时 console 清空）。
- `AiDeckActionSelfTest.Run()`：PASS（7/7）。
- `ReplayRunner.CheckDeckRotation()`（Tools/TG/循环牌库自检）：PASS（无回归）。
- 离线观察（None 迷雾，300s 上限，seed 20261220/1/2/3/4/5）：
  - 5/6 终局：142s / 237s / 142s / 184s / 62s；1/6 超时（seed5 300s，P1 核心 343 vs P2 638）；
  - 各局均出现 DeployUnit / PurchaseProducedCard / UseItem / AlchemizeCard / SwitchCharacter（部分局 EquipItem 出现）；
  - 被拒行动仅在终局后/极少数瞬间出现（harness 已加 Phase 守卫避免终局后决策）。
- 离线观察（Skirmish 迷雾，seed 20261220）：210s 终局，A 胜；行动类型齐全。
- **实机 Play Mode 验收（2026-12-20 晚，全 AI 对战，Skirmish 迷雾）**：

  | # | 模式 / seed | 时长 | 胜方 | 结果 |
  |---|---|---|---|---|
  | 1 | 1v1 / 20261220（修复前） | 175s | P1 | 5× `Barbara_VitalityBurst 不可施放`（CompanionBrain Henka）+ 1× `Amber_Sharpshooter 消耗不足`（自动切换未校验退场者延奏） |
  | 2 | 1v1 / 20261220（修复后） | 163s | P1 | 0 落空 / 0 异常；finalStateHash `-1895108138` |
  | 3 | 2v2 / 20261220（修复后） | 206s | Team A | 0 AI 错误；1 条表现层 `UnitView.Video` 重试警告；65 次切换（AI_1 30 / AI_2 13 / AI_3 6 / AI_4 16）；finalStateHash `-1729395068` |
  | 4 | 1v1 / seed 1（修复后） | 302s | P2 | 0 落空 / 0 异常；1 条表现层 `UnitView.Video` 重试警告；finalStateHash `27092904` |

  - 修复后 3 局扫描 `不可施放/消耗不足/行动落空/拒绝/失败/Exception/Error` 均为 0；console error 0。
  - 行动覆盖：seed 1 局 P1 `DeployUnit 24 / PurchaseProducedCard 10 / AlchemizeCard 7 / SwitchCharacter 8 / UseItem 7 / Skill 1`，P2 `DeployUnit 23 / PurchaseProducedCard 9 / AlchemizeCard 9 / SwitchCharacter 26 / UseItem 3 / EquipItem 1 / Skill 1`（经济/商店/物品/装备/炼金/延奏/升命全链路在实机出现）。
  - 已确认属预期、不改的点：①Skirmish 开局 T2–T6 空过（迷雾 Unexplored + T0 安柏后角色卡共享 CD + 无可烧废卡，`probe-skirmish12` 轨迹实锤）；②2–4 秒连切延奏（玩家级 2s / 同角色 6s 节流约束内的蒙德延奏玩法，2v2 AI_1 在 T54–T130 交替芭芭拉/凯亚/安柏 30 次）；③seed 1 局 P1 T140–T173 连续空过 34 秒（T139 升命凯亚花掉 50 摩拉后：无伤员→不买治疗物品、无就绪角色卡、无能量→延奏未就绪、相持不下；T174 起重新部署凯亚，属被 P2 压制、非停摆）；④实机时长（163–175s）短于离线观察（210s）——实机协程 `SubmitDelaySeconds=0.4s` 与实时帧驱动的节拍差异，非缺陷。
  - 观察（后续可调）：seed 1 局 P1 被压制时在 (4,4) 反复新部署凯亚并阵亡（T174/T203/T233），并对新凯亚连续升命（T218/T250）；与 `升命投资分` 和守势乘子的评分取舍有关，本轮未调参。
  - 日志可观测性：`TryBuildDeploy` 早退路径（⓪b）不打印 `[配额脑] 配额=DeployUnit` 行（仅 `EvaluateUpgrades` 路径打印），部署事实以 `[DeployUnit]` 行与 replay submit 为准。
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
- 实机已确认 1v1/2v2 全 AI 局可正常终局（含跨 seed 胜负互换：seed 20261220 P1 胜、seed 1 P2 胜）；后续可调项：落后方被压制时对新阵亡角色反复升命的投入（`升命投资分 50` 是否应加「战况劣势时降低」）、`UnitView.Video` 偶发帧停重试警告（表现层既有）。
- 实机验收脚本/产物位于 `.codely-cli/tmp/ai-refresh/`（临时目录，不入库）；回放位于 `%USERPROFILE%\AppData\LocalLow\HGAME\gic\Replays`。
