using UnityEngine;

namespace GIC.Battle
{
    /// <summary>预警只消费表现时钟与已确认波次，不推测命中，也不修改战斗状态。</summary>
    internal static class LineWarningVfxPlan
    {
        internal const float UnconfirmedChargeLimit = 0.985f;
        internal const float PulseSeconds = 0.075f;

        internal readonly struct Frame
        {
            internal readonly float Charge, Urgency, Pulse;
            internal readonly int Confirmed, NextImpactTick;

            internal Frame(float charge, float urgency, float pulse, int confirmed, int nextTick)
            {
                Charge = charge;
                Urgency = urgency;
                Pulse = pulse;
                Confirmed = confirmed;
                NextImpactTick = nextTick;
            }
        }

        internal static Frame Sample(ArrowRainVfxPlan.Cadence cadence, float tick, int confirmed, int lastImpactTick)
        {
            if (cadence == null || cadence.ImpactTicks.Length == 0)
                return new Frame(1f, 0f, 0f, 0, int.MaxValue);
            int count = cadence.ImpactTicks.Length;
            confirmed = Mathf.Clamp(confirmed, 0, count);
            float charge = confirmed > 0 ? 1f : Mathf.Clamp(
                (tick - cadence.CastTick) / Mathf.Max(1, cadence.ImpactTicks[0] - cadence.CastTick), 0f, UnconfirmedChargeLimit);
            float urgency = confirmed > 0 ? 0f
                : Mathf.Clamp01(1f - (cadence.ImpactTicks[0] - tick) * BattleMetrics.TickSeconds / 0.2f);
            float pulse = confirmed > 0
                ? Mathf.Clamp01(1f - Mathf.Max(0f, tick - lastImpactTick) * BattleMetrics.TickSeconds / PulseSeconds) : 0f;
            return new Frame(charge, urgency, pulse, confirmed,
                confirmed < count ? cadence.ImpactTicks[confirmed] : int.MaxValue);
        }

        // 同格填充权重总和为 1；最紧急者占主份额，其余边界不被完全抹去。
        internal static Vector2 OverlapWeights(int count, bool primary)
            => count <= 1 ? Vector2.one : primary ? new Vector2(0.65f, 1f)
                : new Vector2(0.35f / (count - 1), 0.4f / (count - 1));
    }
}
