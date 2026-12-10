using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;

namespace GIC.Battle
{
    /// <summary>
    /// 建筑经营系统：按玩家与建筑类型共享货仓，负责完工初始化、周期补货、全价购买和实例升级。
    /// 所有计数与计时都只读 Host tick；UI 不直接修改库存。随机补货复用战斗确定性 RNG。
    /// </summary>
    public sealed class BuildingCommerceSystem
    {
        private readonly BattleSimState _sim;
        private readonly List<BattleCommand> _pendingCommands = new List<BattleCommand>();

        public BuildingCommerceSystem(BattleSimState sim)
        {
            _sim = sim;
        }

        public List<BattleCommand> DrainCommands()
        {
            var result = new List<BattleCommand>(_pendingCommands);
            _pendingCommands.Clear();
            return result;
        }

        /// <summary>逐拍推进完工初始化、核心升级与到期补货。完工标记防止快照恢复后重复赠卡。</summary>
        public void AdvanceTick()
        {
            foreach (var kv in _sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction) continue;
                var data = unit.RawData;
                if (data == null || data.unitType != UnitType.Building) continue;
                if (!unit.CommercialInitialized) InitializeCompletedBuilding(unit);
            }

            ApplyCoreUpgrades();
            RestockAll();
        }

        public static BuildingCommercialConfig ConfigOf(Unit unit)
            => unit?.RawData?.unitType == UnitType.Building ? unit.RawData.commercialConfig : null;

        public static BuildingCommercialConfig ConfigOf(UnitName building)
        {
            var data = Wargame.Instance?.Context?.Get<UnitConfig>()?.GetUnitData(building);
            return data == null || data.unitType != UnitType.Building ? null : data.commercialConfig;
        }

        public static bool HasUpgrade(Unit unit, BuildingUpgradeEffectKind effect)
        {
            if (unit == null || unit.BuildingUpgradeIds.Count == 0) return false;
            var config = ConfigOf(unit);
            if (config?.upgrades == null) return false;
            foreach (var option in config.upgrades)
                if (option != null && option.effect == effect && unit.BuildingUpgradeIds.Contains(option.optionId))
                    return true;
            return false;
        }

        public static BuildingUpgradeConfig FindUpgrade(Unit unit, string optionId)
        {
            var config = ConfigOf(unit);
            if (config?.upgrades == null || string.IsNullOrEmpty(optionId)) return null;
            foreach (var option in config.upgrades)
                if (option != null && string.Equals(option.optionId, optionId, StringComparison.Ordinal))
                    return option;
            return null;
        }

        public static BuildingStockState GetStock(BattleSimState sim, string playerId, UnitName building,
            bool create = false)
        {
            var res = sim?.GetResourceState(playerId);
            if (res == null) return null;
            BuildingStockState stock = null;
            foreach (var item in res.buildingStocks)
                if (item.buildingUnitName == building.ToString()) { stock = item; break; }
            if (stock != null || !create) return stock;

            stock = new BuildingStockState { buildingUnitName = building.ToString() };
            var config = ConfigOf(building);
            if (config?.stockCards != null)
            {
                foreach (var entry in config.stockCards)
                {
                    if (entry == null || entry.card.value <= 0) continue;
                    stock.cards.Add(new BuildingStockCardState
                    {
                        cardType = (int)entry.card.cardType,
                        cardValue = entry.card.value,
                    });
                }
            }
            stock.nextRestockTick = sim.CurrentTick + RestockIntervalTicks(sim, playerId, building);
            res.buildingStocks.Add(stock);
            return stock;
        }

        public static int CompletedCount(BattleSimState sim, string playerId, UnitName building)
        {
            int count = 0;
            if (sim == null) return count;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction) continue;
                if (unit.RawData?.unitName != building) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity != null && identity.OwnerPlayerID == playerId) count++;
            }
            return count;
        }

        private void InitializeCompletedBuilding(Unit unit)
        {
            unit.CommercialInitialized = true;
            var identity = unit.GetUnitComponent<UnitIdentity>();
            var data = unit.RawData;
            var config = ConfigOf(unit);
            if (identity == null || data == null || config == null) return;

            var stock = GetStock(_sim, identity.OwnerPlayerID, data.unitName, create: true);
            if (stock != null && config.stockCards != null)
            {
                foreach (var entry in config.stockCards)
                {
                    if (entry == null || entry.initialStock <= 0) continue;
                    AddStock(identity.OwnerPlayerID, data.unitName, entry.card, entry.initialStock);
                }
            }

            if (config.completionGiftCards == null) return;
            foreach (var card in config.completionGiftCards)
            {
                if (card.value <= 0) continue;
                _sim.GainCard(identity.OwnerPlayerID, card, 1, -1, HandCardSource.PurchasedFreeDeploy);
                _pendingCommands.Add(card.cardType == CardType.Unit
                    ? BattleCommand.CardGain(identity.OwnerPlayerID, -1, 0, card.value, 1,
                        HandCardSource.PurchasedFreeDeploy)
                    : BattleCommand.ItemGain(identity.OwnerPlayerID, -1, 0, card.value, 1, 0,
                        HandCardSource.PurchasedFreeDeploy));
            }
        }

        private void RestockAll()
        {
            foreach (var pair in _sim.SortedResources())
            {
                string playerId = pair.Key;
                var stocks = pair.Value.buildingStocks;
                for (int i = 0; i < stocks.Count; i++)
                {
                    var stock = stocks[i];
                    if (!Enum.TryParse(stock.buildingUnitName, out UnitName building)) continue;
                    var config = ConfigOf(building);
                    if (config == null || config.restockIntervalSeconds <= 0) continue;
                    if (stock.nextRestockTick <= 0)
                        stock.nextRestockTick = _sim.CurrentTick + RestockIntervalTicks(_sim, playerId, building);
                    if (_sim.CurrentTick < stock.nextRestockTick) continue;

                    var restocked = RestockOnePeriod(playerId, building, stock, config);
                    if (building == UnitName.GoodHunter && restocked.Count > 0
                        && HasAnyUpgrade(_sim, playerId, building, BuildingUpgradeEffectKind.RestaurantRandomCard))
                    {
                        var card = restocked[_sim.NextRandomIndex(restocked.Count)];
                        _sim.GainCard(playerId, card, 1, -1, HandCardSource.PurchasedFreeDeploy);
                        _pendingCommands.Add(card.cardType == CardType.Unit
                            ? BattleCommand.CardGain(playerId, -1, 0, card.value, 1, HandCardSource.PurchasedFreeDeploy)
                            : BattleCommand.ItemGain(playerId, -1, 0, card.value, 1, 0,
                                HandCardSource.PurchasedFreeDeploy));
                    }
                    stock.nextRestockTick = _sim.CurrentTick + RestockIntervalTicks(_sim, playerId, building);
                }
            }
        }

        private List<CardId> RestockOnePeriod(string playerId, UnitName building,
            BuildingStockState stock, BuildingCommercialConfig config)
        {
            var eligible = new List<CardId>();
            foreach (var entry in config.stockCards)
            {
                if (entry == null) continue;
                var cardState = FindCard(stock, entry.card);
                int cap = entry.stockCap * CompletedCount(_sim, playerId, building);
                if (cardState != null && cardState.count < cap) eligible.Add(entry.card);
            }

            var restocked = new List<CardId>();
            if (eligible.Count == 0 || CompletedCount(_sim, playerId, building) == 0) return restocked;
            if (config.restockMode == BuildingRestockMode.RandomOneEligible)
            {
                var selected = eligible[_sim.NextRandomIndex(eligible.Count)];
                AddStock(playerId, building, selected, 1);
                restocked.Add(selected);
            }
            else
            {
                foreach (var card in eligible)
                {
                    AddStock(playerId, building, card, 1);
                    restocked.Add(card);
                }
            }
            return restocked;
        }

        private void AddStock(string playerId, UnitName building, CardId card, int amount)
        {
            var stock = GetStock(_sim, playerId, building, create: true);
            var state = FindCard(stock, card);
            if (state == null) return;
            int cap = 0;
            var config = ConfigOf(building);
            if (config?.stockCards != null)
                foreach (var entry in config.stockCards)
                    if (entry.card == card) { cap = entry.stockCap * CompletedCount(_sim, playerId, building); break; }
            int next = Math.Max(0, Math.Min(cap, state.count + amount));
            if (next == state.count) return;
            state.count = next;
            _pendingCommands.Add(StockCommand(playerId, building, card, next));
        }

        private static BuildingStockCardState FindCard(BuildingStockState stock, CardId card)
        {
            if (stock == null) return null;
            foreach (var item in stock.cards)
                if (item.cardType == (int)card.cardType && item.cardValue == card.value) return item;
            return null;
        }

        private static BattleCommand StockCommand(string playerId, UnitName building, CardId card, int after)
            => new BattleCommand
            {
                type = BattleCommandType.BuildingStockChange,
                actorUnitId = playerId,
                targetUnitId = playerId,
                buildingUnitName = (int)building,
                direction = (int)card.cardType,
                metadata = card.value,
                value = after,
            };

        /// <summary>购买接纳校验：共享库存、全价、解锁和摩拉全部通过才允许进入输入批。</summary>
        public static bool CanPurchase(BattleSimState sim, ActionData action,
            Func<string, int, bool> ownsUnit, out int cost)
        {
            cost = 0;
            if (sim == null || action == null) return false;
            var card = new CardId((CardType)action.buyCardType, action.buyCardValue);
            var unitConfig = Wargame.Instance?.Context?.Get<UnitConfig>();
            var itemConfig = card.cardType == CardType.Item
                ? Wargame.Instance?.Context?.Get<ItemConfig>() : null;
            if (!card.TryGetPurchaseCost(unitConfig, itemConfig, out cost)) return false;
            if (action.deployAfterPurchase && card.cardType != CardType.Unit) return false;
            if (card.RequiresPurchaseUnlock(unitConfig) && ownsUnit?.Invoke(action.playerId, card.value) != true)
                return false;
            if (sim.GetMora(action.playerId) < cost) return false;
            return TrySellerStock(sim, action, card, out _, out var stock, out var state)
                && stock != null && state != null && state.count > 0;
        }

        /// <summary>全价购买：扣库存、扣摩拉、授予免费部署来源；炼金 B 按实际支付返还 20%。</summary>
        public static bool TryPurchase(BattleSimState sim, ActionData action, out Segment segment)
        {
            segment = null;
            var card = new CardId((CardType)action.buyCardType, action.buyCardValue);
            var unitConfig = Wargame.Instance?.Context?.Get<UnitConfig>();
            var itemConfig = card.cardType == CardType.Item
                ? Wargame.Instance?.Context?.Get<ItemConfig>() : null;
            if (!card.TryGetPurchaseCost(unitConfig, itemConfig, out int cost)) return false;
            if (!TrySellerStock(sim, action, card, out UnitName seller, out var stock, out var state)
                || state.count <= 0 || sim.GetMora(action.playerId) < cost) return false;
            // 快速购买+打出只接受单位卡；必须在任何库存或摩拉写入前拒绝非法输入。
            if (action.deployAfterPurchase && card.cardType != CardType.Unit) return false;

            state.count--;
            if (!sim.TrySpendMora(action.playerId, cost))
            {
                state.count++;
                return false;
            }
            sim.GainCard(action.playerId, card, 1, -1, HandCardSource.PurchasedFreeDeploy);
            // 快速打出会立即消耗新卡，无需调整既有同来源堆叠的位置，失败回滚也不改变原手牌顺序。
            if (!action.deployAfterPurchase)
                sim.MoveHandCardToMiddle(action.playerId, card, HandCardSource.PurchasedFreeDeploy);

            segment = NewSegment(action);
            segment.commands.Add(StockCommand(action.playerId, seller, card, state.count));
            var receipt = card.cardType == CardType.Unit
                ? BattleCommand.CardGain(action.playerId, -1, 0, card.value, 1, HandCardSource.PurchasedFreeDeploy)
                : BattleCommand.ItemGain(action.playerId, -1, 0, card.value, 1, 0,
                    HandCardSource.PurchasedFreeDeploy);
            if (!action.deployAfterPurchase) receipt.buildingUnitName = (int)seller;
            segment.commands.Add(receipt);
            if (cost != 0)
                segment.commands.Add(BattleCommand.StatChange(action.playerId, -1, 1,
                    BattleCommand.StatKindMora, -cost));

            var unitData = card.cardType == CardType.Unit ? unitConfig?.GetUnitData(card.AsUnitName()) : null;
            int refund = 0;
            if (unitData != null && unitData.unitType == UnitType.Building
                && HasAnyUpgrade(sim, action.playerId, UnitName.AlchemyWorkshop,
                    BuildingUpgradeEffectKind.AlchemyPurchaseRefund))
            {
                refund = cost * 20 / 100;
                if (refund > 0)
                {
                    sim.ApplyMoraDelta(action.playerId, refund);
                    segment.commands.Add(BattleCommand.StatChange(action.playerId, -1, 2,
                        BattleCommand.StatKindMora, refund));
                }
            }
            if (!action.deployAfterPurchase) return true;

            var deploy = new ActionData
            {
                playerId = action.playerId,
                actionType = ActionType.DeployUnit,
                turnNumber = action.turnNumber,
                submitTick = action.submitTick,
                deployUnitName = card.value,
                deployCardSource = (int)HandCardSource.PurchasedFreeDeploy,
                deployCell = action.deployCell,
                deployAtPoint = action.deployAtPoint,
                deployX = action.deployX,
                deployZ = action.deployZ,
                targetUnitId = action.targetUnitId,
                constellationChoice = action.constellationChoice,
                constellationLevel = action.constellationLevel,
            };
            if (DeployUnitExecutor.TryResolve(sim, deploy, out var summon, out var moraChange,
                    out var itemGains, out var cardPlay))
            {
                if (summon != null) segment.commands.Add(summon);
                if (moraChange != null) segment.commands.Add(moraChange);
                if (itemGains != null) segment.commands.AddRange(itemGains);
                if (cardPlay != null) segment.commands.Add(cardPlay);
                return true;
            }

            // 快速购买+打出必须原子失败：卡、货仓、购买价和炼金返还全部回滚。
            sim.LoseCard(action.playerId, card, 1, 0, HandCardSource.PurchasedFreeDeploy);
            state.count++;
            sim.ApplyMoraDelta(action.playerId, cost);
            if (refund > 0) sim.ApplyMoraDelta(action.playerId, -refund);
            segment = null;
            return false;
        }

        private static bool TrySellerStock(BattleSimState sim, ActionData action, CardId card,
            out UnitName seller, out BuildingStockState stock, out BuildingStockCardState state)
        {
            seller = UnitName.Traveler;
            stock = null;
            state = null;
            var res = sim?.GetResourceState(action.playerId);
            if (res == null) return false;
            if (action.buyBuildingUnitName > 0)
            {
                seller = (UnitName)action.buyBuildingUnitName;
                stock = GetStock(sim, action.playerId, seller);
                state = FindCard(stock, card);
                return stock != null && state != null;
            }
            foreach (var candidate in res.buildingStocks)
            {
                if (!Enum.TryParse(candidate.buildingUnitName, out UnitName building)) continue;
                var found = FindCard(candidate, card);
                if (found == null || found.count <= 0) continue;
                seller = building;
                stock = candidate;
                state = found;
                return true;
            }
            return false;
        }

        /// <summary>购买建筑实例升级；互斥组与重复购买在执行拍再次校验。</summary>
        public static bool TryUpgrade(BattleSimState sim, ActionData action, out Segment segment)
        {
            segment = null;
            var unit = sim?.GetUnit(action.targetUnitId);
            if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction) return false;
            var identity = unit.GetUnitComponent<UnitIdentity>();
            if (identity == null || identity.OwnerPlayerID != action.playerId) return false;
            var option = FindUpgrade(unit, action.buildingUpgradeId);
            if (option == null || unit.BuildingUpgradeIds.Contains(option.optionId)) return false;
            if (!string.IsNullOrEmpty(option.mutexGroup))
            {
                var config = ConfigOf(unit);
                foreach (var other in config.upgrades)
                    if (other.mutexGroup == option.mutexGroup && unit.BuildingUpgradeIds.Contains(other.optionId))
                        return false;
            }
            if (sim.GetMora(action.playerId) < option.cost || !sim.TrySpendMora(action.playerId, option.cost))
                return false;

            unit.BuildingUpgradeIds.Add(option.optionId);
            segment = NewSegment(action);
            segment.commands.Add(new BattleCommand
            {
                type = BattleCommandType.BuildingUpgrade,
                actorUnitId = action.playerId,
                targetUnitId = action.targetUnitId,
                buildingUnitName = (int)unit.RawData.unitName,
                buildingUpgradeId = option.optionId,
                value = option.cost,
            });
            if (option.cost != 0)
                segment.commands.Add(BattleCommand.StatChange(action.playerId, -1, 1,
                    BattleCommand.StatKindMora, -option.cost));
            return true;
        }

        private static Segment NewSegment(ActionData action) => new Segment
        {
            turnNumber = action.turnNumber,
            sliceIndex = -1,
            sliceAttackSpeed = 0,
            turnMaxAttackSpeed = 0,
            insertedInstantAction = 1,
        };

        private static bool HasAnyUpgrade(BattleSimState sim, string playerId, UnitName building,
            BuildingUpgradeEffectKind effect)
        {
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction
                    || unit.RawData?.unitName != building) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity != null && identity.OwnerPlayerID == playerId && HasUpgrade(unit, effect)) return true;
            }
            return false;
        }

        private void ApplyCoreUpgrades()
        {
            bool periodic = _sim.CurrentTick % (2 * BattleMetrics.TicksPerSecond) == 0;
            bool reveal = _sim.CurrentTick % BattleMetrics.TicksPerSecond == 0;
            if (!periodic && !reveal) return;
            foreach (var kv in _sim.SortedUnits())
            {
                var core = kv.Value;
                if (core == null || BattleSimState.IsDead(core) || core.RawData?.unitName != UnitName.ProtocolCore)
                    continue;
                var identity = core.GetUnitComponent<UnitIdentity>();
                if (identity == null) continue;
                if (periodic && HasUpgrade(core, BuildingUpgradeEffectKind.CorePeriodicResources))
                {
                    var option = FindEffectOption(core, BuildingUpgradeEffectKind.CorePeriodicResources);
                    int mora = option?.secondaryValue > 0 ? option.secondaryValue : 2;
                    int stamina = option?.value > 0 ? option.value : 2;
                    _sim.ApplyMoraDelta(identity.OwnerPlayerID, mora);
                    _sim.ApplyStaminaDelta(identity.OwnerPlayerID, stamina);
                    var command = BattleCommand.StatChange(identity.OwnerPlayerID, 0, 0, BattleCommand.StatKindMora, mora);
                    command.buildingSourceId = kv.Key;
                    _pendingCommands.Add(command);
                    _pendingCommands.Add(BattleCommand.StatChange(identity.OwnerPlayerID, 0, 1,
                        BattleCommand.StatKindStamina, stamina));
                }
                if (reveal && HasUpgrade(core, BuildingUpgradeEffectKind.CoreVisionExposure))
                    ApplyVisionExposure(core, identity);
            }
        }

        private void ApplyVisionExposure(Unit core, UnitIdentity identity)
        {
            var option = FindEffectOption(core, BuildingUpgradeEffectKind.CoreVisionExposure);
            int radius = option?.radiusCm > 0 ? option.radiusCm : 300;
            int duration = option?.durationSeconds > 0 ? option.durationSeconds : 3;
            var center = _sim.GetPosition(core);
            foreach (var kv in _sim.SortedUnits())
            {
                var target = kv.Value;
                if (target == null || BattleSimState.IsDead(target)) continue;
                var targetIdentity = target.GetUnitComponent<UnitIdentity>();
                if (targetIdentity == null || targetIdentity.Team == identity.Team) continue;
                if (_sim.GetPosition(target).SquaredEuclideanCmTo(center) > (long)radius * radius) continue;
                var buff = BuffFactory.Create(BuffType.VisionExposed, 1, core, turns: duration);
                _sim.ApplyBuff(target, buff, core);
            }
        }

        public static BuildingUpgradeConfig FindEffectOption(Unit unit, BuildingUpgradeEffectKind effect)
        {
            var config = ConfigOf(unit);
            if (config?.upgrades == null) return null;
            foreach (var option in config.upgrades)
                if (option.effect == effect && unit.BuildingUpgradeIds.Contains(option.optionId)) return option;
            return null;
        }

        private static int RestockIntervalTicks(BattleSimState sim, string playerId, UnitName building)
        {
            var config = ConfigOf(building);
            int seconds = config?.restockIntervalSeconds > 0 ? config.restockIntervalSeconds : 60;
            int ticks = Math.Max(1, seconds * BattleMetrics.TicksPerSecond);
            if (sim == null) return ticks;
            Unit core = null;
            foreach (var candidate in sim.GetCoreUnits(playerId))
                if (!BattleSimState.IsDead(candidate) && HasUpgrade(candidate,
                    BuildingUpgradeEffectKind.CoreRestockAcceleration)) { core = candidate; break; }
            if (core == null) return ticks;

            var option = FindEffectOption(core, BuildingUpgradeEffectKind.CoreRestockAcceleration);
            int radius = option?.radiusCm > 0 ? option.radiusCm : 300;
            bool near = building == UnitName.ProtocolCore;
            if (!near)
            {
                var center = sim.GetPosition(core);
                foreach (var kv in sim.SortedUnits())
                {
                    var unit = kv.Value;
                    if (unit == null || BattleSimState.IsDead(unit) || unit.IsUnderConstruction
                        || unit.RawData?.unitName != building) continue;
                    var identity = unit.GetUnitComponent<UnitIdentity>();
                    if (identity == null || identity.OwnerPlayerID != playerId) continue;
                    if (sim.GetPosition(unit).SquaredEuclideanCmTo(center) <= (long)radius * radius)
                    {
                        near = true;
                        break;
                    }
                }
            }
            int percent = near ? (option?.value > 0 ? option.value : 50)
                : (option?.secondaryValue > 0 ? option.secondaryValue : 20);
            return Math.Max(1, (int)((long)ticks * 100 / (100 + percent)));
        }
    }
}
