using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>逐拍技能的毫米几何；判定与预警使用同一条截断后的线。</summary>
    internal static class TickSkillGeometry
    {
        internal const int Fraction = 1024;
        internal const int CellMm = CellMetrics.CellSizeCm * 10;

        internal static bool IsEnabled(bool enabled, SkillConfig.SkillData skill)
            => enabled && skill?.timeline != null && skill.timeline.resolveJudgmentOnTick
                && skill.timeline.clips?.Exists(c => c?.trackType == SkillTrackType.Judgment
                    && c.kind == (int)SkillJudgmentKind.SectorBurst90) != true;

        internal static List<SkillTimelineClip> JudgmentClips(SkillTimelineAsset timeline, out bool isBurst)
        {
            var clips = SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineBurst);
            if (clips.Count == 0) clips = SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.SectorBurst90);
            isBurst = clips.Count > 0;
            return isBurst ? clips : SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineProjectile);
        }

        internal static int SplashMmOf(SkillConfig.SkillData skill) => skill.GetInt(SkillParamKey.AoERadius, 0) * 10;

        internal readonly struct LineSpec
        {
            internal readonly int RangeCm, SpeedCm, DiameterMm;
            internal readonly bool IsSector;
            internal bool IsProjectile => SpeedCm > 0;

            internal LineSpec(SkillTimelineClip clip, bool isBurst)
            {
                RangeCm = clip != null && clip.maxRange > 0 ? clip.maxRange : ProjectileRule.MaxRange;
                SpeedCm = isBurst ? 0 : clip != null && clip.projectileSpeed > 0f
                    ? Math.Max(1, Mathf.RoundToInt(clip.projectileSpeed)) : BattleMetrics.ProjectileSpeedCmPerSecond;
                DiameterMm = Mathf.RoundToInt((clip?.hitDiameter ?? 0f) * CellMm);
                IsSector = clip?.kind == (int)SkillJudgmentKind.SectorBurst90;
            }

            internal int HitRadiusMm(int bodyRadiusMm) => DiameterMm > 0 ? DiameterMm / 2 : bodyRadiusMm;
        }

        /// <summary>A 90-degree sector clipped ray by ray, not at the first obstacle on its axis.</summary>
        internal readonly struct Sector
        {
            private const int HalfSteps = 32;
            private readonly BattleMapData _map;
            private readonly Vector2Int _aim, _side;
            private readonly int _radius;
            internal readonly Vector2Int Start;

            internal Sector(BattleMapData map, Vector2Int start, Vector2Int aim, int rangeCm)
            {
                _map = map;
                Start = start;
                _aim = aim == Vector2Int.zero ? Vector2Int.right : aim;
                _side = new Vector2Int(-_aim.y, _aim.x);
                _radius = rangeCm * 10;
            }

            private Vector2Int RayEnd(Vector2Int direction)
            {
                // Keep sub-unit precision when projecting the direction; no trig in the simulation.
                int length = RTSMovementSystem.SqrtI(Squared(direction) * 1024L);
                return Start + At(Vector2Int.zero, direction * 32, _radius, Math.Max(1, length));
            }

            private Vector2Int ClipRay(Vector2Int direction, List<CellSpan> spans = null)
                => Trace(_map, Start, RayEnd(direction), spans);

            private Vector2Int RimDirection(int step) => _aim * HalfSteps + _side * step;

            internal Vector2Int AxisEnd => ClipRay(_aim);

            internal void SampleRim(List<Vector2Int> rim)
            {
                rim.Clear();
                for (int i = -HalfSteps; i <= HalfSteps; i++)
                    rim.Add(ClipRay(RimDirection(i)));
            }

            internal List<BattleCell> SweptCells()
            {
                var cells = new List<BattleCell>();
                var seen = new HashSet<BattleCell>();
                var spans = new List<CellSpan>();
                for (int i = -HalfSteps; i <= HalfSteps; i++)
                {
                    spans.Clear();
                    ClipRay(RimDirection(i), spans);
                    foreach (var span in spans)
                        if (seen.Add(span.Cell)) cells.Add(span.Cell);
                }
                return cells;
            }

            internal bool HitsTarget(Vector2Int center, int bodyRadiusMm)
            {
                var offset = center - Start;
                long distanceSq = Squared(offset);
                long limit = (long)_radius + bodyRadiusMm;
                if (distanceSq > limit * limit) return false;
                long front = (long)offset.x * _aim.x + (long)offset.y * _aim.y;
                long side = (long)offset.x * _side.x + (long)offset.y * _side.y;
                bool Hits(Vector2Int from, Vector2Int end) => from != end
                    && TryContact(from - center, end - center, bodyRadiusMm, out _);
                if (front >= Math.Abs(side))
                {
                    if (offset == Vector2Int.zero)
                    {
                        var cell = TerrainCellAt(_map, Start);
                        return _map.HasTerrain(cell.x, cell.y);
                    }
                    var end = distanceSq <= (long)_radius * _radius ? center : RayEnd(offset);
                    var clipped = Trace(_map, Start, end);
                    if (clipped == end || Hits(Start, clipped)) return true;
                }
                else
                {
                    // A body that doesn't touch either unclipped flank cannot overlap the sector.
                    var near = side < 0 ? _aim - _side : _aim + _side;
                    var far = _aim * 2 - near;
                    if (!Hits(Start, RayEnd(near)) && !Hits(Start, RayEnd(far))) return false;
                }
                // A circle partly in the shadow of a void may still touch a neighboring clear ray.
                for (int i = -HalfSteps; i <= HalfSteps; i++)
                    if (Hits(Start, ClipRay(RimDirection(i)))) return true;
                return false;
            }
        }

        internal readonly struct Line
        {
            internal readonly Vector2Int Start, End;
            internal readonly LineSpec Spec;
            internal readonly int LengthMm;

            // resolvedAim 已经过 AimVectorOf 的归一；保留既有几何入口的第二次量化。
            internal Line(BattleMapData map, Vector2Int startMm, Vector2Int resolvedAim, LineSpec spec,
                List<CellSpan> spans = null)
            {
                Spec = spec;
                Start = startMm;
                var aim = SkillHitResolver.NormalizePerMille(resolvedAim.x, resolvedAim.y);
                End = Trace(map, startMm, startMm + At(Vector2Int.zero, aim, spec.RangeCm * 10, 1000), spans);
                LengthMm = RTSMovementSystem.SqrtI(Squared(End - Start));
            }

            internal bool HitsBurstTarget(Vector2Int center, int bodyRadiusMm)
            {
                if (LengthMm == 0) return false;
                if (Spec.DiameterMm <= 0)
                    return TryContact(Start - center, End - center, bodyRadiusMm, out _);

                long halfWidth = Spec.DiameterMm / 2;
                if (center.x < Math.Min(Start.x, End.x) - halfWidth || center.x > Math.Max(Start.x, End.x) + halfWidth
                    || center.y < Math.Min(Start.y, End.y) - halfWidth || center.y > Math.Max(Start.y, End.y) + halfWidth)
                    return false;
                // 固定宽度整线按中心点判定：投影不能越过两端，横向距离不超过半宽。
                var run = End - Start;
                var offset = center - Start;
                long lengthSq = Squared(run);
                long along = (long)offset.x * run.x + (long)offset.y * run.y;
                if (along < 0 || along > lengthSq) return false;
                long cross = (long)offset.x * run.y - (long)offset.y * run.x;
                return cross * cross <= halfWidth * halfWidth * lengthSq;
            }

            internal FlightStep StepAt(int age)
            {
                int previous = Math.Max(0, age - 1) * Spec.SpeedCm * 10 / BattleMetrics.TicksPerSecond;
                int distance = age * Spec.SpeedCm * 10 / BattleMetrics.TicksPerSecond;
                int endDistance = Math.Min(distance, LengthMm);
                var from = At(Start, End, previous, Math.Max(1, LengthMm));
                var to = At(Start, End, endDistance, Math.Max(1, LengthMm));
                int activeFraction = age > 0 && distance > previous
                    ? (endDistance - previous) * Fraction / (distance - previous) : Fraction;
                return new FlightStep(from, to, activeFraction, distance >= LengthMm);
            }

            internal int LastFlightAge => AgeAtDistance(LengthMm);

            internal bool TryStationaryContact(Vector2Int center, int bodyRadiusMm, int lastAge,
                out int age, out int fraction)
            {
                age = 0;
                fraction = 0;
                if (LengthMm == 0) return false;
                int radius = Spec.HitRadiusMm(bodyRadiusMm);
                var delta = End - Start;
                if (!ClipFlightAxis(Start.x, delta.x, center.x, radius, ref age, ref lastAge)
                    || !ClipFlightAxis(Start.y, delta.y, center.y, radius, ref age, ref lastAge)) return false;
                for (; age <= lastAge; age++)
                    if (StepAt(age).TouchesCircle(center, center, radius, out fraction)) return true;
                return false;
            }

            // 只扫过受击圆包围盒的拍。用 At 的整数取整反推拍区间，斜线相切也不漏检。
            private bool ClipFlightAxis(int origin, int delta, int center, int radius, ref int firstAge, ref int lastAge)
            {
                if (delta == 0) return Math.Abs(center - origin) <= radius;
                int span = Math.Abs(delta);
                int along = delta > 0 ? center - origin : origin - center;
                int lo = along - radius, hi = along + radius;
                if (hi < 0 || lo > span) return false;
                if (lo > 0) firstAge = Math.Max(firstAge, AgeAtAxisDistance(lo, span));
                // 本拍末端越过 hi，仍可能在该拍内命中；下拍才一定在包围盒之外。
                if (hi < span) lastAge = Math.Min(lastAge, AgeAtAxisDistance(hi + 1, span));
                return firstAge <= lastAge;
            }

            private int AgeAtAxisDistance(int offset, int span)
                => AgeAtDistance((int)(((long)offset * LengthMm + span - 1) / span));

            private int AgeAtDistance(int distanceMm)
            {
                long speedMm = Spec.SpeedCm * 10L;
                return (int)(((long)distanceMm * BattleMetrics.TicksPerSecond + speedMm - 1) / speedMm);
            }
        }

        internal readonly struct FlightStep
        {
            internal readonly Vector2Int Start, End;
            internal readonly int ActiveFraction;
            internal readonly bool ReachedEnd;

            internal FlightStep(Vector2Int start, Vector2Int end, int activeFraction, bool reachedEnd)
            {
                Start = start;
                End = end;
                ActiveFraction = activeFraction;
                ReachedEnd = reachedEnd;
            }

            internal bool TouchesCircle(Vector2Int before, Vector2Int after, int radiusMm, out int fraction)
                => TryContact(Start - before, End - At(before, after, ActiveFraction), radiusMm, out fraction);

            internal bool TouchesTrace(BattleSimState.MovementTrace trace, int radiusMm, out int fraction)
            {
                int from = 0;
                for (int i = 1; i < trace.Points.Count; i++)
                {
                    int boundary = trace.FractionAt(i);
                    int to = Math.Min(boundary, ActiveFraction);
                    var targetStart = trace.Points[i - 1] * 10;
                    var targetEnd = trace.Points[i] * 10;
                    if (to < boundary) targetEnd = At(targetStart, targetEnd, to - from, boundary - from);
                    var arrowStart = At(Start, End, from, ActiveFraction);
                    var arrowEnd = At(Start, End, to, ActiveFraction);
                    if (TryContact(arrowStart - targetStart, arrowEnd - targetEnd, radiusMm, out int local))
                    {
                        fraction = (from * Fraction + (to - from) * local) / ActiveFraction;
                        return true;
                    }
                    if (to == ActiveFraction) break; // 射程耗尽后不再扫后续位移。
                    from = to;
                }
                fraction = 0;
                return false;
            }

            internal Vector2Int PointAt(int fraction) => At(Start, End, fraction);
        }

        internal static bool ContactPrecedes(int fraction, string unitId, int bestFraction, string bestId)
            => fraction < bestFraction || (fraction == bestFraction && string.CompareOrdinal(unitId, bestId) < 0);

        internal static bool InSplash(Vector2Int point, Vector2Int center, int aoeMm)
            => aoeMm > 0 && Squared(center - point) <= (long)aoeMm * aoeMm;

        internal static int RadiusMm(float cylinderDiameter) => Mathf.RoundToInt(cylinderDiameter * CellMm / 2f);

        internal static BattleCell CellAt(Vector2Int point) => CellAt(point, CellMm);

        internal static BattleCell TerrainCellAt(BattleMapData map, Vector2Int point) => CellAt(point, map.TerrainSizeCm * 10);

        private static BattleCell CellAt(Vector2Int point, int size)
            => new BattleCell(BattleMapData.FloorDiv(point.x, size), BattleMapData.FloorDiv(point.y, size));

        internal readonly struct CellSpan
        {
            internal readonly BattleCell Cell;
            internal readonly Vector2Int Start, End;

            internal CellSpan(BattleCell cell, Vector2Int start, Vector2Int end)
            {
                Cell = cell;
                Start = start;
                End = end;
            }
        }

        // 只计实际穿过的格；恰好经过角点不算进入两侧格。
        internal static Vector2Int Trace(BattleMapData map, Vector2Int start, Vector2Int end,
            List<CellSpan> spans = null)
        {
            if (map == null) return start;
            int size = map.TerrainSizeCm * 10;
            var cell = CellAt(start, size);
            int dx = end.x - start.x, dz = end.y - start.y;
            int sx = Math.Sign(dx), sz = Math.Sign(dz);
            int ax = Math.Abs(dx), az = Math.Abs(dz);
            int nx = sx > 0 ? (cell.x + 1) * size - start.x : start.x - cell.x * size;
            int nz = sz > 0 ? (cell.y + 1) * size - start.y : start.y - cell.y * size;
            var entered = start;
            while (map.HasTerrain(cell.x, cell.y))
            {
                long cross = (long)nx * az - (long)nz * ax;
                bool stepX = sx != 0 && (sz == 0 || cross <= 0);
                bool stepZ = sz != 0 && (sx == 0 || cross >= 0);
                bool atEnd = (!stepX && !stepZ) || (stepX ? nx >= ax : nz >= az);
                var next = atEnd ? end : stepX
                    ? new Vector2Int(start.x + sx * nx, start.y + (int)((long)dz * nx / ax))
                    : new Vector2Int(start.x + (int)((long)dx * nz / az), start.y + sz * nz);
                if (entered != next) spans?.Add(new CellSpan(cell, entered, next));
                if (atEnd) return end;
                entered = next;
                if (stepX) { cell.x += sx; nx += size; }
                if (stepZ) { cell.y += sz; nz += size; }
            }
            return entered;
        }

        internal static Vector2Int At(Vector2Int from, Vector2Int to, int numerator, int denominator = Fraction)
            => new Vector2Int(from.x + (int)((long)(to.x - from.x) * numerator / denominator),
                from.y + (int)((long)(to.y - from.y) * numerator / denominator));

        /// <summary>相对运动线段是否穿过以零为圆心的圆，并返回首次相交的拍内比例。</summary>
        internal static bool TryContact(Vector2Int start, Vector2Int end, int radiusMm, out int fraction)
        {
            fraction = 0;
            // 先裁掉远处单位，缩小后续乘积的数值范围。
            if ((start.x > radiusMm && end.x > radiusMm) || (start.x < -radiusMm && end.x < -radiusMm)
                || (start.y > radiusMm && end.y > radiusMm) || (start.y < -radiusMm && end.y < -radiusMm)) return false;
            long r2 = (long)radiusMm * radiusMm;
            if (Squared(start) <= r2) return true;
            long dx = (long)end.x - start.x, dz = (long)end.y - start.y;
            long span2 = dx * dx + dz * dz;
            long toward = -(start.x * dx + start.y * dz);
            if (toward <= 0) return false;

            int closest;
            if (toward >= span2)
            {
                if (Squared(end) > r2) return false;
                closest = Fraction;
            }
            else
            {
                long cross = start.x * dz - start.y * dx;
                if (cross * cross > r2 * span2) return false;
                closest = (int)((toward * Fraction + span2 / 2) / span2);
            }

            // 相切可能落在两个定点刻度之间；是否命中以上面的精确距离为准。
            int low = 0, high = closest;
            long scaledRadius2 = r2 * Fraction * Fraction;
            while (low < high)
            {
                int mid = (low + high) / 2;
                long x = (long)start.x * Fraction + dx * mid;
                long z = (long)start.y * Fraction + dz * mid;
                if (x * x + z * z <= scaledRadius2) high = mid;
                else low = mid + 1;
            }
            fraction = high;
            return true;
        }

        internal static long Squared(Vector2Int point) => (long)point.x * point.x + (long)point.y * point.y;
    }
}
