using System;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    internal static class MovementCollision
    {
        internal enum Obstacle { None, Crowd, Fixed, Enemy }

        internal static ForceType MoveTypeOf(Unit unit)
            => unit.GetUnitComponent<UnitMoveable>()?.NormalMoveType ?? ForceType.Walk;

        internal static bool IsBuilding(Unit unit) => unit.RawData?.unitType == UnitType.Building;

        internal static bool IsFixed(Unit unit)
            => unit != null && (IsBuilding(unit) || BattleSimState.IsDead(unit));

        internal static bool IsOnPlane(Unit unit, ForceType force)
            => (force == ForceType.Fly) == (!IsBuilding(unit) && RTSMovementSystem.IsAirborne(unit));

        internal static bool CanStandOnTerrain(BattleMapData map, ForceType force, Vector2Int pos)
            => BattleMapData.IsPassable(map.GetTerrainAtCm(pos.x, pos.y), force);

        // Compare exact cell-boundary crossing times as fractions. At a shared vertex both side tiles must be open.
        internal static bool TerrainAllows(BattleMapData map, ForceType force, Vector2Int from, Vector2Int to)
        {
            if (from.x < 0 || from.y < 0 || to.x < 0 || to.y < 0) return false;
            const int size = CellMetrics.CellSizeCm;
            int x = from.x / size, z = from.y / size, endX = to.x / size, endZ = to.y / size;
            if (!map.InBounds(x, z)) return false;
            // If ice melts under a unit, allow it to advance within that one tile to reach land.
            // Entering any other impassable tile is still forbidden.
            if (x == endX && z == endZ) return map.HasTile(x, z);
            if (!map.IsPassable(endX, endZ, force)) return false;
            int dx = to.x - from.x, dz = to.y - from.y;
            int sx = Math.Sign(dx), sz = Math.Sign(dz);
            long ax = Math.Abs((long)dx), az = Math.Abs((long)dz);
            while (x != endX || z != endZ)
            {
                long tx = x == endX ? long.MaxValue : Math.Abs((long)(x + (sx > 0 ? 1 : 0)) * size - from.x) * az;
                long tz = z == endZ ? long.MaxValue : Math.Abs((long)(z + (sz > 0 ? 1 : 0)) * size - from.y) * ax;
                if (tx == tz && (!map.IsPassable(x + sx, z, force) || !map.IsPassable(x, z + sz, force)))
                    return false;
                if (tx <= tz) x += sx;
                if (tz <= tx) z += sz;
                if (!map.IsPassable(x, z, force)) return false;
            }
            return true;
        }

        internal static bool Overlaps(Vector2Int point, Vector2Int center, int radius)
        {
            long x = (long)point.x - center.x, z = (long)point.y - center.y;
            return x * x + z * z < (long)radius * radius;
        }

        internal static bool CircleAllows(Vector2Int from, Vector2Int to, Vector2Int center, int radius)
        {
            if (center.x <= Math.Min(from.x, to.x) - radius || center.x >= Math.Max(from.x, to.x) + radius
                || center.y <= Math.Min(from.y, to.y) - radius || center.y >= Math.Max(from.y, to.y) + radius)
                return true;
            long x = (long)from.x - center.x, z = (long)from.y - center.y;
            long dx = to.x - from.x, dz = to.y - from.y;
            long r2 = (long)radius * radius;
            long start = x * x + z * z, dot = x * dx + z * dz;
            // A unit stranded inside a collider can leave, but the segment may never deepen the overlap.
            if (start < r2) return dot >= 0;
            if (dot >= 0) return true;
            long len2 = dx * dx + dz * dz;
            if (-dot >= len2) return !Overlaps(to, center, radius);
            long cross = x * dz - z * dx;
            return cross * cross >= r2 * len2;
        }

        // Run the same centimeter sweep for each waypoint (including the final one) and each held input.
        internal static Vector2Int Advance(BattleSimState sim, Unit unit, Vector2Int from, Vector2Int target,
            Vector2Int heading, Vector2Int? goal, out Obstacle stop)
        {
            var pos = from;
            var delta = target - from;
            var force = MoveTypeOf(unit);
            int extent = Math.Max(Math.Abs(delta.x), Math.Abs(delta.y));
            int radius = RTSMovementSystem.RadiusCmOf(unit);
            stop = Obstacle.None;
            if (extent == 0) return pos;
            // The clear path needs one sweep. Use 1 cm strides only close to contact, to stop at the legal prefix.
            if (FindContact(sim, unit, force, radius, from, target, out _) == Obstacle.None)
            {
                sim.CommitMovement(unit, from, target, walking: true);
                return target;
            }

            var consumed = Vector2Int.zero;
            for (int i = 1; i <= extent; i++)
            {
                var next = new Vector2Int((int)((long)delta.x * i / extent), (int)((long)delta.y * i / extent));
                var stride = next - consumed;
                consumed = next;
                var end = pos + stride;
                var hit = FindContact(sim, unit, force, radius, pos, end, out var other);
                if (hit == Obstacle.None)
                {
                    sim.CommitMovement(unit, pos, end, walking: true);
                    pos = end;
                    continue;
                }

                var crossingHeading = goal.HasValue ? from + heading - pos : AxisCloseTo(heading);
                if (hit == Obstacle.Fixed && force == ForceType.Walk && sim.Map.HasFineTerrain
                    && (crossingHeading.x == 0) != (crossingHeading.y == 0)
                    && !BattleTerrainRules.ClearSweep(sim.Map, force, pos, end, radius)
                    && sim.WaterCrossings.TryBegin(sim, unit, pos, crossingHeading,
                        radius, goal.HasValue, extent - i + 1, out var crossedTo))
                    return crossedTo;

                if (hit == Obstacle.Crowd && (!goal.HasValue || !Overlaps(goal.Value, sim.GetPosCm(other),
                        radius + RTSMovementSystem.RadiusCmOf(other))))
                {
                    int weight = RTSMovementSystem.WeightOf(unit), otherWeight = RTSMovementSystem.WeightOf(other);
                    if (weight > otherWeight && TryYield(sim, unit, other, force, radius, pos, stride, weight, otherWeight))
                    {
                        pos = end;
                        continue;
                    }
                    if (TrySideStep(sim, unit, force, radius, pos, stride, heading, other, out var slide))
                    {
                        sim.CommitMovement(unit, pos, slide, walking: true);
                        pos = slide;
                        continue;
                    }
                    if (weight == otherWeight && TryYield(sim, unit, other, force, radius, pos, stride, weight, otherWeight))
                    {
                        pos = end;
                        continue;
                    }
                }
                else if (!goal.HasValue && hit != Obstacle.Crowd && stride.x != 0 && stride.y != 0)
                {
                    // Held input can retain a free axis against a wall without choosing a new destination.
                    var xSlide = pos + new Vector2Int(stride.x, 0);
                    var zSlide = pos + new Vector2Int(0, stride.y);
                    bool xClear = FindContact(sim, unit, force, radius, pos, xSlide, out _) == Obstacle.None;
                    if (xClear || FindContact(sim, unit, force, radius, pos, zSlide, out _) == Obstacle.None)
                    {
                        var slide = xClear ? xSlide : zSlide;
                        sim.CommitMovement(unit, pos, slide, walking: true);
                        pos = slide;
                        continue;
                    }
                }

                stop = hit;
                break;
            }
            return pos;
        }

        private static Vector2Int AxisCloseTo(Vector2Int heading)
        {
            int x = Math.Abs(heading.x), z = Math.Abs(heading.y);
            if (x >= z * 2) return new Vector2Int(heading.x, 0);
            if (z >= x * 2) return new Vector2Int(0, heading.y);
            return Vector2Int.zero;
        }

        internal static Obstacle FindContact(BattleSimState sim, Unit unit, ForceType force, int radius,
            Vector2Int from, Vector2Int to, out Unit soft, Unit ignored = null,
            BattleTerrainRules.Crossing crossing = default)
        {
            soft = null;
            if (!sim.CanSweepFog(unit, from, to, radius)
                || !BattleTerrainRules.ClearSweep(sim.Map, force, from, to, radius, crossing)
                || sim.WaterCrossings.Blocks(unit, force, from, to, radius)) return Obstacle.Fixed;
            foreach (var pair in sim.SortedUnits())
            {
                var other = pair.Value;
                if (other == null || other == unit || other == ignored) continue;
                var center = sim.GetPosCm(other);
                int touch = radius + RTSMovementSystem.RadiusCmOf(other);
                if (CircleAllows(from, to, center, touch) || !IsOnPlane(other, force)) continue;
                if (IsFixed(other)) return Obstacle.Fixed;
                if (RTSMovementSystem.IsHardBlockerForMover(unit, other)) return Obstacle.Enemy;
                if (soft == null) soft = other;
            }
            return soft != null ? Obstacle.Crowd : Obstacle.None;
        }

        private static bool TrySideStep(BattleSimState sim, Unit unit, ForceType force, int radius, Vector2Int from,
            Vector2Int stride, Vector2Int heading, Unit other, out Vector2Int pos)
        {
            var center = sim.GetPosCm(other);
            var radial = from - center;
            var tangent = new Vector2Int(-radial.y, radial.x);
            var right = new Vector2Int(heading.y, -heading.x);
            long forward = Dot(heading, tangent);
            // Pick the shoulder already being approached; a head-on tie passes on the right of travel.
            if (forward < 0 || (forward == 0 && Dot(right, tangent) < 0)) tangent = -tangent;
            int radiusSum = radius + RTSMovementSystem.RadiusCmOf(other) + 1;
            int length = RTSMovementSystem.SqrtI(Dot(right, right) * 1_000_000);
            int side = Dot(right, tangent) >= 0 ? 1 : -1;
            var shoulder = new Vector2Int((int)((long)right.x * side * radiusSum * 1000 / length),
                (int)((long)right.y * side * radiusSum * 1000 / length));
            // 接近正面接触时先看能否走完整个肩位，不能因墙前还能挪一厘米就扎进死角。
            bool checkClearance = Math.Abs(forward) * 1000 <= (long)length * Math.Max(1, radiusSum / 8);
            if (!ShoulderOpen(shoulder) && ShoulderOpen(-shoulder)) tangent = -tangent;

            if (TryTangentStep(sim, unit, force, radius, from, stride, heading, tangent, false, out pos))
                return true;
            // A blocked shoulder is not a roadblock. Once off-center, do not undo a sidestep
            // unless the alternative makes forward progress; otherwise a narrow gap can cause oscillation.
            return TryTangentStep(sim, unit, force, radius, from, stride, heading, -tangent, forward != 0, out pos);

            bool ShoulderOpen(Vector2Int offset)
            {
                var beyond = center + offset;
                if (!CanStandOnTerrain(sim.Map, force, beyond)) return false;
                if (!checkClearance) return true;
                var alongside = from + offset;
                // 当前接触的友军不参与前瞻；真正执行的每一步仍检查所有碰撞体。
                return FindContact(sim, unit, force, radius, from, alongside, out _, other) == Obstacle.None
                    && FindContact(sim, unit, force, radius, alongside, beyond, out _, other) == Obstacle.None;
            }
        }

        private static bool TryTangentStep(BattleSimState sim, Unit unit, ForceType force, int radius, Vector2Int from,
            Vector2Int stride, Vector2Int heading, Vector2Int tangent, bool requireForward, out Vector2Int pos)
        {
            pos = from;
            long best = 0, bestForward = long.MinValue;
            foreach (var (dx, dz, cost) in BattleNavigation.Neighbors)
            {
                bool diagonal = cost != 10;
                if (diagonal && (stride.x == 0 || stride.y == 0)) continue;
                var step = new Vector2Int(dx, dz);
                int scale = diagonal ? 707 : 1000;
                long alignment = Dot(tangent, step) * scale, progress = Dot(heading, step) * scale;
                if (requireForward && progress <= 0) continue;
                if (alignment <= 0 || alignment < best || (alignment == best && progress <= bestForward)) continue;
                var to = from + step;
                if (FindContact(sim, unit, force, radius, from, to, out _) != Obstacle.None) continue;
                best = alignment;
                bestForward = progress;
                pos = to;
            }
            return pos != from;
        }

        private static long Dot(Vector2Int a, Vector2Int b) => (long)a.x * b.x + (long)a.y * b.y;

        private static bool TryYield(BattleSimState sim, Unit unit, Unit other, ForceType force, int radius,
            Vector2Int from, Vector2Int stride, int weight, int otherWeight)
        {
            if (sim.WaterCrossings.UsesMovementBudget(other.GetUnitComponent<UnitIdentity>().UnitID)) return false;
            var old = sim.GetPosCm(other);
            var moved = old + stride;
            var to = from + stride;
            int otherRadius = RTSMovementSystem.RadiusCmOf(other);
            int touch = radius + otherRadius;
            int share = (int)((long)UnitSeparationSystem.MaxSeparatePerTickCm * weight / (weight + (long)otherWeight));
            int cost = stride.x != 0 && stride.y != 0 ? 2 : 1;
            var id = other.GetUnitComponent<UnitIdentity>().UnitID;
            if (sim.DisplacementUsed(id) + cost > share) return false;
            // One body may yield only if both parts of the exchange fit. No chain may push through a third body.
            if (Overlaps(to, moved, touch)
                || FindContact(sim, other, MoveTypeOf(other), otherRadius, old, moved, out _, unit) != Obstacle.None
                || FindContact(sim, unit, force, radius, from, to, out _, other) != Obstacle.None) return false;
            sim.CommitDisplacement(other, id, old, moved, cost);
            sim.CommitMovement(unit, from, to, walking: true);
            return true;
        }

        internal static bool CanDisplace(BattleSimState sim, Unit unit, Vector2Int from, Vector2Int to)
            => !sim.WaterCrossings.UsesMovementBudget(unit.GetUnitComponent<UnitIdentity>().UnitID)
                && FindContact(sim, unit, MoveTypeOf(unit), RTSMovementSystem.RadiusCmOf(unit), from, to, out _) == Obstacle.None;
    }
}
