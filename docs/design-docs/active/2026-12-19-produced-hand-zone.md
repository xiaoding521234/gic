# 建筑产卡商店区规则（2026-12-19）

> 状态：已实现，编辑器域自检 `Tools/TG/循环牌库自检` PASS；编译 0 错。
> 关联：[建筑随机产线](2026-12-15-building-production-random-lines.md)、[手牌与牌库细化](2026-12-13-deck-hand-refinement.md)、[物品堆叠与炼金充能](2026-12-15-item-stacking-alchemy-charges.md)。

## 1. 背景

后期建筑数量增多后，建筑产卡（Produced 待购卡）进入循环牌库并插队到当前轮换窗口，手牌 2 格被产卡淹没。本批把建筑产卡移出牌库，改为手牌区独立商店区。

## 2. 规则

1. **产卡不进牌库**：建筑周期产卡不再写入 `BattleCardBelt`，而是写入玩家的手牌区产卡队列（`PlayerResourceState.producedHand`，`Produced` 待购语义不变）。
2. **手牌区最多展示 2 种产卡**：队列前 2 项展示在手牌区右侧商店区；同种卡合并数量（显示 `×N`），按卡种计种数。
3. **顺延与过期**：本轮未能展示的品种留在队列中，顺延到下次有效轮换出现；展示过的 2 种在下次有效轮换（打出/炼金标准手牌使牌库组号增加）时消失（未购买即过期）。
4. **购买**：商店区展示中的卡单击购买，只扣摩拉并把已购卡（`PurchasedFreeDeploy`）插入左侧标准手牌末尾；购买不换组、不算有效轮换、不推进产线。买空的展示槽保留到下次有效轮换统一过期，顺延项不提前补位。
5. **使用**：购买后进入标准手牌的卡正常打出/部署/炼金，算有效轮换（与普通手牌一致）。
6. **第 2 座起只 +1**：`RandomTwoEligible` 建筑（餐馆/总部/教堂）第 1 座每周期仍随机两种各 1；同类型第 2 座及以后每座只随机一种 ×1。`RandomOneEligible`（炼金工坊）与 `AllEligible`（协议核心）本来就只产 1 张，不变。
7. **上限**：沿用「每品种 = 完工数 × max(1, productionDeckCap)」，统计手牌区产卡队列（展示 + 顺延）总数；达到上限的品种退出随机候选。
8. **旗帜赠卡不变**：完工赠送的餐馆/炼金工坊仍为 `PurchasedFreeDeploy` 直接进入牌库，不属于待购产卡。
9. **UI**：屏幕左是手牌、右是商店区——手牌槽位右端锚定在炼金台左侧，新卡从右侧加入时已有手牌整体左移让位；商店区卡牌与手牌壳 0.7 同大。
    - 2026-12-20 实测修正：商店区卡牌由 0.62 调到 0.7（与手牌卡同尺寸、同底边）。
    - 2026-12-20 布局改版：炼金台与牌库**固定居中不动**（`炼金台位置=(-95,4)`、`牌库位置=(95,4)`），手牌向左展开、商店向右展开；新增下一轮预告与轮换飞行动画、牌库连续滚动面板。详见 [底部手牌区布局 + 下一轮预告 + 牌库连续滚动](2026-12-20-bottom-hand-zone-preview.md)。
10. **炼金充能**：每 10 秒恢复 1 次（2026-12-19 由 6 秒改为 10 秒；初始 5 次、上限 10 次不变）。

## 3. 实现

- `BattleSnapshot.cs`：新增 `ProducedHandCardState`；`PlayerResourceState.producedHand` + `producedHandStateVersion`。
- `BattleSimState.Deck.cs`：`ProducedHandShowLimit = 2`、`ProducedHandFor` / `CountProducedHand` / `AddProducedHandCard` / `ExpireShownProducedHand` / `FindProducedHandCard`；`TryPurchaseProduced` 改为按 `buyCardType/buyCardValue` 从商店区展示项购买并插入标准手牌末尾；`RestoreDeckResources` 恢复产卡队列；`UsesDealtCard` 移除 `PurchaseProducedCard`。
- `BattleCardBelt.cs`：新增 `AppendPurchasedToDealt`（已购卡插入当前标准手牌末尾，不换组，游标不重复发牌）。
- `BuildingProductionSystem.cs`：`AdvanceGroup` 先过期本轮展示产卡再推进产线；产出写产卡队列（`AddProducedHandCard`）不再 `GainDeckCard`/`InsertPriority`；`ProduceOutputs` 第 2 座起单抽；上限统计改 `CountProducedHand`。
- `BattleResolver.cs`：`PurchaseProducedCard` 段追加已购卡 `CardGain/ItemGain` 命令。
- `BattleSimState.cs`：`TakeSnapshot` 复制产卡队列。
- `RTSFlowController.cs`：状态 hash 折叠产卡队列；`ValidateSubmittedAction` 为 `PurchaseProducedCard` 单独校验 `buyCardType/buyCardValue`；`OnDeckActionResolved` 覆盖 `PurchaseProducedCard`。
- `BattleContentFingerprint.cs`：指纹域 `GIC/battle-content/5`，规则版本数字 3。
- `BattleMessages.cs`：`CurrentRulesVersion = 18`。
- `BattleRecorder.cs`：`ProducedHandZoneFormat = 30`（`CurrentFormat`）。
- `BattleHud.cs` / `BattleHud.Deck.cs` / `BattleHud.HandCards.cs` / `BattleHud.ProducedHand.cs` / `BattleHud.BottomLayout.cs` / `BattleHud.Previews.cs`：布局、预告、动画与商店区构建/刷新/单击购买（详见 2026-12-20 布局改版文档）。
- `ReplayRunner.DeckRotation.cs`：自检断言按新语义重写。

## 4. 验证

- `unity_editor.refresh`：编译 0 错 0 警。
- 编辑器域 `ReplayRunner.CheckDeckRotation()`（反射调用）：PASS。

## 5. 待用户实测项

1. 餐馆/总部到点后，产卡出现在手牌区右侧商店区（最多 2 种，同种显示数量），标准手牌与商店区间距清晰。
2. 下次有效轮换（打出/炼金标准手牌）后，本轮展示过的产卡消失；此前顺延的品种出现。
3. 单击商店区卡片购买：扣摩拉，卡出现在标准手牌最右侧；牌库组号不变、产线倒计时不推进。
4. 购买后的卡打出/部署后正常换组并推进产线（有效轮换）。
5. 同类型第 2 座建成后，到点该座只多产 1 张（第 1 座仍产 2 张）。
6. 联机/回放状态一致（规则版本/回放格式已升级，旧录制需重录）。
