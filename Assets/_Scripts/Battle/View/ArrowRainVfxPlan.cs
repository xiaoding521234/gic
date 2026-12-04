using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Visual-only timing and placement. Sampling never consumes the battle RNG.</summary>
    internal static class ArrowRainVfxPlan
    {
        internal const string Cue = "arrow_rain";
        internal const string ReleaseCue = "arrow_rain_release";
        internal const float DefaultLeadSeconds = 0.30f;
        internal const float DefaultTailSeconds = 0.05f;
        internal const float DefaultDensity = 3f;
        internal const int MaxArrowsPerWave = 32;

        internal sealed class Cadence
        {
            internal readonly int CastTick;
            internal readonly int[] ImpactTicks;
            private readonly float _releaseTick, _leadTicks, _tailTicks;

            internal Cadence(SkillTimelineClip judgment, int count, int castTick, int rate, float releaseSeconds,
                float leadSeconds, float tailSeconds)
            {
                CastTick = castTick;
                rate = rate > 0 ? rate : BattleMetrics.ReleaseSpeedPerMilleBase;
                float ticksPerClipSecond = BattleMetrics.TicksPerSecond * 1000f / Mathf.Max(500, rate);
                _releaseTick = castTick + Mathf.Max(0f, releaseSeconds) * ticksPerClipSecond;
                _leadTicks = Mathf.Max(0f, leadSeconds) * ticksPerClipSecond;
                _tailTicks = Mathf.Max(0f, tailSeconds) * ticksPerClipSecond;
                ImpactTicks = new int[count];
                for (int i = 0; i < count; i++)
                    ImpactTicks[i] = castTick + BattleMetrics.ReleaseTimelineTicks(judgment.startTime + judgment.hitInterval * i, rate);
            }

            internal float LeadOf(int wave) => Mathf.Clamp(ImpactTicks[wave] - _releaseTick, 0f, _leadTicks);

            internal float TailOf(int wave)
            {
                // Decorative tails must not overrun the next wave, even when haste merges ticks.
                float gap = wave + 1 < ImpactTicks.Length ? ImpactTicks[wave + 1] - ImpactTicks[wave]
                    : wave > 0 ? ImpactTicks[wave] - ImpactTicks[wave - 1] : _tailTicks * 2f;
                return Mathf.Clamp(gap * 0.4f, 0f, _tailTicks);
            }
        }

        internal readonly struct Sample
        {
            internal readonly Vector2 Position;
            internal readonly BattleCell Cell;
            internal readonly float Lead, Tail, Size, Height, Lean, Sway, Phase;
            internal readonly bool Linger;

            internal Sample(Vector2 position, BattleCell cell, bool first, ref Noise noise)
            {
                Position = position;
                Cell = cell;
                Lead = Mathf.Lerp(0.55f, 1f, noise.Next());
                Tail = !first && noise.Next() < 0.35f ? Mathf.Lerp(0.35f, 1f, noise.Next()) : 0f;
                Size = Mathf.Lerp(0.64f, 1.08f, noise.Next());
                Height = Mathf.Lerp(0.72f, 1.18f, noise.Next());
                Lean = Mathf.Lerp(-9f, 9f, noise.Next());
                Sway = Mathf.Lerp(-0.20f, 0.20f, noise.Next());
                Phase = noise.Next();
                Linger = first || (Size > 0.86f && Phase < 0.52f);
            }
        }

        internal static List<Sample> Scatter(BattleMapData map, Vector2Int startMm, Vector2Int endMm,
            int widthMm, int warningId, int wave, float density)
        {
            var start = (Vector2)startMm / TickSkillGeometry.CellMm;
            var run = (Vector2)(endMm - startMm) / TickSkillGeometry.CellMm;
            float length = run.magnitude;
            if (map == null || length <= 0f || density <= 0f) return new List<Sample>();
            int count = Mathf.Clamp(Mathf.RoundToInt(length * density), 1, MaxArrowsPerWave);
            var result = new List<Sample>(count);

            var side = new Vector2(-run.y, run.x) / length;
            float halfWidth = Mathf.Max(0, widthMm) / (2f * TickSkillGeometry.CellMm);
            var noise = new Noise(unchecked((uint)warningId * 0x9e3779b9u ^ (uint)(wave + 1) * 0x85ebca6bu));
            bool leftFirst = noise.Next() < 0.5f;
            for (int i = 0; i < count; i++)
            {
                // Stratify the length to avoid clumping, then jitter over both axes within each stratum.
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float along = (i + Mathf.Lerp(0.04f, 0.96f, noise.Next())) / count;
                    float sign = attempt == 0 ? (((i & 1) == 0) == leftFirst ? -1f : 1f) : (noise.Next() < 0.5f ? -1f : 1f);
                    float across = sign * halfWidth * Mathf.Lerp(0.03f, 0.96f, noise.Next());
                    var point = start + run * along + side * across;
                    var cell = new BattleCell(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
                    if (map.GetTerrainAtCm(Mathf.FloorToInt(point.x * CellMetrics.ChunkSizeCm),
                        Mathf.FloorToInt(point.y * CellMetrics.ChunkSizeCm)) == TileType.None) continue;
                    result.Add(new Sample(point, cell, result.Count == 0, ref noise));
                    break;
                }
            }
            return result;
        }

        internal static float AirProgress(float tick, float launchTick, float arrivalTick)
            => Mathf.Clamp((tick - launchTick) / Mathf.Max(0.01f, arrivalTick - launchTick), 0f, 0.976f);

        // The flight accelerates downwards while keeping horizontal speed constant.
        internal static float FallAt(float progress) => progress * (0.55f + 0.45f * progress);
        internal static float FallSpeedAt(float progress) => 0.55f + 0.90f * progress;

        internal struct Noise
        {
            private uint _state;
            internal Noise(uint seed) => _state = seed == 0 ? 1u : seed;

            internal float Next()
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return (_state >> 8) * (1f / 16777216f);
            }
        }
    }
}
