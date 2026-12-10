using UnityEngine;

namespace GIC.Battle
{
    internal enum ConstructionCue { None, Started, Completed }

    /// <summary>Client-only assembly animation. The final fit waits for authoritative completion.</summary>
    internal struct BuildingConstructionVisual
    {
        private int _start, _finish;
        private float _tick;

        internal bool Active { get; private set; }
        internal bool Matches(bool active, int start, int finish)
            => Active == active && (!active || (_start == start && _finish == finish));
        internal float Progress => Active ? Mathf.Clamp((_tick - _start) / (_finish - _start), 0f, 0.995f) : 1f;
        internal float BuiltHeight
        {
            get
            {
                if (!Active) return 1f;
                float t = Progress;
                float footing = Mathf.SmoothStep(0f, 1f, t / 0.18f);
                float walls = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.09f, 0.81f, t));
                float roof = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 1f, t));
                return 0.07f + 0.12f * footing + 0.59f * walls + 0.18f * roof;
            }
        }

        internal ConstructionCue Sync(bool active, int start, int finish, int step, float tick, bool liveDeployment)
        {
            if (!active)
            {
                bool completed = Active;
                Active = false;
                if (finish > start) { _start = start; _finish = finish; }
                return completed ? ConstructionCue.Completed : ConstructionCue.None;
            }
            if (finish <= start) return ConstructionCue.None;
            bool sameBuild = start == _start && finish == _finish;
            if (sameBuild && !Active) return ConstructionCue.None;
            float stepTick = start + (finish - start) * Mathf.Clamp(step, 0, 10) / 10f;
            float reported = Mathf.Max(tick, stepTick);
            _tick = sameBuild ? Mathf.Max(_tick, reported) : reported;
            _start = start;
            _finish = finish;
            Active = true;
            return !sameBuild && liveDeployment ? ConstructionCue.Started : ConstructionCue.None;
        }

        internal bool Advance(float? tick, float deltaSeconds)
        {
            if (!Active) return false;
            float previous = Progress;
            float next = tick ?? (_tick + deltaSeconds * BattleMetrics.TicksPerSecond);
            _tick = Mathf.Max(_tick, Mathf.Min(next, _finish));
            return Progress > previous;
        }

        internal static bool TryGetWorkFace(float before, float after, out float side)
        {
            side = 0f;
            // Skip catch-up bursts when the render clock jumps.
            if (after <= before || after - before >= 0.13f) return false;
            if (before < 0.17f && after >= 0.17f) { side = -0.48f; return true; }
            if (before < 0.46f && after >= 0.46f) { side = 0.50f; return true; }
            if (before < 0.79f && after >= 0.79f) { side = -0.22f; return true; }
            return false;
        }

        internal static int CornerMask(int hp, int maxHp)
        {
            if (maxHp <= 0) return 0;
            long current = Mathf.Max(0, hp);
            int mask = 0;
            if (current * 4 <= (long)maxHp * 3) mask |= 1;
            if (current * 2 <= maxHp) mask |= 2;
            if (current * 4 <= maxHp) mask |= 4;
            return mask;
        }
    }
}
