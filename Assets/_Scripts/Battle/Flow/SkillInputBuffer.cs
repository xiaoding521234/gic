using System;
using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>每个玩家只缓存一条已确认的技能。收输入不结算，恢复首拍取出后走正式技能管线。</summary>
    internal sealed class SkillInputBuffer
    {
        private readonly SortedDictionary<string, Pending> _pending = new(StringComparer.Ordinal);

        private sealed class Pending
        {
            internal readonly ActionData Intent;
            internal readonly int ReadyTick;
            internal readonly SkillName Skill;

            internal Pending(ActionData intent, int readyTick, SkillName skill)
            {
                Intent = intent.Copy();
                ReadyTick = readyTick;
                Skill = skill;
            }
        }

        internal bool HasPending => _pending.Count != 0;

        internal int? SlotFor(string playerId, string unitId)
            => playerId != null && _pending.TryGetValue(playerId, out var entry) && entry.Intent.unitId == unitId
                ? entry.Intent.skillIndex : (int?)null;

        internal static bool IsConfirmation(ActionData action) => action.actionType == ActionType.Skill && action.bufferSkill;

        internal void Confirm(BattleSimState sim, ActionData intent)
        {
            var caster = sim.GetUnit(intent.unitId);
            if (!CanKeep(caster, intent.playerId)
                || SkillExecutor.CheckReadiness(sim, intent, caster, out var skill, out _) != SkillExecutor.Readiness.Ready
                || skill.RawData.skillType == SkillType.Move || !skill.RawData.skillType.IsActive()) return;

            _pending[intent.playerId] = new Pending(intent, sim.CurrentTick + sim.CastLockRemaining(intent.unitId),
                skill.RawData.skillID);
        }

        internal ActionData TakeReady(BattleSimState sim, string playerId)
        {
            if (!_pending.TryGetValue(playerId, out var entry)) return null;
            var intent = entry.Intent;
            var caster = sim.GetUnit(intent.unitId);
            if (!CanKeep(caster, playerId))
            {
                _pending.Remove(playerId);
                return null;
            }
            if (sim.CurrentTick < entry.ReadyTick) return null;

            // 只尝试一次。技能槽变更、竞争施放、冷却或消耗不足均不能顺延到后来。
            _pending.Remove(playerId);
            return !sim.IsCastLocked(intent.unitId)
                && SkillExecutor.CheckReadiness(sim, intent, caster, out var skill, out _) == SkillExecutor.Readiness.Ready
                && skill.RawData.skillID == entry.Skill ? intent : null;
        }

        private static bool CanKeep(Unit caster, string playerId)
            => DirectMovementSystem.CanControl(caster, playerId) && SkillExecutor.CanUseSkills(caster);

        internal void Cancel(string playerId, string unitId = null)
        {
            if (playerId != null && (unitId == null || SlotFor(playerId, unitId).HasValue)) _pending.Remove(playerId);
        }

        internal void Clear() => _pending.Clear();

        internal int FoldHash(int hash)
        {
            if (!HasPending) return hash;
            hash = hash * 31 + _pending.Count;
            foreach (var entry in _pending.Values)
            {
                var intent = entry.Intent;
                hash = FoldText(hash, intent.playerId);
                hash = FoldText(hash, intent.unitId);
                hash = hash * 31 + entry.ReadyTick;
                hash = hash * 31 + (int)entry.Skill;
                hash = hash * 31 + intent.skillIndex;
                hash = hash * 31 + (intent.isPlayerDirectControl ? 1 : 0);
                hash = hash * 31 + (int)intent.direction;
                hash = hash * 31 + intent.aimX;
                hash = hash * 31 + intent.aimZ;
                hash = hash * 31 + intent.targetCell.x;
                hash = hash * 31 + intent.targetCell.y;
                hash = FoldText(hash, intent.targetUnitId);
            }
            return hash;
        }

        private static int FoldText(int hash, string value)
        {
            hash = hash * 31 + (value?.Length ?? 0);
            if (value != null)
                foreach (char c in value) hash = hash * 31 + c;
            return hash;
        }
    }
}
