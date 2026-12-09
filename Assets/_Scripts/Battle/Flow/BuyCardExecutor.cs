using System;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    /// <summary>
    /// 购买接纳与结算（docs/45 §7）：房主接纳时查收藏，结算只读共享配置和模拟状态。
    /// 已接纳的输入可在两端或回放中执行，不依赖执行机器的存档。
    /// </summary>
    internal static class BuyCardExecutor
    {
        public static bool CanAccept(BattleSimState sim, ActionData action, Func<string, int, bool> ownsUnit)
            => BuildingCommerceSystem.CanPurchase(sim, action, ownsUnit, out _);

        /// <summary>在执行拍重新核对共享库存和余额；失败不扣费、不扣货、不发命令。</summary>
        public static bool TryResolve(BattleSimState sim, ActionData action, out Segment segment)
            => BuildingCommerceSystem.TryPurchase(sim, action, out segment);
    }
}
