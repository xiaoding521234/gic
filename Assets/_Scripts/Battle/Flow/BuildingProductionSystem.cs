using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>
    /// 完工赠卡仍在完工时结算；周期产卡只按所属玩家的有效手牌组轮换推进。
    /// 产卡不扣摩拉，待购 Produced 卡单击购买后转为 PurchasedFreeDeploy（购买不换组）。
    /// 所有品种均达到上限时整栋建筑暂停计数；产卡插到当前轮换窗口并立即优先发出。
    /// </summary>
    internal sealed class BuildingProductionSystem
    {
        private readonly BattleSimState _sim;

        internal BuildingProductionSystem(BattleSimState sim) => _sim = sim;

        /// <summary>逐拍只推进完工初始化、一次性赠卡与无周期产线首批卡，不再按现实时间周期产卡。</summary>
        internal List<BattleCommand> AdvanceConstructionTick()
        {
            List<BattleCommand> commands = null;
            foreach (var pair in _sim.SortedUnits())
            {
                var unit = pair.Value;
                if (unit == null || unit.IsUnderConstruction || BattleSimState.IsDead(unit)
                    || unit.CommercialInitialized) continue;
                var data = unit.RawData;
                var config = data?.commercialConfig;
                if (config == null || data.unitType != UnitType.Building) continue;
                var owner = unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID;
                if (_sim.DeckFor(owner) == null || _sim.IsPlayerEliminated(owner)) continue;
                unit.CommercialInitialized = true;
                unit.ProductionGroupsRemaining = config.productionGroupInterval > 0
                    && config.stockCards != null && config.stockCards.Count > 0 ? InitialInterval(config) : -1;
                if (config.completionGiftCards != null)
                    foreach (var card in config.completionGiftCards)
                        GrantGift(owner, data.unitName, card, ref commands);
                // 无周期产线原本就在完工时尝试一批，不属于现实时间周期，保留该一次性行为。
                if (config.productionGroupInterval <= 0 && config.stockCards != null && config.stockCards.Count > 0)
                {
                    var eligible = EligibleOutputs(owner, data.unitName, config);
                    if (config.restockMode == BuildingRestockMode.RandomOneEligible && eligible.Count > 0)
                        Produce(owner, data.unitName, config,
                            eligible[_sim.NextRandomIndex(eligible.Count)], ref commands);
                    else
                        foreach (var card in eligible)
                            Produce(owner, data.unitName, config, card, ref commands);
                }
            }
            return commands;
        }

        /// <summary>所属玩家完成一次手牌组轮换后推进产线；满上限的轮换不递减计数。</summary>
        internal List<BattleCommand> AdvanceGroup(string owner)
        {
            List<BattleCommand> commands = null;
            List<HandCard> producedCards = null;
            var belt = _sim.DeckFor(owner);
            if (belt == null || _sim.IsPlayerEliminated(owner)) return null;
            foreach (var pair in _sim.SortedUnits())
            {
                var unit = pair.Value;
                if (unit == null || unit.IsUnderConstruction || BattleSimState.IsDead(unit)) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != owner) continue;
                var data = unit.RawData;
                var config = data?.commercialConfig;
                int interval = Math.Max(0, config?.productionGroupInterval ?? 0);
                if (data?.unitType != UnitType.Building || interval <= 0
                    || config.stockCards == null || config.stockCards.Count == 0)
                {
                    if (data?.unitType == UnitType.Building) unit.ProductionGroupsRemaining = -1;
                    continue;
                }
                if (unit.ProductionGroupsRemaining == 0) unit.ProductionGroupsRemaining = InitialInterval(config);
                if (unit.ProductionGroupsRemaining < 0) continue;
                var building = data.unitName;
                var eligible = EligibleOutputs(owner, building, config);
                if (eligible.Count == 0) continue; // 达到上限：不产出，也不消耗本次轮换计数。

                unit.ProductionGroupsRemaining--;
                if (unit.ProductionGroupsRemaining > 0) continue;
                if (config.restockMode == BuildingRestockMode.RandomOneEligible)
                {
                    var selected = eligible[_sim.NextRandomIndex(eligible.Count)];
                    AddProduced(Produce(owner, building, config, selected, ref commands), ref producedCards);
                }
                else
                    foreach (var card in eligible)
                        AddProduced(Produce(owner, building, config, card, ref commands), ref producedCards);
                unit.ProductionGroupsRemaining = interval;
            }
            if (producedCards != null && producedCards.Count > 0) belt.InsertPriority(producedCards);
            return commands;
        }

        private static int InitialInterval(BuildingCommercialConfig config)
            => Math.Max(1, config.initialProductionGroupInterval > 0
                ? config.initialProductionGroupInterval : config.productionGroupInterval);

        private List<CardId> EligibleOutputs(string owner, UnitName building, BuildingCommercialConfig config)
        {
            var eligible = new List<CardId>();
            foreach (var output in config.stockCards)
                if (output != null && TryOutput(output.card) && !AtPendingCap(owner, building, config, output.card))
                    eligible.Add(output.card);
            return eligible;
        }

        private static void AddProduced(HandCard card, ref List<HandCard> produced)
        {
            if (card == null) return;
            produced ??= new List<HandCard>();
            if (!produced.Contains(card)) produced.Add(card);
        }

        /// <summary>产线品种校验：只要求 CardId 有配置/可解析价格；货币卡也是合法卡（无功能，靠炼金过牌）。</summary>
        private static bool TryOutput(CardId card)
        {
            var context = Wargame.Instance?.Context;
            return card.value > 0
                && card.TryGetPurchaseCost(context?.Get<UnitConfig>(), context?.Get<ItemConfig>(), out _);
        }

        /// <summary>所有产卡上限都只统计待购买的 Produced 卡；已购卡和普通来源卡不占额度。</summary>
        private bool AtPendingCap(string owner, UnitName building, BuildingCommercialConfig config, CardId card)
        {
            var belt = _sim.DeckFor(owner);
            if (belt == null) return true;
            if (config.productionDeckCap > 0) return belt.CountProduced(card) >= config.productionDeckCap;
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

        /// <summary>产卡入库：只写牌库（Produced 待购来源），不扣摩拉；单击购买后转已购且不换组。</summary>
        private HandCard Produce(string owner, UnitName building, BuildingCommercialConfig config,
            CardId card, ref List<BattleCommand> commands)
        {
            if (!TryOutput(card) || AtPendingCap(owner, building, config, card)) return null;
            const HandCardSource source = HandCardSource.Produced;
            var produced = _sim.GainDeckCard(owner, card, 1, source: source);
            if (produced == null) return null;
            commands ??= new List<BattleCommand>();
            var gain = card.cardType == CardType.Unit
                ? BattleCommand.CardGain(owner, -1, commands.Count, card.value, 1, source)
                : BattleCommand.ItemGain(owner, -1, commands.Count, card.value, 1, source: source);
            gain.buildingSourceId = building.ToString();
            commands.Add(gain);
            return produced;
        }
    }
}
