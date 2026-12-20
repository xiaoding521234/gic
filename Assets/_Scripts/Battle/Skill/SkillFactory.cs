using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    /// <summary>
    /// 技能工厂：全技能统一为纯配置 ConfiguredSkill（docs/18 决策九 D5）。
    /// 两层分流：effects 非空 → ConfiguredSkill 数据驱动通用类（效果原子管线，加技能=配 effects 零代码）；
    /// 空 → UnimplementedSkill 占位。
    /// </summary>
    public static class SkillFactory
    {
        /// <summary>
        /// 创建技能实例。两层分流：
        /// ① effects 非空 → ConfiguredSkill 数据驱动通用类（效果原子管线）；
        /// ② effects 空 → UnimplementedSkill 占位（保 unit.Skills 与 UnitConfig.skills
        /// **索引严格对齐**——ActionData.skillIndex 双端同源映射，占位不可施放）而非 null
        /// （null 会令 InitSkills 跳过 → 后续技能索引整体前移错位）。
        /// </summary>
        public static BaseSkill CreateWithData(SkillConfig.SkillData data)
        {
            if (data == null) return null;

            BaseSkill skill;
            if (data.skillID != SkillName.None && data.HasEffects)
            {
                skill = new ConfiguredSkill(); // 数据驱动通用类（加技能=配 effects 零代码）
            }
            else
            {
                if (data.skillID != SkillName.None && data.skillType != SkillType.Move)
                    GICLog.Warn($"[SkillFactory] 未配置效果原子: {data.skillID} → 占位（不可施放）");
                // 移动由 MoveExecutor 处理；这里只保留技能槽和用于移动的参数、表现资产。
                skill = new UnimplementedSkill();
            }

            skill?.Init(data);
            return skill;
        }
    }
}
