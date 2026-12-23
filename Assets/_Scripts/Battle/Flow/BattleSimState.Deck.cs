using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    public partial class BattleSimState
    {
        /// <summary>现役对局使用循环牌库；存量规则夹具仍可实例化旧手牌模型。</summary>
        internal bool DeckRotationEnabled { get; set; }
        private readonly Dictionary<string, BattleCardBelt> _deckBelts = new Dictionary<string, BattleCardBelt>();

        internal BattleCardBelt DeckFor(string playerId)
            => playerId != null && _deckBelts.TryGetValue(playerId, out var belt) ? belt : null;

        /// <summary>手牌区展示的建筑产卡种数上限；超出部分顺延到下次有效轮换。</summary>
        internal const int ProducedHandShowLimit = 2;

        internal List<ProducedHandCardState> ProducedHandFor(string playerId)
            => playerId != null && _resources.TryGetValue(playerId, out var res) ? res.producedHand : null;

        internal static CardId ProducedHandCardId(ProducedHandCardState entry)
            => entry == null ? default : new CardId((CardType)entry.cardType, entry.cardValue);

        /// <summary>手牌区产卡队列中该卡种的待购总数（展示 + 顺延）。</summary>
        internal int CountProducedHand(string playerId, CardId card)
        {
            var list = ProducedHandFor(playerId);
            if (list == null) return 0;
            int count = 0;
            foreach (var entry in list)
                if (entry != null && entry.cardType == (int)card.cardType && entry.cardValue == card.value)
                    count += entry.count;
            return count;
        }

        /// <summary>写入手牌区产卡队列：同卡种（类型/值/耐久）合并数量，否则追加到队尾等待展示。</summary>
        internal ProducedHandCardState AddProducedHandCard(string playerId, CardId card, int count, int durability = 0)
        {
            if (string.IsNullOrEmpty(playerId) || card.value <= 0 || count <= 0) return null;
            if (!_resources.TryGetValue(playerId, out var res)) return null;
            res.producedHand ??= new List<ProducedHandCardState>();
            foreach (var entry in res.producedHand)
            {
                if (entry == null || entry.cardType != (int)card.cardType || entry.cardValue != card.value
                    || entry.durability != durability) continue;
                entry.count += count;
                return entry;
            }
            var created = new ProducedHandCardState
            {
                cardType = (int)card.cardType,
                cardValue = card.value,
                count = count,
                durability = Math.Max(0, durability),
            };
            res.producedHand.Add(created);
            return created;
        }

        /// <summary>有效轮换时过期本轮展示的产卡（队首最多 ProducedHandShowLimit 种）；顺延项前移成为新展示。</summary>
        internal void ExpireShownProducedHand(string playerId)
        {
            var list = ProducedHandFor(playerId);
            if (list == null || list.Count == 0) return;
            list.RemoveRange(0, Math.Min(ProducedHandShowLimit, list.Count));
        }

        /// <summary>按卡种查找手牌区产卡条目；index &lt; ProducedHandShowLimit 才是当前展示项。</summary>
        internal ProducedHandCardState FindProducedHandCard(string playerId, CardId card, out int index)
        {
            index = -1;
            var list = ProducedHandFor(playerId);
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                if (entry == null || entry.count <= 0 || entry.cardType != (int)card.cardType
                    || entry.cardValue != card.value) continue;
                index = i;
                return entry;
            }
            return null;
        }

        internal List<BuildingProductionState> BuildingProductionLinesFor(string playerId)
            => playerId != null && _resources.TryGetValue(playerId, out var res) ? res.buildingProductions : null;

        internal BuildingProductionState EnsureBuildingProductionLine(string playerId, UnitName building)
        {
            var lines = BuildingProductionLinesFor(playerId);
            if (lines == null) return null;
            foreach (var line in lines)
                if (line != null && line.buildingUnitName == building.ToString()) return line;
            var created = new BuildingProductionState { buildingUnitName = building.ToString() };
            lines.Add(created);
            lines.Sort((a, b) => string.CompareOrdinal(a?.buildingUnitName, b?.buildingUnitName));
            if (_resources.TryGetValue(playerId, out var res)) res.buildingProductionStateVersion = 1;
            return created;
        }

        /// <summary>旧快照只保留实例倒计时；按类型取最小正值，后续重建不得重领首次周期。</summary>
        internal void MigrateLegacyBuildingProduction(string playerId, IEnumerable<UnitState> units)
        {
            if (!_resources.TryGetValue(playerId, out var res) || res.buildingProductionStateVersion > 0) return;
            res.buildingProductions.Clear();
            if (units != null)
                foreach (var unit in units)
                {
                    if (unit == null || unit.playerId != playerId || !unit.commercialInitialized
                        || unit.productionGroupsRemaining <= 0
                        || !Enum.TryParse<UnitName>(unit.unitName, out var building)) continue;
                    var line = EnsureBuildingProductionLine(playerId, building);
                    if (line.productionGroupsRemaining <= 0
                        || unit.productionGroupsRemaining < line.productionGroupsRemaining)
                        line.productionGroupsRemaining = unit.productionGroupsRemaining;
                    line.initialIntervalClaimed = true;
                }
            res.buildingProductionStateVersion = 1;
        }

        internal IReadOnlyList<HandCard> GetMaterialCards(string playerId)
            => DeckRotationEnabled ? DeckFor(playerId)?.Materials : GetHand(playerId);

        internal void DealEmptyHands()
        {
            if (!DeckRotationEnabled) return;
            foreach (string playerId in PlayerIds) DeckFor(playerId)?.DealIfEmpty();
        }

        internal bool RestoreDeckResources(PlayerResourceState snapshot)
        {
            if (snapshot == null || !_resources.TryGetValue(snapshot.playerId, out var res)
                || snapshot.mora < 0 || snapshot.stamina < 0 || snapshot.characterCardReadyTick < 0
                || !BattleCardBelt.TryRestore(snapshot.deck, out var belt)) return false;
            var productions = new List<BuildingProductionState>();
            var seenBuildings = new HashSet<string>(StringComparer.Ordinal);
            if (snapshot.buildingProductions != null)
                foreach (var entry in snapshot.buildingProductions)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.buildingUnitName)
                        || !Enum.TryParse<UnitName>(entry.buildingUnitName, out _)
                        || !seenBuildings.Add(entry.buildingUnitName)) return false;
                    productions.Add(entry.Clone());
                }
            productions.Sort((a, b) => string.CompareOrdinal(a.buildingUnitName, b.buildingUnitName));
            var producedHand = new List<ProducedHandCardState>();
            if (snapshot.producedHand != null)
                foreach (var entry in snapshot.producedHand)
                {
                    if (entry == null || entry.count <= 0 || entry.cardValue <= 0 || entry.durability < 0
                        || (entry.cardType != (int)CardType.Item && entry.cardType != (int)CardType.Unit)) return false;
                    producedHand.Add(entry.Clone());
                }
            if (snapshot.actionCardStateVersion > 0)
            {
                if (snapshot.staminaSpentTowardActionCard < 0 || snapshot.staminaSpentTowardActionCard >= 200
                    || snapshot.firstDeployedUnits == null) return false;
                var captured = belt.Capture();
                captured.staminaSpentTowardActionCard = snapshot.staminaSpentTowardActionCard;
                captured.actionCardStateVersion = snapshot.actionCardStateVersion;
                captured.firstDeployedUnits = new List<int>(snapshot.firstDeployedUnits);
                captured.actionPolicies = snapshot.actionPolicies == null
                    ? new List<ActionPolicyState>() : snapshot.actionPolicies.Select(p => p?.Clone()).ToList();
                if (!BattleCardBelt.TryRestore(captured, out belt)) return false;
            }
            _deckBelts[snapshot.playerId] = belt;
            res.mora = snapshot.mora;
            res.stamina = snapshot.stamina;
            res.characterCardReadyTick = snapshot.characterCardReadyTick;
            res.buildingProductionStateVersion = snapshot.buildingProductionStateVersion;
            res.buildingProductions = productions;
            res.producedHandStateVersion = snapshot.producedHandStateVersion;
            res.producedHand = producedHand;
            return true;
        }

        internal HandCard FindDealtCard(ActionData action)
            => DeckFor(action.playerId)?.FindDealt(action.cardInstanceId, action.cardGroup);

        internal HandCard AddSpecialDeckCard(string playerId, HandCardSource source, UnitName owner, SkillName skill)
            => DeckFor(playerId)?.AppendSpecial(source, owner, skill);

        internal void RemoveSpecialCard(string playerId, int instanceId)
            => DeckFor(playerId)?.RemoveSpecialCard(instanceId);

        internal HandCard DeckCard(string playerId, int instanceId)
            => DeckFor(playerId)?.FindCard(instanceId);

        internal IReadOnlyList<HandCard> PendingConstellations(string playerId, UnitName owner)
            => DeckFor(playerId)?.PendingConstellations(owner) ?? Array.Empty<HandCard>();

        internal HandCard InsertSpecialNextGroup(string playerId, HandCardSource source, UnitName owner, SkillName skill)
            => DeckFor(playerId)?.InsertSpecialNextGroup(source, owner, skill);

        internal IReadOnlyList<HandCard> SpecialCardsFor(string playerId, HandCardSource source, UnitName owner)
        {
            var result = new List<HandCard>();
            var belt = DeckFor(playerId);
            if (belt == null) return result;
            foreach (var card in belt.Cards)
                if (card.Source == source && card.actionOwnerUnit == (int)owner) result.Add(card);
            return result;
        }

        internal bool DestroyActionCard(ActionData action, out HandCard removed)
        {
            removed = null;
            var belt = action == null ? null : DeckFor(action.playerId);
            return belt != null && belt.TryDestroyActionCard(action.cardInstanceId, action.cardGroup, out removed);
        }

        internal bool PlaySpecialCard(ActionData action, out HandCard card)
        {
            card = null;
            if (action == null || DeckFor(action.playerId) == null) return false;
            var belt = DeckFor(action.playerId);
            var candidate = belt.FindDealt(action.cardInstanceId, action.cardGroup);
            if (candidate == null || candidate.Source != HandCardSource.Constellation) return belt.TryPlayActionCard(
                action.cardInstanceId, action.cardGroup, action.actionSkillId, out card);
            var unit = DeployUnitExecutor.FindOwnUnitByName(this, action.playerId, (UnitName)candidate.actionOwnerUnit);
            if (unit == null || unit.ConstellationLevel <= 0 || unit.ConstellationChoices.Count != unit.ConstellationLevel + 1
                || unit.ConstellationChoices[unit.ConstellationChoices.Count - 1] != 0) return false;
            var options = unit.RawData?.GetConstellationOptions(unit.ConstellationLevel);
            var selected = options?.FirstOrDefault(o => o?.skill?.data?.skillID == (SkillName)candidate.actionSkillId);
            if (selected?.skill?.data == null) return false;
            if (!belt.TryPlayActionCard(action.cardInstanceId, action.cardGroup, action.actionSkillId, out card)) return false;
            unit.ConstellationChoices[unit.ConstellationChoices.Count - 1] = card.actionSkillId;
            ConstellationApplier.ApplyPassives(unit);
            ConstellationApplier.ApplyStartingBuffs(this, unit, selected.skill.data);
            return true;
        }

        internal void InsertNextGroup(string playerId, IReadOnlyList<HandCard> cards)
            => DeckFor(playerId)?.InsertNextGroup(cards);

        internal void ReplaceNextGroup(string playerId, IReadOnlyList<HandCard> cards)
            => DeckFor(playerId)?.ReplaceNextGroupWith(cards);

        internal bool MarkFirstCharacterDeployment(string playerId, UnitName owner)
            => DeckFor(playerId)?.MarkFirstDeployment(owner) == true;

        internal (int burst, int defense, string follow, int routeX, int routeZ, bool routeEnabled) ActionPolicy(string playerId, UnitName owner)
            => DeckFor(playerId)?.Policy(owner) ?? (0, 0, null, 0, 0, false);

        internal IEnumerable<(string playerId, int unitName, int routeX, int routeZ)> ActiveRoutes()
        {
            foreach (var pair in _deckBelts.OrderBy(p => p.Key, StringComparer.Ordinal))
                foreach (var policy in pair.Value.ActionPolicies.OrderBy(p => p.Key))
                    if (policy.Value.routeEnabled)
                        yield return (pair.Key, policy.Key, policy.Value.routeX, policy.Value.routeZ);
        }

        internal HandCard MatchDealtCard(ActionData action, CardId id, int durability, HandCardSource source)
        {
            var card = FindDealtCard(action);
            return card != null && card.AsCardId() == id && card.durability == durability
                && (source == HandCardSource.Unspecified || source == card.Source) ? card : null;
        }

        internal static bool UsesDealtCard(ActionType type)
            => type is ActionType.DeployUnit or ActionType.UseItem or ActionType.EquipItem
                or ActionType.AlchemizeCard;

        internal const int AlchemyChargeIntervalTicks = 10 * BattleMetrics.TicksPerSecond;

        /// <summary>在输入结算前推进所有玩家的炼金充能；重复调用保持幂等。</summary>
        internal void AdvanceAlchemy(int tick)
        {
            if (!DeckRotationEnabled) return;
            foreach (string playerId in PlayerIds) DeckFor(playerId)?.AdvanceAlchemy(tick);
        }

        /// <summary>
        /// 建筑产卡（Produced）的待购价格：部署卡=部署价（购买价同源），物品/装备=星级摩拉价值。
        /// 非 Produced 来源恒 0（正常物品打出不收费，PurchasedFreeDeploy 已付费）。
        /// HUD 预检、购买结算与旧打出付费路径共用同一价格单源。
        /// </summary>
        internal static int ProducedDueCost(HandCard card, UnitConfig units = null, ItemConfig items = null)
        {
            if (card == null || !card.IsProduced) return 0;
            var context = Wargame.Instance?.Context;
            units ??= context?.Get<UnitConfig>();
            items ??= context?.Get<ItemConfig>();
            return card.AsCardId().PurchaseCostOf(units, items);
        }

        /// <summary>购买手牌区展示中的待购产卡：只扣款并把已购卡插到标准手牌末尾，不换组、不推进产线。</summary>
        internal bool TryPurchaseProduced(ActionData action, out int cost)
        {
            cost = 0;
            if (action == null) return false;
            var belt = DeckFor(action.playerId);
            var list = ProducedHandFor(action.playerId);
            if (belt == null || list == null || list.Count == 0) return false;
            var cardId = new CardId((CardType)action.buyCardType, action.buyCardValue);
            int index = -1;
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                if (entry != null && entry.count > 0 && entry.cardType == (int)cardId.cardType
                    && entry.cardValue == cardId.value)
                {
                    index = i;
                    break;
                }
            }
            // 只有当前展示的前两种可以购买；顺延队列中的卡尚未出现。
            if (index < 0 || index >= ProducedHandShowLimit) return false;
            var shown = list[index];
            var context = Wargame.Instance?.Context;
            cost = cardId.PurchaseCostOf(context?.Get<UnitConfig>(), context?.Get<ItemConfig>());
            if (cost <= 0 || !TrySpendMora(action.playerId, cost)) return false;
            var purchased = belt.AppendPurchasedToDealt(cardId, shown.durability);
            if (purchased == null)
            {
                ApplyMoraDelta(action.playerId, cost);
                return false;
            }
            // 买空的展示槽保留到下次有效轮换统一过期；顺延项不得提前补位。
            shown.count = Math.Max(0, shown.count - 1);
            return true;
        }

        internal static int AlchemyMoraForStars(int stars) => stars switch
        {
            1 => 1, 2 => 2, 3 => 10, 4 => 20, 5 => 30, _ => 0,
        };

        internal static int AlchemyMoraFor(CardId id, UnitConfig units, ItemConfig items)
            => AlchemyMoraForStars(id.cardType == CardType.Unit ? units?.GetUnitData(id.AsUnitName())?.starLevel ?? 0
                : items?.GetItemData(id.AsItemName())?.starLevel ?? 0);

        internal bool TryAlchemize(ActionData action, out int reward)
        {
            reward = 0;
            var belt = DeckFor(action.playerId);
            belt?.AdvanceAlchemy(CurrentTick);
            var card = belt?.FindDealt(action.cardInstanceId, action.cardGroup);
            if (card == null || belt.AlchemyCharges <= 0) return false;
            var context = Wargame.Instance?.Context;
            reward = AlchemyMoraFor(card.AsCardId(), context?.Get<UnitConfig>(), context?.Get<ItemConfig>());
            if (reward <= 0 || !belt.Alchemize(card, CurrentTick)) return false;
            ApplyMoraDelta(action.playerId, reward);
            return true;
        }
    }
}
