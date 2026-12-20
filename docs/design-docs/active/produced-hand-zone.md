# 建筑产卡商店区规则

> 关联：[建筑随机产线](building-production-random-lines.md)、[手牌与牌库细化](deck-hand-refinement.md)、[物品堆叠与炼金充能](item-stacking-alchemy-charges.md)、[底部手牌区布局](bottom-hand-zone-preview.md)。

## 1. 规则

1. **产卡不进牌库**：建筑周期产卡不写入 `BattleCardBelt`，而写入玩家的手牌区产卡队列（`PlayerResourceState.producedHand`，`Produced` 待购语义不变）。
2. **手牌区最多展示 2 种产卡**：队列前 2 项展示在手牌区右侧商店区；同种卡合并数量（显示 `×N`），按卡种计种数。
3. **顺延与过期**：本轮未能展示的品种留在队列中，顺延到下次有效轮换出现；展示过的 2 种在下次有效轮换（打出/炼金标准手牌使牌库组号增加）时消失（未购买即过期）。买空的展示槽保留到下次有效轮换统一过期，顺延项不提前补位。
4. **购买**：商店区展示中的卡单击购买，只扣摩拉并把已购卡（`PurchasedFreeDeploy`）插入左侧标准手牌末尾；购买不换组、不算有效轮换、不推进产线。同种卡合并数量时，单击一次只买 1 个。
5. **使用**：购买后进入标准手牌的卡正常打出/部署/炼金，算有效轮换（与普通手牌一致）。
6. **第 2 座起只 +1**：`RandomTwoEligible` 建筑（餐馆/总部/教堂）第 1 座每周期仍随机两种各 1；同类型第 2 座及以后每座只随机一种 ×1。`RandomOneEligible`（炼金工坊）与 `AllEligible`（协议核心）本来就只产 1 张。
7. **上限**：每品种 = 完工数 × `max(1, productionDeckCap)`，统计手牌区产卡队列（展示 + 顺延）总数；达到上限的品种退出随机候选。
8. **旗帜赠卡不变**：完工赠送的餐馆/炼金工坊仍为 `PurchasedFreeDeploy` 直接进入牌库，不属于待购产卡。
9. **UI**：屏幕左是手牌、右是商店区——手牌槽位右端锚定在炼金台左侧，新卡从右侧加入时已有手牌整体左移让位；商店区卡牌与手牌壳同为缩放 0.7、同底边。炼金台与牌库固定居中，手牌向左、商店向右展开，下一轮预告与轮换动画见 `bottom-hand-zone-preview.md`。
10. **炼金充能**：初始 5 次、上限 10 次，每 10 秒恢复 1 次；满池首次消耗重新计时，未满时消耗不重置进度。

## 2. 数据与协议

- `BattleSnapshot.cs`：`ProducedHandCardState`；`PlayerResourceState.producedHand` + `producedHandStateVersion`。
- `BattleSimState.Deck.cs`：`ProducedHandShowLimit = 2`、`ProducedHandFor` / `CountProducedHand` / `AddProducedHandCard` / `ExpireShownProducedHand` / `FindProducedHandCard`；`TryPurchaseProduced` 按 `buyCardType/buyCardValue` 从商店区展示项购买并插入标准手牌末尾；`RestoreDeckResources` 恢复产卡队列；`UsesDealtCard` 不含 `PurchaseProducedCard`。
- `BattleCardBelt.cs`：`AppendPurchasedToDealt`（已购卡插入当前标准手牌末尾，不换组，游标不重复发牌）。
- `BuildingProductionSystem.cs`：`AdvanceGroup` 先过期本轮展示产卡再推进产线；产出写产卡队列（`AddProducedHandCard`）；`ProduceOutputs` 第 2 座起单抽；上限统计使用 `CountProducedHand`。
- `BattleResolver.cs`：`PurchaseProducedCard` 段追加已购卡 `CardGain/ItemGain` 命令。
- `BattleSimState.cs`：`TakeSnapshot` 复制产卡队列。
- `RTSFlowController.cs`：状态 hash 折叠产卡队列；`ValidateSubmittedAction` 为 `PurchaseProducedCard` 校验 `buyCardType/buyCardValue`；`OnDeckActionResolved` 覆盖 `PurchaseProducedCard`。
- `BattleContentFingerprint.cs`：指纹域 `GIC/battle-content/5`，规则版本数字 3。
- `BattleMessages.cs`：`CurrentRulesVersion = 18`。
- `BattleRecorder.cs`：`ProducedHandZoneFormat = 30`（`CurrentFormat`）。
- `BattleHud.cs` / `BattleHud.Deck.cs` / `BattleHud.HandCards.cs` / `BattleHud.ProducedHand.cs` / `BattleHud.BottomLayout.cs` / `BattleHud.Previews.cs` / `BattleHud.ShopDrag.cs`：布局、预告、动画与商店区构建/刷新/购买/拖拽。
- `ReplayRunner.DeckRotation.cs`：牌库轮换自检。

## 3. 待验证

1. 餐馆/总部到点后，产卡出现在手牌区右侧商店区（最多 2 种，同种显示数量），标准手牌与商店区间距清晰。
2. 下次有效轮换（打出/炼金标准手牌）后，本轮展示过的产卡消失；顺延的品种出现。
3. 单击商店区卡片购买：扣摩拉，卡出现在标准手牌最右侧；牌库组号不变、产线倒计时不推进。
4. 购买后的卡打出/部署后正常换组并推进产线（有效轮换）。
5. 同类型第 2 座建成后，到点该座只多产 1 张（第 1 座仍按随机两种产出）。
6. 联机/回放状态一致（规则版本与回放格式包含产卡队列）。
