using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 伤害请求（DamagePipeline 输入）
    /// </summary>
    public class DamageRequest
    {
        public Unit Attacker;
        public Unit Target;

        /// <summary>攻击百分比（技能参数 Damage 标注基准 BasedOnAttack 时的换算载体——40 即 40%×攻击力；
        /// 技能类读参后直传即可。**若技能把伤害配成 Fixed 基准（固定点数），勿走本字段**——换算成
        /// 等效百分比或走 FlatDamage，否则固定伤害会被误当百分比（参数基准结算纪律，docs/20）</summary>
        public int AttackPercent = 100;

        /// <summary>额外固定伤害（加法区；Fixed 基准伤害/附加伤害走此。float——换算端 float 直入、
        /// 管线末点单次截断（舍弃小数），防中途截断产生双取整点）</summary>
        public float FlatDamage;
        public int Element;

        /// <summary>易伤乘区增量（元素反应提供：如 1 级融化 +0.5；同乘区加法并入，docs/18 决策五）</summary>
        public float VulnerabilityBonus;

        /// <summary>增伤乘区增量（元素反应提供：如 1 级蒸发 +0.5——与易伤分属两区，docs/06 §反应表）</summary>
        public float DamageBonusDelta;

        /// <summary>暴击乘区增量（幸运=暴击率/理智=暴击效果，独立乘区：暴击时
        /// =攻击者理智/100——理智 20=+20% 伤害、默认 50=×1.5〔GI 同款默认暴伤〕；未暴击恒 0=×1。
        /// roll 不在本管线——种子 RNG 判定在编译出口 EffectCompiler.CompileElementalDamage
        /// 〔模拟核心唯一 Calculate 调用方〕，暴击事实经该入口注入本字段）</summary>
        public float CritBonus;
    }

    /// <summary>
    /// 伤害结果
    /// </summary>
    public class DamageResult
    {
        public int FinalDamage;
        public bool Cancelled;
    }

    /// <summary>
    /// 伤害管线（docs/05 §5.6 核心公式）
    /// 最终伤害 = (攻击力 × 攻击百分比 + 额外伤害) × (增伤 − 免伤) × 易伤 × (1 + 暴击)
    /// 易伤 = 防御 ≥ 0 ? 100/(100+防御) : 1 − 防御/100
    /// 暴击乘区 = 1 + 攻击者理智/100（暴击时；理智 20=×1.2、默认 50=×1.5，
    /// roll 判定在编译出口，见 DamageRequest.CritBonus）
    ///
    /// 元素反应不走本管线：由 EffectCompiler 显式调 ElementReactionResolver.Preview。
    /// 需要命中拦截/乘区注入时，按"带明确生命周期负责人"的方案设计，勿使用静态 List hooks
    /// （跨对局残留风险）。
    /// </summary>
    public static class DamagePipeline
    {
        /// <summary>
        /// 计算最终伤害（只算不改状态；应用由 BattleSimState 统一做）
        /// </summary>
        public static DamageResult Calculate(DamageRequest request)
        {
            var result = new DamageResult();

            var attackerStats = request.Attacker?.GetUnitComponent<UnitStats>();
            var targetStats = request.Target?.GetUnitComponent<UnitStats>();
            if (attackerStats == null || targetStats == null)
            {
                result.Cancelled = true;
                return result;
            }

            // 基础乘区：攻击力 × 攻击百分比 + 额外伤害
            float baseZone = attackerStats.Attack * (request.AttackPercent / 100f) + request.FlatDamage;

            // 增伤免伤乘区：(增伤 − 免伤)，百分比叠加；反应增伤（DamageBonusDelta，如蒸发）同乘区加法并入
            float bonusZone = 1f + (attackerStats.DamageBonus - targetStats.DamageReduction) / 100f
                + request.DamageBonusDelta;
            if (bonusZone < 0f) bonusZone = 0f;

            // 易伤乘区：正防御除法减伤递减，负防御线性增伤（每点 1%）；
            // 反应易伤（VulnerabilityBonus）同乘区加法并入（docs/18 决策五）
            int defense = targetStats.Defense;
            float vulnerability = (defense >= 0
                ? 100f / (100f + defense)
                : 1f - defense / 100f) + request.VulnerabilityBonus;

            // 暴击乘区（理智=暴击效果，需要单独的暴击乘区）：独立第四乘区
            // ×(1+理智/100)，未暴击 CritBonus=0 恒等；负理智暴击可缩伤（乘出负值由末点 Max(0,·) 兜底）
            float critZone = 1f + request.CritBonus;

            // 末点单次截断（最终伤害舍弃小数点，向下取整 FloorToInt；
            // 中途全 float，此处为伤害唯一取整点，勿在中途截断）
            result.FinalDamage = Mathf.Max(0, Mathf.FloorToInt(baseZone * bonusZone * vulnerability * critZone));

            return result;
        }
    }
}
