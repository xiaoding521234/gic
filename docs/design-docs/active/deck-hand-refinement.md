# 手牌与牌库细化

> 范围：循环牌库按组轮换、战斗内牌库只读、建筑产卡来源与付费、物品堆叠与炼金充能衔接。
> 关联：[卡牌与建筑系统设计](card-building-overhaul.md)、[建筑随机产线](building-production-random-lines.md)、[物品堆叠与炼金充能](item-stacking-alchemy-charges.md)、[建筑产卡商店区规则](produced-hand-zone.md)、[底部手牌区布局](bottom-hand-zone-preview.md)。

## 1. 规则

### 1.1 手牌按组轮换

- 权威：`BattleCardBelt.GroupSize = 2`；`Play` / `Alchemize` 成功后 `Deal()` 一次性发下一整组，未打出的同组卡留在牌库、等下一轮绕回。
- 牌库按两张一组轮换：当前组（AB）打出/炼金后发出下一组（CD）。
- 战斗内牌库面板只读，只能查看与滚动；卡组编辑在大厅背包进行。
- 所有卡都进入牌库；摩拉、体力作为真实卡实例存在，可炼金过牌。
- 建筑产卡不先付费入库：`Produced` 待购卡进入手牌区产卡队列并在商店区展示，购买时才扣摩拉；购买后成为 `PurchasedFreeDeploy`，可正常打出、部署或炼金。

### 1.2 牌库面板

- 战斗内牌库面板只读，不挂 `DeckCardReorderDrag`，不支持拖动改序。
- 全部卡牌连续横向排列（步长 165），通过拖拽/滚轮滚动（`_deckScroll`：horizontal、Elastic 0.1、inertia、deceleration 0.135、sensitivity 30），底部带横向滚动条；无分组分隔、翻页按钮与页码。
- 保留「组.位」卡面序号（1.1、1.2、2.1…）与「本组/下一组」标签；打开时聚焦当前组。
- 协议 `ActionType.ReorderDeck` 作为预留路径保留，已有回放录制与编辑器夹具仍可重演；实时 UI 不产生该行动。

### 1.3 建筑产卡来源与付费

- `HandCardSource.Produced` 表示建筑生产入库的**待购卡**，产卡本身不扣摩拉。
- 周期产卡只按所属玩家的有效手牌组轮换推进，不读现实时间；完工赠卡在完工时结算。
- 各建筑共享倒计时与随机品种见 `building-production-random-lines.md`；产卡队列、商店区展示/顺延/过期、购买插入标准手牌末尾与第 2 座起单抽规则见 `produced-hand-zone.md`。
- 所有产卡上限只统计 `Produced` 待购数量（展示 + 顺延）；普通来源和已购卡不占额度，满上限的品种不参与随机。
- 完工赠送卡（旗帜送餐馆/炼金工坊）是 `PurchasedFreeDeploy` 免费卡，直接进入牌库。
- 产出卡品种允许摩拉/体力等无功能物品，可堆叠显示；购买出口为 `ActionType.PurchaseProducedCard`，每次只购买 1 个。
- 购买不消费物品、不增加 `Group`、不触发产线；购买失败不扣款、不拆堆、不改来源。
- 待购卡与其他卡一致：炼金按星级给摩拉，不额外收费；购买后进入标准手牌，正常参与打出/使用/装备/炼金与轮换。

### 1.4 物品堆叠与炼金充能

- `BattleSimState.GainDeckCard` 是牌库装配单源；货币卡也是真实卡实例；资源池由 `ApplyMoraDelta/ApplyStaminaDelta` 维护。
- 物品按「物品 ID + 装备耐久 + 购买状态」堆叠：`Regular` 与 `PurchasedFreeDeploy` 同属已拥有，`Produced` 待购独立；角色和建筑不堆叠。
- 无功能物品单击时复用 `SubmitAlchemy` 快速炼金：非武器/配件且没有 `effects` 即属于此域；每次只烧 1 个，奖励、动画和 Host 校验与手动放入炼金台一致。
- 炼金台初始 5 次、上限 10 次，每 10 秒恢复 1 次；0 次时禁用。满池首次消耗重新计时，未满时消耗不重置进度。
- 快照：所有物品堆的数量、当前手牌、炼金次数和充能拍完整往返；状态 hash 包含 `HandCard.count`。
- 技能材料池排除货币卡与 `Produced` 待购卡；材料预留和扣除均按堆中 `count` 计算。
- 详细规则见 `item-stacking-alchemy-charges.md`。

## 2. 关键文件

- `Assets/_Scripts/Data/Battle/Protocol/BattleSnapshot.cs`（`HandCardSource.Produced`、`IsProduced`、`ProducedHandCardState`）
- `Assets/_Scripts/Battle/Flow/BattleCardBelt.cs`（材料池过滤、快照恢复、`CountProduced`、堆叠、炼金充能）
- `Assets/_Scripts/Battle/Flow/BattleSimState.cs`（`GainDeckCard`、快照货币 count）
- `Assets/_Scripts/Battle/Flow/BattleSimState.Deck.cs`（`ProducedDueCost`、产卡队列、`TryPurchaseProduced`）
- `Assets/_Scripts/Battle/Flow/BuildingProductionSystem.cs`（产卡队列、待购上限、共享产线）
- `Assets/_Scripts/Battle/Flow/UseItemExecutor.cs` / `EquipItemExecutor.cs`（物品支付与服务端校验）
- `Assets/_Scripts/Battle/Flow/BattleDeckBuilder.cs` / `UI/Screen/Battle/BattleScreen.cs`（货币卡入牌库、初始建筑有限来源）
- `Assets/_Scripts/Battle/View/BattleHud.Deck.cs` / `BattleHud.HandCards.cs` / `BattleHud.ProducedHand.cs`（只读牌库滚动、手牌与商店区）
- `Assets/_Scripts/Editor/Tool/ReplayRunner.DeckRotation.cs`（自检）
- 本地化 UIText 84007/84009/84011（五语言）

## 3. 待办

- 大厅背包的卡组编辑是否也要只读。

## 4. 验证要点

- 当前组两张；成功打出/使用/装备/炼金后整组轮换到下一组，未打出的同组卡留在牌库并绕回。
- 战斗内牌库面板只读，连续滚动可查看全部卡牌，序号与「本组/下一组」标签正确，打开时定位当前组。
- 货币卡作为真实卡入牌库，可炼金；物品堆叠数量和 `HandCard.count` hash 正确。
- 商店区购买只扣摩拉、只买 1 个、不换组、不推进产线、不触发产线；已购卡插入标准手牌末尾。
- 无功能物品单击快速炼金，每次只烧 1 个；炼金次数、充能拍、牌库顺序在 Host/客户端/回放一致。
