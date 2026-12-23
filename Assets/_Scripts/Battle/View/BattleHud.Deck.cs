using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using GIC.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private static readonly Color DealGold = new Color(0.99f, 0.79f, 0.44f);
        private static readonly Color DealJade = new Color(0.49f, 0.86f, 0.81f);
        private static readonly Color DealIvory = new Color(0.97f, 0.92f, 0.79f);
        private static readonly Vector2 DealCenter = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 DealBottom = new Vector2(0.5f, 0f);
        private RectTransform _alchemyTarget, _deckBackdrop, _deckPanel, _deckStrip, _deckViewport, _dealFx;
        private Button _alchemyButton, _deckButton;
        private BattleDeckArt _alchemySeal;
        private TMP_Text _deckCount, _alchemySeconds;
        private TextCombiner _alchemyPrompt;
        private CanvasGroup _deckOverlayAlpha;
        private ScrollRect _deckScroll;
        private int _deckStripRevision = -1, _lastAlchemySecond = -1, _lastAlchemyCharges = -1, _lastDeckCount = -1;
        private int _shownDeal, _cardRequestSequence, _pendingCardRequest, _cardReplyDeadline, _burnedInstance, _playedInstance;
        private HandCardSlot _pendingCardSlot;
        private bool _alchemyMode;
        private HudClose _deckClose, _alchemyClose;
        private string _shownAlchemyPrompt;
        private float _deckOpenElapsed;

        private sealed class HudClose : IClosable
        {
            private readonly Action _close;
            internal HudClose(Action close) => _close = close;
            public void Close() => _close();
        }

        private BattleCardBelt MyDeck => _session?.Sim?.DeckFor(_myPlayerId);
        private bool InDealZoneState => _state == HudState.Idle || _state == HudState.UnitSelected;
        private bool CanAlchemize => MyDeck is BattleCardBelt belt && belt.Dealt.Count > 0
            && belt.AlchemyCharges > 0 && _pendingCardRequest == 0;
        private bool DeckBackpackOpen => _deckBackdrop != null && _deckBackdrop.gameObject.activeSelf;

        private void BuildDeckHud()
        {
            if (_handZone == null || _deckButton != null) return;
            // 手牌不滚动：关闭视口裁剪（否则飞入/左扩的卡会被 HandViewport 裁切），ScrollRect 全程停用。
            if (_handCardsRect != null)
            {
                var viewport = _handCardsRect.Find("HandScroll/HandViewport");
                var mask = viewport != null ? viewport.GetComponent<RectMask2D>() : null;
                if (mask != null) mask.enabled = false;
            }
            if (_handScroll != null) _handScroll.enabled = false;
            if (_handTextCombiner != null)
            {
                var label = (RectTransform)_handTextCombiner.transform;
                label.anchoredPosition = new Vector2(0f, 118f);
                var text = label.GetComponent<TMP_Text>();
                if (text != null) text.fontSize = 23f;
            }

            var rail = DeckRect(_handZone, "DealRail", DealCenter, new Vector2(0, -57), new Vector2(330, 30));
            DeckArt(rail, BattleDeckArt.Style.Rail, DealGold);
            rail.SetAsFirstSibling();
            _dealRail = rail;

            // 炼金台/牌库：位置由 CenterPlates 的 HorizontalLayoutGroup 居中排布（BottomLayout 分件）。
            _alchemyTarget = DeckRect(_handZone, "AlchemyTable", DealCenter, Vector2.zero, new Vector2(SidePlateWidth, SidePlateHeight));
            var alchemyFrame = DeckArt(_alchemyTarget, BattleDeckArt.Style.Plate, DealGold, true);
            _alchemyButton = DeckButton(_alchemyTarget, alchemyFrame, ToggleAlchemy);
            _alchemySeal = DeckArt(DeckRect(_alchemyTarget, "Crucible", DealCenter, new Vector2(0, 27), new Vector2(69, 69)),
                BattleDeckArt.Style.Crucible, DealGold);
            DeckLabel(_alchemyTarget, "Title", "Battle_AlchemyTable", new Vector2(0, -23), new Vector2(150, 30), 24);
            _alchemyPrompt = DeckLabel(_alchemyTarget, "Hint", "Battle_AlchemyDrop", new Vector2(0, -48), new Vector2(148, 25), 16);
            _alchemySeconds = DeckText(_alchemyTarget, "Cooldown", new Vector2(0, 27), new Vector2(70, 50), 27);
            _alchemySeconds.color = DealIvory;

            var bag = DeckRect(_handZone, "BattleBackpack", DealCenter, Vector2.zero, new Vector2(SidePlateWidth, SidePlateHeight));
            _deckButton = DeckButton(bag, DeckArt(bag, BattleDeckArt.Style.Plate, DealJade, true), ToggleDeckBackpack);
            var icon = DeckRect(bag, "BackpackIcon", DealCenter, new Vector2(0, 25), new Vector2(70, 70));
            var sprite = Resources.Load<Sprite>("UI/Buttons/backpack_button");
            if (sprite != null)
            {
                var image = icon.gameObject.AddComponent<Image>();
                image.sprite = sprite;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            else DeckArt(icon, BattleDeckArt.Style.Cards, DealJade);
            DeckLabel(bag, "Title", "Battle_DeckBackpack", new Vector2(0, -23), new Vector2(150, 29), 24);
            _deckCount = DeckText(bag, "Count", new Vector2(0, -48), new Vector2(110, 22), 17);
            _deckCount.color = DealJade;

            _deckClose = new HudClose(CloseDeckBackpack);
            _alchemyClose = new HudClose(() => SetAlchemyMode(false));
            BuildProducedHandZone();
            BuildBottomLayout();
        }

        private static RectTransform DeckRect(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        private static BattleDeckArt DeckArt(RectTransform rect, BattleDeckArt.Style style, Color tone, bool interactive = false)
        {
            var graphic = rect.gameObject.AddComponent<BattleDeckArt>();
            graphic.Setup(style, tone);
            graphic.raycastTarget = interactive;
            return graphic;
        }

        private static Button DeckButton(RectTransform root, Graphic graphic, Action click)
        {
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 0.96f, 0.86f);
            colors.pressedColor = new Color(0.78f, 0.75f, 0.67f);
            colors.disabledColor = new Color(0.64f, 0.66f, 0.67f, 0.85f);
            button.colors = colors;
            button.onClick.AddListener(() => click());
            return button;
        }

        private static TextMeshProUGUI DeckText(Transform parent, string name, Vector2 position, Vector2 size, float fontSize)
        {
            var rt = DeckRect(parent, name, DealCenter, position, size);
            var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = BattleViewFactory.WorldTextFont;
            text.fontSize = fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMin = fontSize * 0.67f;
            text.fontSizeMax = fontSize;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.color = DealIvory;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        private static TextCombiner DeckLabel(Transform parent, string name, string key, Vector2 pos, Vector2 size, float font)
        {
            var text = DeckText(parent, name, pos, size, font);
            var combiner = text.gameObject.AddComponent<TextCombiner>();
            combiner.SetSingleEntry(new LocalizedString("UIText", key));
            return combiner;
        }

        private bool OverAlchemy(Vector2 screen, Camera camera)
            => _alchemyTarget != null && _alchemyTarget.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(_alchemyTarget, screen, camera);

        private void ToggleAlchemy()
        {
            if (CombatInputBlocked || !InDealZoneState || DeckBackpackOpen || !CanAlchemize) return;
            CancelHandCardDrag();
            CancelShopCardDrag(immediate: true);
            CloseHandCardDetail();
            ClosePopup();
            SetAlchemyMode(!_alchemyMode);
            UiSfx.Play(UiSfxKind.Toggle, 0.4f);
        }

        private void SetAlchemyMode(bool active)
        {
            if (_alchemyMode == active) return;
            _alchemyMode = active;
            if (active) _inputManager?.RegisterClosable(_alchemyClose);
            else
            {
                _inputManager?.UnregisterClosable(_alchemyClose);
                foreach (var slot in _handCardSlots)
                {
                    if (slot.visual != null) slot.visual.localRotation = Quaternion.identity;
                    if (slot.alchemyValue != null) slot.alchemyValue.gameObject.SetActive(false);
                }
                RefreshHandCardPlayStates();
            }
        }

        private bool SubmitAlchemy(HandCardSlot slot)
        {
            if (CombatInputBlocked || !InDealZoneState || DeckBackpackOpen || slot == null) return false;
            if (!CanAlchemize)
            {
                UiSfx.Play(UiSfxKind.ClickHeavy, 0.26f);
                return false;
            }
            var id = new CardId(slot.isUnit ? CardType.Unit : CardType.Item, slot.unitValue);
            if (BattleSimState.AlchemyMoraFor(id, _unitConfig, _itemConfig) <= 0) return false;
            return SubmitDealtCardAction(new ActionData { playerId = _myPlayerId, actionType = ActionType.AlchemizeCard }, slot);
        }

        private bool SubmitDealtCardAction(ActionData action, HandCardSlot slot)
        {
            if (slot == null || _pendingCardRequest != 0) return false;
            if (slot.instanceId == 0)
            {
                action.actionSkillId = slot.actionSkillId;
                action.actionOwnerUnit = slot.actionOwnerUnit;
                return _session.SubmitAction(action);
            }
            action.actionSkillId = slot.actionSkillId;
            action.actionOwnerUnit = slot.actionOwnerUnit;
            action.actionKind = slot.actionKind;
            action.actionTargetX = slot.actionTargetX;
            action.actionTargetZ = slot.actionTargetZ;
            action.targetUnitId = slot.actionTargetUnitId;
            if (MyDeck?.FindDealt(slot.instanceId, slot.dealGroup) == null) return false;
            action.cardInstanceId = slot.instanceId;
            action.cardGroup = slot.dealGroup;
            return SubmitDeckRequest(action, slot);
        }

        private bool SubmitDeckRequest(ActionData action, HandCardSlot slot = null)
        {
            if (_pendingCardRequest != 0 || _session?.Flow == null) return false;
            action.cardRequestId = _pendingCardRequest = ++_cardRequestSequence;
            _pendingCardSlot = slot;
            _cardReplyDeadline = _session.Flow.CurrentTick + BattleMetrics.MaxInputLeadTicks + BattleMetrics.TicksPerSecond;
            if (_session.SubmitAction(action)) return true;
            _pendingCardSlot = null;
            _pendingCardRequest = 0;
            return false;
        }

        private void OnActionCardResolved(ActionData action)
        {
            if (action.playerId != _myPlayerId) return;
            var slot = _pendingCardSlot;
            if (_pendingCardRequest == action.cardRequestId)
            {
                _pendingCardRequest = 0;
                _pendingCardSlot = null;
                if (slot != null) _playedInstance = slot.instanceId;
            }
        }

        private void OnDeckActionResolved(ActionData action, bool applied)
        {
            if (action.playerId != _myPlayerId || action.cardRequestId != _pendingCardRequest) return;
            var slot = _pendingCardSlot;
            _pendingCardRequest = 0;
            _pendingCardSlot = null;
            if (action.actionType == ActionType.AlchemizeCard)
            {
                SetAlchemyMode(false);
                if (applied && slot?.rt != null)
                {
                    _burnedInstance = slot.instanceId;
                    PlayAlchemyAnimation(slot);
                    slot.group.blocksRaycasts = false;
                    slot.group.alpha = 0f;
                }
                else if (slot?.rt != null) FlyHandCardToSlot(slot);
            }
            else if (applied && action.actionType != ActionType.PurchaseProducedCard && slot != null)
            {
                _playedInstance = slot.instanceId;
                if (_playedHandCard == slot) _playedHandCard = null;
            }
            if (action.actionType == ActionType.PurchaseProducedCard)
            {
                var pending = _pendingShopPlay;
                bool match = pending != null && pending.isUnit == (action.buyCardType == (int)CardType.Unit)
                    && pending.value == action.buyCardValue;
                if (applied && match)
                {
                    pending.ready = true;
                    _pendingPurchaseFlight = null;
                    TryConsumePendingShopPlay();
                }
                else
                {
                    if (!applied) _pendingPurchaseFlight = null;
                    if (pending != null && (!applied || !match)) _pendingShopPlay = null;
                }
            }
            if (applied && action.actionType == ActionType.ReorderDeck) UiSfx.Play(UiSfxKind.ClickSoft, 0.36f);
            if (!applied && action.deployRequestId == 0 && action.actionType != ActionType.ReorderDeck)
                ShowBattleToast("Battle_DeckActionRejected");
        }

        private void UpdateDeckHud()
        {
            UpdateBottomLayout();
            if (_alchemyButton == null || MyDeck is not BattleCardBelt belt) return;
            int tick = _session.Sim.CurrentTick;
            if (_pendingCardRequest != 0 && tick >= _cardReplyDeadline)
            {
                if (_pendingCardSlot != null && _pendingCardSlot.rt != null && _state != HudState.Aiming)
                    FlyHandCardToSlot(_pendingCardSlot);
                _pendingCardRequest = 0;
                _pendingCardSlot = null;
                SetAlchemyMode(false);
            }
            bool ready = CanAlchemize;
            if (CombatInputBlocked || !InDealZoneState || DeckBackpackOpen) SetAlchemyMode(false);
            _alchemyButton.interactable = ready && !CombatInputBlocked && InDealZoneState && !DeckBackpackOpen;
            _deckButton.interactable = !CombatInputBlocked && InDealZoneState;
            int ticks = belt.AlchemyCharges < BattleCardBelt.MaxAlchemyCharges && belt.NextAlchemyChargeTick > 0
                ? Mathf.Max(0, belt.NextAlchemyChargeTick - tick) : 0;
            int seconds = Mathf.CeilToInt(ticks / (float)BattleMetrics.TicksPerSecond);
            if (seconds != _lastAlchemySecond || belt.AlchemyCharges != _lastAlchemyCharges)
            {
                bool restored = _lastAlchemyCharges == 0 && belt.AlchemyCharges > 0;
                _lastAlchemySecond = seconds;
                _lastAlchemyCharges = belt.AlchemyCharges;
                _alchemySeconds.text = belt.AlchemyCharges + "/" + BattleCardBelt.MaxAlchemyCharges;
                if (belt.AlchemyCharges < BattleCardBelt.MaxAlchemyCharges)
                    _alchemySeconds.text += "\n" + seconds + "s";
                if (restored && !_alchemyMode) UiSfx.Play(UiSfxKind.ClickDing, 0.24f);
            }
            var drag = _handDrag;
            bool hot = drag != null && drag.lifted && OverAlchemy(drag.pointer, drag.camera);
            float pulse = 0.66f + Mathf.Sin(Time.unscaledTime * 6f) * 0.18f;
            _alchemySeal.Pose(ticks / (float)BattleSimState.AlchemyChargeIntervalTicks,
                hot && ready ? 1f : _alchemyMode ? pulse : ready ? 0.42f : 0f);
            string prompt = belt.AlchemyCharges <= 0 ? "Battle_AlchemyCooling"
                : _alchemyMode ? "Battle_AlchemyChoose" : "Battle_AlchemyDrop";
            if (prompt != _shownAlchemyPrompt)
            {
                _shownAlchemyPrompt = prompt;
                _alchemyPrompt.SetSingleEntry(new LocalizedString("UIText", prompt));
            }
            int deckCount = 0;
            foreach (var card in belt.Cards) deckCount += card.count;
            if (_lastDeckCount != deckCount)
            {
                if (_lastDeckCount >= 0 && deckCount > _lastDeckCount && _deckButton.isActiveAndEnabled)
                    PlayDeckArrival(deckCount - _lastDeckCount);
                _lastDeckCount = deckCount;
                _deckCount.text = "×" + _lastDeckCount;
            }

            if (_alchemyMode)
                for (int i = 0; i < _handCardSlots.Count; i++)
                {
                    var slot = _handCardSlots[i];
                    if (slot.visual == null) continue;
                    float phase = Time.unscaledTime * 19f + i * 1.7f;
                    slot.visual.localRotation = Quaternion.Euler(0, 0, drag?.slot == slot ? 0f
                        : Mathf.Sin(phase) * 2.4f + Mathf.Sin(phase * 2.1f) * 0.7f);
                    if (!slot.dealing) slot.group.alpha = 1f;
                    if (slot.alchemyValue == null)
                    {
                        var label = CreateHandText(slot.rt, "AlchemyValue", new Vector2(80, 18), new Vector2(114, 39), 26);
                        label.color = DealGold;
                        var id = new CardId(slot.isUnit ? CardType.Unit : CardType.Item, slot.unitValue);
                        label.text = "+" + BattleSimState.AlchemyMoraFor(id, _unitConfig, _itemConfig);
                        slot.alchemyValue = label;
                    }
                    slot.alchemyValue.gameObject.SetActive(true);
                }

            if (DeckBackpackOpen)
            {
                _deckOpenElapsed = Mathf.Min(1f, _deckOpenElapsed + Time.unscaledDeltaTime / 0.25f);
                float fit = Mathf.Min(1f, Mathf.Min((CanvasRect.rect.width - 45f) / 1100f, (CanvasRect.rect.height - 70f) / 482f));
                float t = EaseOut(_deckOpenElapsed);
                _deckOverlayAlpha.alpha = t;
                _deckPanel.localScale = Vector3.one * Mathf.Max(0.1f, fit) * Mathf.Lerp(0.96f, 1f, t);
                _deckPanel.anchoredPosition = new Vector2(0, -24 * (1f - t));
                if (_deckStripRevision != belt.Revision) RefreshDeckBackpack(belt, false);
            }
        }

        private void ToggleDeckBackpack()
        {
            if (DeckBackpackOpen) { CloseDeckBackpack(); return; }
            if (CombatInputBlocked || !InDealZoneState || MyDeck == null) return;
            CancelHandCardDrag();
            CancelShopCardDrag(immediate: true);
            SetAlchemyMode(false);
            CloseHandCardDetail();
            ClosePopup();
            if (_deckBackdrop == null) BuildDeckBackpack();
            _deckBackdrop.SetAsLastSibling();
            _deckOverlayAlpha.alpha = 0f;
            _deckOpenElapsed = 0f;
            _deckBackdrop.gameObject.SetActive(true);
            _inputManager?.RegisterClosable(_deckClose);
            RefreshDeckBackpack(MyDeck, true);
            UiSfx.Play(UiSfxKind.PanelOpen, 0.52f);
        }

        private void CloseDeckBackpack()
        {
            if (!DeckBackpackOpen) return;
            _deckBackdrop.gameObject.SetActive(false);
            _inputManager?.UnregisterClosable(_deckClose);
            UiSfx.Play(UiSfxKind.PanelClose, 0.36f);
        }

        private void BuildDeckBackpack()
        {
            _deckBackdrop = StretchOverlay(CanvasRect, "BattleDeckBackpack");
            _deckOverlayAlpha = _deckBackdrop.gameObject.AddComponent<CanvasGroup>();
            var shade = _deckBackdrop.gameObject.AddComponent<Image>();
            shade.color = new Color(0.026f, 0.051f, 0.067f, 0.79f);
            DeckButton(_deckBackdrop, shade, CloseDeckBackpack).transition = Selectable.Transition.None;
            _deckPanel = DeckRect(_deckBackdrop, "DeckPanel", DealCenter, Vector2.zero, new Vector2(1100, 482));
            DeckButton(_deckPanel, DeckArt(_deckPanel, BattleDeckArt.Style.Plate, DealJade, true), () => { })
                .transition = Selectable.Transition.None; // 面板内空白不冒泡到点外关闭层。
            var title = DeckLabel(_deckPanel, "DeckTitle", "Battle_DeckBackpack", new Vector2(0, 189), new Vector2(520, 51), 39);
            title.GetComponent<TMP_Text>().fontStyle = FontStyles.Bold;
            DeckLabel(_deckPanel, "DeckSubtitle", "Battle_DeckOrderHint", new Vector2(0, 146), new Vector2(850, 32), 20);
            BuildDeckArrow(_deckPanel, "Close", "×", new Vector2(493, 184), CloseDeckBackpack);
            DeckArt(DeckRect(_deckPanel, "Divider", DealCenter, new Vector2(0, 119), new Vector2(1045, 14)),
                BattleDeckArt.Style.Rail, DealJade);

            _deckViewport = DeckRect(_deckPanel, "SequentialCards", DealCenter, new Vector2(0, -44), new Vector2(1020, 300));
            _deckViewport.gameObject.AddComponent<RectMask2D>();
            var scrollHit = _deckViewport.gameObject.AddComponent<Image>();
            scrollHit.color = new Color(0.018f, 0.04f, 0.045f, 0.28f);
            scrollHit.raycastTarget = true;
            _deckScroll = _deckViewport.gameObject.AddComponent<ScrollRect>();
            _deckStrip = DeckRect(_deckViewport, "Cards", new Vector2(0f, 0.5f), Vector2.zero, new Vector2(1020, 288));
            _deckStrip.pivot = new Vector2(0f, 0.5f);
            _deckScroll.viewport = _deckViewport;
            _deckScroll.content = _deckStrip;
            _deckScroll.horizontal = true;
            _deckScroll.vertical = false;
            _deckScroll.movementType = ScrollRect.MovementType.Elastic;
            _deckScroll.elasticity = 0.1f;
            _deckScroll.inertia = true;
            _deckScroll.decelerationRate = 0.135f;
            _deckScroll.scrollSensitivity = 30f;
            _deckScroll.horizontalScrollbar = BuildDeckScrollbar(_deckPanel);
            _deckScroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            _deckScroll.horizontalScrollbarSpacing = 0f;
            _deckBackdrop.gameObject.SetActive(false);
        }

        /// <summary>牌库面板底部横向滚动条（参考背包界面 ScrollView 滚动条）。</summary>
        private Scrollbar BuildDeckScrollbar(RectTransform panel)
        {
            var root = DeckRect(panel, "DeckScrollbar", DealCenter, new Vector2(0, -214), new Vector2(1020, 12));
            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.05f, 0.06f, 0.55f);
            bg.raycastTarget = true;
            var sliding = new GameObject("SlidingArea", typeof(RectTransform)).GetComponent<RectTransform>();
            sliding.SetParent(root, false);
            sliding.anchorMin = Vector2.zero;
            sliding.anchorMax = Vector2.one;
            sliding.offsetMin = Vector2.zero;
            sliding.offsetMax = Vector2.zero;
            var handle = new GameObject("Handle", typeof(RectTransform)).GetComponent<RectTransform>();
            handle.SetParent(sliding, false);
            handle.anchorMin = new Vector2(0f, 0f);
            handle.anchorMax = new Vector2(0f, 1f);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = new Color(DealJade.r, DealJade.g, DealJade.b, 0.85f);
            handleImage.raycastTarget = true;
            var sb = root.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = handle;
            sb.targetGraphic = handleImage;
            sb.direction = Scrollbar.Direction.LeftToRight;
            sb.transition = Selectable.Transition.ColorTint;
            sb.navigation = new Navigation { mode = Navigation.Mode.None };
            return sb;
        }

        private static void BuildDeckArrow(RectTransform parent, string name, string glyph, Vector2 pos, Action click)
        {
            var root = DeckRect(parent, name, DealCenter, pos, new Vector2(62, 50));
            DeckButton(root, DeckArt(root, BattleDeckArt.Style.Plate, DealJade, true), click);
            DeckText(root, "Glyph", Vector2.zero, new Vector2(52, 48), 32).text = glyph;
        }

        private void RefreshDeckBackpack(BattleCardBelt belt, bool focusHand)
        {
            _deckStripRevision = belt.Revision;
            float preserveX = _deckStrip.anchoredPosition.x;
            foreach (Transform child in _deckStrip) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            const float stride = 165f;
            int count = belt.Cards.Count;
            float width = Mathf.Max(_deckViewport.rect.width, count * stride + 26f);
            _deckStrip.sizeDelta = new Vector2(width, 288f);
            int next = count > 0 ? belt.NextIndex % count : -1;
            int nextGroupStart = belt.NextGroupStart(count);
            if (count == 0)
            {
                var empty = DeckLabel(_deckStrip, "Empty", "Battle_DeckEmpty", Vector2.zero, new Vector2(800, 70), 28);
                empty.GetComponent<TMP_Text>().color = DealJade;
            }
            float left = Mathf.Max(13f, (width - count * stride) * 0.5f);
            int activeFirst = -1;
            for (int i = 0; i < count; i++)
            {
                var entry = belt.Cards[i];
                int instance = entry.instanceId;
                bool dealt = belt.FindDealt(instance, belt.Group) != null;
                bool nextInGroup = count > 0 && (i - nextGroupStart + count) % count < BattleCardBelt.GroupSize;
                if (dealt && activeFirst < 0) activeFirst = i;
                var slot = DeckRect(_deckStrip, $"DeckCard_{instance}", new Vector2(0, 0.5f),
                    new Vector2(left + (i + 0.5f) * stride, 0), new Vector2(153f, 272));
                DeckArt(slot, BattleDeckArt.Style.Plate, dealt ? DealJade : DealGold, true);
                var card = BuildDeckCardArt(slot, entry, 0.78f);
                if (card != null) card.anchoredPosition = new Vector2(0, 4f);
                // 组序号按「组.位」显示，避免把组内第二张误读成下一发。
                DeckText(slot, "Order", new Vector2(0, 116), new Vector2(132, 28), 21).text =
                    $"{i / BattleCardBelt.GroupSize + 1}.{i % BattleCardBelt.GroupSize + 1}";
                if (entry.durability > 0)
                    DeckText(slot, "Durability", new Vector2(-48, -76), new Vector2(38, 22), 17).text = entry.durability.ToString();
                if (dealt || nextInGroup)
                    DeckLabel(slot, "Status", dealt ? "Battle_DeckDealt" : "Battle_DeckNextTag",
                        new Vector2(0, -111), new Vector2(140, 27), 18);
                // 牌库面板只读：不挂 DeckCardReorderDrag，不允许在战斗中改牌序。
            }
            _deckScroll.StopMovement();
            int groupStart = activeFirst >= 0 ? activeFirst - activeFirst % BattleCardBelt.GroupSize
                : next >= 0 ? next - next % BattleCardBelt.GroupSize : 0;
            float range = Mathf.Max(0f, width - _deckViewport.rect.width);
            float scroll = focusHand ? groupStart * stride - 20f : -preserveX;
            scroll = Mathf.Clamp(scroll, 0f, range);
            _deckStrip.anchoredPosition = new Vector2(-scroll, 0f);
        }

        private RectTransform BuildDeckCardArt(RectTransform parent, HandCard entry, float scale)
        {
            _handCardPrefab ??= Resources.Load<GameObject>("Prefabs/Backpack/Card");
            if (_handCardPrefab == null || entry == null) return null;
            var go = Instantiate(_handCardPrefab, parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = DealCenter;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(160, 240);
            rt.localScale = Vector3.one * scale;
            foreach (var graphic in go.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            var card = go.GetComponent<Card>();
            var save = new SaveCardData();
            var id = entry.AsCardId();
            if (id.cardType == CardType.Unit) save.SaveUnit(id.AsUnitName(), entry.count);
            else save.SaveItem(id.AsItemName(), entry.count);
            card.SetViewType(ViewType.OnlyDisplay);
            card.Init(save, null);
            ApplyHandCostBadge(card, entry);
            return rt;
        }

        private RectTransform BuildDeckCardArt(RectTransform parent, CardId id, bool prepaid, float scale, int count = 1)
            => BuildDeckCardArt(parent, new HandCard(id, count,
                prepaid ? HandCardSource.PurchasedFreeDeploy : HandCardSource.Regular), scale);

        private static float EaseOut(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
    }
}
