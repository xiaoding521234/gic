using System;
using System.Collections.Generic;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>旧回放的死亡归因：按命令顺序取最后一次受击，不用于 v9 实际致死一击归因。</summary>
    public static class KillCredit
    {
        /// <summary>命令流 [0, uptoExclusive) 内 victimId 最近一次 Damage 的攻击者 unitId（无=返回 null）。
        /// BattleResolver 传 segment.commands.Count（死亡命令刚入列，列表末即死亡位——其后本段不会再有
        /// 针对 victim 的更早 Damage）；OpponentProfiler 传当前 Death 命令下标（同段其后的鞭尸 Damage
        /// 不回填归属）。</summary>
        public static string LastDamagerBefore(List<BattleCommand> commands, int uptoExclusive, string victimId)
        {
            if (commands == null || string.IsNullOrEmpty(victimId)) return null;
            int last = Math.Min(uptoExclusive, commands.Count);
            for (int i = last - 1; i >= 0; i--)
            {
                var c = commands[i];
                if (c.type == BattleCommandType.Damage && c.targetUnitId == victimId)
                    return c.actorUnitId;
            }
            return null;
        }
    }
}
