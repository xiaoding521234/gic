using System;
using System.Collections.Generic;
using GIC.Framework;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 统一消耗门（统一消耗模型，docs/30 §2.2——StaminaGate 的泛化收编；
    /// **C-2 存量迁移完成（2026-09-28）：StaminaGate/GetStaminaCost/GetEnergyCost 已退役删除，
    /// 本门为技能消耗检查/登记唯一出口**；即时制移动免费。
    /// 资源路由（docs/18 决策十五）：
    /// - Energy（单位级）：Has=HasEnoughEnergy（门槛=消耗值非上限，B6a）；Charge=EnergyEffect(-, CategoryCost)
    /// - Stamina（玩家账户）：**实际扣值按施法者层级强制换算**（D 批次操控分层 docs/32 §5.2——
    ///   眷属 0/伙伴 5/魔神 10，UnitTierHelper.StaminaCostOf 唯一真源；技能资产声明值=基准/校验值，
    ///   实际扣值=层级函数——同一技能资产被多层级单位共享，技能级 costs 无法表达 per-tier 价格。
    ///   眷属 0=门槛恒过、登记跳过——决策十「眷属豁免」语义并入层级表自然表达，豁免特判退役）；
    ///   Has=sim.HasEnoughStamina（或调用方传入的决策期虚拟池——CompanionBrain 体力预留用）
    /// - Mora（玩家账户）：Has=池数量判定；Charge=MoraSpendEffect——**眷属豁免**（1-2 星不耗玩家资源）
    /// - Item（玩家手牌，指定物品）：Has=条目 count；Charge=ItemConsumeEffect(指定)——眷属豁免
    /// - AnyItem（玩家手牌，同类任意）：Has=**跨同类条目聚合判定**（3 苹果酒+2 果汁可付「任意饮品×4」）；
    ///   Charge=ItemConsumeEffect(同类任意)——应用时按手牌列表序确定性逐条扣（零随机）、
    ///   **原子性**（防御路径不足额=不扣分毫零命令）；**货币卡（摩拉/体力）不可被 AnyItem 匹配**
    ///   （账户资源不经物品消耗链——LoseCard(货币) 会动资源池，属语义错误）；眷属豁免
    /// v9 按整招预留，同片共用账本；不足时撤销本招的全部预留。旧回放继续逐条查再逐条扣。
    /// </summary>
    public static class ResourceGate
    {
        /// <summary>
        /// 门槛检查（纯查不改）：本条消耗是否可支付。
        /// </summary>
        /// <param name="actor">行动单位（Energy 判定用；层级换算/眷属豁免判定用）</param>
        /// <param name="playerId">资源归属玩家（Stamina/Mora/Item/AnyItem 判定用）</param>
        /// <param name="staminaPoolOverride">决策期虚拟体力池（可选；null=读 sim 实池）——
        /// CompanionBrain 预留口径：伙伴决策时按「实池−己方已提交行动消耗−先前已定伙伴消耗」判定，
        /// 防多伙伴对同一池超额承诺致后手落空（docs/32 §5.2「不出现选了落空」）</param>
        /// <param name="isPlayerDirectControl">玩家直接操控标记（2026-10-12 拍板：伙伴技能解锁——
        /// 玩家通过配额直接操控伙伴时体力减免 5，可减免为负数=获得体力；AI 自主/号令=false 不减免）</param>
        public static bool Has(BattleSimState sim, Unit actor, string playerId, SkillCostEntry cost,
            int? staminaPoolOverride = null, bool isPlayerDirectControl = false)
        {
            if (cost == null || cost.amount <= 0) return true;
            switch (cost.kind)
            {
                case CostKind.Energy:
                    return BattleSimState.HasEnoughEnergy(actor, cost.amount);
                case CostKind.Stamina:
                {
                    int amount = StaminaAmountOf(actor, cost.amount, isPlayerDirectControl);
                    if (amount <= 0) return true; // 眷属 0=门槛恒过；玩家操控伙伴减免后 ≤0=门槛恒过
                    if (staminaPoolOverride.HasValue) return staminaPoolOverride.Value >= amount;
                    return sim.HasEnoughStamina(playerId, amount);
                }
                case CostKind.Mora:
                    if (BattleHeuristics.IsFamiliar(actor)) return true; // 眷属豁免玩家资源（体力先例推广）
                    return sim.GetMora(playerId) >= cost.amount;
                case CostKind.Item:
                    if (BattleHeuristics.IsFamiliar(actor)) return true;
                    var hand = sim.GetHand(playerId);
                    if (hand == null) return false;
                    var target = new CardId(cost.item);
                    foreach (var entry in hand)
                    {
                        if ((CardType)entry.cardType == target.cardType && entry.value == target.value)
                            return entry.count >= cost.amount;
                    }
                    return false;
                case CostKind.AnyItem:
                    if (BattleHeuristics.IsFamiliar(actor)) return true;
                    return CountAnyItems(sim, playerId, cost.subType) >= cost.amount;
                default:
                    GICLog.Warn($"[ResourceGate] 未接路由的消耗种类 {cost.kind}——按可支付处理（请补路由）");
                    return true;
            }
        }

        /// <summary>
        /// 消耗登记（门槛已过）：向 effects 追加对应消耗效应（随片统一应用→命令产出→对账）。
        /// Stamina 按层级换算后的实际值登记（眷属 0=跳过；玩家操控伙伴减免后 ≤0=跳过/负值=获得体力）。
        /// </summary>
        /// <param name="isPlayerDirectControl">玩家直接操控标记（2026-10-12 拍板：伙伴技能解锁——
        /// 玩家通过配额直接操控伙伴时体力减免 5，可减免为负数=获得体力；AI 自主/号令=false 不减免）</param>
        public static void Charge(BattleSimState sim, Unit actor, string playerId, SkillCostEntry cost,
            List<BattleEffect> effects, bool isPlayerDirectControl = false)
        {
            if (cost == null || cost.amount <= 0) return;
            switch (cost.kind)
            {
                case CostKind.Energy:
                    effects.Add(new EnergyEffect(actor != null
                        ? actor.GetUnitComponent<UnitIdentity>()?.UnitID : null, -cost.amount, EnergyEffect.CategoryCost));
                    break;
                case CostKind.Stamina:
                {
                    int amount = StaminaAmountOf(actor, cost.amount, isPlayerDirectControl);
                    if (amount > 0)
                        effects.Add(new StaminaEffect(playerId, -amount));
                    else if (amount < 0)
                        effects.Add(new StaminaEffect(playerId, -amount)); // 负值=获得体力（2026-10-12 玩家操控伙伴减免）
                    break;
                }
                case CostKind.Mora:
                    if (BattleHeuristics.IsFamiliar(actor)) break; // 眷属豁免
                    effects.Add(new MoraSpendEffect(playerId, cost.amount));
                    break;
                case CostKind.Item:
                    if (BattleHeuristics.IsFamiliar(actor)) break;
                    effects.Add(new ItemConsumeEffect(playerId, cost.item, cost.amount));
                    break;
                case CostKind.AnyItem:
                    if (BattleHeuristics.IsFamiliar(actor)) break;
                    effects.Add(new ItemConsumeEffect(playerId, cost.subType, cost.amount));
                    break;
            }
        }

        /// <summary>
        /// 完整技能的只读支付门槛。体力预估可用 CompanionBrain 决策期虚拟池。
        /// </summary>
        public static bool HasAll(BattleSimState sim, Unit actor, string playerId,
            List<SkillCostEntry> costs, out SkillCostEntry missing,
            int? staminaPoolOverride = null, bool isPlayerDirectControl = false)
        {
            missing = null;
            if (costs == null || costs.Count == 0) return true;
            if (sim.CombatRevisionEnabled && (costs.Count > 1
                || costs[0]?.kind is not (null or CostKind.Energy or CostKind.Stamina or CostKind.Mora)))
                return new Reservations().TryReserve(sim, actor, playerId, costs, out missing,
                    staminaPoolOverride, isPlayerDirectControl);
            foreach (var cost in costs)
            {
                if (Has(sim, actor, playerId, cost, staminaPoolOverride, isPlayerDirectControl)) continue;
                missing = cost;
                return false;
            }
            return true;
        }

        /// <summary>只读支付预览：底色以最紧的资源池为准，体力只置暗、不参与水位。</summary>
        internal static (bool CanPay, float Fill) PreviewSkillPayment(BattleSimState sim, Unit actor,
            string playerId, List<SkillCostEntry> costs, bool direct)
        {
            if (HasAll(sim, actor, playerId, costs, out _, isPlayerDirectControl: direct)) return (true, 1f);
            bool familiar = BattleHeuristics.IsFamiliar(actor);
            float fill = 1f;
            var hand = sim.GetHand(playerId);
            var items = Wargame.Instance?.Context?.Get<ItemConfig>();
            foreach (var cost in costs)
            {
                if (cost == null || cost.amount <= 0) continue;
                var kind = PaymentPool(cost);
                if (kind == CostKind.Stamina || (familiar && kind != CostKind.Energy)) continue;

                // 同类任意同时占用该类指定物品的库存；两者都达标才算满。
                long required = 0;
                foreach (var entry in costs)
                {
                    if (entry == null || entry.amount <= 0) continue;
                    var pool = PaymentPool(entry);
                    bool samePool = pool == kind && (kind != CostKind.Item || entry.item == cost.item)
                        && (kind != CostKind.AnyItem || entry.subType == cost.subType);
                    if (samePool || (kind == CostKind.AnyItem && pool == CostKind.Item
                        && IsItemOfType(items, entry.item, cost.subType)))
                        required += entry.amount;
                }

                long held = 0;
                if (kind == CostKind.Energy) held = actor?.GetUnitComponent<UnitStats>()?.Energy ?? 0;
                else if (kind == CostKind.Mora) held = sim.GetMora(playerId);
                else if (hand != null && (kind == CostKind.Item || kind == CostKind.AnyItem))
                    foreach (var card in hand)
                        if (card.cardType == (int)CardType.Item && (kind == CostKind.Item ? card.value == (int)cost.item
                            : IsItemOfType(items, (ItemName)card.value, cost.subType))) held += card.count;
                fill = Math.Min(fill, (float)Math.Max(0, held) / required);
            }
            return (false, fill);
        }

        private static CostKind PaymentPool(SkillCostEntry cost) => cost.kind != CostKind.Item ? cost.kind
            : cost.item == ItemName.Mora ? CostKind.Mora : cost.item == ItemName.Stamina ? CostKind.Stamina : CostKind.Item;

        private static bool IsItemOfType(ItemConfig items, ItemName item, ItemSubType type)
            => type != ItemSubType.Currency && item != ItemName.Mora && item != ItemName.Stamina
                && items?.GetItemData(item)?.subType == type;

        /// <summary>编译期支付账本。每次施放先预留全部资源；失败只撤销本次预留，不改战场。</summary>
        internal sealed class Reservations
        {
            private readonly List<(CostKind Kind, string Owner, int Amount, ItemName Item, int Durability)> _entries = new();

            internal bool TryReserve(BattleSimState sim, Unit actor, string playerId, List<SkillCostEntry> costs,
                out SkillCostEntry missing, int? staminaOverride = null, bool direct = false)
            {
                missing = null;
                if (costs == null || costs.Count == 0) return true;
                var unitId = actor?.GetUnitComponent<UnitIdentity>()?.UnitID;
                var stats = actor?.GetUnitComponent<UnitStats>();
                UnitTier? tier = actor != null ? BattleHeuristics.TierOf(actor) : (UnitTier?)null;
                return TryReserve(costs, unitId, playerId, tier, direct, stats?.Energy ?? 0,
                    staminaOverride ?? sim.GetStamina(playerId), sim.GetMora(playerId), sim.GetHand(playerId),
                    Wargame.Instance?.Context?.Get<ItemConfig>(), out missing);
            }

            internal bool TryReserve(List<SkillCostEntry> costs, string unitId, string playerId, UnitTier? tier, bool direct,
                int energy, int stamina, int mora, IReadOnlyList<HandCard> hand, ItemConfig items, out SkillCostEntry missing)
            {
                missing = null;
                if (costs == null || costs.Count == 0) return true;
                int start = _entries.Count;
                int energyCost = 0;
                // 先锁定指定物品，再用剩余库存满足同类任意；配置表的排列不会让后者抢走指定材料。
                for (int pass = 0; pass < 2; pass++)
                    foreach (var cost in costs)
                    {
                        if (cost == null || cost.amount <= 0 || (cost.kind == CostKind.AnyItem) != (pass == 1)) continue;
                        bool paid = false;
                        switch (cost.kind)
                        {
                            case CostKind.Energy:
                                paid = cost.amount <= Left(energy, CostKind.Energy, unitId) - energyCost;
                                if (paid) energyCost += cost.amount;
                                break;
                            case CostKind.Stamina:
                                paid = ReservePool(CostKind.Stamina, playerId, StaminaAmountOf(tier, cost.amount, direct), stamina);
                                break;
                            case CostKind.Mora:
                                paid = tier == UnitTier.Familiar || ReservePool(CostKind.Mora, playerId, cost.amount, mora);
                                break;
                            case CostKind.Item:
                                paid = tier == UnitTier.Familiar || (cost.item == ItemName.Mora
                                    ? ReservePool(CostKind.Mora, playerId, cost.amount, mora)
                                    : cost.item == ItemName.Stamina
                                        ? ReservePool(CostKind.Stamina, playerId, cost.amount, stamina)
                                        : ReserveItems(playerId, hand, items, cost.amount, cost.item, null));
                                break;
                            case CostKind.AnyItem:
                                paid = tier == UnitTier.Familiar || ReserveItems(playerId, hand, items, cost.amount, null, cost.subType);
                                break;
                        }
                        if (paid) continue;
                        _entries.RemoveRange(start, _entries.Count - start);
                        missing = cost;
                        return false;
                    }
                // 一个技能的元能支出只发一笔，避免按来源去重吞掉重复消耗条目。
                if (energyCost > 0) _entries.Add((CostKind.Energy, unitId, energyCost, default, 0));
                return true;
            }

            private int Left(int total, CostKind kind, string owner, ItemName item = default, int durability = 0)
            {
                foreach (var entry in _entries)
                    if (entry.Kind == kind && entry.Owner == owner && entry.Item == item && entry.Durability == durability)
                        total -= entry.Amount;
                return total;
            }

            private bool ReservePool(CostKind kind, string owner, int amount, int pool)
            {
                if (amount <= 0) return true;
                if (Left(pool, kind, owner) < amount) return false;
                _entries.Add((kind, owner, amount, default, 0));
                return true;
            }

            private bool ReserveItems(string owner, IReadOnlyList<HandCard> hand, ItemConfig items, int amount,
                ItemName? exact, ItemSubType? subType)
            {
                if (hand == null || subType == ItemSubType.Currency) return false;
                foreach (var card in hand)
                {
                    if (card.cardType != (int)CardType.Item) continue;
                    var item = (ItemName)card.value;
                    if (item == ItemName.Mora || item == ItemName.Stamina) continue;
                    if (exact.HasValue ? exact.Value != item : !IsItemOfType(items, item, subType.Value)) continue;
                    int take = Math.Min(amount, Left(card.count, CostKind.Item, owner, item, card.durability));
                    if (take <= 0) continue;
                    _entries.Add((CostKind.Item, owner, take, item, card.durability));
                    amount -= take;
                    if (amount == 0) return true;
                }
                return false;
            }

            internal bool TryReserveUse(BattleSimState sim, string playerId, ItemSubType subType, out ItemName item)
            {
                if (ReserveItems(playerId, sim.GetHand(playerId), Wargame.Instance?.Context?.Get<ItemConfig>(),
                    1, null, subType))
                {
                    item = _entries[_entries.Count - 1].Item;
                    return true;
                }
                item = default;
                return false;
            }

            internal void PrependTo(List<BattleEffect> effects)
            {
                if (_entries.Count == 0) return;
                var costs = new List<BattleEffect>(_entries.Count);
                foreach (var entry in _entries)
                {
                    BattleEffect effect = entry.Kind switch
                    {
                        CostKind.Energy => new EnergyEffect(entry.Owner, -entry.Amount, EnergyEffect.CategoryCost),
                        CostKind.Stamina => new StaminaEffect(entry.Owner, -entry.Amount),
                        CostKind.Mora => new MoraSpendEffect(entry.Owner, entry.Amount),
                        _ => new ItemConsumeEffect(entry.Owner, entry.Item, entry.Amount) { Durability = entry.Durability },
                    };
                    costs.Add(effect);
                }
                effects.InsertRange(0, costs); // 支出先于普通效果；同段回能、掠夺、掉牌不能吃掉已承诺的支付。
            }
        }

        /// <summary>costs 全条目消耗登记（第二段：门槛全过后调用）</summary>
        public static void ChargeAll(BattleSimState sim, Unit actor, string playerId,
            System.Collections.Generic.List<SkillCostEntry> costs, List<BattleEffect> effects,
            bool isPlayerDirectControl = false)
        {
            if (costs == null) return;
            foreach (var cost in costs)
                Charge(sim, actor, playerId, cost, effects, isPlayerDirectControl);
        }

        /// <summary>Stamina 条目实际扣值（层级换算唯一出口，docs/32 §5.2）：声明值=基准/校验值
        /// （全技能资产按魔神基准 10 声明，编辑器校验行防漂移），实际扣值=施法者层级表
        /// （眷属 0/伙伴 5/魔神 10）。**玩家直接操控伙伴时减免 5（2026-10-12 拍板）**——可减免为负数
        /// （负值=获得体力）；AI 伙伴自主不减免。伙伴势力技能号令同带旗标（AI-1 批）——延奏/契约
        /// 资产无体力条目=本函数恒不触，其「0→−5 获得体力」由 SkillExecutor 号令津贴实现。
        /// HUD 支付预览与 AI 脑门槛同读此口径。</summary>
        private static int StaminaAmountOf(Unit actor, int declaredAmount, bool isPlayerDirectControl = false)
            => StaminaAmountOf(actor != null ? BattleHeuristics.TierOf(actor) : (UnitTier?)null,
                declaredAmount, isPlayerDirectControl);

        internal static int StaminaAmountOf(UnitTier? tier, int declaredAmount, bool isPlayerDirectControl)
        {
            if (!tier.HasValue) return declaredAmount;
            int tierCost = UnitTierHelper.StaminaCostOf(tier.Value);
            // 玩家直接操控伙伴=体力减免 5（2026-10-12 拍板，可减免为负数=获得体力）
            if (isPlayerDirectControl && tier == UnitTier.Companion)
                return tierCost - 5;
            return tierCost;
        }

        // ==================== AnyItem 匹配原语（Host 判定与效应应用共用） ====================

        /// <summary>同类物品聚合数量（AnyItem Has 用）：跨手牌条目累加——货币卡不可被匹配（账户资源不经物品消耗链）</summary>
        public static int CountAnyItems(BattleSimState sim, string playerId, ItemSubType subType)
        {
            if (subType == ItemSubType.Currency)
            {
                GICLog.Warn($"[ResourceGate] AnyItem 配了 Currency 子类型——货币=账户资源不经物品消耗链，恒不可匹配（请修正 SkillConfig）");
                return 0;
            }
            var hand = sim.GetHand(playerId);
            if (hand == null) return 0;
            var itemConfig = Wargame.Instance?.Context?.Get<ItemConfig>();
            if (itemConfig == null)
            {
                GICLog.Warn("[ResourceGate] 容器无 ItemConfig（ConfigManager 未构建？）——AnyItem 判定不可用");
                return 0;
            }
            int total = 0;
            foreach (var entry in hand)
            {
                if ((CardType)entry.cardType != CardType.Item) continue;
                var name = (ItemName)entry.value;
                if (name == ItemName.Mora || name == ItemName.Stamina) continue; // 货币卡不可被 AnyItem 匹配
                var data = itemConfig.GetItemData(name);
                if (data != null && data.subType == subType)
                    total += entry.count;
            }
            return total;
        }

        /// <summary>同类物品条目收集（AnyItem 应用用）：手牌列表序=确定性扣减顺序（零随机）。
        /// **物化列表返回（非惰性枚举）**——扣减循环内 LoseCard 会移除手牌条目，惰性枚举=集合修改异常。
        /// 三元组含实例耐久（决策八十一——装备条目按耐久分实例，LoseCard/Consumed 明细需实例匹配；
        /// 非装备恒 0）</summary>
        public static List<(ItemName item, int count, int durability)> CollectAnyItems(BattleSimState sim,
            string playerId, ItemSubType subType)
        {
            var result = new List<(ItemName, int, int)>();
            var hand = sim.GetHand(playerId);
            if (hand == null) return result;
            var itemConfig = Wargame.Instance?.Context?.Get<ItemConfig>();
            if (itemConfig == null)
            {
                GICLog.Warn("[ResourceGate] 容器无 ItemConfig（ConfigManager 未构建？）——AnyItem 条目收集不可用");
                return result;
            }
            foreach (var entry in hand)
            {
                if ((CardType)entry.cardType != CardType.Item) continue;
                var name = (ItemName)entry.value;
                if (name == ItemName.Mora || name == ItemName.Stamina) continue;
                var data = itemConfig.GetItemData(name);
                if (data != null && data.subType == subType && entry.count > 0)
                    result.Add((name, entry.count, entry.durability));
            }
            return result;
        }
    }
}
