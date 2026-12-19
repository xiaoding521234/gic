using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GIC.Data;
using GIC.Framework;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// 手牌区右侧商店区（标准手牌右侧，间隔摆放）：展示玩家产卡队列前两种（Produced 待购），
    /// 单击购买后已购卡插入标准手牌末尾；购买不算有效轮换，打出该卡才算。
    /// 本轮展示过的产卡在下次有效轮换消失，顺延项前移出现。
    /// 轮换时旧商店卡从底部中间飞出，商店预告卡飞入商店区。
    /// </summary>
    public partial class BattleHud
    {
        [Header("商店区（手牌区右侧·建筑产卡）")]
        [Tooltip("商店区卡牌缩放（相对 Card.prefab 原生 160×240；与手牌壳 0.7 同大）")]
        [SerializeField] private float 商店区卡牌缩放 = 0.7f;
        [Tooltip("商店区卡牌间距（卡牌局部单位，随缩放）")]
        [SerializeField] private float 商店区卡间距 = 18f;

        private sealed class ShopCardEntry
        {
            public int slot;
            public int cardType, cardValue, durability, count;
            public string key;
            public RectTransform rt;
            public CanvasGroup group;
            public TextMeshProUGUI countText;
            public HoverTiltEffect hover;
        }

        private sealed class PendingPurchaseFlight
        {
            public bool isUnit;
            public int value;
            public Vector3 worldCenter;
            public float localScale;
        }

        private readonly List<ShopCardEntry> _shopCards = new List<ShopCardEntry>();
        private RectTransform _producedHandZone;
        private string _shownProducedHandSignature;
        private PendingPurchaseFlight _pendingPurchaseFlight;

        private static string ShopEntryKey(int cardType, int cardValue, int durability)
            => cardType + ":" + cardValue + ":" + durability;

        private bool ValidProducedEntry(int cardType, int cardValue)
        {
            var id = new CardId((CardType)cardType, cardValue);
            return id.cardType == CardType.Unit
                ? _unitConfig?.GetUnitData(id.AsUnitName()) != null
                : _itemConfig?.GetItemData(id.AsItemName()) != null;
        }

        private void BuildProducedHandZone()
        {
            if (_handZone == null || _producedHandZone != null) return;
            var go = new GameObject("ShopZone", typeof(RectTransform));
            go.transform.SetParent(_handZone, false);
            _producedHandZone = (RectTransform)go.transform;
            // 位置由 RightCluster 的 HorizontalLayoutGroup 排布（BottomLayout 分件），此处只定尺寸与 pivot。
            _producedHandZone.pivot = new Vector2(0.5f, 0f);
            _producedHandZone.sizeDelta = new Vector2(ShopReservedWidth, ShopCardH);
        }

        /// <summary>按 sim 产卡队列前两种刷新商店区；签名不变不重建。</summary>
        private void RefreshProducedHand(bool rotated)
        {
            if (_producedHandZone == null) return;
            var entries = _session?.Sim?.GetResourceState(_myPlayerId)?.producedHand;
            int shown = entries == null ? 0 : Mathf.Min(BattleSimState.ProducedHandShowLimit, entries.Count);
            var signature = new System.Text.StringBuilder();
            for (int i = 0; i < shown; i++)
            {
                var entry = entries[i];
                if (entry == null) continue;
                signature.Append(entry.cardType).Append(':').Append(entry.cardValue).Append(':')
                    .Append(entry.count).Append(':').Append(entry.durability).Append('|');
            }
            var sig = signature.ToString();
            bool changed = sig != _shownProducedHandSignature;
            if (!changed && !(rotated && (_shopCards.Count > 0 || shown > 0))) return;
            _shownProducedHandSignature = sig;
            if (rotated)
            {
                // 轮换：旧商店卡从底部中间飞出，新展示卡从右下角预告飞入。
                CancelShopCardDrag(immediate: true);
                var flights = CapturePreviewFlights(_shopPreviewCards, _producedHandZone);
                RetireAllShopCardsToBottomCenter();
                RebuildShopCards(entries, shown, flights);
            }
            else
            {
                ReconcileShopCards(entries, shown);
            }
        }

        private float ShopSlotX(int slot, int shown) => (slot - (shown - 1) * 0.5f) * ShopStep;

        private ShopCardEntry BuildShopCard(ProducedHandCardState entry, int slot, int shown)
        {
            var cardId = new CardId((CardType)entry.cardType, entry.cardValue);
            var wrapperGo = new GameObject($"Produced_{cardId}");
            wrapperGo.transform.SetParent(_producedHandZone, false);
            var wrapperRt = wrapperGo.AddComponent<RectTransform>();
            wrapperRt.anchorMin = wrapperRt.anchorMax = new Vector2(0.5f, 0f);
            wrapperRt.pivot = new Vector2(0.5f, 0f);
            wrapperRt.sizeDelta = new Vector2(手牌卡宽, HandCardNativeHeight);
            float scale = ShopScaleValue;
            wrapperRt.localScale = new Vector3(scale, scale, 1f);
            wrapperRt.anchoredPosition = new Vector2(ShopSlotX(slot, shown), 0f);
            var hit = wrapperGo.AddComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            var group = wrapperGo.AddComponent<CanvasGroup>();

            var producedCard = new HandCard(cardId, entry.count, HandCardSource.Produced)
            {
                durability = entry.durability,
            };
            BuildDeckCardArt(wrapperRt, producedCard, 1f);

            // 数量角标（同种合并多张时显示 ×N）。
            var countGo = new GameObject("ProducedCount");
            countGo.transform.SetParent(wrapperGo.transform, false);
            var countRt = countGo.AddComponent<RectTransform>();
            countRt.anchorMin = countRt.anchorMax = new Vector2(1f, 0f);
            countRt.pivot = new Vector2(1f, 0f);
            countRt.anchoredPosition = new Vector2(-10f, 12f);
            countRt.sizeDelta = new Vector2(70f, 34f);
            var countText = countGo.AddComponent<TextMeshProUGUI>();
            countText.font = BattleViewFactory.WorldTextFont;
            countText.fontSize = 26;
            countText.alignment = TextAlignmentOptions.Right;
            countText.color = Palette.高亮金;
            countText.raycastTarget = false;

            var btn = wrapperGo.AddComponent<Button>();
            btn.targetGraphic = hit;
            var captured = cardId;
            btn.onClick.AddListener(() => OnProducedHandCardClicked(captured));
            var hover = wrapperGo.AddComponent<HoverTiltEffect>();
            hover.TiltMax = 手牌悬停倾角;
            hover.ScaleEnabled = false;
            hover.SheenEnabled = 手牌悬停光泽 > 0f;
            hover.SheenIntensity = 手牌悬停光泽;
            hover.RaiseOnHover = false;
            wrapperRt.GetComponentInChildren<Card>(true)?.BindSurfaceSheen(hover);

            var built = new ShopCardEntry
            {
                slot = slot,
                cardType = entry.cardType,
                cardValue = entry.cardValue,
                durability = entry.durability,
                count = entry.count,
                key = ShopEntryKey(entry.cardType, entry.cardValue, entry.durability),
                rt = wrapperRt,
                group = group,
                countText = countText,
                hover = hover,
            };
            // 拖拽：拖到出牌区=购买并打出，拖到手牌区=购买（点击仍走 Button 购买）。
            var fwd = wrapperGo.AddComponent<HandCardDragForwarder>();
            fwd.onBeginDrag = e => OnShopCardBeginDrag(built, e);
            fwd.onDrag = e => OnShopCardDrag(built, e);
            fwd.onEndDrag = e => OnShopCardEndDrag(built, e);
            UpdateShopCountBadge(built);
            return built;
        }

        private static void UpdateShopCountBadge(ShopCardEntry entry)
        {
            if (entry?.countText == null) return;
            entry.countText.text = "×" + entry.count;
            entry.countText.gameObject.SetActive(entry.count > 1);
        }

        private void RebuildShopCards(List<ProducedHandCardState> entries, int shown, Dictionary<string, PreviewFlight> flights)
        {
            for (int slot = 0; slot < shown; slot++)
            {
                var entry = entries[slot];
                if (entry == null || entry.count <= 0 || !ValidProducedEntry(entry.cardType, entry.cardValue)) continue;
                var built = BuildShopCard(entry, slot, shown);
                _shopCards.Add(built);
                StartCoroutine(AnimateShopCardIn(built, slot, shown, flights));
            }
        }

        /// <summary>非轮换变化（购买扣减/买空）：保留未变卡，更新数量或淡出移除。</summary>
        private void ReconcileShopCards(List<ProducedHandCardState> entries, int shown)
        {
            for (int i = _shopCards.Count - 1; i >= 0; i--)
                if (_shopCards[i].slot >= shown) RemoveShopCard(i);
            for (int slot = 0; slot < shown; slot++)
            {
                var entry = entries[slot];
                bool valid = entry != null && entry.count > 0 && ValidProducedEntry(entry.cardType, entry.cardValue);
                int idx = _shopCards.FindIndex(c => c.slot == slot);
                if (!valid)
                {
                    if (idx >= 0) RemoveShopCard(idx);
                    continue;
                }
                if (idx >= 0)
                {
                    var existing = _shopCards[idx];
                    if (existing.cardType == entry.cardType && existing.cardValue == entry.cardValue
                        && existing.durability == entry.durability)
                    {
                        existing.count = entry.count;
                        UpdateShopCountBadge(existing);
                        existing.rt.anchoredPosition = new Vector2(ShopSlotX(slot, shown), 0f);
                        continue;
                    }
                    RemoveShopCard(idx);
                }
                var built = BuildShopCard(entry, slot, shown);
                _shopCards.Add(built);
                StartCoroutine(AnimateShopCardAppear(built, slot, shown));
            }
            foreach (var card in _shopCards)
                if (card.rt != null) card.rt.anchoredPosition = new Vector2(ShopSlotX(card.slot, shown), 0f);
        }

        private void RemoveShopCard(int index)
        {
            var card = _shopCards[index];
            _shopCards.RemoveAt(index);
            if (_shopDrag != null && _shopDrag.card == card) CancelShopCardDrag(immediate: true);
            if (card.rt == null) return;
            if (!isActiveAndEnabled)
            {
                Destroy(card.rt.gameObject);
                return;
            }
            StartCoroutine(FadeOutShopCard(card));
        }

        private IEnumerator FadeOutShopCard(ShopCardEntry card)
        {
            var rt = card.rt;
            if (rt == null) yield break;
            card.group.blocksRaycasts = false;
            Vector3 scale = rt.localScale;
            for (float t = 0f; t < 0.16f && rt != null; t += Time.unscaledDeltaTime)
            {
                float e = Mathf.Clamp01(t / 0.16f);
                card.group.alpha = 1f - e;
                rt.localScale = scale * Mathf.Lerp(1f, 0.86f, e);
                yield return null;
            }
            if (rt != null) Destroy(rt.gameObject);
        }

        private void RetireAllShopCardsToBottomCenter()
        {
            if (_shopCards.Count == 0) return;
            if (!isActiveAndEnabled)
            {
                foreach (var card in _shopCards)
                    if (card.rt != null) Destroy(card.rt.gameObject);
                _shopCards.Clear();
                return;
            }
            var layer = DealEffectsLayer();
            int order = 0;
            foreach (var card in _shopCards)
            {
                if (card.rt == null) continue;
                card.group.blocksRaycasts = false;
                card.rt.SetParent(layer, true);
                StartCoroutine(RetireFloatingCardToBottomCenter(card.rt, card.group, order++ * 0.02f));
            }
            _shopCards.Clear();
        }

        /// <summary>轮换入场：优先从右下角商店预告飞入，否则从底部中间淡入。</summary>
        private IEnumerator AnimateShopCardIn(ShopCardEntry built, int slot, int shown, Dictionary<string, PreviewFlight> flights)
        {
            var rt = built.rt;
            if (rt == null) yield break;
            float toScale = ShopScaleValue;
            Vector2 targetAP = new Vector2(ShopSlotX(slot, shown), 0f);
            Vector2 targetCenter = targetAP + new Vector2(0f, HandCardNativeHeight * 0.5f * toScale);
            PreviewFlight flight = null;
            bool fromPreview = flights != null && flights.TryGetValue(built.key, out flight);
            Vector2 startCenter;
            float fromScale;
            if (fromPreview)
            {
                Vector3 local = _producedHandZone.InverseTransformPoint(flight.worldCenter);
                startCenter = new Vector2(local.x, local.y);
                fromScale = Mathf.Max(0.05f, flight.localScale);
                built.group.alpha = 1f;
            }
            else
            {
                Vector3 local = _producedHandZone.InverseTransformPoint(CanvasBottomCenterWorld());
                startCenter = new Vector2(local.x, local.y);
                fromScale = toScale * 0.5f;
                built.group.alpha = 0f;
            }
            built.group.blocksRaycasts = false;
            rt.localScale = new Vector3(fromScale, fromScale, 1f);
            rt.anchoredPosition = startCenter - new Vector2(0f, HandCardNativeHeight * 0.5f * fromScale);
            float delay = fromPreview ? slot * 0.03f : 0f;
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            const float dur = 0.32f;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                if (rt == null) yield break;
                float e = EaseOut(Mathf.Clamp01(t / dur));
                float s = Mathf.Lerp(fromScale, toScale, e);
                Vector2 center = Vector2.Lerp(startCenter, targetCenter, e);
                center.y += Mathf.Sin(e * Mathf.PI) * 10f;
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = center - new Vector2(0f, HandCardNativeHeight * 0.5f * s);
                if (!fromPreview) built.group.alpha = e;
                yield return null;
            }
            if (rt == null) yield break;
            rt.localScale = new Vector3(toScale, toScale, 1f);
            rt.anchoredPosition = targetAP;
            built.group.alpha = 1f;
            built.group.blocksRaycasts = true;
        }

        private IEnumerator AnimateShopCardAppear(ShopCardEntry built, int slot, int shown)
        {
            var rt = built.rt;
            if (rt == null) yield break;
            float toScale = ShopScaleValue;
            Vector2 targetAP = new Vector2(ShopSlotX(slot, shown), 0f);
            built.group.alpha = 0f;
            built.group.blocksRaycasts = false;
            rt.localScale = new Vector3(toScale * 0.86f, toScale * 0.86f, 1f);
            for (float t = 0f; t < 0.18f && rt != null; t += Time.unscaledDeltaTime)
            {
                float e = EaseOut(Mathf.Clamp01(t / 0.18f));
                built.group.alpha = e;
                float s = Mathf.Lerp(toScale * 0.86f, toScale, e);
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = Vector2.Lerp(targetAP + new Vector2(0f, -8f), targetAP, e);
                yield return null;
            }
            if (rt == null) yield break;
            rt.localScale = new Vector3(toScale, toScale, 1f);
            rt.anchoredPosition = targetAP;
            built.group.alpha = 1f;
            built.group.blocksRaycasts = true;
        }

        private void OnProducedHandCardClicked(CardId cardId)
        {
            if (CombatInputBlocked || DeckBackpackOpen || _alchemyMode || !InDealZoneState || _pendingCardRequest != 0
                || _shopDrag != null) return;
            var sim = _session?.Sim;
            if (sim == null) return;
            int due = cardId.PurchaseCostOf(_unitConfig, _itemConfig);
            if (due <= 0) return;
            if (sim.GetMora(_myPlayerId) < due)
            {
                ShowBattleToast("Battle_PurchaseNoMora");
                return;
            }
            _pendingShopPlay = null;
            // 记录来源卡位置：购买成功后新卡从商店飞入标准手牌末尾。
            var shop = _shopCards.Find(c => c.cardType == (int)cardId.cardType && c.cardValue == cardId.value && c.rt != null);
            if (shop != null && _handContent != null)
            {
                Vector3 center = shop.rt.TransformPoint(shop.rt.rect.center);
                float localScale = Mathf.Abs(shop.rt.lossyScale.x) / Mathf.Max(0.0001f, Mathf.Abs(_handContent.lossyScale.x));
                if (!SubmitProducedPurchase(cardId, true, center, localScale))
                    ShowBattleToast("Battle_DeckActionRejected");
                return;
            }
            if (!SubmitProducedPurchase(cardId, false, Vector3.zero, 0f))
                ShowBattleToast("Battle_DeckActionRejected");
        }
    }
}
