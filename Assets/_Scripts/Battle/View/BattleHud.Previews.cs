using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>
    /// 下一轮预告（2026-12-20）：手牌区左下角显示下一组将发的标准手牌，商店区右下角显示下次轮换将上架的产卡；
    /// 预告卡为手牌卡 0.5 倍大小（预告卡缩放 0.35 = 手牌壳 0.7 × 0.5）。轮换时预告卡飞入对应区域。
    /// </summary>
    public partial class BattleHud
    {
        [Header("下一轮预告（手牌左下 / 商店右下）")]
        [Tooltip("预告卡缩放（相对 Card.prefab 原生 160×240；手牌壳 0.7 的一半=0.35）")]
        [SerializeField] private float 预告卡缩放 = 0.35f;

        private sealed class PreviewCardEntry
        {
            public string key;
            public RectTransform rt;
            public CanvasGroup group;
        }

        private sealed class PreviewFlight
        {
            public Vector3 worldCenter;
            public float localScale;
        }

        private readonly List<PreviewCardEntry> _handPreviewCards = new List<PreviewCardEntry>();
        private readonly List<PreviewCardEntry> _shopPreviewCards = new List<PreviewCardEntry>();
        private string _handPreviewSignature, _shopPreviewSignature;

        private void BuildPreviewZones()
        {
            if (_handZone == null) return;
            if (_handPreviewZone == null && _handCluster != null)
            {
                _handPreviewZone = CreatePreviewZone("HandPreviewZone", _handCluster);
                _handPreviewZone.SetAsFirstSibling(); // 手牌预告在左、手牌在右
            }
            if (_shopPreviewZone == null && _rightCluster != null)
            {
                _shopPreviewZone = CreatePreviewZone("ShopPreviewZone", _rightCluster);
                _shopPreviewZone.SetAsLastSibling(); // 商店预告在右
            }
        }

        private RectTransform CreatePreviewZone(string name, RectTransform parent)
        {
            var rt = CreateBarContainer(parent, name);
            rt.sizeDelta = new Vector2(PreviewReservedWidth, PreviewCardH);
            return rt;
        }

        private bool ValidHandCardForPreview(HandCard card)
        {
            if (card == null) return false;
            var id = card.AsCardId();
            return id.cardType == CardType.Unit
                ? _unitConfig?.GetUnitData(id.AsUnitName()) != null
                : _itemConfig?.GetItemData(id.AsItemName()) != null;
        }

        // ==================== 手牌预告（下一组标准手牌） ====================

        private void RefreshHandPreview(bool rotated)
        {
            if (_handPreviewZone == null) return;
            var cards = new List<HandCard>();
            var belt = MyDeck;
            if (belt != null && belt.Cards.Count > 0)
            {
                int count = belt.Cards.Count;
                int start = belt.NextGroupStart(count);
                int n = Mathf.Min(BattleCardBelt.GroupSize, count);
                for (int k = 0; k < n; k++)
                {
                    var card = belt.Cards[(start + k) % count];
                    if (ValidHandCardForPreview(card)) cards.Add(card.Clone());
                }
            }
            var sig = new System.Text.StringBuilder();
            foreach (var card in cards)
                sig.Append(HandEntryKey(card)).Append(':').Append(card.count).Append(':').Append(card.durability).Append('|');
            var signature = sig.ToString();
            if (signature == _handPreviewSignature && !rotated) return;
            _handPreviewSignature = signature;
            RebuildHandPreviewCards(cards);
        }

        private void RebuildHandPreviewCards(List<HandCard> cards)
        {
            foreach (Transform child in _handPreviewZone)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            _handPreviewCards.Clear();
            if (cards == null || cards.Count == 0) return;
            _handCardPrefab ??= Resources.Load<GameObject>("Prefabs/Backpack/Card");
            if (_handCardPrefab == null) return;
            float scale = PreviewScaleValue;
            int n = cards.Count;
            for (int i = 0; i < n; i++)
            {
                var card = cards[i];
                var wrapperGo = new GameObject($"HandPreview_{card.AsCardId()}");
                wrapperGo.transform.SetParent(_handPreviewZone, false);
                var rt = wrapperGo.AddComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(手牌卡宽, HandCardNativeHeight);
                rt.localScale = new Vector3(scale, scale, 1f);
                rt.anchoredPosition = new Vector2((i - (n - 1) * 0.5f) * PreviewStep, 0f);
                var group = wrapperGo.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.interactable = false;
                BuildDeckCardArt(rt, card, 1f);
                _handPreviewCards.Add(new PreviewCardEntry { key = HandEntryKey(card), rt = rt, group = group });
                StartCoroutine(PreviewCardAppear(rt, group, scale, i * 0.03f));
            }
            RebuildBottomLayout();
        }

        // ==================== 商店预告（下次轮换将上架的产卡） ====================

        private void RefreshShopPreview(bool rotated)
        {
            if (_shopPreviewZone == null) return;
            var entries = _session?.Sim?.GetResourceState(_myPlayerId)?.producedHand;
            int start = 0, slots = 0;
            if (entries != null && entries.Count > 0)
            {
                start = Mathf.Min(BattleSimState.ProducedHandShowLimit, entries.Count);
                slots = Mathf.Min(BattleSimState.ProducedHandShowLimit, entries.Count - start);
            }
            var sig = new System.Text.StringBuilder();
            for (int i = 0; i < slots; i++)
            {
                var e = entries[start + i];
                if (e == null) continue;
                sig.Append(i).Append(':').Append(e.cardType).Append(':').Append(e.cardValue)
                    .Append(':').Append(e.count).Append(':').Append(e.durability).Append('|');
            }
            var signature = sig.ToString();
            if (signature == _shopPreviewSignature && !rotated) return;
            _shopPreviewSignature = signature;
            RebuildShopPreviewCards(entries, start, slots);
        }

        private void RebuildShopPreviewCards(List<ProducedHandCardState> entries, int start, int slots)
        {
            foreach (Transform child in _shopPreviewZone)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            _shopPreviewCards.Clear();
            if (entries == null || slots <= 0) return;
            _handCardPrefab ??= Resources.Load<GameObject>("Prefabs/Backpack/Card");
            if (_handCardPrefab == null) return;
            float scale = PreviewScaleValue;
            for (int i = 0; i < slots; i++)
            {
                var entry = entries[start + i];
                if (entry == null || entry.count <= 0 || !ValidProducedEntry(entry.cardType, entry.cardValue)) continue;
                var cardId = new CardId((CardType)entry.cardType, entry.cardValue);
                var wrapperGo = new GameObject($"ShopPreview_{cardId}");
                wrapperGo.transform.SetParent(_shopPreviewZone, false);
                var rt = wrapperGo.AddComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(手牌卡宽, HandCardNativeHeight);
                rt.localScale = new Vector3(scale, scale, 1f);
                rt.anchoredPosition = new Vector2((i - (slots - 1) * 0.5f) * PreviewStep, 0f);
                var group = wrapperGo.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.interactable = false;
                var card = new HandCard(cardId, entry.count, HandCardSource.Produced) { durability = entry.durability };
                BuildDeckCardArt(rt, card, 1f);
                _shopPreviewCards.Add(new PreviewCardEntry
                {
                    key = ShopEntryKey(entry.cardType, entry.cardValue, entry.durability),
                    rt = rt,
                    group = group,
                });
                StartCoroutine(PreviewCardAppear(rt, group, scale, i * 0.03f));
            }
            RebuildBottomLayout();
        }

        // ==================== 预告卡入场 / 飞入捕获 ====================

        private IEnumerator PreviewCardAppear(RectTransform rt, CanvasGroup group, float scale, float delay)
        {
            if (rt == null) yield break;
            Vector2 target = rt.anchoredPosition;
            float small = scale * 0.82f;
            group.alpha = 0f;
            rt.localScale = new Vector3(small, small, 1f);
            rt.anchoredPosition = target + new Vector2(0f, -10f);
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            const float dur = 0.22f;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime)
            {
                if (rt == null) yield break;
                float e = EaseOut(Mathf.Clamp01(t / dur));
                group.alpha = e;
                float s = Mathf.Lerp(small, scale, e);
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = Vector2.Lerp(target + new Vector2(0f, -10f), target, e);
                yield return null;
            }
            if (rt == null) yield break;
            group.alpha = 1f;
            rt.localScale = new Vector3(scale, scale, 1f);
            rt.anchoredPosition = target;
        }

        /// <summary>捕获当前预告卡的世界中心与相对目标父级的缩放（轮换时新卡从该位置飞入）。</summary>
        private Dictionary<string, PreviewFlight> CapturePreviewFlights(List<PreviewCardEntry> store, RectTransform targetParent)
        {
            var dict = new Dictionary<string, PreviewFlight>();
            if (store == null || targetParent == null) return dict;
            float parentScale = Mathf.Max(0.0001f, Mathf.Abs(targetParent.lossyScale.x));
            foreach (var entry in store)
            {
                if (entry?.rt == null || string.IsNullOrEmpty(entry.key)) continue;
                Vector3 world = entry.rt.TransformPoint(entry.rt.rect.center);
                dict[entry.key] = new PreviewFlight
                {
                    worldCenter = world,
                    localScale = Mathf.Abs(entry.rt.lossyScale.x) / parentScale,
                };
            }
            return dict;
        }
    }
}
