using System.Collections.Generic;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 占位技能（未配置效果原子的兜底）：不可施放、零效应——唯一职责=占住 unit.Skills 槽位，
    /// 保证 ActionData.skillIndex 与 UnitConfig.skills 数组严格对齐（HUD 与 Host 同源映射，
    /// docs/22 §3.1），技能逐步补齐时索引永不漂移。
    /// </summary>
    public class UnimplementedSkill : BaseSkill
    {
        public override bool CanCast(Unit caster) => false;

        public override List<BattleEffect> ResolveEffects(BattleSimState sim, ActionData action, BattleSnapshot sliceSnapshot)
        {
            return new List<BattleEffect>();
        }
    }
}
