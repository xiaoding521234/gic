using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    internal sealed class ConstellationSelection
    {
        private readonly UnitName _unitName;
        private int _choice;

        internal Unit Target { get; }
        internal int Level { get; }
        internal IReadOnlyList<UnitConfig.ConstellationOption> Options { get; }
        internal bool RequiresChoice => Options.Count > 1;
        internal bool CanConfirm => Matches(Target) && (!RequiresChoice || _choice != 0);

        private ConstellationSelection(UnitName unitName, Unit target, int level,
            IReadOnlyList<UnitConfig.ConstellationOption> options)
        {
            _unitName = unitName;
            Target = target;
            Level = level;
            Options = options;
            if (options.Count == 1) _choice = (int)options[0].skill.data.skillID;
        }

        internal static ConstellationSelection Create(UnitConfig.UnitData data, Unit target)
        {
            if (data == null || (target != null && target.RawData != data)) return null;
            var options = target == null ? data.GetConstellationOptions(0) : ConstellationRules.NextOptions(target);
            return options != null
                ? new ConstellationSelection(data.unitName, target, target != null ? target.ConstellationLevel + 1 : 0, options)
                : null;
        }

        internal bool Matches(Unit target) => Level == 0 ? target == null
            : target != null && target == Target && target.ConstellationLevel == Level - 1;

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

        internal bool TryBuildAction(Unit target, string playerId, out ActionData action,
            HandCardSource source = HandCardSource.Unspecified)
        {
            action = null;
            if (!Matches(target) || !CanConfirm) return false;
            string targetId = target != null ? target.GetUnitComponent<UnitIdentity>()?.UnitID : null;
            if (Level > 0 && string.IsNullOrEmpty(targetId)) return false;
            action = new ActionData
            {
                playerId = playerId,
                actionType = ActionType.DeployUnit,
                deployUnitName = (int)_unitName,
                targetUnitId = targetId,
                constellationChoice = _choice,
                constellationLevel = Level,
                deployCardSource = (int)source,
            };
            return true;
        }
    }
}
