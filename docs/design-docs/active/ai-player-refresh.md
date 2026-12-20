# AI 玩家（配额脑）设计

> 关联：[手牌与牌库细化](deck-hand-refinement.md)、[建筑产卡商店区规则](produced-hand-zone.md)、[物品堆叠与炼金充能](item-stacking-alchemy-charges.md)、[建筑随机产线](building-production-random-lines.md)。

## 1. 职责与接入范围

`PlayerQuotaBrain`（AI 玩家配额脑）接入当前卡牌、经济与角色切换系统：

- 在商店区购买待购产卡，避免展示过期作废；
- 使用或装备手牌物品；
- 以次数充能驱动炼金，识别可烧废卡；
- 在 `SwitchOutroEnabled` 下通过 `SwitchCharacter` 触发角色切换延奏；
- 为可出战角色预留最低部署费，避免开局把摩拉花光；
- 提供编辑器域无 Play 的离线观察工具与牌库经济自检。

## 2. 可测性与共享入口（`PlayerQuotaBrain.cs`）

- `_sim` 字段在 `Bind` 时设值，`MyTeam` 读取 `_sim`；`Decide` / `BindOffline` 为 internal；`Bind` 容忍 `session == null`（离线观察只需模拟与玩家）。
- `PrepareAutoSwitch(sim, action)` 把“操控伙伴前自动切入该伙伴（退场者触发延奏）”收口为实时/离线共用方法，并带玩家级延奏节流（`切换延奏最短间隔秒`）。
- `Decide` 选中 `SwitchCharacter` 时记录 `_lastSwitchOutroTick`。
- `PrepareAutoSwitch` 先取 `sim.CharacterSwitch.ActiveFor(_playerId)`；没有活跃角色或活跃角色即目标时返回 null；再用 `TryGetReadyEnso(sim, active, out _)` 校验退场者延奏就绪，之后才记录 `_lastSwitchOutroTick` 并返回 `SwitchCharacter`。

## 3. 商店区购买（`PlayerQuotaBrain.DeckActions.cs`）

- `TryPurchaseFromShop`：在决策最前（优先于会触发换组的行动）评估商店展示的前 `ProducedHandShowLimit = 2` 项；买得起且通过 `DeployableRoleReserve` 预留时提交 `ActionType.PurchaseProducedCard`（`buyCardType/buyCardValue`）。
- `EvaluateShopPurchase`：
  - 角色：未实装技能（琴/诺艾尔，所有非 Talent 技能无 effects）→ 0；同名在场且可升命 → `购买角色分 - 10`；满命/尸体 → 0；不在场 → `购买角色分 (+4★+10)`；
  - 建筑：持有数 + 牌库计数 ≥ 2 → 0；效果调整（炼金工坊 +25、旗帜 +30/已有 +12、总部 +25、教堂按是否有伤员 ±、餐馆按体力是否偏低 ±）；
  - 物品：装备类按词条/配件；食物按当前最大治疗缺口，且手牌已有治疗物品时不重复买（`HandContainsHealItem`）。
- 购买后卡进入标准手牌末尾（Host 既有链），下一次 `Decide` 的部署/物品/装备候选自然接上。

## 4. 手牌物品：使用与装备

- `TryUseHandItem`：遍历当前手牌组的可饮用物品（`ItemData.HasEffects`），以与 `EffectCompiler.ResolveItemAtom` 同口径的 `ResolveItemValue` 解析物品原子的 `HealAmount/SanityCost`；选有效治疗 ≥ `物品治疗门槛` 且评分最高的己方存活非建筑角色；负理智物品要求目标 `Sanity >= 50` 并扣分。提交 `UseItem`（`cardInstanceId/cardGroup/itemCardSource`）。
- `TryEquipHandItem`：武器/配件 → 空闲槽或可补耐久的己方非建筑角色（按攻击力选目标），提交 `EquipItem`（带 `equipDurability`）。

## 5. 炼金（`TryAlchemize` + `AlchemyPriority`）

- 货币卡 100、无功能物品 70、无治疗需求的食物 55，均可直接烧。
- **初始无限角色卡永不烧**；例外：同名存活且已满命（无法再用/无须复苏的废卡），权重 90。
- 尸体挡路的无限卡保留，等待复苏技能。
- 可再生产建筑（同名 ≥ 2 座）35；一般建筑/角色卡 5～15。
- 主动候选只烧废卡（分 = `炼金清理分` 22）；非废卡仅在“无其他候选 + 手牌组停滞 ≥ `炼金滞止秒数`（8 秒）”兜底。
- 角色卡共享 CD 不阻塞炼金。
- 牌带使用 `_lastAlchemyGroup/_alchemyGroupObservedTick` 记录炼金停滞。

## 6. 角色切换延奏（`SwitchOutroEnabled` 路径）

- `EvaluateCharacterSwitches`（`sim.SwitchOutroEnabled` 时替代 `EvaluateEnsoSkills`）：
  - 枚举 `CharacterSwitchSystem.CanSwitchTo` 的己方 3★+ 角色（`unitId` 升序）；
  - 有活跃角色：找其 Enso 槽（`TryGetReadyEnso`：CanCast/资源/通用节流/同角色间隔 `切换延奏同角色间隔秒` = 6 秒），对每个可切入目标按 `EvaluateEnsoTarget(..., mondOrSelf = IsMondstadtUnitName(target))` 评分，`≥ 切换延奏最低分`（25）才入池；行动 = `SwitchCharacter { targetUnitId = 目标 }`（Host 由退场者触发延奏）；
  - 无活跃角色：选“Enso 对另一人潜在收益最高”的角色，低分（`切换建立活跃分` 10 或潜在收益/3）建立 active；
  - 玩家级节流 `_lastSwitchOutroTick`（`切换延奏最短间隔秒` = 2）与 `PrepareAutoSwitch` 共用。
- `EvaluateEnsoTarget`：目标已持有该 buff 但未满层时，续层价值按 `延奏续层折减百分比`（50%）折减，避免切换延奏高频刷满层或互切循环；满层/续期逻辑不变。
- `CompanionBrain.ScoreAttackCandidates` 在 `CombatRevisionEnabled` 下跳过 `SkillType.Henka`：Henka 只由延奏 `TriggerSkill` 自动触发，不作为主动施放候选。
- 离线观察同步：`AiObservationRunner` 复刻自动切换与每逻辑秒一次决策（对齐 `_lastSubmittedSecond`）。

## 7. 经济与部署适配

- `DeployableRoleReserve`：手牌里有可出战角色（未在场/非冷却）时，建筑部署与商店购买必须保留其最低部署费（`UnitCardCost`）。
- `TryBuildDeploy`：建筑桶检查预留；`StanceTier` 的 Develop 档补 `StaminaIncome`（猎鹿人餐馆）。
- `AITuningConfig` 字段（资产缺省走 C# 默认值，Inspector 可调）：
  `购买角色分 70 / 购买建筑分 45 / 购买物品分 20 / 商店购买保留摩拉 0 / 物品治疗门槛 8 / 炼金清理分 22 /
  炼金溢出预警次数 1（保留）/ 炼金滞止秒数 8 / 切换建立活跃分 10 / 切换延奏最低分 25 / 切换延奏最短间隔秒 2 /
  切换延奏同角色间隔秒 6 / 延奏续层折减百分比 50`。

## 8. 离线观察与自检

### 8.1 `Assets/_Scripts/Editor/Tool/AiObservationRunner.cs`

- 编辑器域无 Play 运行真实 `BattleSimState + RTSFlowController + PlayerQuotaBrain(BindOffline)`。
- 1v1 双 AI（默认 Grandmaster/经济家）、AI 默认卡组、初始 200/60、协议核心；可配 seed/Fog/难度/人格/时长。
- 每逻辑秒对齐真实协程节奏调用一次 `Decide` 并 `OnSubmitAction`（含 `PrepareAutoSwitch` 自动切换同源）。
- 输出：终局/时长、各玩家行动类型统计、被拒行动（含 Skill 槽位/目标诊断）、空过秒数/最长空窗、每 10 秒时间线（摩拉/体力/核心 HP/组号/手牌/牌库/商店/单位数/建筑）、可选逐动作轨迹。
- 菜单：`Tools/TG/AI 对局观察（离线·1v1 双 AI）`。

### 8.2 `Assets/_Scripts/Editor/Tool/AiDeckActionSelfTest.cs`

菜单 `Tools/TG/AI 牌库经济自检`，7 项断言：

1. 商店购买优先（旗帜）；
2. 购买执行（扣 50、入组末 `PurchasedFreeDeploy`）；
3. 角色预留阻止抢钱购买；
4. 食物用于受伤角色；
5. 主动炼金焚烧货币卡（2 星 = 2 摩拉）；
6. 初始无限角色卡不被炼金；
7. `SwitchOutroEnabled` 下不生成 Enso Skill 行动。

## 9. 预期行为

- 商店区购买、物品使用/装备、炼金、角色切换延奏与基础部署/技能均可被 AI 使用；经济/商店/物品/装备/炼金/延奏/升命全链路参与对局。
- Skirmish 开局 T2–T6 空过：迷雾 Unexplored + T0 安柏后角色卡共享 CD + 无可烧废卡，属于当前规则节奏。
- 2～4 秒连切延奏：玩家级 2 秒 / 同角色 6 秒节流约束内的蒙德延奏玩法。
- 被压制时可出现较长空过（无伤员、无就绪角色卡、无能量延奏未就绪、相持）；属战况压制而非停摆。
- 离线观察与实机时长差异来自实机协程 `SubmitDelaySeconds = 0.4s` 与实时帧驱动节拍。
- 日志可观测性：`TryBuildDeploy` 早退路径不打印 `[配额脑] 配额=DeployUnit` 行，部署事实以 `[DeployUnit]` 行与 replay submit 为准。

## 10. 已知限制与待办

- 契约（Contract）号令 AI 档未实现（行秋/璃月实装批统一接）。
- 空过率偏高（约 50%～75% 秒数）：1 行动/秒 + 角色卡共享 CD（3★ 15 秒）+ 经济瓶颈（落后方被掠夺至无钱）；属于当前规则节奏，不是 AI 停止工作；离线观察工具输出空过/最长空窗便于后续评估。
- 镜像/对等策略 + 穷经济时可能持续较久，属对局平衡/推进问题（三脑领域）。
- AI 不购买未实装角色（琴/诺艾尔）；不主动买卖/升级建筑（建筑升级入口当前对局未开放）。
- 炼金会把牌库烧到 0（只剩角色卡后再满命/消耗），此后手牌清空，只能靠建筑产线与商店；属循环牌库设计边缘态，观察中仍可终局。
- 离线观察以编辑器域同步推进，不渲染；画面/表现层仍由用户实机验证。
- 可调项：落后方被压制时对新阵亡角色反复升命的投入（`升命投资分 50` 是否加“战况劣势时降低”）；`UnitView.Video` 偶发帧停重试警告（表现层）。
- 已知测试夹具问题：`ReplayRunner.SelfTest()` 报“录制自测未实际到账”4 条、`ReplayRunner.FrameSyncPipelineSelfTest()` 10 项失败，测试夹具尚未与当前循环牌库/建筑规则同步。
