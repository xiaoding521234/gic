# 手牌与牌库细化（2026-12-13）

> **2026-12-19 更新**：建筑产卡（Produced）已移出循环牌库，改入手牌区商店区（展示 2 种、顺延、下次有效轮换消失；购买后插入标准手牌末尾），不再插队到当前轮换窗口。以 [建筑产卡商店区规则](2026-12-19-produced-hand-zone.md) 为准。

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

### 2.3 建筑产卡：入库、单击购买

- `HandCardSource.Produced` 表示建筑生产入库的**待购买卡**，产卡本身不扣摩拉。
- `BuildingProductionSystem`：
  - 周期产卡只按所属玩家的有效手牌组轮换推进，不再读取现实时间；完工赠卡仍在完工时结算。
  - 协议核心首次 1 次有效轮换产一面西风旗帜，此后每 20 次产一面；其他建筑后续改为同种共享倒计时、每座独立随机，现行周期与随机两种规则见 `2026-12-15-building-production-random-lines.md`。
  - `Produce` 通过 `GainDeckCard` 以 `Produced` 来源入库，不再 `TrySpendMora`；本批产卡插到当前轮换窗口并立即优先发出，原当前组顺延。
  - 所有产卡上限只统计 `Produced` 待购卡。默认上限为每座完工建筑每种卡各 1 张，核心同样为 1 张；普通来源和已购卡不占额度，满上限时不产出且暂停轮换计数。
  - 完工赠送卡（旗帜送餐馆/炼金工坊）仍是 `PurchasedFreeDeploy` 免费卡。
  - 产出卡品种允许摩拉/体力（不再排除），与第 4 条一致。
- 购买出口：
  - 单击待购卡提交 `ActionType.PurchaseProducedCard`，`BattleSimState.TryPurchaseProduced` 校验精确卡实例与 `ProducedDueCost` 价格，每次只购买 1 个。
  - 待购堆大于 1 时，原槽保留剩余待购数量，已购 1 个插入后一位并加入当前手牌；当前组可暂时超过两张，下一轮换恢复两张。
  - 购买不消费物品、不增加 `Group`、不触发产线；插入新槽时只为保持原下一牌位置修正游标。已购物品在下一次轮换时并入牌头同键堆。
  - HUD 预检摩拉不足时仍按 `HandPlayBlockReason.Mora` 提示，失败不扣款、不拆堆、不改来源。
- 炼金：待购卡与其他卡一致，`TryAlchemize` 只按星级给摩拉，不额外收费。

### 2.4 物品堆叠与炼金充能（2026-12-15 修订）

- `GainDeckCard` 是牌库装配单源：货币卡也作为真实卡实例 `Append`，资源池仍由 `ApplyMoraDelta/ApplyStaminaDelta` 维护。
- 所有物品按「物品 ID + 装备耐久 + 购买状态」堆叠：`Regular` 与 `PurchasedFreeDeploy` 同属已拥有，`Produced` 待购独立；角色和建筑不堆叠。数量角标显示真实数量，获得即合并，轮换时向牌头整理。
- 无功能物品单击时直接复用 `SubmitAlchemy` 快速炼金：非武器/配件且没有 `effects` 即属于此域，不写货币名称特判；每次只烧 1 个，奖励、动画和 Host 校验与手动放入炼金台一致。
- 炼金台初始 5 次、上限 10 次，每 10 秒恢复 1 次（2026-12-19 由 6 秒改为 10 秒）；0 次时禁用。满池首次消耗重新计时，未满时消耗不重置进度。
- 快照：所有物品堆的数量、扩展当前手牌、炼金次数和充能拍原样往返；状态 hash 包含 `HandCard.count`。
- 技能材料池：排除货币卡与 `Produced` 待购卡；材料预留和扣除均按堆中 `count` 计算。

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
- 仍待用户拍板：
  1. 大厅背包的卡组编辑是否也要改为只读。
  2. 建筑产卡在库上限采用「每座完工建筑每种 1 张」；是否需要按 `stockCap` 放宽。
- 2026-12-15 已拍板：待购物品显示购买价；所有物品按性质堆叠；拆堆购买可扩展当前手牌；炼金改为初始 5、上限 10、每 6 秒恢复 1 次（2026-12-19 改为每 10 秒恢复 1 次）。详见 `2026-12-15-item-stacking-alchemy-charges.md`。
