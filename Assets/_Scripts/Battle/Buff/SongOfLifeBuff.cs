using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>永久光环，在持有者倒下时移除。以持有者位置为中心，
    /// 半径、治疗、元能、附着及叠层加成按施加者实际选中的命座读取。</summary>
    public class SongOfLifeBuff : BaseBuff
    {
        private SongOfLifeBuffConfig Cfg => (SongOfLifeBuffConfig)Config;

        public override BuffType Type => BuffType.SongOfLife;

        public override bool RemoveOnHolderDeath => Cfg.removeOnHolderDeath;

        public SongOfLifeBuff(SongOfLifeBuffConfig config)
        {
            Config = config;
            Level = 1;          // 新光环固定为一层；叠层只发生于重复施加。
            RemainingSeconds = -1; // 永久（IsPermanent 标记——不计时，倒下即失）
        }

        /// <summary>只有叠层成功，或在不减层的前提下接管已无施加者的环，才换源。周期不重置。</summary>
        public override void Merge(BaseBuff newer)
        {
            if (newer is not SongOfLifeBuff ring || !CanImproveOnReapply(ring.AppliedSource)) return;
            if (Level < StackLimit(ring.AppliedSource)) Level++;
            source = ring.AppliedSource;
            SourceSkillId = ring.SourceSkillId;
        }

        internal override bool CanImproveOnReapply(Unit incomingSource)
        {
            if (incomingSource == null) return false;
            int limit = StackLimit(incomingSource);
            return Level < limit || (AppliedSource == null && Level == limit);
        }

        public override List<BattleEffect> OnEffectBeat()
        {
            var effects = new List<BattleEffect>();
            if (owner == null || Sim == null) return effects;

            var holderIdentity = owner.GetUnitComponent<UnitIdentity>();
            if (holderIdentity == null) return effects;
            var holderPos = Sim.GetPosition(owner);
            var holderTeam = holderIdentity.Team;
            var ownerId = holderIdentity.UnitID;

            var applier = AppliedSource;
            var attacker = applier != null ? applier : owner;
            int stacks = Mathf.Max(1, Level);
            int energyGainPerLayer = ConstellationRules.BuffValue(applier, Cfg, ConstellationRuleKind.OverrideAuraEnergy,
                Cfg.基础元能获取, add: false);
            int radius = ConstellationRules.AuraRadius(applier, Cfg);
            bool attachAllies = Cfg.attachAllies && !ConstellationRules.TryBuffRule(applier, Cfg,
                ConstellationRuleKind.DisableAuraAllyAttachment, out _);

            // 施加者离场后，攻与生命取持有者；命座不转借给持有者。
            string attackerId = attacker.GetUnitComponent<UnitIdentity>()?.UnitID ?? ownerId;
            var attackerStats = attacker.GetUnitComponent<UnitStats>();
            // 逐层口径（2026-10-01 拍板④「2层相当于有两个此buff，应当各弹一次」）：伤害/治疗/元能/理智
            // 逐层各弹一次（第 i 层时刻=i×BuffLayerStaggerSeconds 错峰；Host 状态恒即时结算）——元能=
            // 每层一枚 EnergyEffect（BuffTickGain 合并键含层时刻=逐层条目不互吞）；理智=每层一枚 +1
            //（同日拍板②；命令层按目标合并总值防漂移）；附着=每目标一枚（覆盖幂等；敌方附着为
            // 统一拍板新增——tick 参与反应链，docs/18 决策二十三）
            // 治疗基准=施加者（芭芭拉）最大生命（与伤害同基准单位；float 末点 FloorToInt 同 ResolveHealAmount 口径）
            int healPercent = ConstellationRules.BuffValue(applier, Cfg, ConstellationRuleKind.OverrideAuraHeal,
                Cfg.每拍治疗百分比, add: false);
            int healPerLayer = attackerStats != null
                ? Mathf.FloorToInt(attackerStats.GetStatStruct(StatType.HP).Max * healPercent / 100f) : 0;

            foreach (var kv in Sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null) continue;
                if (!BattleMetrics.AuraCovers(holderPos, Sim.GetPosition(unit), radius)) continue;

                if (identity.Team != holderTeam)
                {
                    // 敌方（含尸体——尸体保留势力归属仍算敌人，鞭尸同 Burn 先例）：逐层各弹一次。
                    // 伤害=% 施加者攻——**只声明命中**（PendingAuraHit，拍时刻=layer×0.15）：
                    // BattleResolver 效果拍交错管道按拍排序过共享编译视图统一结算（反应预判+消耗+
                    // 每层附着=决策二十四终版「同时进行」——双异元素光环同拍交错互融）
                    for (int layer = 0; layer < stacks; layer++)
                    {
                        effects.Add(new PendingAuraHit(attackerId, kv.Key, attacker, unit, ElementType.Hydro,
                            new DamageRequest
                            {
                                Attacker = attacker,
                                Target = unit,
                                Element = (int)ElementType.Hydro,
                                AttackPercent = Cfg.每拍伤害百分比,
                            }, BattleMetrics.LayerBeatSeconds(layer)));
                    }
                }
                else
                {
                    // 我方单位（含持有者）：元能=存活与倒下均喂（2026-10-15 拍板「尸体可以获得元能」——
                    // 倒下凯亚的寒冰之棱因此过阈碎裂；喂能对无冰棱尸体无害=能量留存到复活）
                    if (energyGainPerLayer > 0)
                        for (int layer = 0; layer < stacks; layer++)
                            effects.Add(new EnergyEffect(kv.Key, energyGainPerLayer, EnergyEffect.CategoryBuffTickGain)
                            {
                                HitSeconds = BattleMetrics.LayerBeatSeconds(layer),
                            });
                    // 我方存活（含持有者）：治疗/理智逐层各弹一次+附着逐层声明
                    // （尸体不治疗——血量恒 0 铁律 docs/05 §5.4；理智恢复与治疗同拍结算）
                    if (BattleSimState.IsDead(unit)) continue;
                    // 治疗效率双乘区（2026-10-01 拍板「发起治疗者也应当乘治疗效率；自己治疗自己
                    // 不乘两次」——施法者=施加者芭芭拉〔若 +50% 效率则全环治疗 ×150%〕、受疗者=
                    // 各我方单位各自过效率；施奶自己=
                    // 同单位单次；ApplyHealEfficiency 单出口；基准 healPerLayer=施加者 % MaxHp 不变）
                    int healForTarget = EffectCompiler.ApplyHealEfficiency(attacker, unit, healPerLayer);
                    if (healForTarget > 0)
                        for (int layer = 0; layer < stacks; layer++)
                            effects.Add(new HealEffect(attackerId, kv.Key, healForTarget)
                            {
                                HitSeconds = BattleMetrics.LayerBeatSeconds(layer),
                            });
                    // 理智恢复逐层（2026-10-01 拍板②「+1 应当也是每层的效果」）：每层各一枚
                    // ——命令层按目标合并总值（BattleResolver 发射，防状态/命令漂移）
                    for (int layer = 0; layer < stacks; layer++)
                        effects.Add(new SanityEffect(kv.Key, Cfg.每拍理智恢复));
                    // 未选清沐和声时附着我方：逐层纯附着声明（Request=null），同进交错管道，敌方异元素
                    // 光环 tick 同拍可见可反应（挂水的我方被敌方冰棱 tick 冻结等）
                    if (attachAllies)
                        for (int layer = 0; layer < stacks; layer++)
                            effects.Add(new PendingAuraHit(attackerId, kv.Key, attacker, unit, ElementType.Hydro,
                                null, BattleMetrics.LayerBeatSeconds(layer)));
                }
            }
            return effects;
        }

        public override bool IsAtStackCap() => Level >= StackLimit(AppliedSource);

        /// <summary>叠层上限按施加者所选命座修正。</summary>
        private int StackLimit(Unit applier) => ConstellationRules.BuffValue(applier, Cfg,
            ConstellationRuleKind.AddBuffStackLimit, Cfg.baseStackLimit, add: true);
    }
}
