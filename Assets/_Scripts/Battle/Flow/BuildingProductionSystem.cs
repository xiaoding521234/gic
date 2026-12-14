using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>
    /// 完工建筑按原定品种和节拍制卡：卡直接进入牌库，**产卡不扣摩拉**，打出时才按购买价付费，
    /// 也可以被炼金台烧掉过牌（HandCardSource.Produced 单源）。不存在库存或升级。
    /// 在库上限=每座完工建筑每种卡各 1 张未打出的产卡，防止无摩拉门槛后牌库被产卡灌满。
    /// </summary>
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
                var building = data.unitName;

                int interval = Math.Max(0, config.restockIntervalSeconds) * BattleMetrics.TicksPerSecond;
                bool first = unit.NextProductionTick == 0;
                unit.NextProductionTick = interval > 0 ? _sim.CurrentTick + interval : -1;
                if (first && config.completionGiftCards != null)
                    foreach (var card in config.completionGiftCards)
                        GrantGift(owner, building, card, ref commands);

                // 有周期的产线完工后开始计时；无周期的只在完工时尝试一批。
                if ((first && interval > 0) || config.stockCards == null || config.stockCards.Count == 0) continue;

                if (config.restockMode == BuildingRestockMode.RandomOneEligible)
                {
                    var eligible = new List<CardId>();
                    foreach (var output in config.stockCards)
                        if (output != null && TryOutput(output.card) && !AtPendingCap(owner, building, output.card))
                            eligible.Add(output.card);
                    if (eligible.Count > 0)
                        Produce(owner, building, eligible[_sim.NextRandomIndex(eligible.Count)], ref commands);
                }
                else
                    foreach (var output in config.stockCards)
                        if (output != null) Produce(owner, building, output.card, ref commands);
            }
            return commands;
        }

        /// <summary>产线品种校验：只要求 CardId 有配置/可解析价格；货币卡也是合法卡（无功能，靠炼金过牌）。</summary>
        private static bool TryOutput(CardId card)
        {
            var context = Wargame.Instance?.Context;
            return card.value > 0
                && card.TryGetPurchaseCost(context?.Get<UnitConfig>(), context?.Get<ItemConfig>(), out _);
        }

        /// <summary>该玩家该建筑每种产卡的在库上限：每座完工建筑各 1 张未打出产卡。</summary>
        private bool AtPendingCap(string owner, UnitName building, CardId card)
        {
            var belt = _sim.DeckFor(owner);
            if (belt == null) return true;
            int cap = Math.Max(1, BuildingCommerceSystem.CompletedCount(_sim, owner, building));
            return belt.CountProduced(card) >= cap;
        }

        /// <summary>完工赠送卡（旗帜送餐馆/炼金工坊等）：一次性免费卡，保留 PurchasedFreeDeploy 语义。</summary>
        private void GrantGift(string owner, UnitName building, CardId card, ref List<BattleCommand> commands)
        {
            if (card.value <= 0) return;
            const HandCardSource source = HandCardSource.PurchasedFreeDeploy;
            _sim.GainDeckCard(owner, card, 1, source: source);
            commands ??= new List<BattleCommand>();
            var gain = card.cardType == CardType.Unit
                ? BattleCommand.CardGain(owner, -1, commands.Count, card.value, 1, source)
                : BattleCommand.ItemGain(owner, -1, commands.Count, card.value, 1, source: source);
            gain.buildingSourceId = building.ToString();
            commands.Add(gain);
        }

        /// <summary>产卡入库：只写牌库（Produced 来源），不扣摩拉——付费推迟到实际打出。</summary>
        private void Produce(string owner, UnitName building, CardId card, ref List<BattleCommand> commands)
        {
            if (!TryOutput(card) || AtPendingCap(owner, building, card)) return;
            const HandCardSource source = HandCardSource.Produced;
            _sim.GainDeckCard(owner, card, 1, source: source);
            commands ??= new List<BattleCommand>();
            var gain = card.cardType == CardType.Unit
                ? BattleCommand.CardGain(owner, -1, commands.Count, card.value, 1, source)
                : BattleCommand.ItemGain(owner, -1, commands.Count, card.value, 1, source: source);
            gain.buildingSourceId = building.ToString();
            commands.Add(gain);
        }
    }
}
