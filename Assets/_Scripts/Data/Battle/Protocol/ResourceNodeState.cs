using System;
namespace GIC.Data
{


    /// <summary>
    /// 资源点运行时状态（docs/47）：开局态随 BattleMapData 一次下发（对齐 tiles/spawnCenters
    /// 协议模式）+秒拍头快照权威自愈（BattleSnapshot.resourceNodes）；采集余量变化走
    /// ResourceHarvest 命令增量（Host 权威，客户端零采集逻辑只镜像）。每格至多一个资源点
    /// （cell 可作唯一键；摩拉堆不占体积——与单位同格共存是常态而非异常）。
    /// </summary>
    [Serializable]
    public class ResourceNodeState
    {
        /// <summary>种类（ResourceNodeKind 的 int 值）</summary>
        public int kind;

        /// <summary>所在格（每格至多一个资源点）</summary>
        public BattleCell cell;

        /// <summary>剩余可采次数（charges 模型——SC2 矿脉同构：逐次扣减、归零即耗尽消失）</summary>
        public int remainingCharges;

        /// <summary>普通采集基础读条时间（秒；0=旧数据回落默认值）</summary>
        public int harvestSeconds = ResourceNodeMetrics.DefaultHarvestSeconds;

        /// <summary>旗帜宝箱所属队伍；仅其它队伍可开启。摩拉堆不使用此字段。</summary>
        public int ownerTeam = -1;

        /// <summary>可选开箱奖励。默认 0/0/0=无奖励，避免未拍板数值进入战斗。</summary>
        public int rewardCardType;
        public int rewardCardValue;
        public int rewardCardCount;

        public ResourceNodeKind Kind => (ResourceNodeKind)kind;
        public int EffectiveHarvestSeconds => harvestSeconds > 0 ? harvestSeconds : ResourceNodeMetrics.DefaultHarvestSeconds;

        public ResourceNodeState Clone()
        {
            return new ResourceNodeState
            {
                kind = kind,
                cell = cell,
                remainingCharges = remainingCharges,
                harvestSeconds = harvestSeconds,
                ownerTeam = ownerTeam,
                rewardCardType = rewardCardType,
                rewardCardValue = rewardCardValue,
                rewardCardCount = rewardCardCount,
            };
        }
    }
}
