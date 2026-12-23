using System;
using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>每席位记录实际切入角色；旧角色的延奏由权威切换生成，客户端不能指定技能或施法者。</summary>
    internal sealed class CharacterSwitchSystem
    {
        private readonly SortedDictionary<string, string> _active = new(StringComparer.Ordinal);

        internal string ActiveFor(string playerId)
            => playerId != null && _active.TryGetValue(playerId, out var id) ? id : null;

        internal static bool CanSwitchTo(BattleSimState sim, string playerId, string unitId)
        {
            var unit = sim?.GetUnit(unitId);
            if (sim?.SwitchOutroEnabled != true || string.IsNullOrEmpty(playerId) || sim.IsPlayerEliminated(playerId)
                || !DirectMovementSystem.CanControl(unit, playerId) || unit.RawData?.unitType != UnitType.Character
                || unit.Dimension != BattleDimension.MainWorld) return false;
            return BattleHeuristics.TierOf(unit) is UnitTier.Companion or UnitTier.Archon;
        }

        internal bool TrySwitchTo(BattleSimState sim, ActionData input, out ActionData outro, out bool changedCharacter)
        {
            outro = null;
            changedCharacter = false;
            if (!CanSwitchTo(sim, input.playerId, input.targetUnitId)) return false;
            string previous = ActiveFor(input.playerId);
            bool same = previous == input.targetUnitId;
            // A stale repeat must not cast from a different character; with no active character it can reselect.
            if (same && !input.repeatSelection) return false;
            if (!same && input.repeatSelection && CanSwitchTo(sim, input.playerId, previous)) return false;

            if (!same)
            {
                changedCharacter = true;
                _active[input.playerId] = input.targetUnitId;
                sim.SkillInputs.Cancel(input.playerId);
            }
            if (!CanSwitchTo(sim, input.playerId, previous)) return true;

            var caster = sim.GetUnit(previous);
            for (int i = 0; i < caster.Skills.Count; i++)
            {
                if (caster.Skills[i]?.RawData?.skillType != SkillType.Enso) continue;
                outro = BuildOutro(input, previous, i, same);
                break;
            }
            return true;
        }

        private static ActionData BuildOutro(ActionData input, string previous, int skillIndex, bool same)
            => new ActionData
            {
                playerId = input.playerId,
                unitId = previous,
                targetUnitId = input.targetUnitId,
                actionType = ActionType.SwitchCharacter,
                skillIndex = skillIndex,
                repeatSelection = same,
                submitTick = input.submitTick,
                turnNumber = input.turnNumber,
            };

        internal void Release(string playerId, string unitId)
        {
            if (playerId != null && (unitId == null || ActiveFor(playerId) == unitId)) _active.Remove(playerId);
        }

        internal int FoldHash(int hash)
        {
            foreach (var pair in _active)
            {
                foreach (char c in pair.Key) hash = hash * 31 + c;
                hash = hash * 31 + 0;
                foreach (char c in pair.Value) hash = hash * 31 + c;
                hash = hash * 31 + 0;
            }
            return hash;
        }
    }
}
