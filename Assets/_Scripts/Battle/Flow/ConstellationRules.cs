using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>只读命座补丁；用同一个入口解析单位实况与 HUD 快照，不重复执行一次性授予。</summary>
    internal static class ConstellationRules
    {
        internal readonly struct Rule
        {
            internal readonly SkillConfig.SkillData Source;
            internal readonly ConstellationRuleConfig Config;

            internal Rule(SkillConfig.SkillData source, ConstellationRuleConfig config)
            {
                Source = source;
                Config = config;
            }

            internal int Value(int fallback = 0) => Source.GetInt(Config.valueKey, fallback);
            internal int Radius => Source.GetInt(Config.radiusKey);
            internal int Interval => Source.GetInt(Config.intervalKey);
            internal BuffConfig AppliedBuff => BuffConfig.ByKey(Config.appliedBuffKey);
        }

        internal static IEnumerable<Rule> Of(Unit unit, ConstellationRuleKind kind)
            => Of(unit?.RawData, unit?.ConstellationLevel ?? 0, unit?.ConstellationChoices, kind);

        private static IEnumerable<Rule> Of(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            ConstellationRuleKind kind)
        {
            if (unit == null || level <= 0) yield break;
            if (unit.HasBranchConstellation)
            {
                if (choices == null) yield break;
                for (int i = 0; i < choices.Count && i < level; i++)
                {
                    var data = unit.GetConstellationOption(i + 1, choices[i])?.skill?.data;
                    if (data?.constellationRules == null) continue;
                    foreach (var rule in data.constellationRules)
                        if (rule != null && rule.kind == kind && rule.minConstellation <= level)
                            yield return new Rule(data, rule);
                }
                yield break;
            }

            if (unit.skills == null) yield break;
            foreach (var talent in unit.skills)
            {
                var data = talent?.data;
                if (data == null || data.skillType != SkillType.Talent || data.constellationRules == null) continue;
                foreach (var rule in data.constellationRules)
                    if (rule != null && rule.kind == kind && rule.minConstellation <= level)
                        yield return new Rule(data, rule);
            }
        }

        internal static bool TrySkillRule(Unit unit, SkillConfig.SkillData skill, ConstellationRuleKind kind,
            out Rule result, SkillParamKey param = SkillParamKey.None)
        {
            if (skill != null && unit != null && unit.ConstellationLevel > 0)
                foreach (var rule in Of(unit, kind))
                    if (rule.Config.skill != null && rule.Config.skill.data == skill
                        && (param == SkillParamKey.None || rule.Config.valueKey == param))
                    {
                        result = rule;
                        return true;
                    }
            result = default;
            return false;
        }

        internal static int BuffValue(Unit unit, BuffConfig buff, ConstellationRuleKind kind, int value, bool add)
            => BuffValue(unit?.RawData, unit?.ConstellationLevel ?? 0, unit?.ConstellationChoices, buff, kind, value, add);

        internal static int BuffValue(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            BuffConfig buff, ConstellationRuleKind kind, int value, bool add)
        {
            if (buff == null || level <= 0) return value;
            foreach (var rule in Of(unit, level, choices, kind))
            {
                if (rule.Config.buff != buff) continue;
                if (!add) return rule.Value(value);
                value += rule.Value();
            }
            return value;
        }

        internal static bool TryBuffRule(Unit unit, BuffConfig buff, ConstellationRuleKind kind, out Rule result)
        {
            if (buff != null && unit != null && unit.ConstellationLevel > 0)
                foreach (var rule in Of(unit, kind))
                    if (rule.Config.buff == buff)
                    {
                        result = rule;
                        return true;
                    }
            result = default;
            return false;
        }
    }
}
