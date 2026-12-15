using System;
using System.Collections.Generic;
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
            _deckBelts[snapshot.playerId] = belt;
            res.mora = snapshot.mora;
            res.stamina = snapshot.stamina;
            res.characterCardReadyTick = snapshot.characterCardReadyTick;
            res.buildingProductionStateVersion = snapshot.buildingProductionStateVersion;
            res.buildingProductions = productions;
            return true;
        }

        internal HandCard FindDealtCard(ActionData action)
            => DeckFor(action.playerId)?.FindDealt(action.cardInstanceId, action.cardGroup);

        internal HandCard MatchDealtCard(ActionData action, CardId id, int durability, HandCardSource source)
        {
            var card = FindDealtCard(action);
            return card != null && card.AsCardId() == id && card.durability == durability
                && (source == HandCardSource.Unspecified || source == card.Source) ? card : null;
        }

        internal static bool UsesDealtCard(ActionType type)
            => type is ActionType.DeployUnit or ActionType.UseItem or ActionType.EquipItem
                or ActionType.AlchemizeCard or ActionType.PurchaseProducedCard;

        internal const int AlchemyChargeIntervalTicks = 6 * BattleMetrics.TicksPerSecond;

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

        /// <summary>购买当前组中的待购产卡：只扣款并改来源，不消费卡牌、不触发手牌组轮换。</summary>
        internal bool TryPurchaseProduced(ActionData action, out int cost)
        {
            cost = 0;
            if (action == null) return false;
            var belt = DeckFor(action.playerId);
            var card = belt?.FindDealt(action.cardInstanceId, action.cardGroup);
            if (card == null || !card.IsProduced) return false;
            cost = ProducedDueCost(card);
            if (cost <= 0 || !TrySpendMora(action.playerId, cost)) return false;
            if (belt.MarkPurchased(card)) return true;
            ApplyMoraDelta(action.playerId, cost); // 防御性回滚；正常校验通过后 MarkPurchased 不会失败。
            return false;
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
