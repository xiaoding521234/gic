using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
namespace GIC.Battle
{
    /// <summary>
    /// 冻结层消耗效应（决策七十四「冻结 Buff 可作为冰元素参与反应」）：附着为空时冻结 Buff 作为
    /// 第二冰源参与融化/超导——每秒相当于 1 层冰，反应消耗 FreezeConsumed 秒（即时制直译）。
    /// 应用=FreezeBuff.RemainingSeconds -= AppliedSeconds；**归零立即解冻**（拍板「消耗到 0 立即解冻」：
    /// _sim.RemoveBuff 注销+清 Frozen 状态+Depleted=true→命令层发 RemoveBuff〔霜化即时退场——
    /// 随寒冰之棱碎裂先例立即应用，勿当延迟 bug〕）。AppliedSeconds&gt;0 且未归零=零命令（冻结徽章
    /// 秒数靠下一拍快照自愈——Frost 表现由 Frozen 状态驱动、仍冻结中故不受影响）；无冻结 Buff
    /// （编译后状态被外部移除的防御路径）=AppliedSeconds=0 零命令零动作。
    /// </summary>
    public class ConsumeFreezeEffect : BattleEffect
    {
        public float HitSeconds;
        public string SourceUnitId;

        /// <summary>申请消耗秒数（=反应级别；原回合数语义随 2026-11-09 残留清理批秒化改名）</summary>
        public int Seconds;

        /// <summary>实际消耗秒数（应用回填；0=无冻结 Buff 防御路径）</summary>
        public int AppliedSeconds;

        /// <summary>归零即解冻（应用回填；true=已移除冻结 Buff，命令层发 RemoveBuff）</summary>
        public bool Depleted;

        /// <summary>被移除的冻结 Buff 具名身份（应用回填=Config 资产名——RemoveBuff 命令载荷）</summary>
        public string AppliedKey;

        public ConsumeFreezeEffect(string sourceUnitId, string targetUnitId, int seconds)
        {
            SourceUnitId = sourceUnitId;
            TargetUnitId = targetUnitId;
            Seconds = seconds;
        }
    }
}
