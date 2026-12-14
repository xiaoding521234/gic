# 手牌与牌库细化（2026-12-13）

> 目标：把「循环牌库、两两发牌、炼金过牌」这套机制按用户口径收紧：按组轮换、牌库只读、建筑产卡延后付费、货币卡也进牌库。

## 1. 用户口径

1. 手牌按组轮换，不逐张滚动：ABCDE 当前组 AB，操作后整组轮换到 CD。
2. 背包（战斗内牌库面板）只能看牌库，不能修改牌序。
3. 建筑产出的卡不先付费入库：卡进入牌库，打出时才扣费；也可以炼金。
4. 所有卡都应进入牌库；摩拉、体力这类无功能物品卡也一样，它们可以炼金来过牌。

## 2. 实现

### 2.1 按组轮换（已存在语义的确认与界面强化）

- 权威：`BattleCardBelt.GroupSize = 2`；`Play`/`Alchemize` 成功后 `Deal()` 一次性发下一整组，未打出的同组卡留在牌库、等下一轮绕回。
- 牌库面板（`BattleHud.Deck.cs`）：
  - `‹ ›` 与滚动改为**每次移动一整组**（`GroupSize × stride`）；`ScrollRect` 停用，避免逐张自由滑动。
  - 卡面序号改为「组.位」（1.1、1.2、2.1…），组间加分隔线。
  - 状态标签按组：当前两组标「本组」，下一组两张标「下一组」。

### 2.2 牌库只读

- 移除战斗内牌库面板的 `DeckCardReorderDrag` 绑定与拖动滚动；面板只保留查看和按组翻页。
- 协议 `ActionType.ReorderDeck` 保留为预留路径（旧回放/编辑器夹具仍可重演），但实时 UI 不再产生该行动。
- 大厅背包的卡组编辑不在本批范围（待用户确认是否也要只读）。

### 2.3 建筑产卡：入库、打出付费

- 新来源 `HandCardSource.Produced`：建筑生产入库卡，产卡不扣摩拉，打出时按购买价付费。
- `BuildingProductionSystem`：
  - `Produce` 只写牌库（`GainDeckCard`，来源 `Produced`），不再 `TrySpendMora`。
  - 在库上限=`每座完工建筑每种卡各 1 张未打出产卡`（`AtPendingCap`，按 `CompletedCount` 计算），防止无付费门槛后无限灌库。
  - 完工赠送卡（旗帜送餐馆/炼金工坊）仍是 `PurchasedFreeDeploy` 免费卡。
  - 产出卡品种允许摩拉/体力（不再排除），与第 4 条一致。
- 付费出口：
  - 单位卡：既有部署价（=购买价）扣费路径直接生效。
  - 物品/装备卡：`BattleSimState.ProducedDueCost`（星级摩拉价值）在 `UseItemExecutor` / `EquipItemExecutor` 校验并追加 `MoraSpendEffect`。
  - HUD 预检：生产物品卡摩拉不足时按 `HandPlayBlockReason.Mora` 变红/弹提示。
- 炼金：生产卡与其他卡一致，`TryAlchemize` 只按星级给摩拉，不额外收费。

### 2.4 摩拉/体力卡进牌库

- `GainDeckCard` 是牌库装配单源：货币卡也作为真实卡实例 `Append`，资源池仍由 `ApplyMoraDelta/ApplyStaminaDelta` 维护。
- 货币卡是**一张带数量的叠卡**（不是 N 个卡位）：数量=牌库条目数量（初始档摩拉 100 / 体力 100，上限 `maxStack`），卡面数量角标显示真实张数；AI 默认卡组各带 1 张。炼金每次从叠里烧 1 张（5 秒冷却）并轮换本组，叠有剩余时留在牌库等下一轮。
- 快照：货币叠卡的数量原样往返（不再被资源池余额覆盖）；`BattleCardBelt.TryRestore` 允许货币叠卡与 `Produced` 来源。
- 技能材料池：排除货币卡与 `Produced` 卡（货币消耗走资源池；生产卡必须在实际打出时付费，不能被技能免费吃掉）。

## 3. 关键文件

- `Assets/_Scripts/Data/Battle/Protocol/BattleSnapshot.cs`（`HandCardSource.Produced`、`IsProduced`）
- `Assets/_Scripts/Battle/Flow/BattleCardBelt.cs`（材料池过滤、快照恢复、`CountProduced`）
- `Assets/_Scripts/Battle/Flow/BattleSimState.cs`（`GainDeckCard`、快照货币 count）
- `Assets/_Scripts/Battle/Flow/BattleSimState.Deck.cs`（`ProducedDueCost`）
- `Assets/_Scripts/Battle/Flow/BuildingProductionSystem.cs`（不付费、在库上限、赠送分离）
- `Assets/_Scripts/Battle/Flow/UseItemExecutor.cs` / `EquipItemExecutor.cs`（生产卡打出扣费）
- `Assets/_Scripts/Battle/Flow/BattleDeckBuilder.cs` / `UI/Screen/Battle/BattleScreen.cs`（货币卡入牌库）
- `Assets/_Scripts/Battle/View/BattleHud.Deck.cs` / `BattleHud.HandCards.cs`（只读、按组翻页、生产物品预检）
- `Assets/_Scripts/Editor/Tool/ReplayRunner.DeckRotation.cs`（自检）
- 本地化 UIText 84007/84009/84011（五语言）

## 4. 验证与待确认

- 编译：Tuanjie 编辑器重编译通过（仅既有 `PetTtsClient CS0414` 警告）。
- 自检：`Tools/TG/循环牌库自检` 已补组轮换/货币卡/延后付费断言，需在编辑器菜单执行。
- 待用户拍板：
  1. 大厅背包的卡组编辑是否也要改为只读。
  2. 建筑产卡在库上限采用「每座完工建筑每种 1 张」；是否需要按 `stockCap` 放宽。
  3. 生产物品卡是否需要卡面直接显示「打出价格」。
  4. 货币叠卡炼金目前每次烧 1 张（5 秒冷却）；是否需要「整叠炼金」或按数量选择。
