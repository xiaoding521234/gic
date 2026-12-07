using System;
using UnityEngine;

namespace GIC.Data
{
    public enum ConstellationRuleKind
    {
        [InspectorName("覆盖技能参数")] OverrideSkillParam = 0,
        [InspectorName("为附近敌人施加 Buff")] NearbyEnemyBuff = 1,
        [InspectorName("首段整线命中时揭雾")] RevealLine = 2,
        [InspectorName("技能命中存活目标时施加 Buff")] BuffOnSkillHit = 3,
        [InspectorName("全队对有指定状态的目标增伤（不叠加）")] TeamDamageAgainstStatus = 4,
        [InspectorName("周期发现资源点")] DiscoverResource = 5,
        [InspectorName("增加光环半径")] AddAuraRadius = 6,
        [InspectorName("增加施加 Buff 时的层数")] AddBuffStacks = 7,
        [InspectorName("增加 Buff 叠层上限")] AddBuffStackLimit = 8,
        [InspectorName("覆盖光环元能收益")] OverrideAuraEnergy = 9,
        [InspectorName("取消光环对友方的元素附着")] DisableAuraAllyAttachment = 10,
        [InspectorName("光环命中时施加 Buff")] BuffOnAuraHit = 11,
        [InspectorName("覆盖光环治疗比例")] OverrideAuraHeal = 12,
        [InspectorName("覆盖碎裂治疗比例")] OverrideShatterHeal = 13,
    }

    /// <summary>命座对现有技能或 Buff 的有限规则补丁；数值引用当前命座资产的参数。</summary>
    [Serializable]
    public sealed class ConstellationRuleConfig
    {
        public ConstellationRuleKind kind;
        [Tooltip("技能规则限定此技能；不按技能类型或角色名猜测")]
        public SkillConfig skill;
        [Tooltip("受补丁影响的 Buff；增伤条件按此状态类型匹配，其他规则按资产匹配")]
        public BuffConfig buff;
        [Tooltip("附近/技能/光环命中时施加的 Buff（具名资产键，如 Buff_VisionExposure）")]
        public string appliedBuffKey;
        [Tooltip("覆盖参数、增量、增伤百分比、Buff 持续秒数或资源点次数")]
        public SkillParamKey valueKey;
        public SkillParamKey radiusKey;
        public SkillParamKey intervalKey;
        public ResourceNodeKind resourceKind;
    }
}
