namespace GIC.Battle
{


    /// <summary>
    /// BattleResolver 对宿主的依赖面（headless 回放解耦用）。
    /// 生产宿主=RTSFlowController；回放宿主=ReplayRunner。
    /// 片 ack 门控随回合机退役（docs/active/49）：命令流带 startTick，客户端按绝对时刻播，
    /// Host 无需等待客户端回执。
    /// </summary>
    public interface IBattleResolverHost
    {
        /// <summary>片已推送（即时制保留钩子：录制/诊断用）</summary>
        void NotifySegmentPushed(int turnNumber, int sliceIndex);
    }
}
