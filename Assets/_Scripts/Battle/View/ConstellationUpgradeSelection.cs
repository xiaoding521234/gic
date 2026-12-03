using System;
using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    internal sealed class ConstellationUpgradeSelection
    {
        private readonly UnitName _unitName;
        private int _choice;

        internal Unit Target { get; }
        internal int NextLevel { get; }
        internal IReadOnlyList<UnitConfig.ConstellationOption> Options { get; }
        internal bool RequiresChoice => Options.Count != 0;
        internal bool CanConfirm => Matches(Target) && (!RequiresChoice || _choice != 0);

        private ConstellationUpgradeSelection(UnitName unitName, Unit target, int nextLevel,
            IReadOnlyList<UnitConfig.ConstellationOption> options = null)
        {
            _unitName = unitName;
            Target = target;
            NextLevel = nextLevel;
            Options = options ?? Array.Empty<UnitConfig.ConstellationOption>();
        }

        internal static ConstellationUpgradeSelection Create(UnitConfig.UnitData data, Unit target)
        {
            if (data == null || target == null || target.ConstellationLevel < 0
                || target.ConstellationLevel >= ConstellationApplier.MaxConstellation) return null;

            int next = target.ConstellationLevel + 1;
            if (!data.HasBranchConstellation)
                return new ConstellationUpgradeSelection(data.unitName, target, next);

            if (target.ConstellationChoices.Count != next - 1) return null;
            var options = data.GetConstellationOptions(next);
            return options != null ? new ConstellationUpgradeSelection(data.unitName, target, next, options) : null;
        }

        internal bool Matches(Unit target) => target != null && target == Target && target.ConstellationLevel == NextLevel - 1;

        internal bool TrySelect(int choice)
        {
            if (!Matches(Target)) return false;
            for (int i = 0; i < Options.Count; i++)
            {
                if ((int)Options[i].skill.data.skillID != choice) continue;
                _choice = choice;
                return true;
            }
            return false;
        }

        internal bool TryBuildAction(Unit target, string playerId, out ActionData action)
        {
            action = null;
            if (target != Target || !CanConfirm) return false;
            action = new ActionData
            {
                playerId = playerId,
                actionType = ActionType.DeployUnit,
                deployUnitName = (int)_unitName,
                constellationChoice = _choice,
            };
            return true;
        }
    }
}
