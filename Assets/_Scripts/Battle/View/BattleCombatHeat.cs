using System;
using System.Collections.Generic;

namespace GIC.Battle
{
    /// <summary>
    /// 激斗值追踪（纯客户端表现层，不进模拟/命令流/回放）。
    /// 只统计「己方 + 与己方交战的一方」：伤害双方有一方属于本端队伍时，
    /// 双方单位进入 5 秒战斗状态（再次伤害刷新计时）；与本端无关的第三方交战不计入，
    /// 因此本端音乐只受本队参战影响（对手客户端按各自队伍独立计算）。
    /// 贡献：角色/建筑按星级（1~2★=1，3~5★=3），协议核心战斗状态固定 +10；
    /// 3 星及以上角色倒下时额外 +10 持续 5 秒（按己方 / 正与己方交战判定）。
    /// 激斗值达到 10 进入战斗音乐态；低于 10 后宽限 10 秒——
    /// 宽限期内回到 10 不打断、不重播战斗音乐，超时才退出。
    /// </summary>
    public sealed class BattleCombatHeat
    {
        public const float CombatStateSeconds = 5f;
        public const float LeaveGraceSeconds = 10f;
        public const float FallBoostSeconds = 5f;
        public const int MusicThreshold = 10;
        public const int CoreCombatHeat = 10;
        public const int FallBoostHeat = 10;

        /// <summary>单位画像查询：true=身份可查（主世界）；heat=存活时贡献；team=队伍；alive=是否存活可贡献。</summary>
        public delegate bool UnitProbe(string unitId, out int heat, out int team, out bool alive);

        private readonly int _localTeam;
        private readonly UnitProbe _probe;
        private readonly Dictionary<string, float> _combatUntil = new Dictionary<string, float>();
        private readonly List<string> _stale = new List<string>();
        private readonly List<float> _fallBoosts = new List<float>();

        /// <summary>本端所在队伍（只统计己方与交战方）</summary>
        public int LocalTeam => _localTeam;

        /// <summary>当前激斗值（战斗状态单位贡献 + 倒下加成）</summary>
        public int Heat { get; private set; }

        /// <summary>是否处于战斗音乐态（含低于阈值后的宽限期）</summary>
        public bool InBattleMusic { get; private set; }

        /// <summary>低于阈值的宽限截止时刻（调用方时间基准；-1=不在宽限期）</summary>
        public float LeaveDeadline { get; private set; } = -1f;

        public BattleCombatHeat(int localTeam, UnitProbe probe)
        {
            _localTeam = localTeam;
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        public void Reset()
        {
            _combatUntil.Clear();
            _stale.Clear();
            _fallBoosts.Clear();
            Heat = 0;
            InBattleMusic = false;
            LeaveDeadline = -1f;
        }

        /// <summary>伤害事件：仅当双方互为敌队且有一方属于己方时计数；
        /// 同队、无效单位、与本端无关的第三方交战均忽略。</summary>
        public void NotifyDamage(string attackerId, string targetId, float now)
        {
            if (string.IsNullOrEmpty(attackerId) || string.IsNullOrEmpty(targetId)
                || string.Equals(attackerId, targetId, StringComparison.Ordinal)) return;
            if (!_probe(attackerId, out _, out int attackerTeam, out _)
                || !_probe(targetId, out _, out int targetTeam, out _)) return;
            if (attackerTeam == targetTeam) return;
            if (attackerTeam != _localTeam && targetTeam != _localTeam) return;

            _combatUntil[attackerId] = now + CombatStateSeconds;
            _combatUntil[targetId] = now + CombatStateSeconds;
        }

        /// <summary>3 星及以上角色倒下：属于己方或正处于己方交战集合中时，
        /// 激斗值 +10 持续 5 秒（每次独立计时，可叠加）。</summary>
        public void NotifyCharacterFell(string unitId, int team, bool isHighStarCharacter, float now)
        {
            if (!isHighStarCharacter) return;
            bool involved = team == _localTeam
                || (!string.IsNullOrEmpty(unitId) && _combatUntil.ContainsKey(unitId));
            if (!involved) return;
            _fallBoosts.Add(now + FallBoostSeconds);
        }

        /// <summary>每帧推进：剔除过期/已死亡或离场单位，重算激斗值与倒下加成并推进战斗音乐状态。</summary>
        public void Update(float now)
        {
            int total = 0;
            if (_combatUntil.Count > 0)
            {
                _stale.Clear();
                foreach (var pair in _combatUntil)
                {
                    if (now >= pair.Value || !_probe(pair.Key, out int value, out _, out bool alive) || !alive)
                    {
                        _stale.Add(pair.Key);
                        continue;
                    }
                    total += value;
                }
                for (int i = 0; i < _stale.Count; i++) _combatUntil.Remove(_stale[i]);
                _stale.Clear();
            }
            for (int i = _fallBoosts.Count - 1; i >= 0; i--)
            {
                if (now >= _fallBoosts[i]) _fallBoosts.RemoveAt(i);
                else total += FallBoostHeat;
            }
            Heat = total;

            if (total >= MusicThreshold)
            {
                LeaveDeadline = -1f;
                InBattleMusic = true;
            }
            else if (InBattleMusic)
            {
                if (LeaveDeadline < 0f) LeaveDeadline = now + LeaveGraceSeconds;
                else if (now >= LeaveDeadline)
                {
                    InBattleMusic = false;
                    LeaveDeadline = -1f;
                }
            }
        }
    }
}
