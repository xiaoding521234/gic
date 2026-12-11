using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>发布前校验配置与实际结算入口的契约；不在战斗逻辑拍中运行。</summary>
    internal static class CharacterKitValidation
    {
        internal static List<string> Check(UnitConfig units, ItemConfig items, IEnumerable<BuffConfig> buffAssets)
        {
            var errors = new List<string>();
            if (units?.unitDataList == null || items?.itemDataList == null)
            {
                errors.Add("UnitConfig / ItemConfig catalog missing.");
                return errors;
            }
            var buffs = new Dictionary<string, BuffConfig>(StringComparer.Ordinal);
            var relatedKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var buff in buffAssets ?? Enumerable.Empty<BuffConfig>())
            {
                if (buff == null || string.IsNullOrEmpty(buff.name) || !buffs.TryAdd(buff.name, buff))
                    errors.Add($"Buff catalog: missing or duplicate key {buff?.name}.");
                else
                {
                    // 燃烧、冻结是系统反应，不需要技能关联面板入口。
                    bool linked = !string.IsNullOrWhiteSpace(buff.关联名);
                    if (!ValidBuff(buff) || (linked ? !relatedKeys.Add(buff.关联名)
                            : buff.buffType is not (BuffType.Burn or BuffType.Freeze)))
                        errors.Add($"Buff {buff.name}: invalid family, lifecycle values or related name.");
                }
            }
            var itemIds = new HashSet<ItemName>();
            foreach (var item in items.itemDataList)
                if (item == null || !Enum.IsDefined(typeof(ItemName), item.itemID) || !itemIds.Add(item.itemID))
                    errors.Add($"ItemConfig: missing, unknown or duplicate item ID {item?.itemID}.");

            var unitIds = new HashSet<UnitName>();
            var branchIds = new HashSet<SkillName>();
            var skillIds = new Dictionary<SkillName, SkillConfig>();
            foreach (var unit in units.unitDataList)
            {
                if (unit == null || !Enum.IsDefined(typeof(UnitName), unit.unitName) || !unitIds.Add(unit.unitName))
                {
                    errors.Add($"UnitConfig: missing entry or duplicate unit ID {unit?.unitName}.");
                    continue;
                }
                var bound = new HashSet<SkillName>();
                var slotTypes = new HashSet<SkillType>();
                foreach (var skill in unit.skills ?? Enumerable.Empty<SkillConfig>())
                {
                    if (skill == null || skill.data == null || !IsSkillId(skill.data.skillID) || skill.data.skillType == SkillType.Talent
                        || !Enum.IsDefined(typeof(SkillType), skill.data.skillType))
                        errors.Add($"{unit.unitName}: invalid active skill binding ({skill?.name}).");
                    else if (!bound.Add(skill.data.skillID)) errors.Add($"{unit.unitName}: repeated skill binding {skill.data.skillID}.");
                    else RegisterSkill(skill);

                    if (unit.HasConstellation && skill != null && skill.data != null)
                    {
                        if (!slotTypes.Add(skill.data.skillType)) errors.Add($"{unit.unitName}: repeated {skill.data.skillType} slot.");
                        CheckSkill(skill.data, false, $"{unit.unitName}/{skill.name}", buffs, items, errors);
                    }
                }

                if ((unit.constellationTiers?.Count ?? 0) == 0) continue;
                if (!unit.HasConstellation)
                {
                    errors.Add($"{unit.unitName}: a branched kit requires a 3+ star character and tiers C0 through C3.");
                    continue;
                }
                var exclusive = new Dictionary<(ConstellationRuleKind, string, SkillParamKey), int>();
                for (int tier = 0; tier <= UnitConfig.MaxConstellation; tier++)
                {
                    var options = unit.GetConstellationOptions(tier);
                    if (options == null)
                    {
                        errors.Add($"{unit.unitName} C{tier}: invalid options (count, Talent reference or ID).");
                        continue;
                    }
                    foreach (var option in options)
                    {
                        var data = option.skill.data;
                        var path = $"{unit.unitName} C{tier}/{option.skill.name}";
                        if (!IsSkillId(data.skillID) || !branchIds.Add(data.skillID))
                            errors.Add($"{path}: Talent ID is missing, unknown or already used by another option: {data.skillID}.");
                        RegisterSkill(option.skill);
                        CheckSkill(data, true, path, buffs, items, errors);
                        foreach (var atom in data.effects ?? Enumerable.Empty<SkillEffectConfig>())
                            if (atom != null) CheckDeployAtom(atom, data, tier, path, items, errors);

                        var local = new HashSet<(ConstellationRuleKind, string, SkillParamKey)>();
                        foreach (var rule in data.constellationRules ?? Enumerable.Empty<ConstellationRuleConfig>())
                        {
                            string issue = RuleIssue(unit, data, rule, buffs);
                            if (issue != null) { errors.Add($"{path} / {rule?.kind}: {issue}"); continue; }
                            var key = RuleKey(rule);
                            if (Composes(rule.kind)) continue;
                            if (!local.Add(key) || (exclusive.TryGetValue(key, out int earlier) && earlier != tier))
                                errors.Add($"{path}: conflicting {rule.kind} ({key.Item2}, {key.Item3}) in concurrently selectable rules.");
                            else exclusive[key] = tier;
                        }
                    }
                }
            }
            return errors;

            void RegisterSkill(SkillConfig config)
            {
                var id = config.data.skillID;
                if (skillIds.TryGetValue(id, out var previous) && previous != config)
                    errors.Add($"Skill ID {id}: both {previous.name} and {config.name} use the same ID.");
                else skillIds[id] = config;
            }
        }

        private static bool IsSkillId(SkillName id) => id != SkillName.None && Enum.IsDefined(typeof(SkillName), id);

        private static void CheckSkill(SkillConfig.SkillData skill, bool talent, string path,
            Dictionary<string, BuffConfig> buffs, ItemConfig items, List<string> errors)
        {
            var seen = new HashSet<SkillParamKey>();
            foreach (var param in skill.customParams ?? Array.Empty<SkillParam>())
                if (param == null || param.key == SkillParamKey.None || !Enum.IsDefined(typeof(SkillParamKey), param.key)
                    || !Enum.IsDefined(typeof(SkillBaseType), param.baseType) || !seen.Add(param.key))
                    errors.Add($"{path}: customParams has an invalid or repeated key ({param?.key}).");

            if (skill.cooldownSeconds < 0 || skill.cooldownSeconds > int.MaxValue / BattleMetrics.TicksPerSecond
                || (skill.cooldownSeconds > 0 && skill.skillType is not (SkillType.Normal or SkillType.Burst))
                || skill.costs?.Exists(c => c == null || c.amount <= 0 || !Enum.IsDefined(typeof(CostKind), c.kind)
                    || (c.kind == CostKind.Item && items.GetItemData(c.item) == null)
                    || (c.kind == CostKind.AnyItem && (!Enum.IsDefined(typeof(ItemSubType), c.subType)
                        || c.subType == ItemSubType.Currency))) == true)
                errors.Add($"{path}: invalid costs or cooldownSeconds.");
            if (talent && (skill.timeline != null || skill.HasCosts || skill.cooldownSeconds != 0))
                errors.Add($"{path}: Talent cards do not have a cast timeline, cost or cooldown.");
            if (!talent && (skill.constellationRules?.Count ?? 0) > 0)
                errors.Add($"{path}: constellationRules belong on a Talent card.");

            foreach (var atom in skill.effects ?? Enumerable.Empty<SkillEffectConfig>())
            {
                if (atom == null || atom.kind == SkillEffectKind.None || !Enum.IsDefined(typeof(SkillEffectKind), atom.kind)
                    || !Enum.IsDefined(typeof(SkillEffectCondition), atom.condition)
                    || !Enum.IsDefined(typeof(SkillEffectTargetFilter), atom.targetFilter))
                {
                    errors.Add($"{path}: invalid effect atom.");
                    continue;
                }
                foreach (var key in new[] { atom.paramKey, atom.paramKey2, atom.paramKey3, atom.radiusKey })
                    if (key != SkillParamKey.None && !seen.Contains(key)) errors.Add($"{path}/{atom.kind}: missing parameter {key}.");
                if (atom.condition is SkillEffectCondition.TargetHasTag or SkillEffectCondition.TargetNotHasTag
                    && (atom.requiredTag == UnitTag.None || !Enum.IsDefined(typeof(UnitTag), atom.requiredTag)))
                    errors.Add($"{path}/{atom.kind}: a tag condition needs a valid requiredTag.");
                if (atom.kind == SkillEffectKind.Damage && (atom.paramKey != SkillParamKey.Damage || atom.elementLayers < 0
                    || Find(skill, atom.paramKey)?.baseType is not (SkillBaseType.BasedOnAttack or SkillBaseType.BasedOnMaxHealth)))
                    errors.Add($"{path}: Damage needs the Damage key based on caster Attack or MaxHealth, and non-negative element layers.");
                if (atom.kind is SkillEffectKind.Heal or SkillEffectKind.Revive && atom.paramKey != SkillParamKey.None
                    && !IsHealBase(Find(skill, atom.paramKey)?.baseType))
                    errors.Add($"{path}/{atom.kind}: unsupported healing base for {atom.paramKey}.");
                if (atom.targetFilter is SkillEffectTargetFilter.CasterRadiusAllies or SkillEffectTargetFilter.CasterRadiusEnemies
                    && !ValueOf(skill, atom.radiusKey, SkillBaseType.Fixed, 1))
                    errors.Add($"{path}/{atom.kind}: radiusKey must be a positive Fixed value in cm.");
                if (atom.kind == SkillEffectKind.ApplyBuff && !Registered(buffs, atom.buffAsset))
                    errors.Add($"{path}: ApplyBuff must reference a named Buff asset from Configs/Buffs.");
                if (skill.skillType == SkillType.Enso && (atom.kind == SkillEffectKind.EnergyGain
                    || (atom.kind == SkillEffectKind.TriggerSkill && atom.targetSkillType == SkillType.Henka)))
                    errors.Add($"{path}: do not redeclare shared coordination Energy or the Henka trigger on an Enso.");
                if (!talent && !IsActiveAtom(skill, atom))
                    errors.Add($"{path}/{atom.kind}: {atom.trigger} or {atom.targetFilter} is not consumed by this delivery.");
            }

            if (!talent) CheckTimeline(skill, path, errors);
        }

        private static void CheckTimeline(SkillConfig.SkillData skill, string path, List<string> errors)
        {
            var timeline = skill.timeline;
            if (skill.skillType == SkillType.Move && (timeline?.aimMode != SkillAimMode.MovePointOrDirection
                    || skill.HasCosts || skill.HasEffects))
                errors.Add($"{path}: movement uses MovePointOrDirection and does not cast effects or pay costs.");

            bool attack = skill.skillType is SkillType.Normal or SkillType.Burst;
            if (attack && (timeline == null || !skill.HasEffects))
                errors.Add($"{path}: a Normal or Burst needs a timeline and effects.");
            if (timeline == null) return;
            if (!FiniteNonNegative(timeline.totalTime) || timeline.totalTime > int.MaxValue / (double)BattleMetrics.TicksPerSecond
                || !Enum.IsDefined(typeof(SkillAimMode), timeline.aimMode)
                || timeline.clips == null || timeline.clips.Any(c => c == null))
            {
                errors.Add($"{path}: invalid timeline duration, aimMode or null clip.");
                return;
            }

            bool directional = attack && timeline.aimMode == SkillAimMode.FreeDirection;
            var judgment = timeline.clips.Where(c => c.trackType == SkillTrackType.Judgment).ToArray();
            if ((attack && !directional && !skill.IsUnitTargeted() && !skill.IsSelfCast())
                || (directional ? judgment.Length != 1 : judgment.Length != 0) || (timeline.resolveJudgmentOnTick && !directional))
                errors.Add($"{path}: a direction attack needs exactly one judgment clip; other deliveries must not declare one.");
            foreach (var clip in judgment)
            {
                var damageCount = Find(skill, SkillParamKey.DamageCount);
                int count = damageCount?.value ?? 1;
                bool sector = clip.kind == (int)SkillJudgmentKind.SectorBurst90;
                if ((!sector && clip.kind != (int)SkillJudgmentKind.LineBurst && clip.kind != (int)SkillJudgmentKind.LineProjectile)
                    || (sector && timeline.resolveJudgmentOnTick)
                    || !FiniteNonNegative(clip.startTime) || !FiniteNonNegative(clip.hitInterval)
                    || !FiniteNonNegative(clip.hitDiameter) || !FiniteNonNegative(clip.projectileSpeed)
                    || clip.maxRange <= 0 || (damageCount != null && damageCount.baseType != SkillBaseType.Fixed)
                    || count < 1 || (count > 1 && clip.hitInterval <= 0)
                    || clip.startTime + (count - 1) * clip.hitInterval > timeline.totalTime + 0.0001f)
                    errors.Add($"{path}: invalid judgment kind, range, dimensions, or pulse schedule.");
            }
        }

        internal static bool IsSupportedOverride(SkillConfig.SkillData skill, SkillParamKey key)
        {
            if (skill?.customParams == null || key == SkillParamKey.None || key is SkillParamKey.EnergyCost
                or SkillParamKey.DamageDistance or SkillParamKey.ProjectileDistance or SkillParamKey.MoveDistance) return false;
            var param = Find(skill, key);
            if (param == null) return false;
            if (skill.skillType == SkillType.Move) return key == SkillParamKey.CollectCount && param.baseType == SkillBaseType.Fixed;
            return skill.effects?.Exists(atom => atom != null && IsActiveAtom(skill, atom) && (
                (atom.radiusKey == key && param.baseType == SkillBaseType.Fixed
                    && (atom.targetFilter is SkillEffectTargetFilter.CasterRadiusAllies or SkillEffectTargetFilter.CasterRadiusEnemies))
                || (atom.paramKey == key && (atom.kind switch
                {
                    SkillEffectKind.Heal or SkillEffectKind.Revive => IsHealBase(param.baseType),
                    SkillEffectKind.MoraPlunder => param.baseType == SkillBaseType.Fixed,
                    _ => false,
                })))) == true;
        }

        private static bool IsActiveAtom(SkillConfig.SkillData skill, SkillEffectConfig atom)
        {
            bool direction = skill.skillType is SkillType.Normal or SkillType.Burst
                && skill.timeline?.aimMode == SkillAimMode.FreeDirection;
            return atom.trigger switch
            {
                SkillEffectTrigger.OnCast => skill.skillType != SkillType.Move
                    && atom.kind is not (SkillEffectKind.Damage or SkillEffectKind.GrantItem or SkillEffectKind.StatBoost)
                    && (atom.kind != SkillEffectKind.Revive || (skill.IsUnitTargeted() && skill.skillType == SkillType.Burst
                        && atom.targetFilter == SkillEffectTargetFilter.Target && atom.condition == SkillEffectCondition.TargetIsCorpse))
                    && (skill.IsUnitTargeted() || (atom.targetFilter is SkillEffectTargetFilter.Caster
                        or SkillEffectTargetFilter.AllAllies or SkillEffectTargetFilter.CasterRadiusAllies
                        or SkillEffectTargetFilter.CasterRadiusEnemies)),
                SkillEffectTrigger.OnHit or SkillEffectTrigger.OnContact => direction
                    && (atom.trigger != SkillEffectTrigger.OnContact
                        || skill.timeline.clips?.Exists(c => c?.trackType == SkillTrackType.Judgment
                            && c.kind == (int)SkillJudgmentKind.LineProjectile) == true)
                    && atom.kind is not (SkillEffectKind.Revive or SkillEffectKind.TriggerSkill or SkillEffectKind.GrantItem or SkillEffectKind.StatBoost)
                    && atom.targetFilter is SkillEffectTargetFilter.Target or SkillEffectTargetFilter.Caster
                        or SkillEffectTargetFilter.CasterRadiusAllies or SkillEffectTargetFilter.CasterRadiusEnemies,
                _ => false,
            };
        }

        private static void CheckDeployAtom(SkillEffectConfig atom, SkillConfig.SkillData skill, int tier, string path,
            ItemConfig items, List<string> errors)
        {
            bool valid = atom.trigger == SkillEffectTrigger.OnDeploy && atom.condition == SkillEffectCondition.None
                && atom.targetFilter is SkillEffectTargetFilter.Target or SkillEffectTargetFilter.Caster && (atom.kind switch
                {
                    SkillEffectKind.ApplyBuff => tier == 0,
                    SkillEffectKind.StatBoost => Enum.IsDefined(typeof(StatType), atom.statType)
                        && (atom.paramKey == SkillParamKey.None || Find(skill, atom.paramKey)?.baseType == SkillBaseType.Fixed
                            || (atom.statType != StatType.Energy && Find(skill, atom.paramKey)?.baseType == SkillBaseType.Percent)),
                    SkillEffectKind.GrantItem => atom.paramKey == SkillParamKey.None && atom.value > 0
                        && items.GetItemData((ItemName)atom.value) is { subType: not ItemSubType.Currency },
                    _ => false,
                });
            if (!valid) errors.Add($"{path}: unsupported OnDeploy atom or payload ({atom.kind}); starting Buffs belong on C0.");
        }

        private static string RuleIssue(UnitConfig.UnitData unit, SkillConfig.SkillData option, ConstellationRuleConfig rule,
            Dictionary<string, BuffConfig> buffs)
        {
            if (rule == null) return "missing rule.";
            var target = rule.skill != null && unit.skills?.Contains(rule.skill) == true ? rule.skill.data : null;
            var buff = Registered(buffs, rule.buff) ? rule.buff : null;
            buffs.TryGetValue(rule.appliedBuffKey ?? "", out var applied);
            bool hit = target != null && (target.skillType is SkillType.Normal or SkillType.Burst)
                && target.timeline?.aimMode == SkillAimMode.FreeDirection;
            bool ownAura = buff != null && (unit.skills?.Exists(s => s != null && GivesBuff(s.data, buff, false)) == true
                || unit.GetConstellationOptions(0)?.Any(o => GivesBuff(o.skill.data, buff, true)) == true);
            bool Fixed(SkillParamKey key, int min = 1) => ValueOf(option, key, SkillBaseType.Fixed, min);
            bool valid = rule.kind switch
            {
                ConstellationRuleKind.OverrideSkillParam => IsSupportedOverride(target, rule.valueKey)
                    && ValueOf(option, rule.valueKey, Find(target, rule.valueKey).baseType,
                        target.effects?.Exists(a => a != null && a.radiusKey == rule.valueKey) == true ? 1 : 0),
                ConstellationRuleKind.NearbyEnemyBuff => SupportsDuration(applied) && Fixed(rule.valueKey) && Fixed(rule.radiusKey),
                ConstellationRuleKind.RevealLine => hit && target.timeline.clips?.Exists(c => c?.trackType == SkillTrackType.Judgment
                    && c.kind == (int)SkillJudgmentKind.LineBurst) == true,
                ConstellationRuleKind.BuffOnSkillHit => hit && SupportsDuration(applied) && Fixed(rule.valueKey),
                ConstellationRuleKind.TeamDamageAgainstStatus => buff != null && ValueOf(option, rule.valueKey, SkillBaseType.Percent, 1),
                ConstellationRuleKind.DiscoverResource => Fixed(rule.valueKey) && Fixed(rule.radiusKey) && Fixed(rule.intervalKey)
                    && rule.resourceKind != ResourceNodeKind.None && Enum.IsDefined(typeof(ResourceNodeKind), rule.resourceKind),
                ConstellationRuleKind.AddAuraRadius => ownAura && (buff is SongOfLifeBuffConfig or IcicleBuffConfig) && Fixed(rule.valueKey),
                ConstellationRuleKind.AddBuffStacks => ownAura && buff is IcicleBuffConfig && Fixed(rule.valueKey),
                ConstellationRuleKind.AddBuffStackLimit => ownAura && buff is SongOfLifeBuffConfig && Fixed(rule.valueKey),
                ConstellationRuleKind.OverrideAuraEnergy => ownAura && buff is SongOfLifeBuffConfig && Fixed(rule.valueKey, 0),
                ConstellationRuleKind.DisableAuraAllyAttachment => ownAura && buff is SongOfLifeBuffConfig { attachAllies: true },
                ConstellationRuleKind.BuffOnAuraHit => ownAura && buff is IcicleBuffConfig && applied != null && ValidBuff(applied),
                ConstellationRuleKind.OverrideAuraHeal => ownAura && buff is SongOfLifeBuffConfig
                    && ValueOf(option, rule.valueKey, SkillBaseType.BasedOnMaxHealth, 0),
                ConstellationRuleKind.OverrideShatterHeal => ownAura && buff is IcicleBuffConfig
                    && ValueOf(option, rule.valueKey, SkillBaseType.BasedOnAttack, 0),
                _ => false,
            };
            return valid ? null : $"unsupported binding or parameter (skill={rule.skill?.name}, buff={rule.buff?.name}, "
                + $"applied={rule.appliedBuffKey}, valueKey={rule.valueKey}, radiusKey={rule.radiusKey}, intervalKey={rule.intervalKey}).";
        }

        private static bool Composes(ConstellationRuleKind kind) => kind is ConstellationRuleKind.NearbyEnemyBuff
            or ConstellationRuleKind.AddAuraRadius or ConstellationRuleKind.AddBuffStacks or ConstellationRuleKind.AddBuffStackLimit;

        private static (ConstellationRuleKind, string, SkillParamKey) RuleKey(ConstellationRuleConfig rule)
            => (rule.kind, rule.kind is ConstellationRuleKind.TeamDamageAgainstStatus or ConstellationRuleKind.DiscoverResource
                    ? "kit" : rule.skill?.data?.skillID.ToString() ?? rule.buff?.name ?? "",
                rule.kind == ConstellationRuleKind.OverrideSkillParam ? rule.valueKey : SkillParamKey.None);

        private static bool SupportsDuration(BuffConfig buff) => buff is VisionExposureBuffConfig or StatBuffConfig;
        private static bool IsHealBase(SkillBaseType? type) => type is SkillBaseType.Fixed or SkillBaseType.BasedOnAttack
            or SkillBaseType.BasedOnMaxHealth or SkillBaseType.BasedOnTargetMaxHealth;
        private static bool GivesBuff(SkillConfig.SkillData skill, BuffConfig buff, bool starting)
            => skill?.effects?.Exists(a => a != null && a.kind == SkillEffectKind.ApplyBuff && a.buffAsset == buff
                && (starting ? a.trigger == SkillEffectTrigger.OnDeploy : IsActiveAtom(skill, a))) == true;
        private static bool ValidBuff(BuffConfig buff) => buff.buffType switch
        {
            BuffType.Burn => buff is BurnBuffConfig b && b.effectIntervalSeconds > 0 && b.每级持续秒数 > 0,
            BuffType.Freeze => buff is FreezeBuffConfig f && f.每级持续秒数 > 0,
            BuffType.AttackUp or BuffType.MoveSpeedUp or BuffType.DefenseDown => buff is StatBuffConfig s
                && s.叠层上限 > 0 && s.持续秒数 != 0,
            BuffType.VisionExposed => buff is VisionExposureBuffConfig v && v.持续秒数 != 0,
            BuffType.Icicle => buff is IcicleBuffConfig i && i.effectIntervalSeconds > 0 && i.AuraRadius > 0
                && i.基础叠层上限 > 0 && i.碎裂元能阈值百分比 >= 0 && i.碎裂元能阈值百分比 <= 100,
            BuffType.SongOfLife => buff is SongOfLifeBuffConfig a && a.effectIntervalSeconds > 0 && a.AuraRadius > 0 && a.baseStackLimit > 0,
            _ => false,
        };
        private static bool Registered(Dictionary<string, BuffConfig> buffs, BuffConfig buff)
            => buff != null && buffs.TryGetValue(buff.name, out var registered) && registered == buff;
        private static SkillParam Find(SkillConfig.SkillData skill, SkillParamKey key)
            => Array.Find(skill?.customParams ?? Array.Empty<SkillParam>(), p => p != null && p.key == key);
        private static bool ValueOf(SkillConfig.SkillData skill, SkillParamKey key, SkillBaseType type, int min)
            => Find(skill, key) is { } p && p.baseType == type && p.value >= min;
        private static bool FiniteNonNegative(float value) => value >= 0 && !float.IsInfinity(value);
    }
}
