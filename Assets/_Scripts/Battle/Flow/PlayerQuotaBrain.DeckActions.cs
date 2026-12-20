using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Framework;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>
    /// 配额脑·牌库经济行动（2026-12-20 AI 翻新）：适配循环牌库/商店区/物品/装备/炼金/角色切换延奏。
    /// 与 PlayerQuotaBrain.cs 共用同一确定性决策循环（枚举序固定、严格大于替换、零随机 roll）。
    /// </summary>
    public partial class PlayerQuotaBrain
    {
        /// <summary>上次实际提交角色切换（延奏）的 tick——玩家级节流，防止双角色互相切换无限刷延奏。</summary>
        private int _lastSwitchOutroTick = int.MinValue;

        /// <summary>当前手牌组观察（炼金非废卡兜底需要「停滞 ≥ 阈值秒」条件，防止一没钱就把好卡烧掉）。</summary>
        private int _lastAlchemyGroup = -1, _alchemyGroupObservedTick;

        /// <summary>
        /// 提交「直接操控伙伴」行动前自动切入该伙伴（退场者触发延奏）——实时路径与离线观察共用。
        /// 受玩家级延奏节流约束（AITuning.切换延奏最短间隔秒）；不满足则返回 null。
        /// </summary>
        internal ActionData PrepareAutoSwitch(BattleSimState sim, ActionData action)
        {
            if (sim == null || action == null || action.actionType == ActionType.Pass) return null;
            if (!sim.SwitchOutroEnabled) return null;
            var tuning = AITuningConfig.Instance;
            bool allowed = tuning.切换延奏最短间隔秒 <= 0 || _lastSwitchOutroTick == int.MinValue
                || sim.CurrentTick - _lastSwitchOutroTick >= tuning.切换延奏最短间隔秒 * BattleMetrics.TicksPerSecond;
            if (!allowed) return null;
            if (!CharacterSwitchSystem.CanSwitchTo(sim, _playerId, action.unitId)) return null;
            string activeId = sim.CharacterSwitch.ActiveFor(_playerId);
            if (string.IsNullOrEmpty(activeId) || activeId == action.unitId) return null;
            // 2026-12-20：退场者延奏未就绪（元能不足/节流）时不自动切换——切换只为触发延奏，
            // 落空还会白占玩家级切换节流（实机 20261220 局 T114 安柏延奏元能不足落空实证）。
            var active = sim.GetUnit(activeId);
            if (active == null || !TryGetReadyEnso(sim, active, out _)) return null;
            _lastSwitchOutroTick = sim.CurrentTick;
            return new ActionData
            {
                playerId = _playerId,
                actionType = ActionType.SwitchCharacter,
                targetUnitId = action.unitId,
                turnNumber = action.turnNumber,
            };
        }

        // ==================== 商店区购买（建筑产卡 Produced 待购） ====================

        /// <summary>
        /// 购买手牌区商店展示的待购产卡：只扣摩拉并把已购卡插入标准手牌末尾（不换组、不推进产线）。
        /// 展示过的产卡会在下一次有效轮换过期——只要有价值且买得起，就应优先于会换组的行动。
        /// </summary>
        private ActionData TryPurchaseFromShop(BattleSimState sim, int turn)
        {
            var shop = sim.ProducedHandFor(_playerId);
            if (shop == null || shop.Count == 0) return null;
            var context = Wargame.Instance?.Context;
            var units = context?.Get<UnitConfig>();
            var items = context?.Get<ItemConfig>();
            if (units == null) return null;
            int mora = sim.GetMora(_playerId);
            int roleReserve = Math.Max(AITuningConfig.Instance.商店购买保留摩拉, DeployableRoleReserve(sim));
            ProducedHandCardState best = null;
            CardId bestCard = default;
            int bestValue = 0, bestCost = 0;
            int limit = Math.Min(BattleSimState.ProducedHandShowLimit, shop.Count);
            for (int i = 0; i < limit; i++)
            {
                var entry = shop[i];
                if (entry == null || entry.count <= 0) continue;
                var cardId = BattleSimState.ProducedHandCardId(entry);
                int cost = cardId.PurchaseCostOf(units, items);
                if (cost <= 0 || mora < cost) continue;
                if (mora - cost < roleReserve) continue;
                int value = EvaluateShopPurchase(sim, cardId, units, items);
                if (value <= 0 || value <= bestValue) continue;
                bestValue = value;
                best = entry;
                bestCard = cardId;
                bestCost = cost;
            }
            if (best == null) return null;
            GICLog.Info($"[配额脑] {_playerId} T{turn} 商店购买 {CardLabel(bestCard)} 价={bestCost}" +
                $" 分={bestValue} 余摩拉={mora - bestCost}");
            return new ActionData
            {
                playerId = _playerId,
                actionType = ActionType.PurchaseProducedCard,
                buyCardType = (int)bestCard.cardType,
                buyCardValue = bestCard.value,
                turnNumber = turn,
            };
        }

        /// <summary>商店待购卡估值（0=不买）：角色看能否出战/升命、建筑看同类数量与效果、物品看治疗缺口。</summary>
        private int EvaluateShopPurchase(BattleSimState sim, CardId cardId, UnitConfig units, ItemConfig items)
        {
            var tuning = AITuningConfig.Instance;
            if (cardId.cardType == CardType.Unit)
            {
                var data = units.GetUnitData(cardId.AsUnitName());
                if (data == null) return 0;
                if (data.IsCharacter)
                {
                    if (!UnitHasImplementedSkill(data)) return 0; // 占位角色（琴/诺艾尔）不买
                    var existing = DeployUnitExecutor.FindOwnUnitByName(sim, _playerId, data.unitName);
                    if (existing != null)
                    {
                        if (BattleSimState.IsDead(existing)) return 0; // 尸体不投入
                        if (!data.HasConstellation) return 0;
                        if (existing.ConstellationLevel >= UnitConfig.MaxConstellation) return 0;
                        return tuning.购买角色分 - 10; // 升命用
                    }
                    return tuning.购买角色分 + (data.starLevel >= 4 ? 10 : 0);
                }
                if (data.unitType == UnitType.Building)
                {
                    int total = CountOwnBuilding(sim, data.unitName) + (sim.DeckFor(_playerId)?.Count(cardId) ?? 0);
                    if (total >= 2) return 0; // 同类两座后边际价值低
                    int value = tuning.购买建筑分;
                    switch (data.建筑效果)
                    {
                        case BuildingEffectKind.MoraIncome: value += 25; break;                // 炼金工坊：经济+高级建筑产线
                        case BuildingEffectKind.EnergyAura: value += total == 0 ? 30 : 12; break; // 旗帜：完工赠两张建筑卡
                        case BuildingEffectKind.EnergySummon: value += total == 0 ? 25 : 0; break; // 总部：骑士召唤
                        case BuildingEffectKind.HealWounded: value += HasWoundedAlly(sim) ? 20 : 0; break;
                        case BuildingEffectKind.StaminaIncome: value += sim.GetStamina(_playerId) < 40 ? 20 : -10; break;
                    }
                    return value;
                }
                return 0;
            }
            var itemData = items?.GetItemData(cardId.AsItemName());
            if (itemData == null) return 0;
            if (itemData.subType == ItemSubType.Weapon || itemData.subType == ItemSubType.Accessory)
            {
                int statValue = 0;
                if (itemData.equipStats != null)
                    foreach (var stat in itemData.equipStats) statValue += Math.Abs(stat.value);
                return statValue > 0 || itemData.subType == ItemSubType.Accessory ? tuning.购买物品分 + 10 : 0;
            }
            if (!itemData.HasEffects) return 0;
            // 手牌里已有可用的治疗物品：先把它用掉，不要每拍继续囤（避免商店购买刷屏）。
            if (HandContainsHealItem(sim)) return 0;
            int missing = LargestHealMissing(sim);
            if (missing <= 0) return 0;
            int heal = ItemHealAmount(itemData);
            int effective = Math.Min(heal, missing);
            if (effective < tuning.物品治疗门槛) return 0;
            return tuning.购买物品分 + Math.Min(20, effective);
        }

        // ==================== 手牌物品：使用 / 装备 ====================

        /// <summary>使用手牌中的可饮用物品（食物/饮品）：有效治疗达到门槛才出手，目标选缺口最大的己方角色。</summary>
        private ActionData TryUseHandItem(BattleSimState sim, int turn)
        {
            var belt = sim.DeckFor(_playerId);
            if (belt == null) return null;
            var items = Wargame.Instance?.Context?.Get<ItemConfig>();
            if (items == null) return null;
            var tuning = AITuningConfig.Instance;
            ActionData bestAction = null;
            int bestScore = 0;
            string bestLabel = null;
            foreach (var card in belt.Dealt)
            {
                if (card == null || card.IsUnit || card.IsProduced) continue;
                var itemData = items.GetItemData((ItemName)card.value);
                if (itemData == null || !itemData.HasEffects) continue;
                int heal = ItemHealAmount(itemData);
                int sanityDelta = ItemSanityDelta(itemData);
                if (heal <= 0 && sanityDelta == 0) continue;
                foreach (var kv in sim.SortedUnits())
                {
                    var unit = kv.Value;
                    if (unit == null || BattleSimState.IsDead(unit) || unit.IsSoul) continue;
                    var identity = unit.GetUnitComponent<UnitIdentity>();
                    if (identity == null || identity.Team != MyTeam) continue;
                    if (unit.RawData == null || unit.RawData.unitType == UnitType.Building) continue;
                    var stats = unit.GetUnitComponent<UnitStats>();
                    if (stats == null) continue;
                    int missing = Math.Max(0, stats.GetStatStruct(StatType.HP).Max - stats.HP);
                    int effective = Math.Min(heal, missing);
                    if (effective < tuning.物品治疗门槛) continue;
                    int score = effective;
                    if (sanityDelta < 0)
                    {
                        if (stats.Sanity < 50) continue;
                        score -= (-sanityDelta) / 2;
                    }
                    else if (sanityDelta > 0)
                    {
                        score += Math.Min(sanityDelta, Math.Max(0, 100 - stats.Sanity)) / 2;
                    }
                    if (score <= 0 || score <= bestScore) continue;
                    bestScore = score;
                    bestLabel = $"{itemData.itemID}→{identity.UnitID}";
                    bestAction = new ActionData
                    {
                        playerId = _playerId,
                        actionType = ActionType.UseItem,
                        useItemId = (int)itemData.itemID,
                        itemCardSource = card.source,
                        targetUnitId = kv.Key,
                        cardInstanceId = card.instanceId,
                        cardGroup = belt.Group,
                        turnNumber = turn,
                    };
                }
            }
            if (bestAction != null)
                GICLog.Info($"[配额脑] {_playerId} T{turn} 使用物品 {bestLabel} 分={bestScore}");
            return bestAction;
        }

        /// <summary>装备手牌中的武器/配件：优先给攻击最高的己方可用角色；已装备同物只补耐久，不重复浪费。</summary>
        private ActionData TryEquipHandItem(BattleSimState sim, int turn)
        {
            var belt = sim.DeckFor(_playerId);
            if (belt == null) return null;
            var items = Wargame.Instance?.Context?.Get<ItemConfig>();
            if (items == null) return null;
            ActionData bestAction = null;
            int bestScore = 0;
            string bestLabel = null;
            foreach (var card in belt.Dealt)
            {
                if (card == null || card.IsUnit || card.IsProduced) continue;
                var itemData = items.GetItemData((ItemName)card.value);
                if (itemData == null) continue;
                bool isWeapon = itemData.subType == ItemSubType.Weapon;
                bool isAccessory = itemData.subType == ItemSubType.Accessory;
                if (!isWeapon && !isAccessory) continue;
                int statValue = 0;
                if (itemData.equipStats != null)
                    foreach (var stat in itemData.equipStats) statValue += Math.Abs(stat.value);
                if (statValue == 0) statValue = 10;
                foreach (var kv in sim.SortedUnits())
                {
                    var unit = kv.Value;
                    if (unit == null || BattleSimState.IsDead(unit) || unit.IsSoul) continue;
                    var identity = unit.GetUnitComponent<UnitIdentity>();
                    if (identity == null || identity.Team != MyTeam) continue;
                    if (unit.RawData == null || unit.RawData.unitType == UnitType.Building) continue;
                    var equipment = unit.GetUnitComponent<UnitEquipment>();
                    if (equipment == null) continue;
                    bool already = equipment.HasEquipped(itemData.itemID);
                    if (already)
                    {
                        int current = isWeapon ? equipment.WeaponDurability
                            : equipment.HeldAccessoryDurability(itemData.itemID);
                        if (!UnitEquipment.CanRefillFromCard(itemData.itemID, current, card.durability)) continue;
                    }
                    else
                    {
                        bool slotFree = isWeapon ? equipment.HasFreeWeaponSlot : equipment.HasFreeAccessorySlot;
                        if (!slotFree) continue;
                    }
                    var stats = unit.GetUnitComponent<UnitStats>();
                    int attack = stats != null ? stats.Attack : 0;
                    int score = statValue * 10 + attack - (already ? 20 : 0);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    bestLabel = $"{itemData.itemID}→{identity.UnitID}";
                    bestAction = new ActionData
                    {
                        playerId = _playerId,
                        actionType = ActionType.EquipItem,
                        equipItemId = (int)itemData.itemID,
                        equipDurability = card.durability,
                        itemCardSource = card.source,
                        targetUnitId = kv.Key,
                        cardInstanceId = card.instanceId,
                        cardGroup = belt.Group,
                        turnNumber = turn,
                    };
                }
            }
            if (bestAction != null)
                GICLog.Info($"[配额脑] {_playerId} T{turn} 装备 {bestLabel} 分={bestScore}");
            return bestAction;
        }

        // ==================== 炼金（主动过牌 / 兜底防死水） ====================

        /// <summary>
        /// 炼金候选：消耗 1 张当前手牌并整组轮换（推进建筑产线/刷新手牌），按星级返还摩拉。
        /// fallbackOnly=true 用于无其他候选时的兜底（任何可烧卡都行）；
        /// false 用于主动进候选池（只烧废卡：货币卡/无功能物品/无治疗需求的食材，或充能将溢出时允许非废卡）。
        /// 永不烧还能使用的初始无限角色卡；满命或尸体挡路的无限卡=废卡可烧。
        /// </summary>
        private ActionData TryAlchemize(BattleSimState sim, int turn, bool fallbackOnly,
            bool logSelection, out int score)
        {
            score = 0;
            var belt = sim.DeckFor(_playerId);
            if (belt == null || belt.Dealt.Count == 0 || belt.AlchemyCharges <= 0) return null;
            var context = Wargame.Instance?.Context;
            var units = context?.Get<UnitConfig>();
            var items = context?.Get<ItemConfig>();
            var tuning = AITuningConfig.Instance;
            if (_lastAlchemyGroup != belt.Group)
            {
                _lastAlchemyGroup = belt.Group;
                _alchemyGroupObservedTick = sim.CurrentTick;
            }
            int staleSeconds = (sim.CurrentTick - _alchemyGroupObservedTick) / BattleMetrics.TicksPerSecond;
            bool staleEnough = staleSeconds >= Math.Max(0, tuning.炼金滞止秒数);
            HandCard selected = null;
            int selectedPriority = int.MinValue;
            foreach (var card in belt.Dealt)
            {
                if (card == null) continue;
                int priority = AlchemyPriority(sim, card, units, items, out bool disposable);
                if (priority < 0) continue;
                // 主动候选只烧废卡；非废卡只有在「无候选 + 手牌组停滞 ≥ 阈值秒」时兜底放行。
                if (!disposable && (!fallbackOnly || !staleEnough)) continue;
                if (priority <= selectedPriority) continue;
                selectedPriority = priority;
                selected = card;
            }
            if (selected == null) return null;
            score = fallbackOnly ? Math.Max(1, selectedPriority) : tuning.炼金清理分;
            if (logSelection)
                GICLog.Info($"[配额脑] {_playerId} T{turn} 炼金 {CardLabel(selected.AsCardId())}" +
                    $" 优先={selectedPriority} 充能={belt.AlchemyCharges} 兜底={fallbackOnly}");
            return new ActionData
            {
                playerId = _playerId,
                actionType = ActionType.AlchemizeCard,
                cardInstanceId = selected.instanceId,
                cardGroup = belt.Group,
                turnNumber = turn,
            };
        }

        /// <summary>炼金焚烧优先级（-1=保留不烧）：货币卡/无功能物品等废卡最高，普通建筑/角色卡只作兜底。</summary>
        private int AlchemyPriority(BattleSimState sim, HandCard card, UnitConfig units, ItemConfig items,
            out bool disposable)
        {
            disposable = false;
            if (card.IsUnit)
            {
                var data = units?.GetUnitData(card.AsUnitName());
                if (card.IsInitialInfinite)
                {
                    // 初始无限角色卡是永久战力：只有同名**存活且已满命**（无法再部署/升命且不涉及复苏）时才放行。
                    // 尸体挡路的卡保留等待复苏技能——烧掉会让角色永久消失。
                    var existing = data != null
                        ? DeployUnitExecutor.FindOwnUnitByName(sim, _playerId, data.unitName) : null;
                    if (existing == null || BattleSimState.IsDead(existing)) return -1;
                    if (data.HasConstellation && existing.ConstellationLevel >= UnitConfig.MaxConstellation)
                    {
                        disposable = true;
                        return 90;
                    }
                    return -1;
                }
                if (data != null && data.unitType == UnitType.Building)
                {
                    int count = CountOwnBuilding(sim, data.unitName);
                    return count >= 2 ? 35 : 5; // 同名两座以上才视为可牺牲；否则只兜底
                }
                return 15;
            }
            if (card.IsCurrency) { disposable = true; return 100; }
            var itemData = items?.GetItemData(card.AsItemName());
            if (itemData == null) { disposable = true; return 80; }
            if (itemData.HasEffects)
            {
                if (HasWoundedAlly(sim)) return 5;
                disposable = true;
                return 55;
            }
            if (itemData.subType == ItemSubType.Weapon || itemData.subType == ItemSubType.Accessory) return 10;
            disposable = true;
            return 70;
        }

        // ==================== 角色切换延奏（SwitchOutroEnabled 路径） ====================

        /// <summary>
        /// 新版延奏：SwitchOutroEnabled 下 Enso 改为「切换角色时由退场者对新角色触发」。
        /// 旧号令（SkillType.Enso 的 ActionType.Skill）在该模式下不是可施放槽位，必须改走 SwitchCharacter。
        /// 有活跃角色：评估切入每个可切换角色时退场者 Enso 的价值；
        /// 无活跃角色：评估建立活跃的准备分（为下一拍延奏铺路），避免延奏链永远不启动。
        /// </summary>
        private void EvaluateCharacterSwitches(BattleSimState sim, int turn,
            CompanionBrain.CandidateTracker tracker, OpponentThreatModel.ThreatMap threat, float ensoMul)
        {
            var tuning = AITuningConfig.Instance;
            if (tuning.切换延奏最短间隔秒 > 0 && _lastSwitchOutroTick != int.MinValue
                && sim.CurrentTick - _lastSwitchOutroTick < tuning.切换延奏最短间隔秒 * BattleMetrics.TicksPerSecond)
                return;
            var switchables = new List<(string unitId, Unit unit)>();
            foreach (var kv in sim.SortedUnits())
            {
                if (kv.Value == null || BattleSimState.IsDead(kv.Value)) continue;
                if (!CharacterSwitchSystem.CanSwitchTo(sim, _playerId, kv.Key)) continue;
                switchables.Add((kv.Key, kv.Value));
            }
            switchables.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));

            string activeId = sim.CharacterSwitch.ActiveFor(_playerId);
            if (string.IsNullOrEmpty(activeId))
            {
                if (switchables.Count < 2) return;
                string bestTarget = null;
                int bestPotential = 0;
                foreach (var caster in switchables)
                {
                    if (!TryGetReadyEnso(sim, caster.unit, out int ensoIndex)) continue;
                    var data = caster.unit.Skills[ensoIndex].RawData;
                    foreach (var target in switchables)
                    {
                        if (target.unitId == caster.unitId) continue;
                        var targetIdentity = target.unit.GetUnitComponent<UnitIdentity>();
                        bool mond = targetIdentity != null
                            && BattleHeuristics.IsMondstadtUnitName(targetIdentity.UnitName.ToString());
                        int value = EvaluateEnsoTarget(data, caster.unit, target.unit, target.unitId, threat, mond);
                        if (value <= bestPotential) continue;
                        bestPotential = value;
                        bestTarget = caster.unitId;
                    }
                }
                if (bestTarget == null || bestPotential <= 0) return;
                int setupScore = Mathf.Max(AITuningConfig.Instance.切换建立活跃分, bestPotential / 3);
                tracker.Offer(setupScore, new ActionData
                {
                    playerId = _playerId,
                    actionType = ActionType.SwitchCharacter,
                    targetUnitId = bestTarget,
                    turnNumber = turn,
                });
                return;
            }

            var active = sim.GetUnit(activeId);
            if (active == null || !TryGetReadyEnso(sim, active, out int ensoSlot)) return;
            var ensoData = active.Skills[ensoSlot].RawData;
            foreach (var target in switchables)
            {
                if (target.unitId == activeId) continue;
                var targetIdentity = target.unit.GetUnitComponent<UnitIdentity>();
                bool mond = targetIdentity != null
                    && BattleHeuristics.IsMondstadtUnitName(targetIdentity.UnitName.ToString());
                int value = EvaluateEnsoTarget(ensoData, active, target.unit, target.unitId, threat, mond);
                if (value < tuning.切换延奏最低分) continue; // 低价值延奏不占行动（避免刷切换）
                tracker.Offer(Mathf.RoundToInt(value * ensoMul), new ActionData
                {
                    playerId = _playerId,
                    actionType = ActionType.SwitchCharacter,
                    targetUnitId = target.unitId,
                    turnNumber = turn,
                });
            }
        }

        /// <summary>退场者 Enso 是否就绪（存在、CanCast、资源足、未触 AI 节流）。</summary>
        private bool TryGetReadyEnso(BattleSimState sim, Unit caster, out int ensoIndex)
        {
            ensoIndex = -1;
            if (caster?.Skills == null) return false;
            for (int i = 0; i < caster.Skills.Count; i++)
            {
                var data = caster.Skills[i]?.RawData;
                if (data == null || data.skillType != SkillType.Enso) continue;
                ensoIndex = i;
                break;
            }
            if (ensoIndex < 0) return false;
            var skill = caster.Skills[ensoIndex];
            if (!skill.CanCast(caster)) return false;
            if (!ResourceGate.HasAll(sim, caster, _playerId, skill.RawData.costs, out _)) return false;
            if (BattleHeuristics.AiCastThrottled(sim, caster, ensoIndex)) return false;
            // 同角色延奏间隔（> 通用 2 秒节流）：防止两名角色互相切换每 2 秒无限刷延奏。
            int roleInterval = AITuningConfig.Instance.切换延奏同角色间隔秒;
            if (roleInterval > 0 && caster.TryGetLastSkillCastTick(ensoIndex, out int lastCast)
                && sim.CurrentTick - lastCast < roleInterval * BattleMetrics.TicksPerSecond)
                return false;
            return true;
        }

        // ==================== 共用小工具 ====================

        private static string CardLabel(CardId id)
            => id.cardType == CardType.Unit ? ((UnitName)id.value).ToString() : ((ItemName)id.value).ToString();

        private static int UnitCardCost(HandCardSource source, UnitConfig.UnitData data)
            => source == HandCardSource.PurchasedFreeDeploy ? 0 : data.GetEffectiveDeployCost();

        /// <summary>
        /// 可部署角色卡的最低部署费预留（2026-12-20 AI 翻新）：手牌里有可出战的角色卡（未在场/非冷却/
        /// 非免费）时，建筑部署与商店购买必须保留这笔钱，避免前期把摩拉花光角色迟迟无法上场。
        /// </summary>
        private int DeployableRoleReserve(BattleSimState sim)
        {
            if (sim == null || sim.IsCharacterCardCoolingDown(_playerId)) return 0;
            var hand = sim.GetHand(_playerId);
            var config = Wargame.Instance?.Context?.Get<UnitConfig>();
            if (hand == null || config == null) return 0;
            int reserve = 0;
            foreach (var card in hand)
            {
                if (card == null || !card.IsUnit || card.count <= 0) continue;
                var data = config.GetUnitData((UnitName)card.value);
                if (data == null || data.IsCharacter == false) continue;
                if (DeployUnitExecutor.FindOwnUnitByName(sim, _playerId, data.unitName) != null) continue;
                int cost = UnitCardCost(card.Source, data);
                if (cost > 0 && (reserve == 0 || cost < reserve)) reserve = cost;
            }
            return reserve;
        }

        private static bool UnitHasImplementedSkill(UnitConfig.UnitData data)
        {
            if (data?.skills == null) return false;
            foreach (var skill in data.skills)
            {
                if (skill?.data == null) continue;
                if (skill.data.skillType == SkillType.Talent) continue; // 命座/被动占位不算实装
                if (skill.data.HasEffects) return true;
            }
            return false;
        }

        private int CountOwnBuilding(BattleSimState sim, UnitName building)
        {
            int count = 0;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit)) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.OwnerPlayerID != _playerId) continue;
                if (identity.UnitName == building) count++;
            }
            return count;
        }

        /// <summary>己方阵营是否有需要治疗的存活非建筑角色（缺口 ≥ 物品治疗门槛）。</summary>
        private bool HasWoundedAlly(BattleSimState sim) => LargestHealMissing(sim) > 0;

        /// <summary>当前手牌组是否已有可用的治疗物品（购买物品前的去重——先使用再买）。</summary>
        private bool HandContainsHealItem(BattleSimState sim)
        {
            var belt = sim.DeckFor(_playerId);
            var items = Wargame.Instance?.Context?.Get<ItemConfig>();
            if (belt == null || items == null) return false;
            foreach (var card in belt.Dealt)
            {
                if (card == null || card.IsUnit || card.IsProduced) continue;
                var data = items.GetItemData((ItemName)card.value);
                if (data != null && data.HasEffects && ItemHealAmount(data) > 0) return true;
            }
            return false;
        }

        private int LargestHealMissing(BattleSimState sim)
        {
            int threshold = AITuningConfig.Instance.物品治疗门槛;
            int largest = 0;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || BattleSimState.IsDead(unit) || unit.IsSoul) continue;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.Team != MyTeam) continue;
                if (unit.RawData == null || unit.RawData.unitType == UnitType.Building) continue;
                var stats = unit.GetUnitComponent<UnitStats>();
                if (stats == null) continue;
                int missing = Math.Max(0, stats.GetStatStruct(StatType.HP).Max - stats.HP);
                if (missing > largest) largest = missing;
            }
            return largest >= threshold ? largest : 0;
        }

        /// <summary>物品原子数值解析（与 EffectCompiler.ResolveItemAtom 同口径：customParams 按参数名查值）。</summary>
        private static int ResolveItemValue(ItemConfig.ItemData data, SkillEffectConfig atom)
        {
            if (atom == null) return 0;
            if (atom.paramKey == SkillParamKey.None) return atom.value;
            string key = atom.paramKey.ToString();
            if (data.customParams != null)
            {
                foreach (var p in data.customParams)
                {
                    if (p != null && p.key == key) return p.value;
                }
            }
            return 0;
        }

        private static int ItemHealAmount(ItemConfig.ItemData data)
        {
            int heal = 0;
            if (data?.effects == null) return 0;
            foreach (var atom in data.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnCast) continue;
                if (atom.kind == SkillEffectKind.Heal) heal += ResolveItemValue(data, atom);
            }
            return heal;
        }

        /// <summary>物品理智变化（SanityCost 键=正数储存的消耗→取负；其余 delta 直读）。</summary>
        private static int ItemSanityDelta(ItemConfig.ItemData data)
        {
            int delta = 0;
            if (data?.effects == null) return 0;
            foreach (var atom in data.effects)
            {
                if (atom == null || atom.trigger != SkillEffectTrigger.OnCast) continue;
                if (atom.kind != SkillEffectKind.SanityChange) continue;
                int value = ResolveItemValue(data, atom);
                delta += atom.paramKey == SkillParamKey.SanityCost ? -value : value;
            }
            return delta;
        }
    }
}
