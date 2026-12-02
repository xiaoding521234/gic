// ==================== BackpackScreen.Display.cs ====================
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using GIC.Framework;
using GIC.Battle;
using GIC.Data;
namespace GIC.UI
{


    public partial class BackpackScreen
    {
        private void RefreshCurrentDeckCache()
        {
            currentDeckId = saveManager.CurrentSave.progress.currentDeck;
            currentDeckCards.Clear();

            if (currentDeckId >= 0 && currentDeckId < cardManager.decks.Length)
            {
                foreach (var card in cardManager.decks[currentDeckId].Cards)
                    currentDeckCards.Add(card);
            }
        }

        private List<SaveCardData> BuildDisplayList()
        {
            var result = new List<SaveCardData>();
            var added = new HashSet<SaveCardData>();

            // 1. 卡组中的卡牌
            if (currentDeckId >= 0 && currentDeckId < cardManager.decks.Length)
            {
                foreach (var card in cardManager.decks[currentDeckId].Cards)
                    if (added.Add(card)) result.Add(card);
            }

            // 2. 当前分类下的已拥有卡牌
            foreach (var card in saveManager.CurrentSave.ownedCards)
            {
                if (!added.Add(card)) continue;
                if (card.Config?.GetBackpackTab() != currentTab) continue;
                if (IsHidden(card)) continue;
                result.Add(card);
            }

            return result;
        }

        private bool IsHidden(SaveCardData card)
        {
            if (card.id.cardType == CardType.Unit)
            {
                var unitData = unitConfig.GetUnitData(card.id.AsUnitName());
                return unitData?.hideInBackpack ?? false;
            }
            return false;
        }

        private void JumpToCard(CardId id)
        {
            if (isClosing || !isActiveAndEnabled || cardDetailView == null) return;
            var config = CardConfigResolver.Instance?.Resolve(id);
            if (config == null) return;

            skillDetailView.ClosePanel();
            var tab = config.GetBackpackTab();
            if (tab == currentTab)
            {
                var card = spawnedCards.Find(c => c != null && c.saveCardData?.id == id);
                if (card != null)
                {
                    SelectCard(card, reveal: true);
                    return;
                }
            }
            SetCategory(tab, isInit: false, target: id);
        }

        public void RefreshCardList() => RefreshCardList(null);

        private void RefreshCardList(CardId? target)
        {
            RefreshCurrentDeckCache();
            ReleaseSpawnedCards();
            // 清组引用（2026-09-27 SelectButton 改版返修）：卡牌归还池时 Group 置空但组的 Current 仍持旧实例——
            // 池化复用下同实例再当第一张会命中 Select 的 Current==item no-op，初始选中彻底失效；释放列表后清 Current
            if (cardSelectionGroup != null) cardSelectionGroup.ClearSelection(false);
            if (_spawnCoroutine != null) StopCoroutine(_spawnCoroutine);
            _spawnCoroutine = StartCoroutine(SpawnCardsWithDelay(BuildDisplayList(), target));
        }

        private IEnumerator SpawnCardsWithDelay(List<SaveCardData> cardDataList, CardId? target)
        {
            var linked = target.HasValue ? cardDataList.Find(data => data.id == target.Value) : null;
            if (target.HasValue && linked == null)
            {
                // 未拥有的卡也能在原详情位置查看，但不加进背包列表或修改存档。
                cardDetailView.gameObject.SetActive(true);
                cardDetailView.Init(new SaveCardData { id = target.Value, count = 1 });
            }

            bool selected = false;
            const float interval = 0.012f;
            foreach (var data in cardDataList)
            {
                var card = SpawnCard(data);
                if (!selected && card != null && (data == linked || (!target.HasValue && card.selectButton != null)))
                {
                    SelectCard(card, reveal: target.HasValue);
                    selected = true;
                }
                // 跳转时保持原排列，但不等目标前面的卡逐张入场。
                if (linked != null && !selected) continue;
                float elapsed = 0f;
                while (elapsed < interval)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
            }

            if (isEditMode)
            {
                foreach (var card in spawnedCards)
                    if (card != null) card.EnterEditMode();
            }
        }

        private void SelectCard(Card card, bool reveal)
        {
            card.selectButton?.SetSelected(true);
            card.OpenDetailView();
            if (!reveal) return;

            var scroll = cardContent.GetComponentInParent<ScrollRect>();
            if (scroll == null || !scroll.vertical || scroll.content == null) return;
            scroll.StopMovement();
            Canvas.ForceUpdateCanvases();
            var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
            float range = scroll.content.rect.height - viewport.rect.height;
            if (range <= 0f)
            {
                scroll.verticalNormalizedPosition = 1f;
                return;
            }
            var cardRect = (RectTransform)card.transform;
            float cardY = viewport.InverseTransformPoint(cardRect.TransformPoint(cardRect.rect.center)).y;
            float delta = viewport.rect.center.y - cardY;
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - delta / range);
        }

        /// <summary>背包点卡查看详情时的「选中语音」（2026-11-10 用户要求）：优先 choose_high_hp，
        /// 回落 choose_low_hp / go_war；单通道播放，连点不叠音</summary>
        private void PlayUnitSelectVoice(SaveCardData cardData)
        {
            if (cardData == null || cardData.id.cardType != Data.CardType.Unit) return;

            var unitName = cardData.id.AsUnitName();
            var unitData = unitConfig.GetUnitData(unitName);
            var voices = unitData != null ? unitData.voices : null;
            if (voices == null) return;

            var pool = voices.onChooseHighHP;
            if (pool == null || pool.Count == 0) pool = voices.onChooseLowHP;
            if (pool == null || pool.Count == 0) pool = voices.onGoWar;
            if (pool == null || pool.Count == 0) return;

            var clip = pool.GetRandomClip();
            if (clip != null)
                AudioManager.Instance?.PlayVoiceExclusive(clip);
        }

        private Card SpawnCard(SaveCardData data)
        {
            Card card = _cardPool.Get(data, cardDetailView);

            if (card == null) return null;

            // 点卡查看详情时播该角色的「选中语音」（只挂在背包浏览卡上；战斗手牌与卡组面板不挂）
            card.onCardClickedDetail = PlayUnitSelectVoice;

            card.onDeck?.gameObject.SetActive(currentDeckCards.Contains(data));
            if (card.selectButton != null)
            {
                card.selectButton.SetSelected(false);
                card.selectButton.Group = cardSelectionGroup;
            }
            card.SetViewType(ViewType.Display);
            spawnedCards.Add(card);
            return card;
        }

        private void ReleaseSpawnedCards()
        {
            foreach (var c in spawnedCards)
            {
                if (c != null)
                {
                    c.ExitEditDeck(); // 重置 overlay 和 isEditMode
                    _cardPool.Release(c);
                }
            }
            spawnedCards.Clear();
        }
    }

}


