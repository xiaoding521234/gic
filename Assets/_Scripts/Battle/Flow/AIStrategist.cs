using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    /// <summary>
    /// AI 战略层（AI-5 批，docs/active/42 §5/§11）：五态状态机＋指挥黑板（态势派生桶乘子）＋
    /// 三账本预算器（硬保底/红线）＋军团倾向三态＋ResourceDigest 报告链。
    /// 协作机制（§3）：**权重注入而非指令下达**——战略层只调战役层效用乘子与军团软系数，
    /// 不直接指定行动；战术不盲从战略（斩杀分恒赢=设计意图）。
    /// 生命周期：每场模拟独立持有，不与同进程的其它对局共享态势。
    /// 确定性：全链纯确定性推演（快照/单位表直读，零随机）。
    /// v1 标定注记：五态阈值=§5.1 示例值（待实测标定）；态势**每秒拍重估**（§5 报告链的
    /// 「每 3 回合例行重估」〔原措辞引文〕=成本优化预留——驻留+滞回已保稳，每秒拍重估等价且更简）；
    /// 意图黑板 v1=态势派生桶乘子（意图清单随决策日志输出，目标定向加成随 AI-3 外交层）。
    /// </summary>
    public sealed class AIStrategist
    {
        /// <summary>五态（§5.1；进入判据阈值=示例值待实测标定）</summary>
        public enum AIStance
        {
            [InspectorName("发育")] Develop = 0,
            [InspectorName("相持")] Stalemate = 1,
            [InspectorName("压制")] Push = 2,
            [InspectorName("守势")] Defend = 3,
            [InspectorName("终局")] Endgame = 4,
        }

        /// <summary>军团倾向三态（§3 协作机制 2——软系数进伙伴脑：回防态激进度下调；
        /// 推进=基线零变化；集结语义随多单位协同标定=v1 与推进同档）</summary>
        public enum AILegionTendency
        {
            [InspectorName("推进")] Push = 0,
            [InspectorName("集结")] Hold = 1,
            [InspectorName("回防")] Regroup = 2,
        }

        // ==================== 标定阈值（#4 审查批资产化：数值真源=Resources/Configs/AI/AITuning.asset——
        // 调态势/红线=改资产 Inspector 零代码；下列属性=代码侧访问别名。v1 示例值仍待实测标定） ====================

        /// <summary>战力比进入压制阈值（>1.3=我方战力优势）；退回滞回 1.15（±0.15）</summary>
        private static float PushRatioEnter => AITuningConfig.Instance.压制进入战力比;
        private static float PushRatioStay => AITuningConfig.Instance.压制保持战力比;

        /// <summary>战力比进入守势阈值（&lt;0.7=劣势）；退回滞回 0.85</summary>
        private static float DefendRatioEnter => AITuningConfig.Instance.守势进入战力比;
        private static float DefendRatioStay => AITuningConfig.Instance.守势保持战力比;

        /// <summary>最小驻留秒数（防抖动）</summary>
        private static int MinStanceHoldSeconds => AITuningConfig.Instance.态势最小驻留秒数;

        /// <summary>发育期秒数（开局铺场）</summary>
        private static int DevelopSeconds => AITuningConfig.Instance.发育期秒数;

        /// <summary>终局判据（1v1 形态）：敌方核心 HP 占比低于此值=全资源转火</summary>
        private static float EndgameCoreHpRatio => AITuningConfig.Instance.终局核心血量比;

        /// <summary>回防态激进度乘子（§3「激进度下调」——军团软系数作用于斩杀加成）</summary>
        public static float RegroupAggressionMul => AITuningConfig.Instance.回防激进度乘数;

        /// <summary>经济红线（§5.3）：摩拉&lt;50 发育桶（升命）腰斩；体力&lt;15 进攻桶（操控/魔神）腰斩</summary>
        private static int MoraRedLine => AITuningConfig.Instance.摩拉红线;
        private static int StaminaRedLine => AITuningConfig.Instance.体力红线;

        // ==================== 状态 ====================

        /// <summary>单 AI 玩家战略态（态势/军团/桶乘子/红线门/报告链）</summary>
        public sealed class StrategistState
        {
            public AIStance Stance = AIStance.Develop;
            public AILegionTendency Legion = AILegionTendency.Push;
            public int StanceSinceSecond = 1; // 现态势进入秒（最小驻留计数）

            /// <summary>ResourceDigest（§3 报告链——每秒拍更新）</summary>
            public int Mora;
            public int Stamina;
            public int ArmyValue;        // 我方存活非建筑价值（出战费加总=战力代理）
            public int EnemyArmyValue;
            public float PowerRatio;     // ArmyValue/max(1,Enemy)
            public float MyCoreHpRatio = 1f;
            public float EnemyCoreHpRatio = 1f;
            public bool CoreThreatened;  // 我核心在敌预测火线（守势判据之一）

            /// <summary>三账本（§5.3——v1 消费面：体力硬保底门+摩拉/体力红线乘子；元能账=dormant）</summary>
            public int StaminaFloor;     // 存活伙伴数×伙伴档体力×2（保留两次自主行动的预算）

            /// <summary>指挥黑板（§5.2 态势派生桶乘子——1=中性；意图清单随战略层日志输出）。
            /// 英文名=纯逻辑标识符规范（docs/20 §1.1——中文直名例外仅限 Inspector 序列化字段，
            /// 2026-10-15 审查拍板改英文）；语义对应 PersonaPack 四桶权重（军备/契约/升命/科技）</summary>
            public float armyMul = 1f;
            public float contractMul = 1f;
            public float upgradeMul = 1f;
            public float techMul = 1f;

            /// <summary>意图清单（态势派生——随日志输出；目标定向加成随 AI-3）</summary>
            public readonly List<string> Intents = new List<string>();
        }

        private readonly BattleSimState _sim;
        private readonly Dictionary<string, StrategistState> _states = new(StringComparer.Ordinal);

        internal AIStrategist(BattleSimState sim) => _sim = sim;

        /// <summary>态势只读查询（伙伴脑/调试）</summary>
        public AIStance StanceOf(string playerId)
            => _states.TryGetValue(playerId, out var s) ? s.Stance : AIStance.Develop;

        /// <summary>军团激进度乘子查询（伙伴脑斩杀加成消费；未注册=1）</summary>
        public float LegionAggressionOf(string playerId)
            => _states.TryGetValue(playerId, out var s) && s.Legion == AILegionTendency.Regroup
                ? RegroupAggressionMul
                : 1f;

        // ==================== 每秒拍更新（配额脑 Decide 头部调） ====================

        /// <summary>
        /// 战略层秒拍更新：报告链→态势机（滞回+驻留）→军团倾向→黑板乘子→红线。
        /// 人格基线×态势乘子=乘法合成于配额脑消费点（人格只改权重不改规则，§9.1「性格≠刻板」
        /// ——态势判据对人格不可感知，故本层不持人格引用）。
        /// 学徒档「战略层仅发育态」（§9.2 开启件）：跳过态势机与威胁图构建，恒发育乘子
        /// ＋红线/体力保底照常（三账本是硬保底语义非决策质量件，全档生效）。
        /// </summary>
        public StrategistState UpdateForSecond(BattleSnapshot snapshot,
            string playerId, TeamType team, int turnNumber)
        {
            var sim = _sim;
            var state = GetOrCreate(playerId);

            // ── ResourceDigest（§3 报告链）──
            int myValue = 0, enemyValue = 0, companionCount = 0;
            var alliedCoreCells = new List<BattleCell>();
            var coreTeams = new HashSet<TeamType>();
            float alliedCoreHp = 1f, enemyCoreHp = 1f;
            foreach (var kv in sim.SortedUnits())
            {
                var unit = kv.Value;
                var id = unit.GetUnitComponent<UnitIdentity>();
                if (id == null || unit.RawData == null || BattleSimState.IsDead(unit)) continue;
                bool mine = id.Team == team;
                if (BattleHeuristics.IsCore(unit))
                {
                    coreTeams.Add(id.Team);
                    var stats = unit.GetUnitComponent<UnitStats>();
                    if (stats == null) continue;
                    var hp = stats.GetStatStruct(StatType.HP);
                    float ratio = hp.Value / (float)Mathf.Max(1, hp.Max);
                    if (mine)
                    {
                        alliedCoreHp = Mathf.Min(alliedCoreHp, ratio);
                        alliedCoreCells.Add(sim.GetPosition(unit));
                    }
                    else enemyCoreHp = Mathf.Min(enemyCoreHp, ratio);
                    continue;
                }
                if (BattleHeuristics.IsBuilding(unit)) continue; // 战力及体力保底只计机动单位
                if (id.OwnerPlayerID == playerId && BattleHeuristics.IsCompanion(unit)) companionCount++;
                if (!mine && !sim.IsUnitVisibleTo(team, unit)) continue; // AI 雾限（追拍三）：雾内敌不入战力比
                int value = unit.RawData.GetEffectiveDeployCost();
                if (mine) myValue += value;
                else enemyValue += value;
            }
            state.Mora = sim.GetMora(playerId);
            state.Stamina = sim.GetStamina(playerId);
            state.ArmyValue = myValue;
            state.EnemyArmyValue = enemyValue;
            // 空盘守卫：双方机动兵力均为 0（开局未部署/全灭对峙）=战力比语义未定义，取中性 1.0
            // ——否则 0/max(1,0)=0 会伪触发守势（观察局 Match B 实证 T1 伪 Defend、T2 部署后退回）
            state.PowerRatio = myValue + enemyValue > 0
                ? myValue / (float)Mathf.Max(1, enemyValue)
                : 1f;

            state.MyCoreHpRatio = alliedCoreCells.Count > 0 ? alliedCoreHp : 0f;
            state.EnemyCoreHpRatio = enemyCoreHp;

            // 核心受威胁=我核心格在敌预测火线（§5.1 守势判据；威胁图 ms 级——每 AI 每秒拍一张）。
            // 学徒=战略层仅发育态（§9.2）：不建图（CoreThreatened 恒 false——学徒档配额脑本就
            // 无威胁图，战略侧同步零成本）；三账本红线与体力保底非态势机件、全档照常
            bool developOnly = AIPlayerConfig.StrategistDevelopOnly(sim.GetAiDifficulty(playerId));
            state.CoreThreatened = false;
            if (!developOnly && alliedCoreCells.Count > 0)
            {
                var threat = OpponentThreatModel.BuildCached(sim, snapshot, team, turnNumber);
                state.CoreThreatened = alliedCoreCells.Exists(threat.ThreatenedCells.Contains);
            }

            // ── 三账本（§5.3）：体力硬保底=当前伙伴数×层级成本×2（自主军团两次行动运转量）──
            state.StaminaFloor = companionCount * UnitTierHelper.StaminaCostOf(UnitTier.Companion) * 2;

            // ── 五态状态机（滞回±0.15＋最小驻留 3 秒）；学徒=恒发育态（§9.2）──
            if (developOnly)
            {
                if (state.Stance != AIStance.Develop) SwitchStance(state, AIStance.Develop, turnNumber);
                state.Legion = AILegionTendency.Hold; // 发育=按兵集结
                ApplyStanceMultipliers(state);
                ApplyRedLines(state);
                return state;
            }
            // 两队仍有活核心只是普通对峙；只有确实淘汰过第三队才构成多队终局。
            bool lastRivalTeam = coreTeams.Count == 2 && coreTeams.Contains(team) && sim.HadRegisteredCoreOutside(coreTeams);
            UpdateStance(state, turnNumber, lastRivalTeam);

            // ── 军团倾向（§3 协作机制 2）──
            state.Legion = state.Stance switch
            {
                AIStance.Defend => state.CoreThreatened || state.MyCoreHpRatio < 0.5f
                    ? AILegionTendency.Regroup // 仅极端守势硬性回防
                    : AILegionTendency.Hold,
                AIStance.Push or AIStance.Endgame => AILegionTendency.Push,
                _ => AILegionTendency.Hold, // 发育/相持=按兵集结（基线推进语义由单位自主脑承担）
            };

            // ── 指挥黑板（§5.2 态势派生桶乘子）＋经济红线（§5.3）──
            ApplyStanceMultipliers(state);
            ApplyRedLines(state);

            return state;
        }

        // ==================== 内部 ====================

        private StrategistState GetOrCreate(string playerId)
        {
            if (!_states.TryGetValue(playerId, out var s))
            {
                s = new StrategistState();
                _states[playerId] = s;
            }
            return s;
        }

        /// <summary>五态机：终局＞守势＞压制＞发育（秒≤3）＞相持；战力比迁移带滞回＋最小驻留。
        /// 终局/守势=硬判据（保命优先于防抖，不受驻留限制）；1v1 终局=敌方核心濒破，
        /// 多玩家终局=核心存活的敌对**队伍**仅剩一队（2026-10-15 审查修正：队伍聚合防 2v2 提前触发）</summary>
        private static void UpdateStance(StrategistState state, int turnNumber, bool lastRivalTeam)
        {
            // 终局不回退。
            bool endgame = state.EnemyCoreHpRatio < EndgameCoreHpRatio || lastRivalTeam;
            if (endgame && state.Stance != AIStance.Endgame)
            {
                SwitchStance(state, AIStance.Endgame, turnNumber);
                return;
            }
            if (state.Stance == AIStance.Endgame) return;

            // 硬判据 2：守势（核心入敌预测火线 或 战力比劣势）——进出双阈值滞回
            bool wantDefend = state.CoreThreatened || state.PowerRatio < DefendRatioEnter;
            bool stayDefend = state.CoreThreatened || state.PowerRatio < DefendRatioStay;
            if (state.Stance == AIStance.Defend ? stayDefend : wantDefend)
            {
                if (state.Stance != AIStance.Defend) SwitchStance(state, AIStance.Defend, turnNumber);
                return;
            }
            if (state.Stance == AIStance.Defend) SwitchStance(state, AIStance.Stalemate, turnNumber); // 滞回通过=离开守势

            // 战力比滞回：压制进出双阈值
            if (state.Stance == AIStance.Push ? state.PowerRatio > PushRatioStay : state.PowerRatio > PushRatioEnter)
            {
                if (state.Stance != AIStance.Push) SwitchStance(state, AIStance.Push, turnNumber);
                return;
            }
            if (state.Stance == AIStance.Push) SwitchStance(state, AIStance.Stalemate, turnNumber);

            // 发育期（开局铺场）——在压制/守势之后（硬判据优先）
            if (turnNumber <= DevelopSeconds)
            {
                if (state.Stance != AIStance.Develop) SwitchStance(state, AIStance.Develop, turnNumber);
                return;
            }
            if (state.Stance == AIStance.Develop && turnNumber - state.StanceSinceSecond >= MinStanceHoldSeconds)
                SwitchStance(state, AIStance.Stalemate, turnNumber); // 驻留期满→相持兜底
            // 其余=维持现态（相持）
        }

        private static void SwitchStance(StrategistState state, AIStance next, int turnNumber)
        {
            if (state.Stance == next) return;
            GICLog.Info($"[战略层] 态势切换 {state.Stance} → {next}（T{turnNumber}，战力比 {state.PowerRatio:F2}）");
            state.Stance = next;
            state.StanceSinceSecond = turnNumber;
        }

        /// <summary>态势派生桶乘子（§5.2 指挥黑板——权重注入而非指令下达）＋意图清单</summary>
        private static void ApplyStanceMultipliers(StrategistState state)
        {
            state.Intents.Clear();
            switch (state.Stance)
            {
                case AIStance.Develop:
                    state.armyMul = 0.8f; state.contractMul = 0.9f; state.upgradeMul = 1.2f; state.techMul = 1.0f;
                    state.Intents.Add("攒资源×1.2"); state.Intents.Add("保核心×1.1");
                    break;
                case AIStance.Stalemate:
                    state.armyMul = 1.0f; state.contractMul = 1.0f; state.upgradeMul = 1.1f; state.techMul = 1.0f;
                    state.Intents.Add("升命投资×1.1"); state.Intents.Add("保核心×1.1");
                    break;
                case AIStance.Push:
                    state.armyMul = 1.3f; state.contractMul = 0.8f; state.upgradeMul = 0.7f; state.techMul = 0.8f;
                    state.Intents.Add("集火推进×1.2"); state.Intents.Add("清除入侵者×1.2");
                    break;
                case AIStance.Defend:
                    state.armyMul = 0.7f; state.contractMul = 1.2f; state.upgradeMul = 1.0f; state.techMul = 0.9f;
                    state.Intents.Add("保核心×1.4"); state.Intents.Add("救援伤员×1.2");
                    break;
                case AIStance.Endgame:
                    state.armyMul = 1.6f; state.contractMul = 0.4f; state.upgradeMul = 0.5f; state.techMul = 0.3f;
                    state.Intents.Add("全员转火×1.5");
                    break;
            }
        }

        /// <summary>经济红线（§5.3 三条）：摩拉&lt;50 升命腰斩（保部署）；体力&lt;15 进攻腰斩（防打空）</summary>
        private static void ApplyRedLines(StrategistState state)
        {
            if (state.Mora < MoraRedLine) state.upgradeMul *= 0.5f;
            if (state.Stamina < StaminaRedLine) state.armyMul *= 0.5f;
        }
    }
}
