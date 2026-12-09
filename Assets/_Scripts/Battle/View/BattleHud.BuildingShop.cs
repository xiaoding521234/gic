using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>
    /// 建筑购买面板分件（决策八十六批E，docs/45 §7.4——BattleHud partial）：选择阶段点击
    /// 我方存活建筑（含协议核心）=选中+购买面板弹出（敌方建筑/执行阶段点击=纯查看不弹）。
    /// 面板=可购买卡横排（Card.prefab 唯一形态复用+购买价角标覆写〔部署费角标字段填 PurchaseCostOf〕
    /// +未解锁/摩拉不足灰显）+**拖卡入手牌区（下方）=购买**（拍板原文「拖入下方」——客户端预检
    /// 解锁/摩拉→SubmitAction；单机同步结算，联机到权威拍后经本地 CardGain/ItemGain 更新手牌）。
    /// 点击卡=无动作。收口=点外/换选/进瞄准（ExitAiming 同路）/阶段流转（OnPhaseChanged）/
    /// 拖起手牌（进入部署等 ClosePopup 同族）——全部经 CloseBuildingShop 单出口；
    /// 面板开态计入 BrowseUiOpen 聚合=单人局选择倒计时自动暂停（N0 同口径）。
    /// 卡行无滚动（当前建筑列表 ≤3 项；未来建筑增多时挂账扩展 ScrollRect）。
    /// </summary>
    public partial class BattleHud
    {
        private GameObject _shopRoot;
        private RectTransform _shopRow;
        private readonly List<(GameObject wrapper, ShopCardDragHandler drag, Image gray, int cost, bool locked)> _shopCards
            = new List<(GameObject, ShopCardDragHandler, Image, int, bool)>();
        private RectTransform _shopDragGhost; // 拖拽中的 wrapper 本体（跟随指针）

        [Header("建筑购买面板（结构=BuildingShopPanel.prefab；可调参数此处单源）")]
        [Tooltip("未解锁/摩拉不足卡片的灰显遮罩色（2026-10-26 T9：原字面量迁 Inspector）")]
        [SerializeField] private Color 购买灰显遮罩色 = new Color(0f, 0f, 0f, 0.55f);

        private bool BuildingShopOpen => _shopRoot != null && _shopRoot.activeSelf;

        /// <summary>选择我方存活建筑=弹购买面板（SelectUnit 尾部调用；条件不满足静默=敌方纯查看）</summary>
        private void TryOpenBuildingShop(string unitId)
        {
            if (_session == null || _session.Phase != BattlePhase.Selecting) return;
            var snapshot = _session.Player?.LatestSnapshot;
            if (snapshot == null) return;
            UnitState buildingState = null;
            foreach (var u in snapshot.units)
                if (u.unitId == unitId) { buildingState = u; break; }
            if (buildingState == null || buildingState.isCorpse != 0) return;
            if (buildingState.playerId != _myPlayerId) return; // 仅我方建筑（2v2 队友建筑=纯查看）
            var unitData = _unitConfig != null ? _unitConfig.GetUnitData(ResolveUnitName(buildingState.unitName)) : null;
            if (unitData == null || unitData.unitType != UnitType.Building) return;
            bool hasGoods = ShopCardIds(unitData).Count > 0;
            bool hasUpgrades = unitData.commercialConfig?.upgrades?.Count > 0;
            if (!hasGoods && !hasUpgrades) return;
            OpenBuildingShop(unitData, unitId);
        }

        private static UnitName ResolveUnitName(string name)
        {
            return Enum.TryParse<UnitName>(name, out var parsed) ? parsed : UnitName.Amber;
        }

        /// <summary>建件+填充（幂等复用根；每开重建卡行——灰显/摩拉态随开面板与购买后刷新）。
        /// 末尾重估 ApplyStateVisibility：SelectUnit 的调用序在面板创建**之前**（当时 BuildingShopOpen
        /// 尚 false，手牌被 acting 态隐藏）——面板激活后重估才吃到「面板开=手牌显示」规则
        /// （2026-10-22 报障①返修：顺序 bug）</summary>
        private void OpenBuildingShop(UnitConfig.UnitData buildingData, string unitId)
        {
            if (_shopRoot == null) BuildBuildingShop();
            if (_shopRoot == null || _shopRow == null) return;
            _shopBuildingData = buildingData;
            _shopBuildingUnitId = unitId;
            _shopRoot.SetActive(true);
            RebuildShopCards(buildingData);
            RebuildShopUpgrades();
            ApplyStateVisibility();
        }

        /// <summary>单位卡入手后按已更新的手牌镜像重建；物品卡统一走 OnItemGainedHandler。</summary>
        private void OnUnitCardGainedHandler(string playerId, int unitName, int amount)
        {
            if (playerId != _myPlayerId) return;
            var snapshot = _session?.Player?.LatestSnapshot;
            if (snapshot == null) return;
            PlayerResourceState myRes = null;
            foreach (var r in snapshot.resources)
                if (r.playerId == _myPlayerId) { myRes = r; break; }
            if (myRes != null) RebuildHandCards(myRes);
        }

        /// <summary>角色卡打出后按已更新的来源镜像重建；初始无限卡仅共享 CD 变化也走同一刷新。</summary>
        private void OnUnitCardPlayedHandler(string playerId)
        {
            if (playerId != _myPlayerId) return;
            var snapshot = _session?.Player?.LatestSnapshot;
            if (snapshot?.resources == null) return;
            foreach (var r in snapshot.resources)
                if (r.playerId == _myPlayerId) { RebuildHandCards(r); break; }
        }

        /// <summary>面板收口单出口（DeselectUnit/OnPhaseChanged/ExitAiming 同族调用；幂等）</summary>
        private void CloseBuildingShop()
        {
            CancelShopDrag();
            if (_shopRoot != null) _shopRoot.SetActive(false);
        }

        private void BuildBuildingShop()
        {
            // 结构真源=BuildingShopPanel.prefab（2026-10-26 fix-batch2 ①a 烘焙迁移：原运行时建件退役为
            // 寻址接线——槽契约=根下 ShopRow 容器；卡行内容（RebuildShopCards）仍为运行时数据绑定）
            var prefab = Resources.Load<GameObject>("Prefabs/Battle/BuildingShopPanel");
            if (prefab == null)
            {
                GICLog.Warn("[BuildingShop] BuildingShopPanel.prefab 缺失（Assets/Resources/Prefabs/Battle/）——面板不可用");
                return;
            }
            // 挂画布根（HandPlayZone 同款先例）：**勿挂 BattleHud 组件根**——prefab 根=3px 左边缘竖条
            // （(0,0)-(0,1) 锚），挂其下会把面板画到屏幕外（首版实证）；画布引用=_canvas 字段单源
            // （CanvasRect/手牌热区同源——GetComponentInParent<Canvas> 在 BattleHud 实例上实测返回 null）
            Transform canvasTransform = _canvas != null ? _canvas.transform : null;
            if (canvasTransform == null)
            {
                var found = GetComponentInParent<Canvas>();
                if (found != null) canvasTransform = found.transform;
            }
            if (canvasTransform == null)
            {
                GICLog.Warn("[BuildingShop] 画布引用缺失，面板不建（Bind 前点击防御）");
                return;
            }
            _shopRoot = Instantiate(prefab, canvasTransform, false);
            _shopRoot.transform.SetAsLastSibling(); // 顶栏/手牌之上（同画布后画的在上）
            _shopRow = _shopRoot.transform.Find("ShopRow") as RectTransform; // 槽寻址（prefab 契约）
            if (_shopRow == null)
                GICLog.Warn("[BuildingShop] prefab 缺 ShopRow 槽——卡行不可用");
            EnsureShopUpgradeRow();
        }

        /// <summary>开面板时构建卡行；摩拉变化只更新购买状态。</summary>
        private void RebuildShopCards(UnitConfig.UnitData buildingData)
        {
            foreach (var entry in _shopCards)
                if (entry.wrapper != null) Destroy(entry.wrapper);
            _shopCards.Clear();
            _shopStockLabels.Clear();

            if (_handCardPrefab == null)
                _handCardPrefab = Resources.Load<GameObject>("Prefabs/Backpack/Card");
            if (_handCardPrefab == null) { GICLog.Warn("[BuildingShop] Card.prefab 未找到"); return; }

            var itemConfig = CardConfigResolver.Instance?.ItemConfig;
            var cardIds = ShopCardIds(buildingData);
            int count = cardIds.Count;
            const float cardW = 150f, cardH = 225f, gap = 24f;
            float totalW = count * cardW + (count - 1) * gap;
            for (int i = 0; i < count; i++)
            {
                var cardId = cardIds[i];
                if (!cardId.TryGetPurchaseCost(_unitConfig, itemConfig, out int cost)) continue;
                bool locked = IsShopCardLocked(cardId);

                var wrapperGo = new GameObject($"Shop_{cardId}");
                wrapperGo.transform.SetParent(_shopRow, false);
                var wrapperRt = wrapperGo.AddComponent<RectTransform>();
                wrapperRt.pivot = new Vector2(0.5f, 0.5f);
                wrapperRt.anchoredPosition = new Vector2(-totalW / 2f + cardW / 2f + i * (cardW + gap), 0f);
                wrapperRt.sizeDelta = new Vector2(cardW, cardH);

                var hit = wrapperGo.AddComponent<UnityEngine.UI.Image>();
                hit.color = Color.clear;
                hit.raycastTarget = true;

                var cardGo = Instantiate(_handCardPrefab, wrapperGo.transform, false);
                var cardRt = cardGo.GetComponent<RectTransform>();
                cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.localScale = Vector3.one * (cardW / 160f); // 等比缩（160×240 原生）
                foreach (var graphic in cardGo.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    graphic.raycastTarget = false; // 卡内关射线防拦截（手牌同口径）

                var card = cardGo.GetComponent<Card>();
                if (card != null)
                {
                    var saveData = new GIC.Framework.SaveCardData();
                    if (cardId.cardType == CardType.Unit) saveData.SaveUnit(cardId.AsUnitName(), 1);
                    else saveData.SaveItem(cardId.AsItemName(), 1);
                    card.SetViewType(GIC.UI.ViewType.OnlyDisplay);
                    card.Init(saveData, null);
                    // 购买价角标覆写（Card 部署费角标字段：单位卡 Init 已填部署价——覆写为购买价
                    // =部署价一半；物品卡角标被 UnitCardViewStrategy 隐藏，此处显式开+填）
                    if (card.部署费角标 != null) card.部署费角标.SetActive(cardId.cardType == CardType.Unit);
                    if (card.部署费数字 != null) card.部署费数字.text = cost.ToString();
                }

                // 灰显遮罩（未解锁/摩拉不足——点击/拖拽全拦；面板刷新时重评）
                var grayGo = new GameObject("GrayOverlay");
                grayGo.transform.SetParent(wrapperGo.transform, false);
                var grayRt = grayGo.AddComponent<RectTransform>();
                grayRt.anchorMin = grayRt.anchorMax = Vector2.zero;
                grayRt.offsetMin = Vector2.zero;
                grayRt.offsetMax = Vector2.zero;
                var gray = grayGo.AddComponent<UnityEngine.UI.Image>();
                gray.color = 购买灰显遮罩色; // T9：原字面量迁 Inspector（2026-10-26）

                var dragHandler = wrapperGo.AddComponent<ShopCardDragHandler>();
                dragHandler.Setup(this, cardId);
                var stockLabel = CreateShopText(wrapperGo.transform, "Stock",
                    new Vector2(0f, -91f), new Vector2(142f, 30f), 20f);
                _shopStockLabels[dragHandler] = stockLabel;

                _shopCards.Add((wrapperGo, dragHandler, gray, cost, locked));
            }
            RefreshShopAffordability();
        }

        /// <summary>客户端使用自己的收藏预检；房主使用开局为该座位收集的许可。</summary>
        private bool IsShopCardLocked(CardId cardId)
        {
            if (!cardId.RequiresPurchaseUnlock(_unitConfig)) return false;
            var save = _saveManager?.CurrentSave;
            if (save != null)
                foreach (int ownedId in save.EnumerateOwnedUnitIds())
                    if (ownedId == cardId.value) return false;
            return true;
        }

        private void RefreshShopAffordability()
        {
            if (!BuildingShopOpen) return;
            foreach (var entry in _shopCards)
            {
                bool noMora = _myMora < entry.cost;
                int stock = ShopStockCount(entry.drag.CardId);
                bool noStock = stock <= 0;
                entry.gray.enabled = entry.locked || noMora || noStock;
                entry.gray.raycastTarget = false; // 灰显也要允许长按查看详情，实际点击由手势层拦截。
                entry.drag.SetAvailability(entry.locked, noMora, noStock);
                if (_shopStockLabels.TryGetValue(entry.drag, out var label))
                {
                    label.text = $"库存 {stock}/{ShopStockCap(entry.drag.CardId)}";
                    label.color = noStock ? new Color(1f, 0.55f, 0.48f) : Color.white;
                }
            }
            RefreshShopUpgrades();
        }

        /// <summary>单击或拖入手牌区=购买入手牌；拖出战场的重载在 BuildingCommerce 分件。</summary>
        private void SubmitShopPurchase(CardId cardId) => SubmitShopPurchase(cardId, null);

        // ==================== 拖拽（拖入手牌区=购买）====================

        private void CancelShopDrag()
        {
            if (_shopDragGhost != null)
            {
                var handler = _shopDragGhost.GetComponent<ShopCardDragHandler>();
                if (handler != null) handler.ResetPosition();
            }
            _shopDragGhost = null;
        }

        /// <summary>面板卡拖拽承载（IBeginDrag/IDrag/IEndDrag——拖入手牌区松手=购买；拖回面板=反悔弹回）</summary>
        private class ShopCardDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
            IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
        {
            private BattleHud _hud;
            private CardId _cardId;
            private bool _locked;
            private bool _noMora;
            private bool _noStock;
            private Vector2 _homePos;
            private RectTransform _rt;
            private bool _dragging;
            private bool _dragConsumed;
            private bool _pressed;
            private bool _longTriggered;
            private float _pressedAt;

            public CardId CardId => _cardId;

            public void Setup(BattleHud hud, CardId cardId)
            {
                _hud = hud;
                _cardId = cardId;
                _rt = (RectTransform)transform;
                _homePos = _rt.anchoredPosition;
            }

            public void SetAvailability(bool locked, bool noMora, bool noStock = false)
            {
                _locked = locked;
                _noMora = noMora;
                _noStock = noStock;
            }

            public void ResetPosition()
            {
                if (_rt != null) _rt.anchoredPosition = _homePos;
                _dragging = false;
                _pressed = false;
            }

            private void Update()
            {
                if (!_pressed || _longTriggered) return;
                if (Time.unscaledTime - _pressedAt < 0.45f) return;
                _pressed = false;
                _longTriggered = true;
                _hud.OpenShopCardDetail(_cardId);
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left) return;
                _pressed = true;
                _longTriggered = false;
                _dragConsumed = false;
                _pressedAt = Time.unscaledTime;
            }

            public void OnPointerUp(PointerEventData eventData) => _pressed = false;

            public void OnPointerClick(PointerEventData eventData)
            {
                _pressed = false;
                if (_longTriggered || _dragConsumed)
                {
                    _longTriggered = false;
                    _dragConsumed = false;
                    return;
                }
                if (!Unavailable()) _hud.SubmitShopPurchase(_cardId);
                else ShowUnavailable();
            }

            private bool Unavailable() => _locked || _noMora || _noStock;

            private void ShowUnavailable()
            {
                if (_noStock) BattleHud.ShowBattleToast("Battle_StockEmpty");
                else BattleHud.ShowBattleToast(_locked ? "Battle_PurchaseLocked" : "Battle_PurchaseNoMora");
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                _pressed = false;
                if (Unavailable())
                {
                    ShowUnavailable();
                    return;
                }
                _dragging = true;
                _dragConsumed = true;
                _hud._shopDragGhost = _rt;
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (!_dragging) return;
                _rt.anchoredPosition += eventData.delta / GetCanvasScale();
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (!_dragging) return;
                _dragging = false;
                _hud._shopDragGhost = null;
                bool inHandZone = _hud.IsPointerNearHand(_hud.CanvasRect);
                ResetPosition();
                if (inHandZone)
                {
                    _hud.SubmitShopPurchase(_cardId);
                    return;
                }
                if (_cardId.cardType == CardType.Unit
                    && _hud.TryPickBoardCm(eventData.position, out var point, out _))
                    _hud.SubmitShopPurchase(_cardId, point);
            }

            private float GetCanvasScale()
            {
                var canvas = GetComponentInParent<Canvas>();
                return canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
            }
        }
    }
}
