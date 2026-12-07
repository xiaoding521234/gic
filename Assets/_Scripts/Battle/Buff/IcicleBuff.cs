using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Framework;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>常驻冰棱光环，倒下仍保留。叠层上限、伤害及碎裂阈值由 Buff 资产配置；
    /// 已选命座可增加每次施放的冰棱数量、扩大作用半径或强化碎裂治疗。</summary>
    public class IcicleBuff : BaseBuff
    {
        private IcicleBuffConfig Cfg => (IcicleBuffConfig)Config;

        public override BuffType Type => BuffType.Icicle;

        public override bool RemoveOnHolderDeath => Cfg.removeOnHolderDeath;

        public IcicleBuff(IcicleBuffConfig config, int initialStacks = 1)
        {
            Config = config;
            Level = Mathf.Max(1, initialStacks); // 层数（初始=ShardCount+命座召唤增补；上限=资产常驻值 4）
            RemainingSeconds = -1;                  // 永久（IsPermanent 标记——不计时，碎裂才消失）
        }

        /// <summary>在注册或叠层前，为本次新生成的冰棱应用施加者已选分支的增量。</summary>
        public void ApplyConstellationSummonBonus()
        {
            int bonus = ConstellationRules.BuffValue(AttackerOf(), Cfg, ConstellationRuleKind.AddBuffStacks, 0, add: true);
            Level += Mathf.Max(0, bonus);
        }

        /// <summary>同类重复施加：叠层（钳资产常驻上限）+刷新施加者（数值基准随之更新）。
        /// 溢出层（超上限吸收不了的召唤层）不再静默消失——BattleResolver ApplyBuff 分支按碎裂口径
        /// 逐枚弹治疗（2026-10-15 拍板「溢出的层数立刻破碎」；状态与命令均在应用点收口）</summary>
        public override void Merge(BaseBuff newer)
        {
            if (newer is IcicleBuff)
                source = newer.source;
            Level = Mathf.Min(Level + Mathf.Max(1, newer.Level), StackLimit());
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

            // 数值基准=施加者（自施放=凯亚自身；无施加者回落持有者）——AttackerOf/AttackerIdOf 单源
            var attacker = AttackerOf();
            string attackerId = AttackerIdOf(ownerId);

            // tick：**逐层各弹一次**（2026-10-01 拍板「2层相当于有两个此buff，应当各弹一次」——每层=
            // 独立 buff 实例；第 i 层时刻=i×BuffLayerStaggerSeconds 错峰避免同拍弹出，Host 状态恒即时
            // 结算、错峰纯表现层）。每层对半径内敌方 % 施加者攻冰伤（含尸体——鞭尸同 Burn/歌声之环
            // 先例）；选中削甲寒棱后，每层命中额外施加一次冰棱减防。
            // 碎裂不在此判定（复测拍板①「元能>50% 立刻触发」——移除后本效果拍末自然无 tick）
            int radius = ConstellationRules.BuffValue(attacker, Cfg, ConstellationRuleKind.AddAuraRadius, Cfg.AuraRadius, add: true);
            var hitBuff = ConstellationRules.TryBuffRule(attacker, Cfg, ConstellationRuleKind.BuffOnAuraHit, out var rule)
                ? rule.AppliedBuff : null;
            int layers = Mathf.Max(1, Level);

            foreach (var kv in Sim.SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit.GetUnitComponent<UnitIdentity>();
                if (identity == null || identity.Team == holderTeam) continue; // 只作用敌方
                long auraR = radius; // 欧氏平方（决策九十五 P3 统一资产 cm 制：作用半径资产迁 100cm 直比——不再 ×CellSizeCm）
                if (Sim.GetPosition(unit).SquaredEuclideanCmTo(holderPos) > auraR * auraR)
                    continue; // 出半径

                // 每层伤害=% 施加者攻——**只声明命中**（PendingAuraHit，拍时刻=layer×0.15）：效果拍
                // 交错管道统一结算（反应预判+消耗+每层附着=决策二十四终版；伤害走 DamagePipeline 全
                // 乘区——目标防御/易伤乘区对 tick 生效〔现场取证返修口径延续〕）。选中饮霜时，吸血随一切
                // DamageEffect 统一结算（ApplyEffects）——tick 命中也吸血=预期
                for (int layer = 0; layer < layers; layer++)
                {
                    effects.Add(new PendingAuraHit(attackerId, kv.Key, attacker, unit, ElementType.Cryo,
                        new DamageRequest
                        {
                            Attacker = attacker,
                            Target = unit,
                            Element = (int)ElementType.Cryo,
                            AttackPercent = Cfg.每拍伤害百分比,
                        }, BattleMetrics.LayerBeatSeconds(layer)));
                    if (hitBuff != null)
                        effects.Add(new ApplyBuffEffect(attackerId, kv.Key, (int)hitBuff.buffType, 1,
                            buffKey: hitBuff.name)
                        {
                            HitSeconds = BattleMetrics.LayerBeatSeconds(layer),
                        });
                }
            }

            // 元素×地形（决策七十六「凯亚的寒冰之棱同样影响」）：作用半径内全部**水面/沼泽格**→薄冰
            // （含无单位格；每 tick 维持——格已是薄冰自动跳过幂等；冰棱碎裂后已冻薄冰不回水=无寿命
            // 拍板③）。范围与伤害半径同源（上方欧氏判定同值 radius——格循环半径=cm÷100 桥，
            // 冰棱光环=1 格=100cm）
            var cm = Sim.GetPosCm(owner);
            var terrain = Sim.Map;
            var center = terrain.TerrainCellAtCm(cm.x, cm.y);
            int radiusCells = terrain.HasFineTerrain ? (radius + terrain.TerrainSizeCm - 1) / terrain.TerrainSizeCm
                : radius / CellMetrics.CellSizeCm;
            for (int dx = -radiusCells; dx <= radiusCells; dx++)
            for (int dy = -radiusCells; dy <= radiusCells; dy++)
            {
                int tx = center.x + dx, ty = center.y + dy;
                if (terrain.HasFineTerrain)
                {
                    long x = terrain.TerrainCenterCm(tx) - cm.x, z = terrain.TerrainCenterCm(ty) - cm.y;
                    if (x * x + z * z > (long)radius * radius) continue;
                }
                if (BattleMapData.IsWater(terrain.GetTerrain(tx, ty)))
                    effects.Add(new TerrainChangeEffect(new BattleCell(tx, ty), (int)TileType.ThinIce));
            }
            return effects;
        }

        /// <summary>当前叠层上限（常驻=资产基础叠层上限——2026-10-08 拍板不再依靠命座，
        /// 旧 C2/C3StackLimit 命座通道退役）</summary>
        private int StackLimit() => Cfg.基础叠层上限;

        /// <summary>已达叠层上限（AI 脑自身增益候选排除——重施加无增益不占行动）</summary>
        public override bool IsAtStackCap() => Level >= StackLimit();

        // ==================== 碎裂（2026-10-01 复测拍板：元能>50% 立刻触发，非回合末延迟） ====================

        /// <summary>元能结算后若严格超过阈值，移除所有冰棱并按枚治疗；倒下同样碎裂但不回血。</summary>
        public static bool TryShatter(BattleSimState sim, Unit holder, out int healPerShard, out Unit sourceUnit, out IcicleBuff buff)
        {
            healPerShard = 0;
            sourceUnit = null;
            buff = null;
            if (sim == null || holder == null) return false;
            buff = holder.Buffs.Find(b => b != null && b.Type == BuffType.Icicle) as IcicleBuff;
            if (buff == null) return false;
            if (buff.Config is not IcicleBuffConfig cfg) return false;

            var stats = holder.GetUnitComponent<UnitStats>();
            if (stats == null) return false;
            var energy = stats.GetStatStruct(StatType.Energy);
            if (energy.Max <= 0 || energy.Value <= energy.Max * cfg.碎裂元能阈值百分比 / 100f)
                return false; // 未过阈值（「超过50%」=严格大于）

            bool holderDead = BattleSimState.IsDead(holder); // 倒下同判（2026-10-15 拍板）——尸体可获能过阈即碎
            int layers = Mathf.Max(1, buff.Level);
            sourceUnit = buff.AttackerOf(); // 施加者优先、亡佚回落持有者（BaseBuff 单源）
            if (!holderDead)
            {
                healPerShard = ShatterHealPerShard(sourceUnit, holder, cfg);

                sim.ApplyHeal(holder, healPerShard * layers); // 状态=总值即时（Host 不做层间延迟——错峰纯表现层）
            }
            // 倒下：healPerShard=0 不治疗（血量恒 0 铁律）——调用方 healPerShard>0 门自动零治疗命令

            sim.RemoveBuff(holder, buff);
            GICLog.Info($"[IcicleBuff] {holder.GetUnitComponent<UnitIdentity>()?.UnitID} 寒冰之棱碎裂" +
                        $"（元能 {energy.Value}/{energy.Max} > {cfg.碎裂元能阈值百分比}%，{layers} 枚" +
                        $"{(holderDead ? "持有者倒下不治疗" : $"各治疗 {healPerShard}——合计 {healPerShard * layers}")}）");
            return true;
        }

        /// <summary>过阈碎裂与溢出碎裂使用同一治疗公式。</summary>
        internal static int ShatterHealPerShard(Unit source, Unit holder, IcicleBuffConfig config)
        {
            if (source == null) return 0;
            int attack = source.GetUnitComponent<UnitStats>()?.Attack ?? 0;
            int percent = ConstellationRules.BuffValue(source, config, ConstellationRuleKind.OverrideShatterHeal,
                config.碎裂治疗百分比, add: false);
            return EffectCompiler.ApplyHealEfficiency(source, holder, Mathf.FloorToInt(attack * percent / 100f));
        }
    }
}
