using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GIC.Data;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// 商店区卡牌拖拽（2026-12-20）：拖到出牌区=购买并打出，拖到手牌区=购买，其他区域=取消飞回。
    /// 拖拽期用独立影子卡跟随指针，原商店卡隐藏；松手后恢复原卡并交由购买回执刷新。
    /// </summary>
    public partial class BattleHud
    {
        private sealed class ShopCardDragState
        {
            public ShopCardEntry card;
            public RectTransform shadow;
            public bool lifted;
            public PointerEventData eventData;
            public int pointerId;
            public Camera camera;
            public Vector2 pointer;
            public Vector2 lastPointer;
            public Vector2 grabLocal;
            public bool inPlayZone;
            public bool overHand;
            public HandPlayBlockReason block;
            public Vector3 baseScale;
            public float tilt;
        }

        /// <summary>拖到出牌区松手后的待打出记录：购买回执确认后，手牌重建出这张新卡时自动抬起并打出。</summary>
        private sealed class PendingShopPlay
        {
            public bool isUnit;
            public int value;
            public int durability;
            public Vector2 releaseScreenPos;
            public Vector3 releaseWorldCenter;
            public HashSet<string> baselineKeys;
            public bool ready;
            public float deadline;
        }

        private ShopCardDragState _shopDrag;
        private PendingShopPlay _pendingShopPlay;

        // ==================== 拖拽生命周期 ====================

        private void OnShopCardBeginDrag(ShopCardEntry card, PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || CombatInputBlocked || DeckBackpackOpen || _alchemyMode
                || !InDealZoneState || _pendingCardRequest != 0 || _canvas == null || _layoutEditing) return;
            if (_handDrag != null || _shopDrag != null)
            {
                e.eligibleForClick = false;
                return;
            }
            if (card == null || card.rt == null || card.group == null) return;
            var st = new ShopCardDragState
            {
                card = card,
                pointerId = e.pointerId,
                camera = e.pressEventCamera,
                eventData = e,
            };
            _shopDrag = st;
            LiftShopCard(st, e);
        }

        private void OnShopCardDrag(ShopCardEntry card, PointerEventData e)
        {
            var st = _shopDrag;
            if (st == null || st.card != card || st.pointerId != e.pointerId) return;
            if (CombatInputBlocked) { CancelShopCardDrag(); return; }
            if (!st.lifted) return;
            st.pointer = e.position;
            PlaceShopShadowAtPointer(st);
        }

        private void OnShopCardEndDrag(ShopCardEntry card, PointerEventData e)
        {
            var st = _shopDrag;
            if (st == null || st.card != card || st.pointerId != e.pointerId) return;
            if (CombatInputBlocked || PointerLost(st.pointerId)) { CancelShopCardDrag(); return; }
            _shopDrag = null;
            if (!st.lifted) return;
            st.pointer = e.position;
            st.inPlayZone = !_alchemyMode && !OverAlchemy(st.pointer, st.camera) && PointerInPlayZone(st.pointer);
            st.overHand = !st.inPlayZone && PointerOverHandZone(st.pointer, st.camera);
            var cardId = new CardId((CardType)card.cardType, card.cardValue);

            if (st.inPlayZone)
            {
                st.block = ShopDragBlock(card, true);
                if (st.block != HandPlayBlockReason.None)
                {
                    if (st.block == HandPlayBlockReason.UnsupportedItem) SetTip("Battle_TipItemCardPending");
                    else ShowBattleToast(HandPlayBlockToastKey(st.block));
                    UiSfx.Play(UiSfxKind.ClickHeavy, 0.34f);
                    ReturnShopShadowToOrigin(st);
                    return;
                }
                Vector3 center = st.shadow != null
                    ? st.shadow.TransformPoint(st.shadow.rect.center) : CanvasBottomCenterWorld();
                var pending = new PendingShopPlay
                {
                    isUnit = card.cardType == (int)CardType.Unit,
                    value = card.cardValue,
                    durability = card.durability,
                    releaseScreenPos = e.position,
                    releaseWorldCenter = center,
                    baselineKeys = new HashSet<string>(),
                    deadline = Time.unscaledTime + 5f,
                };
                foreach (var s in _handCardSlots) pending.baselineKeys.Add(s.key);
                _pendingShopPlay = pending;
                if (!SubmitProducedPurchase(cardId, false, Vector3.zero, 0f))
                {
                    _pendingShopPlay = null;
                    ShowBattleToast("Battle_DeckActionRejected");
                    ReturnShopShadowToOrigin(st);
                    return;
                }
                DestroyShopShadow(st);
                RestoreShopCard(card);
                UiSfx.Play(UiSfxKind.CardFlip, 0.4f);
                return;
            }

            if (st.overHand)
            {
                if (ShopDragBlock(card, false) != HandPlayBlockReason.None)
                {
                    ShowBattleToast("Battle_PurchaseNoMora");
                    UiSfx.Play(UiSfxKind.ClickHeavy, 0.34f);
                    ReturnShopShadowToOrigin(st);
                    return;
                }
                Vector3 center = st.shadow != null
                    ? st.shadow.TransformPoint(st.shadow.rect.center) : card.rt.position;
                float localScale = st.shadow != null && _handContent != null
                    ? Mathf.Abs(st.shadow.lossyScale.x) / Mathf.Max(0.0001f, Mathf.Abs(_handContent.lossyScale.x))
                    : ShopScaleValue;
                _pendingShopPlay = null;
                if (!SubmitProducedPurchase(cardId, true, center, localScale))
                {
                    ShowBattleToast("Battle_DeckActionRejected");
                    ReturnShopShadowToOrigin(st);
                    return;
                }
                DestroyShopShadow(st);
                RestoreShopCard(card);
                UiSfx.Play(UiSfxKind.ClickDing, 0.36f);
                return;
            }

            ReturnShopShadowToOrigin(st);
        }

        private void LiftShopCard(ShopCardDragState st, PointerEventData e)
        {
            var card = st.card;
            var rt = card?.rt;
            if (rt == null) { _shopDrag = null; return; }
            var rect = rt.rect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.pressPosition, st.camera, out var grab))
                grab = rect.center;
            st.grabLocal = new Vector2(Mathf.Clamp(grab.x, rect.xMin, rect.xMax), Mathf.Clamp(grab.y, rect.yMin, rect.yMax));
            e.eligibleForClick = false;

            var layer = EnsureHandDragLayer();
            layer.SetAsLastSibling();
            var shadowGo = Instantiate(rt.gameObject, layer, true);
            shadowGo.name = "ShopDragShadow";
            shadowGo.transform.SetAsLastSibling();
            var btn = shadowGo.GetComponent<Button>();
            if (btn != null) btn.enabled = false;
            var fwd = shadowGo.GetComponent<HandCardDragForwarder>();
            if (fwd != null) fwd.enabled = false;
            var hover = shadowGo.GetComponent<HoverTiltEffect>();
            if (hover != null) hover.enabled = false;
            foreach (var graphic in shadowGo.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            var shadowGroup = shadowGo.GetComponent<CanvasGroup>();
            if (shadowGroup == null) shadowGroup = shadowGo.AddComponent<CanvasGroup>();
            shadowGroup.alpha = 1f;
            shadowGroup.blocksRaycasts = false;
            shadowGroup.interactable = false;

            var shadowRt = (RectTransform)shadowGo.transform;
            st.shadow = shadowRt;
            st.baseScale = shadowRt.localScale;
            st.lifted = true;
            st.pointer = st.lastPointer = e.position;
            PlaceShopShadowAtPointer(st);

            card.group.blocksRaycasts = false;
            card.group.alpha = 0f;
            card.hover?.Suspend(keepSheen: true);
            UiSfx.Play(UiSfxKind.Pickup, 0.46f);
            ShowHandPlayZone();
        }

        private void PlaceShopShadowAtPointer(ShopCardDragState st)
        {
            if (st?.shadow == null || _handDragLayer == null) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_handDragLayer, st.pointer, st.camera, out var world))
                st.shadow.position = world - st.shadow.TransformVector(st.grabLocal);
        }

        /// <summary>每帧驱动（LateUpdate 调）：影子跟随、倾斜缩放、出牌区/手牌区判定与边界提示。</summary>
        private void UpdateShopCardDrag()
        {
            if (_pendingShopPlay != null && Time.unscaledTime > _pendingShopPlay.deadline)
                _pendingShopPlay = null;
            var st = _shopDrag;
            if (st != null && (CombatInputBlocked || !InDealZoneState || DeckBackpackOpen || _alchemyMode || _layoutEditing
                || PointerLost(st.pointerId) || st.shadow == null || st.card == null || st.card.rt == null))
            {
                CancelShopCardDrag();
                st = null;
            }
            float dt = Time.unscaledDeltaTime;
            if (st != null && st.lifted && dt > 0f)
            {
                st.inPlayZone = !_alchemyMode && !OverAlchemy(st.pointer, st.camera) && PointerInPlayZone(st.pointer);
                st.overHand = !st.inPlayZone && PointerOverHandZone(st.pointer, st.camera);
                st.block = ShopDragBlock(st.card, st.inPlayZone);
                Vector2 velocity = (st.pointer - st.lastPointer) / (dt * Mathf.Max(0.01f, _canvas.scaleFactor));
                st.lastPointer = st.pointer;
                float tiltTarget = Mathf.Clamp(-velocity.x * 拖拽倾斜系数, -拖拽最大倾斜角, 拖拽最大倾斜角);
                st.tilt = Mathf.Lerp(st.tilt, tiltTarget, 1f - Mathf.Exp(-dt * 20f));
                st.shadow.localRotation = Quaternion.Euler(0f, 0f, st.tilt);
                bool ready = st.block == HandPlayBlockReason.None && (st.inPlayZone || st.overHand);
                float scale = st.inPlayZone && ready ? 出牌区命中缩放 : 手牌拖拽缩放;
                st.shadow.localScale = Vector3.Lerp(st.shadow.localScale, st.baseScale * scale, 1f - Mathf.Exp(-dt * 26f));
                PlaceShopShadowAtPointer(st);
            }
            if (_shopDrag != null) UpdateHandPlayZoneAlpha();
        }

        private bool PointerOverHandZone(Vector2 screenPos, Camera camera)
        {
            if (_handCluster != null)
                return RectTransformUtility.RectangleContainsScreenPoint(_handCluster, screenPos, camera);
            return _handCardsRect != null && RectTransformUtility.RectangleContainsScreenPoint(_handCardsRect, screenPos, camera);
        }

        /// <summary>商店卡拖拽预检：任何目标都要求摩拉足够；拖到出牌区还要求该卡满足打出条件。</summary>
        private HandPlayBlockReason ShopDragBlock(ShopCardEntry card, bool forPlay)
        {
            if (card == null) return HandPlayBlockReason.UnsupportedItem;
            var cardId = new CardId((CardType)card.cardType, card.cardValue);
            if (MyMora < cardId.PurchaseCostOf(_unitConfig, _itemConfig)) return HandPlayBlockReason.Mora;
            if (!forPlay) return HandPlayBlockReason.None;
            var probe = new HandCardSlot
            {
                isUnit = card.cardType == (int)CardType.Unit,
                unitValue = card.cardValue,
                durability = card.durability,
                source = (int)HandCardSource.PurchasedFreeDeploy,
            };
            return GetHandPlayBlockReason(probe);
        }

        private bool SubmitProducedPurchase(CardId cardId, bool recordFlight, Vector3 flightWorldCenter, float flightLocalScale)
        {
            var action = new ActionData
            {
                playerId = _myPlayerId,
                actionType = ActionType.PurchaseProducedCard,
                buyCardType = (int)cardId.cardType,
                buyCardValue = cardId.value,
            };
            if (recordFlight && _handContent != null)
                _pendingPurchaseFlight = new PendingPurchaseFlight
                {
                    isUnit = cardId.cardType == CardType.Unit,
                    value = cardId.value,
                    worldCenter = flightWorldCenter,
                    localScale = flightLocalScale,
                };
            if (SubmitDeckRequest(action)) return true;
            _pendingPurchaseFlight = null;
            return false;
        }

        private void DestroyShopShadow(ShopCardDragState st)
        {
            if (st?.shadow != null) Destroy(st.shadow.gameObject);
            st.shadow = null;
        }

        private void RestoreShopCard(ShopCardEntry card)
        {
            if (card == null || card.rt == null || card.group == null) return;
            card.group.alpha = 1f;
            card.group.blocksRaycasts = true;
            card.hover?.Resume();
        }

        private void ReturnShopShadowToOrigin(ShopCardDragState st)
        {
            if (st == null) return;
            var shadow = st.shadow;
            var card = st.card;
            if (shadow == null || card == null || card.rt == null || !isActiveAndEnabled)
            {
                if (shadow != null) Destroy(shadow.gameObject);
                st.shadow = null;
                RestoreShopCard(card);
                return;
            }
            StartCoroutine(ReturnShopShadowRoutine(shadow, card, st.baseScale));
        }

        private IEnumerator ReturnShopShadowRoutine(RectTransform shadow, ShopCardEntry card, Vector3 baseScale)
        {
            Vector3 from = shadow.position;
            Vector3 fromScale = shadow.localScale;
            Quaternion fromRot = shadow.localRotation;
            const float dur = 0.18f;
            for (float t = 0f; t < dur && shadow != null; t += Time.unscaledDeltaTime)
            {
                if (card?.rt == null) break;
                float e = EaseOut(Mathf.Clamp01(t / dur));
                shadow.position = Vector3.Lerp(from, card.rt.position, e);
                shadow.localScale = Vector3.Lerp(fromScale, baseScale, e);
                shadow.localRotation = Quaternion.Slerp(fromRot, Quaternion.identity, e);
                yield return null;
            }
            if (shadow != null) Destroy(shadow.gameObject);
            RestoreShopCard(card);
        }

        private void CancelShopCardDrag(bool immediate = false)
        {
            var st = _shopDrag;
            if (st == null) return;
            _shopDrag = null;
            if (st.eventData != null) st.eventData.eligibleForClick = false;
            if (!st.lifted) return;
            if (immediate || !isActiveAndEnabled)
            {
                if (st.shadow != null) Destroy(st.shadow.gameObject);
                st.shadow = null;
                RestoreShopCard(st.card);
                return;
            }
            ReturnShopShadowToOrigin(st);
        }

        // ==================== 购买并打出（购买回执后消费） ====================

        /// <summary>购买回执确认后，在手牌重建出的新卡上消费待打出记录。</summary>
        private void TryConsumePendingShopPlay()
        {
            var pending = _pendingShopPlay;
            if (pending == null || !pending.ready) return;
            HandCardSlot found = null;
            for (int i = _handCardSlots.Count - 1; i >= 0; i--)
            {
                var s = _handCardSlots[i];
                if (s == null || s.rt == null) continue;
                if (s.isUnit != pending.isUnit || s.unitValue != pending.value) continue;
                if (pending.baselineKeys != null && pending.baselineKeys.Contains(s.key)) continue;
                found = s;
                break;
            }
            if (found == null) return;
            _pendingShopPlay = null;
            PlayShopPurchasedCard(found, pending);
        }

        /// <summary>把刚购买的新卡从手牌槽抬到松手位置并走既有打出流程（建筑在棋盘上直接落点）。</summary>
        private void PlayShopPurchasedCard(HandCardSlot slot, PendingShopPlay pending)
        {
            if (slot?.rt == null) return;
            if (CombatInputBlocked || !InDealZoneState || _pendingCardRequest != 0)
            {
                FlyHandCardToSlot(slot);
                return;
            }
            var layer = EnsureHandDragLayer();
            layer.SetAsLastSibling();
            slot.dealing = false;
            slot.hover?.Suspend(keepSheen: true);
            slot.group.blocksRaycasts = false;
            slot.group.alpha = 1f;
            slot.rt.SetParent(layer, true);
            slot.rt.SetAsLastSibling();
            slot.rt.localScale = HandScaleInParent(slot, layer);
            slot.rt.localRotation = Quaternion.identity;
            // 手牌 wrapper pivot=顶边中点，rect 高 240：中心在 pivot 下方 120（乘缩放后为世界偏移）。
            slot.rt.position = pending.releaseWorldCenter
                - slot.rt.TransformVector(new Vector3(0f, -HandCardNativeHeight * 0.5f, 0f));
            HandleHandCardPlayed(slot);
            if (_state == HudState.Aiming && slot.isUnit && _deployAimUnit == slot.unitValue
                && _unitConfig?.GetUnitData((UnitName)slot.unitValue) is { unitType: UnitType.Building } data
                && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
                && TryPickBoardCm(pending.releaseScreenPos, out var point, out _))
            {
                var placement = GetDeployPlacement(point, data);
                if (placement == BattleTerrainRules.Placement.Allowed)
                {
                    _deployFromDrag = true;
                    SubmitDeploymentAt(point);
                }
            }
        }
    }
}
