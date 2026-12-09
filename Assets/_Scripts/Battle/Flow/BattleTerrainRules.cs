using System;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    internal static class BattleTerrainRules
    {
        internal enum Placement { Allowed, OutsideMap, Unsupported, Unstable, OutsideDeployment, Occupied, Unavailable, Unexplored }

        internal static Sweep FogSweep(BattleMapData map, Vector2Int from, Vector2Int to, int radius)
            => new Sweep(CellMetrics.ChunkSizeCm, map.width, map.height, from, to, Math.Max(1, radius));

        internal static bool ClearFogSweep(BattleMapData map, BattleFogExploration.TeamGrid fog,
            Vector2Int from, Vector2Int to, int radius)
        {
            if (fog == null) return true;
            if (!FitsBounds(map, from, radius) || !FitsBounds(map, to, radius)) return false;
            var sweep = FogSweep(map, from, to, radius);
            for (int z = sweep.MinZ; z <= sweep.MaxZ; z++)
            for (int x = sweep.MinX; x <= sweep.MaxX; x++)
                if (!fog.IsOpen(x, z) && sweep.Overlaps(x, z)) return false;
            return true;
        }

        internal static Placement CheckFootprint(BattleMapData map, Vector2Int point, int radius, ForceType force,
            bool requireStable = false)
        {
            if (!FitsBounds(map, point, radius)) return Placement.OutsideMap;
            if (!map.HasFineTerrain)
                return MovementCollision.CanStandOnTerrain(map, force, point) ? Placement.Allowed : Placement.Unsupported;
            var footprint = new Sweep(map, point, point, radius);
            bool unstable = false;
            for (int z = footprint.MinZ; z <= footprint.MaxZ; z++)
            for (int x = footprint.MinX; x <= footprint.MaxX; x++)
            {
                var tile = map.GetTerrain(x, z);
                if ((requireStable && tile == TileType.ThinIce) || !BattleMapData.IsPassable(tile, force))
                {
                    if (!footprint.Overlaps(x, z)) continue;
                    if (tile == TileType.None) return Placement.OutsideMap;
                    if (!BattleMapData.IsPassable(tile, force)) return Placement.Unsupported;
                    unstable = true;
                }
            }
            return unstable ? Placement.Unstable : Placement.Allowed;
        }

        internal static bool ClearSweep(BattleMapData map, ForceType force, Vector2Int from, Vector2Int to,
            int radius, Crossing crossing = default, bool evacuating = false)
        {
            if (!map.HasFineTerrain) return MovementCollision.TerrainAllows(map, force, from, to);
            if (!FitsBounds(map, from, radius) || !FitsBounds(map, to, radius)) return false;
            var sweep = new Sweep(map, from, to, radius);
            var initial = evacuating ? new Sweep(map, from, from, radius) : default;
            for (int z = sweep.MinZ; z <= sweep.MaxZ; z++)
            for (int x = sweep.MinX; x <= sweep.MaxX; x++)
            {
                var tile = map.GetTerrain(x, z);
                if (BattleMapData.IsPassable(tile, force)) continue;
                int axis = crossing.Horizontal ? x : z;
                if (crossing.Valid && axis >= crossing.FirstWater && axis <= crossing.LastWater
                    && BattleMapData.IsWater(tile)) continue;
                // 应急撤离只容许离开原本压住的不通行格，不容许扫过其它水格或虚空。
                if (evacuating && initial.Overlaps(x, z)) continue;
                if (sweep.Overlaps(x, z)) return false;
            }
            return true;
        }

        internal readonly struct Crossing
        {
            internal readonly Vector2Int Takeoff, Landing;
            internal readonly int FirstWater, LastWater;
            internal readonly bool Horizontal;
            internal bool Valid => Takeoff != Landing;

            internal Crossing(Vector2Int takeoff, Vector2Int landing, int firstWater, int lastWater, bool horizontal)
            {
                Takeoff = takeoff;
                Landing = landing;
                FirstWater = firstWater;
                LastWater = lastWater;
                Horizontal = horizontal;
            }
        }

        internal static bool TryCrossing(BattleMapData map, Vector2Int from, int dx, int dz,
            int radius, int limit, out Crossing crossing)
        {
            crossing = default;
            int size = map.TerrainSizeCm;
            if (!map.HasFineTerrain || limit < size || (dx == 0) == (dz == 0)) return false;
            bool horizontal = dx != 0;
            int step = Math.Sign(horizontal ? dx : dz);
            int at = horizontal ? from.x : from.y;
            int lateral = horizontal ? from.y : from.x;
            int fixedCell = BattleMapData.FloorDiv(lateral, size);
            var startTile = At(BattleMapData.FloorDiv(at, size));
            if (!BattleMapData.IsPassable(startTile, ForceType.Walk)) return false;

            int i = BattleMapData.FloorDiv(at, size) + step;
            int entry = Edge(i);
            while ((entry - at) * step <= radius + size)
            {
                var tile = At(i);
                if (BattleMapData.IsWater(tile)) break;
                if (!BattleMapData.IsPassable(tile, ForceType.Walk)) return false;
                i += step;
                entry = Edge(i);
            }
            if ((entry - at) * step < radius || (entry - at) * step > radius + size) return false;

            int waterStart = i;
            do
            {
                i += step;
                if (Math.Abs(i - waterStart) * size > limit) return false;
            } while (BattleMapData.IsWater(At(i)));
            if (!BattleMapData.IsPassable(At(i), ForceType.Walk)) return false;

            int exit = Edge(i);
            var takeoff = Point(entry - step * radius);
            var landing = Point(exit + step * radius);
            int endWater = i - step;
            var route = new Crossing(takeoff, landing, Math.Min(waterStart, endWater), Math.Max(waterStart, endWater), horizontal);
            if (CheckFootprint(map, takeoff, radius, ForceType.Walk) != Placement.Allowed
                || CheckFootprint(map, landing, radius, ForceType.Walk) != Placement.Allowed
                || !ClearSweep(map, ForceType.Walk, takeoff, landing, radius, route)) return false;
            crossing = route;
            return true;

            int Edge(int along) => (along + (step < 0 ? 1 : 0)) * size;
            TileType At(int along) => horizontal ? map.GetTerrain(along, fixedCell) : map.GetTerrain(fixedCell, along);
            Vector2Int Point(int along) => horizontal ? new Vector2Int(along, lateral) : new Vector2Int(lateral, along);
        }

        internal static bool FitsBounds(BattleMapData map, Vector2Int point, int radius)
            => point.x >= radius && point.y >= radius && point.x < map.width * CellMetrics.ChunkSizeCm
                && point.y < map.height * CellMetrics.ChunkSizeCm
                && point.x <= map.width * CellMetrics.ChunkSizeCm - radius
                && point.y <= map.height * CellMetrics.ChunkSizeCm - radius;

        // 用真实圆与方格相交，不把圆的包围方框当占地；贴边不算重叠。
        internal readonly struct Sweep
        {
            private readonly Vector2Int _from, _to;
            private readonly int _size, _radius;
            internal readonly int MinX, MaxX, MinZ, MaxZ;

            internal Sweep(BattleMapData map, Vector2Int from, Vector2Int to, int radius)
                : this(map.TerrainSizeCm, map.TerrainWidth, map.TerrainHeight, from, to, radius) { }

            internal Sweep(int size, int width, int height, Vector2Int from, Vector2Int to, int radius)
            {
                _from = from; _to = to; _size = size; _radius = radius;
                MinX = Math.Max(0, (Math.Min(from.x, to.x) - radius) / size);
                MinZ = Math.Max(0, (Math.Min(from.y, to.y) - radius) / size);
                MaxX = Math.Min(width - 1, (Math.Max(from.x, to.x) + radius) / size);
                MaxZ = Math.Min(height - 1, (Math.Max(from.y, to.y) + radius) / size);
            }

            internal bool Overlaps(int x, int z)
            {
                int left = x * _size, bottom = z * _size, right = left + _size, top = bottom + _size;
                if (Math.Max(_from.x, _to.x) <= left - _radius || Math.Min(_from.x, _to.x) >= right + _radius
                    || Math.Max(_from.y, _to.y) <= bottom - _radius || Math.Min(_from.y, _to.y) >= top + _radius)
                    return false;
                long r2 = (long)_radius * _radius;
                if (_from.x == _to.x || _from.y == _to.y)
                {
                    long dx = Gap(Math.Min(_from.x, _to.x), Math.Max(_from.x, _to.x), left, right);
                    long dz = Gap(Math.Min(_from.y, _to.y), Math.Max(_from.y, _to.y), bottom, top);
                    return dx * dx + dz * dz < r2;
                }
                if (NearRect(_from, left, bottom, right, top, r2) || NearRect(_to, left, bottom, right, top, r2)) return true;
                var a = new Vector2Int(left, bottom); var b = new Vector2Int(right, bottom);
                var c = new Vector2Int(right, top); var d = new Vector2Int(left, top);
                long ca = Cross(_from, _to, a), cb = Cross(_from, _to, b);
                long cc = Cross(_from, _to, c), cd = Cross(_from, _to, d);
                bool hitsVertical = (Math.Min(_from.y, _to.y) <= top && Math.Max(_from.y, _to.y) >= bottom)
                    && ((Between(left, _from.x, _to.x) && BetweenZero(ca, cd))
                        || (Between(right, _from.x, _to.x) && BetweenZero(cb, cc)));
                bool hitsHorizontal = (Math.Min(_from.x, _to.x) <= right && Math.Max(_from.x, _to.x) >= left)
                    && ((Between(bottom, _from.y, _to.y) && BetweenZero(ca, cb))
                        || (Between(top, _from.y, _to.y) && BetweenZero(cd, cc)));
                return hitsVertical || hitsHorizontal || !MovementCollision.CircleAllows(_from, _to, a, _radius)
                    || !MovementCollision.CircleAllows(_from, _to, b, _radius)
                    || !MovementCollision.CircleAllows(_from, _to, c, _radius)
                    || !MovementCollision.CircleAllows(_from, _to, d, _radius);
            }

            private static bool NearRect(Vector2Int p, int left, int bottom, int right, int top, long r2)
            {
                long dx = Gap(p.x, p.x, left, right), dz = Gap(p.y, p.y, bottom, top);
                return dx * dx + dz * dz < r2;
            }

            private static int Gap(int min, int max, int low, int high) => Math.Max(0, Math.Max(low - max, min - high));
            private static long Cross(Vector2Int a, Vector2Int b, Vector2Int c)
                => (long)(b.x - a.x) * (c.y - a.y) - (long)(b.y - a.y) * (c.x - a.x);
            private static bool BetweenZero(long a, long b) => (a <= 0 && b >= 0) || (a >= 0 && b <= 0);
            private static bool Between(int v, int a, int b) => v >= Math.Min(a, b) && v <= Math.Max(a, b);
        }
    }
}
