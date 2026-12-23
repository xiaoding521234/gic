using System;
using System.Collections.Generic;
using GIC.Framework;
using GIC.Data;
namespace GIC.Battle
{
    /// <summary>
    /// 技能行动执行器（正式技能链——ActionData.skillIndex 索引 unit.Skills（=UnitConfig.skills
    /// 顺序创建），BaseSkill.ResolveEffects 纯结算产出效应）。
    /// 单位指向型技能只对目标单位生效（不适用格子判定，docs/05 §5.3）；允许鞭尸。
    /// 目标校验读片前快照（瞬发效应按片初状态结算）。
    /// 时轮（B-S1）：通过全部门槛的施放各产一条 SkillCast 命令（castsOut，段内最前发射——
    /// 客户端时轮演出起点；元能不足/不可施放=行动落空，不产施放事件）。
    /// 目标失效口径（docs/18 决策十四）：门槛过后目标在结算时已亡
    /// （同时制必然场景——选择时有效、执行时死亡）=行动已使用——体力元能照扣、SkillCast 照播；
    /// 与「门槛不足=落空不扣」为并行口径（不足=未获执行权；失效=已执行无效果）。
    /// </summary>
    public static class SkillExecutor
    {
        internal enum Readiness { Ready, Unavailable, Cooldown, MissingResources }

        /// <summary>只检查门槛，不扣费。僵直独立于就绪条件：可以确认意图，但不能实际施放。</summary>
        internal static Readiness CheckReadiness(BattleSimState sim, ActionData action, Unit caster,
            out BaseSkill skill, out SkillCostEntry missing, ResourceGate.Reservations payments = null)
        {
            missing = null;
            skill = GetSkill(caster, action.skillIndex);
            if (skill?.RawData == null) return Readiness.Unavailable;
            bool usable = action.actionType == ActionType.SwitchCharacter ? IsTriggeredOutro(sim, action, skill.RawData)
                : CanUseSkills(caster) && (!sim.CombatRevisionEnabled || IsActiveCast(skill.RawData.skillType, sim.SwitchOutroEnabled));
            if (!usable || !skill.CanCast(caster))
                return Readiness.Unavailable;
            if (sim.IsSkillOnCooldown(action.unitId, skill.RawData.skillType)) return Readiness.Cooldown;
            var costs = EffectiveCosts(sim, action, skill.RawData);
            bool payable = payments != null
                ? payments.TryReserve(sim, caster, action.playerId, costs, out missing)
                : ResourceGate.HasAll(sim, caster, action.playerId, costs, out missing);
            return payable ? Readiness.Ready : Readiness.MissingResources;
        }

        internal static bool IsActiveSlot(Unit caster, int slot, bool switchOutroEnabled = true)
            => GetSkill(caster, slot)?.RawData is SkillConfig.SkillData data && IsActiveCast(data.skillType, switchOutroEnabled);

        internal static bool HasSelectableTarget(BattleSimState sim, ActionData action, Unit caster, TeamType casterTeam)
        {
            var data = GetSkill(caster, action.skillIndex)?.RawData;
            if (data == null || !data.IsUnitTargeted()) return true;
            var target = sim.GetUnit(action.targetUnitId);
            var identity = target?.GetUnitComponent<UnitIdentity>();
            return identity != null && data.AllowsUnitTarget(casterTeam, identity.Team, BattleSimState.IsDead(target),
                !target.IsSoul && target.Dimension == BattleDimension.MainWorld)
                && (data.skillType != SkillType.Contract || sim.IsUnitVisibleTo(casterTeam, target));
        }

        internal static bool CanUseSkills(Unit caster)
            => caster?.GetUnitComponent<UnitStatus>()?.CanUseSkills == true;

        private static bool IsActiveCast(SkillType type, bool switchOutroEnabled)
            => type != SkillType.Move && (type.IsActive() || (!switchOutroEnabled && type == SkillType.Enso));

        private static bool IsTriggeredOutro(BattleSimState sim, ActionData action, SkillConfig.SkillData data)
            => sim.SwitchOutroEnabled && action.actionType == ActionType.SwitchCharacter && data?.skillType == SkillType.Enso
                && (action.unitId == action.targetUnitId) == action.repeatSelection
                && sim.CharacterSwitch.ActiveFor(action.playerId) == action.targetUnitId
                && CharacterSwitchSystem.CanSwitchTo(sim, action.playerId, action.unitId)
                && CharacterSwitchSystem.CanSwitchTo(sim, action.playerId, action.targetUnitId);

        public static List<BattleEffect> Resolve(BattleSimState sim, ActionData action, BattleSnapshot sliceSnapshot,
            List<BattleCommand> castsOut = null)
        {
            var effects = new List<BattleEffect>();

            var attacker = sim.GetUnit(action.unitId);
            if (attacker == null) return effects;
            bool outro = IsTriggeredOutro(sim, action, GetSkill(attacker, action.skillIndex)?.RawData);
            if (BattleSimState.IsDead(attacker) || (!outro && !BattleSimState.CanAct(attacker))) return effects;
            if (!outro && sim.IsCastLocked(action.unitId)) return effects;

            var payments = sim.CombatRevisionEnabled ? sim.ReserveCompilePayments() ?? new ResourceGate.Reservations() : null;
            var readiness = CheckReadiness(sim, action, attacker, out var skill, out var missing, payments);
            if (readiness == Readiness.Unavailable)
            {
                if (skill == null)
                    GICLog.Warn($"[SkillExecutor] 单位 {action.unitId} 无技能索引 {action.skillIndex}，行动落空");
                else
                    GICLog.Info($"[SkillExecutor] 单位 {action.unitId} 技能 {skill.RawData?.skillID} 不可施放，行动落空");
                return effects;
            }

            // 攻击冷却 gate（决策九十五 P3，蓝图 §4.3：战技〔Normal 型〕3 秒/爆发〔Burst 型〕6 秒——
            // 即时制攻击节流主闸；延奏/契约/势力/移动/命座无 CD。CD 未就绪=行动落空不扣资源不播施放
            //（与「消耗不足=落空不扣」同口径——CD 属门槛维度；目标失效口径不受影响）
            if (readiness == Readiness.Cooldown)
            {
                GICLog.Info($"[SkillExecutor] 单位 {action.unitId} 技能 {skill.RawData?.skillID} 冷却中，行动落空");
                return effects;
            }

            // ==================== 消耗段（统一消耗模型）====================
            // 消耗单源=SkillData.costs（docs/30）：先全查后全扣（多 cost 防「扣了体力才发现苹果不够」
            // ——任一不足=行动落空且不登记任何消耗）；**costs 空=免费技能**（无消耗语义，数据即事实）
            if (readiness == Readiness.MissingResources)
            {
                string missingDesc = missing.kind == CostKind.Item
                    ? missing.item.ToString()
                    : missing.kind == CostKind.AnyItem
                        ? $"任意{missing.subType}"
                        : missing.kind.ToString();
                GICLog.Info($"[SkillExecutor] 单位 {action.unitId} 技能 {skill.RawData?.skillID} 消耗不足" +
                            $"（{missingDesc}×{missing.amount}），行动落空");
                return effects;
            }
            var effectiveCosts = EffectiveCosts(sim, action, skill.RawData);
            if (payments == null)
                ResourceGate.ChargeAll(sim, attacker, action.playerId, effectiveCosts, effects);
            else if (sim.CompilePayments == null)
                payments.PrependTo(effects);
            if (!outro) sim.CancelHarvestChannel(action.unitId);
            var casterState = SkillHitResolver.FindUnitState(sliceSnapshot, action.unitId);
            int castRate = BattleMetrics.ReleaseSpeedPerMille(casterState?.attackSpeed ?? 0);
            float castSeconds = skill.RawData.timeline?.totalTime ?? 0f;
            if (!outro && sim.DirectControlsEnabled && skill.RawData.skillType != SkillType.Move && castSeconds > 0f)
            {
                // 前摇到后摇是同一个结算锁；飞行中的弹道不延长它，方向输入保留到恢复。
                sim.BeginCastLock(attacker, action.unitId, BattleMetrics.ReleaseTimelineTicks(castSeconds, castRate));
                var stop = RTSMovementSystem.StopPath(sim, attacker, action.unitId);
                if (stop != null) castsOut?.Add(stop);
            }
            // CD 消耗（门槛全过后与资源扣减同拍——按技能资产写就绪 tick）
            sim.ConsumeSkillCooldown(action.unitId, skill.RawData.skillType, skill.RawData);
            // AI 施放节流记账（P5-D）：全 gate 通过=实际出招——三脑候选域按「单位×技能槽」判节流
            attacker.RecordSkillCast(action.skillIndex, sim.CurrentTick);

            effects.AddRange(skill.ResolveEffects(sim, action, sliceSnapshot));
            EffectCompiler.LegacyLineReveal reveal = null;
            int revealIndex = effects.FindIndex(effect => effect is EffectCompiler.LegacyLineReveal);
            if (revealIndex >= 0)
            {
                reveal = (EffectCompiler.LegacyLineReveal)effects[revealIndex];
                effects.RemoveAt(revealIndex); // 已更新探索账本；这里只带出表现事实。
            }

            // 时轮施放事件（B-S1）：施放者片初位置=发射格/朝向参考（sliceIndex/indexInSlice 由发射出口回填）；
            // 技能元素随命令下发（箭雨染色单源——丘丘人借凯亚霜袭=冰色箭雨非施法者物理灰）。
            // P3（蓝图 §4.1/§4.3）：瞄准千分向量+CD 剩余+释放速度千分随命令下发（P4 HUD 消费）
            if (castsOut != null)
            {
                var aim = SkillHitResolver.AimVectorOf(sim, action, sliceSnapshot);
                int cdTicks = sim.SkillCdRemainTicks(action.unitId, skill.RawData.skillType);
                var cast = BattleCommand.SkillCast(action.unitId, 0, 0,
                    (int)skill.RawData.skillID, (int)action.direction,
                    casterState != null ? casterState.position : BattleCell.zero,
                    (int)SkillHitResolver.ResolveProjectileElement(sim, action),
                    aim.x, aim.y, cdTicks, castRate,
                    casterState?.PosXCm() ?? 0, casterState?.PosZCm() ?? 0);
                cast.tickJudgment = effects.Exists(effect => effect is TickSkillResolver.Request) ? 1 : 0;
                if (skill.RawData.skillType == SkillType.Enso && effects.Exists(effect => effect is EnergyEffect energy
                    && energy.Category == EnergyEffect.CategoryEnsoGain && energy.TargetUnitId == action.targetUnitId))
                    cast.targetUnitId = action.targetUnitId;
                if (reveal != null)
                {
                    cast.path = reveal.Cells;
                    cast.visibilityScope = (int)reveal.Team;
                    cast.launchMs = reveal.DelayMs;
                }
                castsOut.Add(cast);
            }

            return effects;
        }

        /// <summary>skillIndex = unit.Skills 数组索引（InitSkills 按 UnitConfig.skills 顺序创建，HUD 同源映射）</summary>
        private static List<SkillCostEntry> EffectiveCosts(BattleSimState sim, ActionData action, SkillConfig.SkillData data)
        {
            var result = data?.costs == null ? new List<SkillCostEntry>() : new List<SkillCostEntry>(data.costs);
            if (!sim.SwitchOutroEnabled || action?.actionType != ActionType.SwitchCharacter || data?.skillType != SkillType.Enso)
                return result;
            const int staminaCost = 5;
            for (int i = result.Count - 1; i >= 0; i--)
                if (result[i] != null && (result[i].kind == CostKind.Stamina
                    || (result[i].kind == CostKind.Item && result[i].item == ItemName.Stamina))) result.RemoveAt(i);
            result.Add(new SkillCostEntry { kind = CostKind.Stamina, amount = staminaCost });
            return result;
        }

        private static BaseSkill GetSkill(Unit unit, int skillIndex)
        {
            if (unit == null || skillIndex < 0 || skillIndex >= unit.Skills.Count) return null;
            return unit.Skills[skillIndex];
        }
    }
}
