# 底部手牌区布局 + 下一轮预告 + 牌库连续滚动（2026-12-20）

> 关联：[建筑产卡商店区规则](2026-12-19-produced-hand-zone.md)、[手牌与牌库细化](2026-12-13-deck-hand-refinement.md)。

## 1. 背景

实测发现两个问题：
1. 从商店区购买两张卡后，标准手牌向左扩展被炼金台遮住；且炼金台/牌库随布局外移时手感不直观。
2. 牌库面板按两张一组分页、用 ‹ › 翻页，不能连续查看全部卡牌。

本次拍板：
- **炼金台与牌库固定在屏幕底部中间不动**；标准手牌贴在炼金台左侧、向右端锚定向左展开；商店区贴在牌库右侧。购买扩充时手牌向左展开，不遮挡、不滚动。
- **下一轮预告**：手牌区左下角显示下一组标准手牌，商店区右下角显示下次轮换将上架的产卡；预告卡大小为手牌卡的 0.5 倍（缩放 0.35 = 手牌壳 0.7 × 0.5）。
- **轮换动画**：轮换时手牌区旧卡、商店区旧卡都从画布底部中间飞出（缩小淡出）；手牌预告卡飞入手牌槽、商店预告卡飞入商店槽；预告本身淡入上浮。购买获得的卡从商店卡位置飞入手牌末尾，已有手牌平滑左移让位。
- **牌库面板**：连续横向排列全部卡牌，可拖拽/滚轮滚动（惯性 + 弹性，参考背包界面 ScrollView），底部带横向滚动条；移除分组分隔、翻页按钮与页码。

## 2. 布局数值（HandZone 局部坐标，中心 x=0）

- **采用 Unity 自带布局组件驱动**（2026-12-20 修正：首版手写 anchoredPosition 与手牌 ScrollRect 冲突——3 张手牌时 ScrollRect 被重新启用并把 HandContent 位置重置为 0，导致手牌与炼金台/牌库重叠）：
  - `CenterPlates`：`HorizontalLayoutGroup`（MiddleCenter，间距 `侧板间距 = 32`）+ `ContentSizeFitter`（水平/垂直 PreferredSize），锚定 HandZone 底部居中（`侧板底边偏移 = -5.5`），装炼金台/牌库（各 158×139），固定不动。
  - `HandCluster`：`HorizontalLayoutGroup`（LowerRight，间距 `底部区间间距 = 18`，`childControlWidth/Height = false`，`childScaleWidth/Height = true`）+ `ContentSizeFitter`（水平 PreferredSize）；锚定 HandZone 底部、pivot(1,0)、`anchoredPosition.x = HandRightEdgeX = -192`（炼金台左缘 - 18），宽度随子项向左自动扩展。子项顺序：`HandPreviewZone`（118.3×84，固定预留 2 个预告槽）→ `HandCards`（scale 0.7，sizeDelta = 行宽局部值 × 300，布局组按 0.7 折算）。
  - `RightCluster`：`HorizontalLayoutGroup`（LowerLeft，间距 18）+ `ContentSizeFitter`（水平 PreferredSize），锚定底部、pivot(0,0)、`anchoredPosition.x = ShopLeftEdgeX = 192`（牌库右缘 + 18）。子项：`ShopZone`（236.6×168，固定预留 2 个商店槽）→ `ShopPreviewZone`（118.3×84）。
- 手牌槽宽 = 行宽（`_handCardsRect.sizeDelta.x = count×160 + (count-1)×18`，壳 0.7 折算画布行宽）；槽内卡牌居中 `HandSlotX(i, count) = (i - (count - 1)/2) × (160 + 18)`，`HandContent.anchoredPosition = 0`。槽右缘固定在 -192：新卡加在最右时槽宽 +1 步，已有手牌左移一步、新卡落最右。
- **手牌 ScrollRect 全程停用**（`_handScroll.enabled = false`，不再按张数重新启用；横向拖动转交滚动与拖拽自动滚动路径同步关闭），并关闭 `HandViewport` 的 `RectMask2D` 裁剪（避免飞入/左扩卡被裁）。
- `UpdateHandHover` 暂停分支不再写 `_handCardsRect.anchoredPosition`（HandCards 位置归布局组驱动）。
- 布局自检（编辑器域模拟三组布局组）：n=2/3/4 手牌时 cards [-428.6,-192] / [-553.2,-192] / [-677.8,-192]，预告 [-564.9,-446.6] / [-689.5,-571.2] / [-814.1,-695.8]，炼金台 [-174,-16]、牌库 [16,174]、商店 [192,428.6]、商店预告 [446.6,564.9] 均无重叠。
- 所有布局字段（`侧板间距`、`侧板底边偏移`、`底部区间间距`、`布局让位速度`、`预告卡缩放`、`商店区卡牌缩放`、`商店区卡间距`）均在 `BattleHud` Inspector 可调。

## 3. 数据与动画

- **手牌预告内容**：`BattleCardBelt.NextGroupStart(count)` 起的下一组（最多 2 张，循环回绕）。
- **商店预告内容**：`producedHand` 队列中 `min(2, count)` 之后的至多 2 项（下次轮换过期展示项后将上架的产卡）。
- **轮换匹配**：手牌预告卡与新手牌按 `HandEntryKey`（牌库实例 `instanceId`）匹配；商店预告卡与新商店卡按 `cardType:cardValue:durability` 匹配；匹配到的卡从预告卡世界位置与缩放飞入目标槽（`FlyHandCardInFromWorld` / `AnimateShopCardIn`）。
- **退场**：`RetireFloatingCardToBottomCenter` 统一处理手牌与商店旧卡——飞向画布底部中间（`CanvasBottomCenterWorld` 下方 40），缩小到 42%、轻微旋转、后半程淡出，0.30s，按序错峰 0.022s。
- **购买**：点击商店卡时记录其世界位置（`PendingPurchaseFlight`）；确认后新卡从商店飞入手牌末尾（`AnimateHandRekey`），已有手牌从旧位置指数趋近新槽位（`ApplyHandYield` 跳过飞行中的卡）。
- **非轮换商店变化**（购买扣减/买空）：`ReconcileShopCards` 保留未变卡只更新数量角标，买空淡出移除。
- **预告入场**：`PreviewCardAppear` 淡入 + 0.82→1 缩放 + 上浮 10，0.22s，错峰 0.03s。
- **牌库面板**：`_deckScroll` 启用（horizontal、Elastic 0.1、inertia、deceleration 0.135、sensitivity 30），`BuildDeckScrollbar` 生成底部横向滚动条并绑定 `horizontalScrollbar`（AutoHide）；`RefreshDeckBackpack` 连续排列（步长 165），保留组序号与「本组/下一组」标签，打开时聚焦当前组。
- **商店卡拖拽**（2026-12-20 追加）：
  - 商店卡可拖动：拖到**出牌区**（顶部 75%）= 购买并打出；拖到**手牌区**（`HandCluster` 矩形，含预告区）= 购买（卡进手牌末尾）；拖到其他区域 = 取消并飞回商店原位。点击仍走原购买逻辑。
  - 拖拽期使用独立影子卡（复制商店卡外观挂到 `HandDragLayer`，关闭 Button/Hover/raycast），原商店卡隐藏；影子跟随指针、带倾斜/缩放与出牌区边界提示（摩拉不足或打出条件不满足时边界变红，松手 toast 原因且不购买）。取消时影子 0.18s 飞回原卡位置后恢复原卡显示。
  - 拖到手牌区松手：记录影子世界位置/缩放为 `PendingPurchaseFlight`，购买确认后新卡从松手位置飞入手牌末尾。
  - 拖到出牌区松手：记录 `PendingShopPlay`（松手屏幕坐标/世界中心 + 购买前手牌键基线）；购买确认且手牌重建出新卡后，新卡直接抬到松手位置并走 `HandleHandCardPlayed` 打出流程（建筑若松手在棋盘合法格直接落点，否则进入瞄准；物品进入使用/装备瞄准）。
  - 互斥：与手牌拖拽一次只允许一张；进入炼金模式/牌库/布局编辑/轮换/阶段离开手牌态时自动取消商店拖拽。
- **右键快速炼金**（2026-12-20 追加）：右键默认绑定 `CloseUI`（会走 `BattleScreen.Close` 弹退出确认）。`BattleScreen.Close` 在弹退出确认前先询问 `BattleHud.TryQuickAlchemyFromRightClick()`：右键按下且指针落在手牌卡上时消费右键，关闭卡详情/技能弹窗并直接 `SubmitAlchemy(slot)`（不要求先进炼金模式）；炼金次数不足提示 `Battle_AlchemyCooling`，其它失败提示 `Battle_DeckActionRejected`；未命中手牌卡或处于瞄准/布局编辑/牌库/拖拽中等状态时返回 false，保持原 `CloseUI` 行为（ESC 与空白处右键仍打开退出确认；炼金模式/牌库打开时右键仍优先关闭对应面板）。

## 4. 实现文件

- 新增 `BattleHud.BottomLayout.cs`：布局字段、三组布局容器（CenterPlates/HandCluster/RightCluster，HorizontalLayoutGroup + ContentSizeFitter）、`BuildBottomLayout` / `ApplyBottomLayoutNow` / `RebuildBottomLayout` / `UpdateBottomLayout`、`CanvasBottomCenterWorld`。
- 新增 `BattleHud.Previews.cs`：`预告卡缩放`、预告区构建、手牌/商店预告刷新与入场动画、`CapturePreviewFlights`。
- 新增 `BattleHud.ShopDrag.cs`：商店卡拖拽状态机（影子卡、出牌区/手牌区判定、预检、取消飞回）、`PendingShopPlay` 购买并打出消费、`SubmitProducedPurchase` 统一购买提交。
- `BattleHud.ProducedHand.cs`：商店卡列表（`ShopCardEntry`，含 hover 引用）与对账、轮换飞入/飞出、购买来源捕获（`PendingPurchaseFlight`）、挂接拖拽转发器。
- `BattleHud.DealAnimation.cs`：`RetireFloatingCardToBottomCenter`、`AnimateIncomingDeal(previewFlights)`、`FlyHandCardInFromWorld`、`AnimateHandRekey`。
- `BattleHud.cs`：`RefreshConfirmedHud` 串接旋转标记与预告刷新；`RefreshHand` 返回是否轮换并传递购买来源；`RebuildHandCards` 捕获旧位置/预告飞行。
- `BattleHud.Deck.cs`：移除旧左右件位置字段与页码/翻页按钮，改连续滚动 + 滚动条；`UpdateDeckHud` 每帧 `UpdateBottomLayout()`。
- `BattleHud.HandCards.cs`：移除 `手牌右端偏移` 字段；`ApplyHandYield` 跳过飞行中的槽位。
- `BattleHud.Deck.cs` `BuildDeckHud`：手牌壳加宽并关闭视口裁剪；记录 `_dealRail`。

## 5. 验证

- `unity_editor.refresh`：编译 0 错 0 警。
- 编辑器域 `ReplayRunner.CheckDeckRotation()`：PASS（演算层未改动）。

## 6. 待用户实测

1. 炼金台/牌库固定在屏幕底部中间；连续购买多张卡后手牌向左展开，最左卡完整可见不被炼金台遮挡。
2. 手牌区左下角出现 0.5 倍大小的下一轮预告（下一组两张），商店区右下角出现下次轮换将上架的产卡预告。
3. 打出/炼金触发轮换：手牌旧卡与商店旧卡向底部中间飞出缩小淡出；手牌预告卡飞入手牌槽，商店预告卡飞入商店槽；新预告淡入。
4. 购买商店卡：卡从商店位置飞入手牌末尾，已有手牌平滑左移；商店数量角标同步减少，买空后该卡淡出且槽位留空到下次轮换。
5. 点击牌库：全部卡牌连续横向排列，可拖拽/滚轮滚动（带惯性与弹性），底部滚动条随滚动变化；打开时定位到当前组。
6. 联机/回放一致性不受表现层改动影响（纯 HUD 层）。
7. 商店卡拖拽：拖到出牌区松手 → 扣摩拉购买并自动打出（建筑直接落在松手格/其他进入瞄准）；拖到手牌区松手 → 购买，新卡从松手位置飞入手牌末尾；拖到其他区域松手 → 影子飞回商店原位、不购买；摩拉不足/打出条件不满足时出牌区边界变红并 toast 原因。
8. 右键点击手牌卡 → 直接快速炼金（烧卡动画+加摩拉+扣充能），不弹出退出确认；右键点空白/棋盘/ESC 仍弹退出确认；炼金次数不足时提示冷却中。
