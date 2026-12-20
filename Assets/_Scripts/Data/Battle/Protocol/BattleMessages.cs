using System;
using System.Collections.Generic;
namespace GIC.Data
{


    /// <summary>
    /// 战斗传输消息类型（信封路由用）
    /// </summary>
    public enum BattleMessageType
    {
        BattleStart = 0,        // Host→Client：对局开始（地形全量 + 初始快照）
        Snapshot = 1,          // Host→Client：选择阶段头全量
        // 2 保留不复用：统一使用 InputCommand。
        Segment = 3,           // Host→Client：片命令块推流
        // 4 保留不复用（docs/active/49：SegmentAck 无对应消息）
        // 5 保留不复用：即时行动统一走帧同步。
        // 6 保留不复用：TurnEnd 无独立消息，秒拍段即回合结束段。
        Pause = 7,             // Host↔Client：硬停交互点（占位）
        Resume = 8,            // Host↔Client：硬停恢复（占位）
        BattleOver = 9,        // Host→Client：战斗结束（轻量全灭软停）
        // 10 保留不复用：无行动预告/执行预览，按即时制命令流走 InputCommand。

        // ===== 帧同步（docs/active/50 §4）=====
        InputCommand = 11,     // Client→Host：单条输入（玩家行动 + seq/submitTick）
        InputBatch = 12,       // Host→All：逐拍封存的定序输入批，允许为空
        HashReport = 13,       // Client→Host：本地状态 hash（每秒）
        DesyncAlert = 14,      // Host→Client：hash 失配诊断（F1 只告警）
    }

    /// <summary>
    /// 传输信封（类型 + JSON 载荷；本地模式也走本格式以验证可序列化性）
    /// </summary>
    [Serializable]
    public class BattleMessageEnvelope
    {
        public BattleMessageType messageType;
        public string json;
    }

    [Serializable]
    public class BattleStartMessage
    {
        // 模拟代码或协议变更时递增；规则资产另由指纹识别。
        public const int CurrentRulesVersion = 18;
        public const string RulesMismatchMessage = "战斗规则版本或配置不一致，请使用同一版本和同一套规则配置。";
        public int rulesVersion;
        public string rulesFingerprint;
        public BattleMapData map;
        public BattleSnapshot initialSnapshot;

        /// <summary>F1 帧同步：战斗种子（客户端按同 seed 建 DeterministicRng，RNG 序列与 Host 一致）</summary>
        public int seed;

        /// <summary>F1 帧同步：开局名册（客户端按同序建协议核心，保证 unitId 分配序一致；
        /// 类型在 GIC.Battle 命名空间，同程序集内可跨命名空间引用）</summary>
        public List<GIC.Battle.BattlePlayerSetup> roster;

        /// <summary>迷雾模式（BattleFogMode 枚举值；客户端 Sim 与 Host 同模式）</summary>
        public int fogMode;
    }

    // ==================== 帧同步（docs/active/50 §4） ====================

    [Serializable]
    public class InputCommandMessage
    {
        public string playerId;
        public int seq;          // 输入源单调递增（同一玩家内定序）
        public int submitTick;   // 客户端本地提交 tick（Host 重定基用）
        public ActionData action;
    }

    [Serializable]
    public class OrderedInput
    {
        public string playerId;
        public int seq;
        public int isAi;         // 1=AI 行动（Host 生成，客户端只消费，不跑脑）
        public ActionData action;
    }

    [Serializable]
    public class InputBatchMessage
    {
        public int tick;         // targetTick：收到这一拍的批后，各端才可推进至该拍。
        public List<OrderedInput> inputs = new List<OrderedInput>();
    }

    [Serializable]
    public class HashReportMessage
    {
        public int tick;
        public int hash;
        public int unitCount;
    }

    [Serializable]
    public class DesyncAlertMessage
    {
        public int tick;
        public int hostHash;
        public int clientHash;
    }

    [Serializable]
    public class SnapshotMessage
    {
        public BattleSnapshot snapshot;

        /// <summary>本选择阶段时限秒：host 随快照下发——客户端凭此值本地倒数。
        /// 即时制无选择倒计时：恒 -1（字段保留供既有消息体兼容）。
        /// -1=无时限信息（调试直开/回放等场景，客户端不显示倒计时）</summary>
        public int selectLimitSeconds = -1;
    }

    [Serializable]
    public class SegmentMessage
    {
        public Segment segment;
    }

    [Serializable]
    public class PauseMessage
    {
        public string reason;
    }

    [Serializable]
    public class ResumeMessage
    {
        public string reason;
    }

    /// <summary>战斗结束消息：winnerTeam 为存活队伍，所有核心在同一结算阶段互毁时为 -1。</summary>
    [Serializable]
    public class BattleOverMessage
    {
        public const int Draw = -1;
        public int winnerTeam;
        public int finalTick;   // 联机客户端应消费至这一拍，再发布 Host 终局结果。
        public bool IsDraw => winnerTeam == Draw;
    }

}
