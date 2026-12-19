using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>
    /// 同种建筑共享轮换倒计时，到点后每座完工建筑独立随机产出。
    /// 产卡不扣摩拉，也不进入循环牌库：写入玩家手牌区产卡队列（Produced 待购），
    /// 手牌区最多展示 2 种，多余顺延；下次有效轮换时本轮展示过的产卡消失。
    /// 同类型第 1 座随机两种各 1，第 2 座起每座只随机一种 ×1。
    /// 所有品种均达到上限时该类型暂停计数。
    /// </summary>
    internal sealed class BuildingProductionSystem
    {
        private readonly BattleSimState _sim;

        internal BuildingProductionSystem(BattleSimState sim) => _sim = sim;

        /// <summary>完工时初始化共享产线；旗帜赠卡仍按每个建筑实例分别执行。</summary>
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
                bool periodic = config.productionGroupInterval > 0
                    && config.stockCards != null && config.stockCards.Count > 0;
                if (periodic)
                {
                    var line = _sim.EnsureBuildingProductionLine(owner, data.unitName);
                    if (line != null)
                    {
                        if (!line.initialIntervalClaimed)
                        {
                            line.productionGroupsRemaining = InitialInterval(config);
                            line.initialIntervalClaimed = true;
                        }
                        unit.ProductionGroupsRemaining = line.productionGroupsRemaining;
                    }
                }
                else unit.ProductionGroupsRemaining = -1;
                if (config.completionGiftCards != null)
                    foreach (var card in config.completionGiftCards)
                        GrantGift(owner, data.unitName, card, ref commands);
                // 无周期产线保留每座完工时的一次性产出；现有教堂已改为十次轮换周期。
                if (!periodic && config.stockCards != null && config.stockCards.Count > 0)
                {
                    var eligible = EligibleOutputs(owner, data.unitName, config);
                    ProduceOutputs(owner, data.unitName, config, eligible, ref commands, firstBuilding: true);
                }
            }
            return commands;
        }

        /// <summary>
        /// 同种建筑共享一次倒数；到点后每座独立抽取。有效轮换先过期本轮展示的产卡，
        /// 顺延队列前移；本轮到点产出追加到队尾等待展示。
        /// </summary>
        internal List<BattleCommand> AdvanceGroup(string owner)
        {
            List<BattleCommand> commands = null;
            var belt = _sim.DeckFor(owner);
            if (belt == null || _sim.IsPlayerEliminated(owner)) return null;
            _sim.ExpireShownProducedHand(owner);
            var groups = new SortedDictionary<UnitName, List<Unit>>();
            foreach (var pair in _sim.SortedUnits())
            {
                var unit = pair.Value;
                if (unit == null || unit.IsUnderConstruction || BattleSimState.IsDead(unit)) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != owner) continue;
                var data = unit.RawData;
                var config = data?.commercialConfig;
                if (data?.unitType != UnitType.Building || config == null || config.productionGroupInterval <= 0
                    || config.stockCards == null || config.stockCards.Count == 0) continue;
                if (!groups.TryGetValue(data.unitName, out var units))
                    groups.Add(data.unitName, units = new List<Unit>());
                units.Add(unit);
            }

            foreach (var pair in groups)
            {
                var building = pair.Key;
                var units = pair.Value;
                var config = units[0].RawData.commercialConfig;
                int interval = Math.Max(1, config.productionGroupInterval);
                var line = _sim.EnsureBuildingProductionLine(owner, building);
                if (line == null) continue;
                if (!line.initialIntervalClaimed)
                {
                    line.productionGroupsRemaining = InitialInterval(config);
                    line.initialIntervalClaimed = true;
                }
                if (line.productionGroupsRemaining < 0) continue;
                if (line.productionGroupsRemaining == 0) line.productionGroupsRemaining = interval;
                MirrorRemaining(units, line.productionGroupsRemaining);
                if (EligibleOutputs(owner, building, config).Count == 0) continue;

                line.productionGroupsRemaining--;
                if (line.productionGroupsRemaining > 0)
                {
                    MirrorRemaining(units, line.productionGroupsRemaining);
                    continue;
                }
                for (int i = 0; i < units.Count; i++)
                {
                    var eligible = EligibleOutputs(owner, building, config);
                    if (eligible.Count > 0)
                        ProduceOutputs(owner, building, config, eligible, ref commands, firstBuilding: i == 0);
                }
                line.productionGroupsRemaining = interval;
                MirrorRemaining(units, line.productionGroupsRemaining);
            }
            return commands;
        }

        private static void MirrorRemaining(IReadOnlyList<Unit> units, int remaining)
        {
            foreach (var unit in units) unit.ProductionGroupsRemaining = remaining;
        }

        /// <summary>
        /// 按配置产出：随机两种无放回，候选不足两种时全部产出且不消耗 RNG；
        /// 同类型第 2 座起（firstBuilding=false）只随机一种 ×1（第 1 座仍随机两种各 1）。
        /// </summary>
        private void ProduceOutputs(string owner, UnitName building, BuildingCommercialConfig config,
            IReadOnlyList<CardId> eligible, ref List<BattleCommand> commands, bool firstBuilding)
        {
            if (eligible == null || eligible.Count == 0) return;
            bool single = config.restockMode == BuildingRestockMode.RandomOneEligible
                || (config.restockMode == BuildingRestockMode.RandomTwoEligible && !firstBuilding);
            if (single)
            {
                var selected = eligible.Count == 1 ? eligible[0] : eligible[_sim.NextRandomIndex(eligible.Count)];
                Produce(owner, building, config, selected, ref commands);
                return;
            }
            if (config.restockMode == BuildingRestockMode.RandomTwoEligible && eligible.Count > 2)
            {
                var pool = new List<CardId>(eligible);
                for (int i = 0; i < 2; i++)
                {
                    int index = _sim.NextRandomIndex(pool.Count);
                    var selected = pool[index];
                    pool.RemoveAt(index);
                    Produce(owner, building, config, selected, ref commands);
                }
                return;
            }
            foreach (var card in eligible)
                Produce(owner, building, config, card, ref commands);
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

        /// <summary>产线品种校验：只要求 CardId 有配置/可解析价格；货币卡也是合法卡（无功能，靠炼金过牌）。</summary>
        private static bool TryOutput(CardId card)
        {
            var context = Wargame.Instance?.Context;
            return card.value > 0
                && card.TryGetPurchaseCost(context?.Get<UnitConfig>(), context?.Get<ItemConfig>(), out _);
        }

        /// <summary>产卡上限统计手牌区产卡队列（展示 + 顺延）；已购卡和普通来源卡不占额度。</summary>
        private bool AtPendingCap(string owner, UnitName building, BuildingCommercialConfig config, CardId card)
        {
            if (_sim.DeckFor(owner) == null) return true;
            int cap = Math.Max(1, BuildingCommerceSystem.CompletedCount(_sim, owner, building))
                * Math.Max(1, config.productionDeckCap);
            return _sim.CountProducedHand(owner, card) >= cap;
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

        /// <summary>产卡入队：写入玩家手牌区产卡队列（Produced 待购），不进牌库、不扣摩拉。</summary>
        private void Produce(string owner, UnitName building, BuildingCommercialConfig config,
            CardId card, ref List<BattleCommand> commands)
        {
            if (!TryOutput(card) || AtPendingCap(owner, building, config, card)) return;
            const HandCardSource source = HandCardSource.Produced;
            if (_sim.AddProducedHandCard(owner, card, 1) == null) return;
            commands ??= new List<BattleCommand>();
            var gain = card.cardType == CardType.Unit
                ? BattleCommand.CardGain(owner, -1, commands.Count, card.value, 1, source)
                : BattleCommand.ItemGain(owner, -1, commands.Count, card.value, 1, source: source);
            gain.buildingSourceId = building.ToString();
            commands.Add(gain);
        }
    }
}
