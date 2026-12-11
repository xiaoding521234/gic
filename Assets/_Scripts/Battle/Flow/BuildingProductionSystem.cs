using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>完工建筑以原定品种和节拍自动付费制卡，不存在库存或升级。</summary>
    internal sealed class BuildingProductionSystem
    {
        private readonly BattleSimState _sim;

        internal BuildingProductionSystem(BattleSimState sim) => _sim = sim;

        internal List<BattleCommand> AdvanceTick()
        {
            List<BattleCommand> commands = null;
            foreach (var pair in _sim.SortedUnits())
            {
                var unit = pair.Value;
                if (unit == null || unit.IsUnderConstruction || BattleSimState.IsDead(unit)
                    || unit.NextProductionTick == -1 || unit.NextProductionTick > _sim.CurrentTick) continue;
                var data = unit.RawData;
                var config = data?.commercialConfig;
                if (config == null || data.unitType != UnitType.Building) continue;
                var owner = unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID;
                if (_sim.DeckFor(owner) == null || _sim.IsPlayerEliminated(owner)) continue;

                int interval = Math.Max(0, config.restockIntervalSeconds) * BattleMetrics.TicksPerSecond;
                bool first = unit.NextProductionTick == 0;
                unit.NextProductionTick = interval > 0 ? _sim.CurrentTick + interval : -1;
                if (first && config.completionGiftCards != null)
                    foreach (var card in config.completionGiftCards)
                        Produce(owner, pair.Key, card, ref commands);

                // 有周期的产线完工后开始计时；无周期的只在完工时尝试一批。
                if ((first && interval > 0) || config.stockCards == null || config.stockCards.Count == 0) continue;

                if (config.restockMode == BuildingRestockMode.RandomOneEligible)
                {
                    var eligible = new List<CardId>();
                    foreach (var output in config.stockCards)
                        if (output != null && TryPrice(output.card, out int cost) && cost <= _sim.GetMora(owner))
                            eligible.Add(output.card);
                    if (eligible.Count > 0)
                        Produce(owner, pair.Key, eligible[_sim.NextRandomIndex(eligible.Count)], ref commands);
                }
                else
                    foreach (var output in config.stockCards)
                        if (output != null) Produce(owner, pair.Key, output.card, ref commands);
            }
            return commands;
        }

        private static bool TryPrice(CardId card, out int cost)
        {
            var context = Wargame.Instance?.Context;
            if (!card.TryGetPurchaseCost(context?.Get<UnitConfig>(), context?.Get<ItemConfig>(), out cost) || cost <= 0)
                return false;
            return card.cardType == CardType.Unit || (card.AsItemName() != ItemName.Mora && card.AsItemName() != ItemName.Stamina);
        }

        private void Produce(string owner, string building, CardId card, ref List<BattleCommand> commands)
        {
            if (!TryPrice(card, out int cost) || !_sim.TrySpendMora(owner, cost)) return;
            // 单位卡已在制卡时支付全价，打出不重复收费。
            const HandCardSource source = HandCardSource.PurchasedFreeDeploy;
            _sim.GainCard(owner, card, 1, source: source);
            commands ??= new List<BattleCommand>();
            var gain = card.cardType == CardType.Unit ? BattleCommand.CardGain(owner, -1, commands.Count, card.value, 1, source)
                : BattleCommand.ItemGain(owner, -1, commands.Count, card.value, 1, source: source);
            gain.buildingSourceId = building;
            commands.Add(gain);
            commands.Add(BattleCommand.StatChange(owner, -1, commands.Count, BattleCommand.StatKindMora, -cost));
        }
    }
}
