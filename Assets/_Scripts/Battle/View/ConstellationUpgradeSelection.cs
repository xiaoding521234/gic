using GIC.Data;

namespace GIC.Battle
{
    internal sealed class ConstellationUpgradeSelection
    {
        private readonly UnitName _unitName;
        private int _choice;

        internal Unit Target { get; }
        internal int NextLevel { get; }
        internal SkillConfig.SkillData OptionA { get; }
        internal SkillConfig.SkillData OptionB { get; }
        internal bool RequiresChoice => OptionA != null;
        internal bool CanConfirm => Matches(Target) && (!RequiresChoice || _choice != 0);

        private ConstellationUpgradeSelection(UnitName unitName, Unit target, int nextLevel,
            SkillConfig.SkillData optionA = null, SkillConfig.SkillData optionB = null)
        {
            _unitName = unitName;
            Target = target;
            NextLevel = nextLevel;
            OptionA = optionA;
            OptionB = optionB;
        }

        internal static ConstellationUpgradeSelection Create(UnitConfig.UnitData data, Unit target)
        {
            if (data == null || target == null || target.ConstellationLevel < 0
                || target.ConstellationLevel >= ConstellationApplier.MaxConstellation) return null;

            int next = target.ConstellationLevel + 1;
            if (!data.HasBranchConstellation)
                return new ConstellationUpgradeSelection(data.unitName, target, next);

            if (next > data.constellationTiers.Count || target.ConstellationChoices.Count != next - 1) return null;
            var options = data.constellationTiers[next - 1]?.options;
            if (options == null || options.Length != 2) return null;
            var a = options[0]?.skill?.data;
            var b = options[1]?.skill?.data;
            if (a == null || b == null || a.skillID == SkillName.None || b.skillID == SkillName.None
                || a.skillID == b.skillID) return null;
            return new ConstellationUpgradeSelection(data.unitName, target, next, a, b);
        }

        internal bool Matches(Unit target) => target != null && target == Target && target.ConstellationLevel == NextLevel - 1;

        internal bool TrySelect(int choice)
        {
            if (!Matches(Target) || !RequiresChoice || (choice != (int)OptionA.skillID && choice != (int)OptionB.skillID))
                return false;
            _choice = choice;
            return true;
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
