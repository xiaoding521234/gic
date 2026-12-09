using System;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>
    /// 卡牌建筑施工系统（M2）：建筑部署即以 50% 基础上限入场，按绝对 start/finishTick 推进十个
    /// 生命档位。施工建筑仍可受击和被毁，但是否可产效、售货或作为部署锚由 IsUnderConstruction 统一门控。
    /// 本系统不写表现命令；Host 与客户端同构推进，快照和 desync hash 携带完整施工真值。
    /// </summary>
    public sealed class BuildingConstructionSystem
    {
        public const int ConstructionSteps = 10;

        private readonly BattleSimState _sim;

        public BuildingConstructionSystem(BattleSimState sim)
        {
            _sim = sim;
        }

        /// <summary>初始化一张卡牌部署的建筑。开局核心、技能召唤等未经过本入口的建筑保持完工状态。</summary>
        internal static void Begin(Unit unit, int startTick)
        {
            if (unit?.RawData == null || unit.RawData.unitType != UnitType.Building) return;
            int baseHp = Math.Max(1, unit.RawData.GetEffectiveHP());
            int durationTicks = Math.Max(1,
                unit.RawData.GetEffectiveConstructionSeconds() * BattleMetrics.TicksPerSecond);
            unit.IsUnderConstruction = true;
            unit.ConstructionStartTick = startTick;
            unit.ConstructionFinishTick = startTick + durationTicks;
            unit.ConstructionBaseHp = baseHp;
            unit.ConstructionStep = 0;
            unit.PeriodicSummonAnchorTick = startTick;
            unit.GetUnitComponent<UnitStats>()?.SetCapacityValue(StatType.HP, MaxHpAtStep(baseHp, 0));
        }

        /// <summary>逐 tick 推进全部仍在施工且存活的建筑。只处理新到达的档位，重复调用天然幂等。</summary>
        public void AdvanceTick()
        {
            if (_sim == null) return;
            foreach (var kv in _sim.SortedUnits())
                Advance(kv.Value, _sim.CurrentTick);
        }

        /// <summary>推进单个建筑到指定绝对 tick；编辑器回归可用同一入口验证跳 tick 与重复调用。</summary>
        internal static void Advance(Unit unit, int currentTick)
        {
            if (unit == null || !unit.IsUnderConstruction || BattleSimState.IsDead(unit)) return;
            int targetStep = StepAt(unit.ConstructionStartTick, unit.ConstructionFinishTick, currentTick);
            if (targetStep <= unit.ConstructionStep) return;
            var stats = unit.GetUnitComponent<UnitStats>();
            if (stats == null) return;

            var hp = stats.GetStatStruct(StatType.HP);
            int targetMaxHp = MaxHpAtStep(unit.ConstructionBaseHp, targetStep);
            int increase = targetMaxHp - hp.Max;
            if (increase > 0)
            {
                // 先抬上限，再增加等量当前生命。即使跨越多档，也只补到本 tick 的目标上限一次。
                hp.SetMax(targetMaxHp);
                hp.Add(increase);
            }
            else
            {
                hp.SetMax(targetMaxHp);
            }
            stats.SetStatStruct(StatType.HP, hp);
            unit.ConstructionStep = targetStep;
            if (targetStep >= ConstructionSteps)
                unit.IsUnderConstruction = false;
        }

        /// <summary>按已经过的工期比例计算应到达的档位；finishTick 当拍必定为第 10 档。</summary>
        internal static int StepAt(int startTick, int finishTick, int currentTick)
        {
            int duration = finishTick - startTick;
            if (duration <= 0) return ConstructionSteps;
            long elapsed = Math.Max(0, currentTick - startTick);
            return (int)Math.Min(ConstructionSteps, elapsed * ConstructionSteps / duration);
        }

        /// <summary>第 0~9 档目标上限为基础生命的 50%+5%×档位，第 10 档显式回到基础生命 100%。
        /// 使用目标值而非反复乘当前上限，避免整数舍入累积和重复治疗。</summary>
        internal static int MaxHpAtStep(int baseHp, int step)
        {
            if (baseHp <= 0) return 0;
            if (step >= ConstructionSteps) return baseHp;
            step = Math.Max(0, step);
            int percent = 50 + step * 5;
            return Math.Max(1, (int)((long)baseHp * percent / 100));
        }
    }
}
