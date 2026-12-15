using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    public static class BattleDeckBuilder
    {
        /// <summary>防御异常上传导致单位卡无限展开；当前收藏通常每建筑只有 0/1 张。</summary>
        internal const int MaxInitialBuildingCopies = 8;

        /// <summary>AI 的有序初始卡组；前两组交替给出角色与建筑选择。
        /// 摩拉/体力也作为真实卡进入牌库（无功能、可炼金过牌）——它们是牌而不是资源池。</summary>
        public static List<HandCard> BuildAIDefaultDeck() => new List<HandCard>
        {
            new HandCard(new CardId(UnitName.Amber), 1, HandCardSource.InitialInfinite),
            new HandCard(new CardId(UnitName.FavoniusBanner), 1),
            new HandCard(new CardId(UnitName.Kaeya), 1, HandCardSource.InitialInfinite),
            new HandCard(new CardId(UnitName.GoodHunter), 1),
            new HandCard(new CardId(UnitName.Barbara), 1, HandCardSource.InitialInfinite),
            new HandCard(new CardId(UnitName.KnightsOfFavonius), 1),
            new HandCard(new CardId(UnitName.FavoniusCathedral), 1),
            new HandCard(new CardId(ItemName.Stamina), 1),
            new HandCard(new CardId(ItemName.Mora), 1),
        };

        /// <summary>沿存档顺序投影卡组；角色固定无限，建筑按拥有数有限携带，物品按备战数携带。</summary>
        public static List<HandCard> BuildCurrentDeck(SaveManager saveManager, CardManager cardManager, bool fallback = true)
        {
            var entries = new List<HandCard>();
            var save = saveManager?.CurrentSave;
            var decks = cardManager?.decks;
            int current = save?.progress.currentDeck ?? -1;
            if (decks != null && current >= 0 && current < decks.Length)
                foreach (var card in decks[current].Cards)
                    entries.Add(new HandCard(card.id, card.id.cardType == CardType.Unit ? card.count
                        : save.GetItemCount(card.id.AsItemName())));
            return SanitizeUploadedDeck(entries, fallback);
        }

        /// <summary>房主统一按配置限制卡数、备战数与来源，保留上报顺序。</summary>
        internal static List<HandCard> SanitizeUploadedDeck(IReadOnlyList<HandCard> entries, bool fallback = true)
        {
            var result = new List<HandCard>();
            var seen = new HashSet<CardId>();
            var units = Wargame.Instance?.Context?.Get<UnitConfig>();
            var items = CardConfigResolver.Instance?.ItemConfig;
            if (entries != null)
                foreach (var entry in entries)
                {
                    if (result.Count >= CardManager.MaxDeckSize) break;
                    if (entry == null || entry.count <= 0 || !seen.Add(entry.AsCardId())) continue;
                    var id = entry.AsCardId();
                    if (entry.IsUnit)
                    {
                        var data = units?.GetUnitData(id.AsUnitName());
                        if (data == null || System.Array.IndexOf(data.tags ?? System.Array.Empty<UnitTag>(), UnitTag.Core) >= 0) continue;
                        var source = InitialSourceOf(id);
                        int count = source == HandCardSource.InitialInfinite ? 1
                            : Mathf.Min(entry.count, MaxInitialBuildingCopies);
                        if (count > 0) result.Add(new HandCard(id, count, source));
                    }
                    else if (id.cardType == CardType.Item)
                    {
                        // 货币卡（摩拉/体力）在牌库里是一张「带数量的叠卡」：数量=牌库条目数量
                        // （初始档 100/100），不做备战数裁剪——用户明确按卡组数量看待。
                        // 其它物品按备战数携带；同 ID、同耐久、同购买状态的物品入库后堆叠。
                        var itemData = items?.GetItemData(id.AsItemName());
                        bool currency = id.AsItemName() == ItemName.Mora || id.AsItemName() == ItemName.Stamina;
                        int count = currency
                            ? Mathf.Min(entry.count, itemData?.maxStack ?? entry.count)
                            : Mathf.Min(entry.count, itemData?.maxPrepareCount ?? 0);
                        if (count > 0) result.Add(new HandCard(id, count));
                    }
                }
            if (result.Count == 0 && fallback)
                result.Add(new HandCard(new CardId(UnitName.Hilichurl), 2, HandCardSource.InitialInfinite));
            return result;
        }

        private static HandCardSource InitialSourceOf(CardId id)
        {
            if (id.cardType != CardType.Unit) return HandCardSource.Regular;
            var data = Wargame.Instance?.Context?.Get<UnitConfig>()?.GetUnitData(id.AsUnitName());
            return data?.IsCharacter == true ? HandCardSource.InitialInfinite : HandCardSource.Regular;
        }
    }
}
