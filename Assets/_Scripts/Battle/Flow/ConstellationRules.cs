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

        /// <summary>战斗界面、AI 和权威结算共用的升命入口；已选等级与稳定 ID 必须逐级对齐。</summary>
        internal static IReadOnlyList<UnitConfig.ConstellationOption> NextOptions(Unit unit)
        {
            if (unit?.RawData == null) return null;
            int level = unit.ConstellationLevel;
            if (level < 0 || level >= UnitConfig.MaxConstellation || unit.ConstellationChoices.Count != level + 1)
                return null;
            for (int i = 0; i <= level; i++)
            {
                var options = unit.RawData.GetConstellationOptions(i);
                int id = unit.ConstellationChoices[i];
                if (id == 0 && i == level) continue; // 当前等级已提升但命座卡仍待玩家选择。
                if (!TryResolveChoice(options, id, out var selected) || (id == 0 && selected != null)) return null;
            }
            return unit.RawData.GetConstellationOptions(level + 1);
        }

        /// <summary>没卡只接受空选择；一张时可省略选择；多张时必须提交本级卡片的 ID。</summary>
        internal static bool TryResolveChoice(IReadOnlyList<UnitConfig.ConstellationOption> options, int requested,
            out UnitConfig.ConstellationOption selected)
        {
            selected = null;
            if (options == null) return false;
            if (requested == 0)
            {
                if (options.Count == 1) selected = options[0];
                return options.Count <= 1;
            }
            foreach (var option in options)
                if ((int)option.skill.data.skillID == requested)
                {
                    selected = option;
                    return true;
                }
            return false;
        }

        /// <summary>AI 和无交互的脚本召唤使用确定性的分支偏好。</summary>
        internal static UnitConfig.ConstellationOption PreferredOption(IReadOnlyList<UnitConfig.ConstellationOption> options)
        {
            if (options == null || options.Count == 0) return null;
            var best = options[0];
            for (int i = 1; i < options.Count; i++)
            {
                var option = options[i];
                if (option.aiScore > best.aiScore || (option.aiScore == best.aiScore
                    && option.skill.data.skillID < best.skill.data.skillID)) best = option;
            }
            return best;
        }

        internal static IEnumerable<SkillConfig.SkillData> Selected(UnitConfig.UnitData unit, int level,
            IReadOnlyList<int> choices)
        {
            if (unit?.HasConstellation != true || choices == null || level < 0 || level > UnitConfig.MaxConstellation
                || choices.Count != level + 1) yield break;
            for (int i = 0; i <= level; i++)
            {
                if (choices[i] == 0) continue;
                var skill = unit.GetConstellationOption(i, choices[i])?.skill.data;
                if (skill != null) yield return skill;
            }
        }

        private static IEnumerable<Rule> Of(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            ConstellationRuleKind kind)
        {
            foreach (var data in Selected(unit, level, choices))
            {
                if (data.constellationRules == null) continue;
                foreach (var rule in data.constellationRules)
                    if (rule != null && rule.kind == kind)
                        yield return new Rule(data, rule);
            }
        }

        internal static int SkillValue(Unit unit, SkillConfig.SkillData skill, SkillParamKey key, int fallback = 0)
            => SkillValue(unit?.RawData, unit?.ConstellationLevel ?? 0, unit?.ConstellationChoices, skill, key, fallback);

        internal static int SkillValue(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            SkillConfig.SkillData skill, SkillParamKey key, int fallback = 0)
        {
            if (key == SkillParamKey.None || skill == null) return fallback;
            var original = skill.GetInt(key, fallback);
            return TrySkillRule(unit, level, choices, skill, ConstellationRuleKind.OverrideSkillParam, out var rule, key)
                ? rule.Value(original) : original;
        }

        internal static bool TrySkillRule(Unit unit, SkillConfig.SkillData skill, ConstellationRuleKind kind,
            out Rule result)
            => TrySkillRule(unit?.RawData, unit?.ConstellationLevel ?? 0, unit?.ConstellationChoices, skill, kind, out result);

        private static bool TrySkillRule(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            SkillConfig.SkillData skill, ConstellationRuleKind kind, out Rule result, SkillParamKey param = SkillParamKey.None)
        {
            if (skill != null && unit != null)
                foreach (var rule in Of(unit, level, choices, kind))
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

        internal static int AuraRadius(Unit applier, BuffConfig buff)
            => AuraRadius(applier?.RawData, applier?.ConstellationLevel ?? 0, applier?.ConstellationChoices, buff);

        internal static int AuraRadius(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices, BuffConfig buff)
            => BuffValue(unit, level, choices, buff, ConstellationRuleKind.AddAuraRadius, buff?.AuraRadius ?? 0, add: true);

        internal static int IcicleSummonBonus(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices, BuffConfig buff)
            => System.Math.Max(0, BuffValue(unit, level, choices, buff, ConstellationRuleKind.AddBuffStacks, 0, add: true));

        internal static int BuffValue(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            BuffConfig buff, ConstellationRuleKind kind, int value, bool add)
        {
            if (buff == null) return value;
            foreach (var rule in Of(unit, level, choices, kind))
            {
                if (rule.Config.buff != buff) continue;
                if (!add) return rule.Value(value);
                value += rule.Value();
            }
            return value;
        }

        internal static bool TryBuffRule(Unit unit, BuffConfig buff, ConstellationRuleKind kind, out Rule result)
            => TryBuffRule(unit?.RawData, unit?.ConstellationLevel ?? 0, unit?.ConstellationChoices, buff, kind, out result);

        internal static bool TryBuffRule(UnitConfig.UnitData unit, int level, IReadOnlyList<int> choices,
            BuffConfig buff, ConstellationRuleKind kind, out Rule result)
        {
            if (buff != null && unit != null)
                foreach (var rule in Of(unit, level, choices, kind))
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
