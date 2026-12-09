using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    // Static routes use the same terrain sweep and expanded solid circles as execution.
    // Live troops are handled locally rather than rebuilding the map when a troop moves.
    internal sealed class BattleNavigation
    {
        internal static readonly (int x, int z, int cost)[] Neighbors =
        {
            (1, 0, 10), (-1, 0, 10), (0, 1, 10), (0, -1, 10),
            (1, 1, 14), (1, -1, 14), (-1, 1, 14), (-1, -1, 14),
        };

        private readonly Dictionary<(ForceType, int, BattleFogExploration.TeamGrid), (int revision, Graph graph)> _graphs = new();
        private List<(Vector2Int pos, int radius, bool air)> _solids = new(), _scratch = new();
        private int _scannedTick = -1;
        private int _terrainRevision = -1;

        internal int BodiesRevision { get; private set; }

        internal void InvalidateBodies()
        {
            _scannedTick = -1;
            BodiesRevision++;
        }

        internal Graph For(BattleSimState sim, ForceType force, int radius, TeamType team = TeamType.A)
        {
            if (_scannedTick != sim.CurrentTick)
            {
                _scratch.Clear();
                foreach (var pair in sim.SortedUnits())
                {
                    var unit = pair.Value;
                    if (!MovementCollision.IsFixed(unit)) continue;
                    _scratch.Add((sim.GetPosCm(unit), RTSMovementSystem.RadiusCmOf(unit),
                        MovementCollision.IsOnPlane(unit, ForceType.Fly)));
                }

                bool changed = _scratch.Count != _solids.Count;
                for (int i = 0; i < _scratch.Count && !changed; i++) changed = _scratch[i] != _solids[i];
                if (changed)
                {
                    (_solids, _scratch) = (_scratch, _solids);
                    _graphs.Clear();
                }
                _scannedTick = sim.CurrentTick;
            }
            if (_terrainRevision != sim.Map.TerrainRevision)
            {
                _terrainRevision = sim.Map.TerrainRevision;
                _graphs.Clear();
            }
            var fog = sim.FogFor(team);
            var key = (force, radius, fog);
            int revision = fog?.OpenRevision ?? 0;
            if (!_graphs.TryGetValue(key, out var entry) || entry.revision != revision)
                _graphs[key] = entry = (revision, new Graph(sim.Map, force, radius, _solids, fog));
            return entry.graph;
        }

        internal sealed class Graph
        {
            private readonly BattleMapData _map;
            private readonly BattleFogExploration.TeamGrid _fog;
            private readonly ForceType _force;
            private readonly int _radius, _size;
            private readonly (Vector2Int pos, int radius)[] _solids;
            private readonly int[] _components;
            private readonly int[] _crossings;
            internal readonly int Width, Height;
            internal readonly byte[] Edges;

            internal Graph(BattleMapData map, ForceType force, int radius, List<(Vector2Int pos, int radius, bool air)> solids,
                BattleFogExploration.TeamGrid fog = null)
            {
                _map = map;
                _fog = fog;
                _force = force;
                _radius = radius;
                _size = map.TerrainSizeCm;
                Width = map.TerrainWidth + (map.HasFineTerrain ? 1 : 0);
                Height = map.TerrainHeight + (map.HasFineTerrain ? 1 : 0);
                var expanded = new List<(Vector2Int, int)>();
                foreach (var body in solids)
                    if (body.air == (force == ForceType.Fly)) expanded.Add((body.pos, radius + body.radius));
                _solids = expanded.ToArray();
                int count = Width * Height;
                Edges = new byte[count];
                if (map.HasFineTerrain && force == ForceType.Walk && radius >= _size)
                    _crossings = new int[count * 4];
                _components = new int[count];
                for (int cell = 0; cell < count; cell++)
                    _components[cell] = CanStand(Center(cell)) ? -1 : 0;
                for (int cell = 0; cell < count; cell++)
                {
                    if (_components[cell] == 0) continue;
                    var point = Center(cell);
                    for (int n = 0; n < Neighbors.Length; n++)
                    {
                        int neighbor = Neighbor(cell, n);
                        if (neighbor >= 0 && _components[neighbor] != 0 && CanTravel(point, Center(neighbor)))
                        {
                            Edges[cell] |= (byte)(1 << n);
                            continue;
                        }
                        if (_crossings == null || n >= 4) continue;
                        var (dx, dz, _) = Neighbors[n];
                        if (!BattleTerrainRules.TryCrossing(map, point, dx, dz, radius, radius, out var crossing)) continue;
                        // 路点取落岸之后的第一个格线节点；运动时在精确岸边启动跨步。
                        int x = crossing.Horizontal ? Align(crossing.Landing.x, dx) : cell % Width;
                        int z = crossing.Horizontal ? cell / Width : Align(crossing.Landing.y, dz);
                        if (!InBounds(x, z)) continue;
                        int other = z * Width + x;
                        if (_components[other] != 0 && CanTravel(point, Center(other)))
                        {
                            _crossings[cell * 4 + n] = other + 1;
                            Edges[cell] |= (byte)(1 << n);
                        }
                    }
                }

                var queue = new int[count];
                int component = 0;
                for (int cell = 0; cell < count; cell++)
                {
                    if (_components[cell] != -1) continue;
                    _components[cell] = ++component;
                    int head = 0, tail = 1;
                    queue[0] = cell;
                    while (head < tail)
                    {
                        int current = queue[head++];
                        for (int n = 0; n < Neighbors.Length; n++)
                        {
                            if ((Edges[current] & (1 << n)) == 0) continue;
                            int neighbor = Neighbor(current, n);
                            if (_components[neighbor] != -1) continue;
                            _components[neighbor] = component;
                            queue[tail++] = neighbor;
                        }
                    }
                }
            }

            private int Align(int coordinate, int step)
                => step > 0 ? (coordinate + _size - 1) / _size : coordinate / _size;

            private bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Height;

            internal int Neighbor(int cell, int direction)
            {
                if (_crossings != null && direction < 4 && _crossings[cell * 4 + direction] != 0)
                    return _crossings[cell * 4 + direction] - 1;
                var (dx, dz, _) = Neighbors[direction];
                int x = cell % Width + dx, z = cell / Width + dz;
                return InBounds(x, z) ? z * Width + x : -1;
            }

            internal Vector2Int Center(int cell)
            {
                int offset = _map.HasFineTerrain ? 0 : CellMetrics.CellHalfCm;
                return new Vector2Int(cell % Width * _size + offset, cell / Width * _size + offset);
            }

            internal bool CanStand(Vector2Int point)
            {
                if (!BattleTerrainRules.ClearFogSweep(_map, _fog, point, point, _radius)) return false;
                if (_map.HasFineTerrain
                    ? BattleTerrainRules.CheckFootprint(_map, point, _radius, _force) != BattleTerrainRules.Placement.Allowed
                    : !MovementCollision.CanStandOnTerrain(_map, _force, point)) return false;
                foreach (var body in _solids)
                    if (MovementCollision.Overlaps(point, body.pos, body.radius)) return false;
                return true;
            }

            internal bool CanTravel(Vector2Int from, Vector2Int to)
            {
                if (!BattleTerrainRules.ClearFogSweep(_map, _fog, from, to, _radius)) return false;
                if (!BattleTerrainRules.ClearSweep(_map, _force, from, to, _radius))
                {
                    var delta = to - from;
                    int distance = Math.Abs(delta.x) + Math.Abs(delta.y);
                    if (_crossings == null || distance < 2 * _radius + _size
                        || !BattleTerrainRules.TryCrossing(_map, from, delta.x, delta.y, _radius, _radius, out var crossing)
                        || (to.x - crossing.Landing.x) * Math.Sign(delta.x) < 0
                        || (to.y - crossing.Landing.y) * Math.Sign(delta.y) < 0
                        || !BattleTerrainRules.ClearSweep(_map, _force, from, to, _radius, crossing)) return false;
                }
                foreach (var body in _solids)
                    if (!MovementCollision.CircleAllows(from, to, body.pos, body.radius)) return false;
                return true;
            }

            // Link off-center positions to the graph through actual clear segments, not just their cell labels.
            private int CollectLinks(Vector2Int point, bool departing, Span<int> buffer)
            {
                var cell = _map.TerrainCellAtCm(point.x, point.y);
                int count = 0;
                for (int z = cell.y - 1; z <= cell.y + 1; z++)
                for (int x = cell.x - 1; x <= cell.x + 1; x++)
                {
                    if (!InBounds(x, z)) continue;
                    int index = z * Width + x;
                    if (_components[index] == 0) continue;
                    var center = Center(index);
                    if (departing ? CanTravel(point, center) : CanTravel(center, point)) buffer[count++] = index;
                }
                return count;
            }

            internal bool TryRoute(Vector2Int from, Vector2Int requested, bool clamp, out int start,
                out int end, out Vector2Int destination)
            {
                start = end = -1;
                destination = requested;
                if (_map.width <= 0 || _map.height <= 0) return false;
                bool legal = CanStand(requested);
                if (legal && CanTravel(from, requested)) return true; // No graph vertices needed.
                Span<int> starts = stackalloc int[9];
                int startCount = CollectLinks(from, true, starts);
                Span<int> ends = stackalloc int[9];
                int endCount = legal && startCount > 0 ? CollectLinks(requested, false, ends) : 0;
                long best = long.MaxValue;
                for (int j = 0; j < endCount; j++)
                for (int i = 0; i < startCount; i++)
                {
                    int a = starts[i], b = ends[j];
                    if (_components[a] != _components[b]) continue;
                    long cost = SquareDistance(from, Center(a)) + SquareDistance(requested, Center(b));
                    if (cost >= best) continue;
                    best = cost;
                    start = a;
                    end = b;
                }
                if (end >= 0) return true;
                if (!clamp) return false;

                return TryClampedRoute(from, requested, starts.Slice(0, startCount), out start, out end, out destination);
            }

            private bool TryClampedRoute(Vector2Int from, Vector2Int requested, ReadOnlySpan<int> starts,
                out int start, out int end, out Vector2Int destination)
            {
                int size = _size;
                var bounded = new Vector2Int(Math.Clamp(requested.x, 0, _map.width * CellMetrics.ChunkSizeCm - 1),
                    Math.Clamp(requested.y, 0, _map.height * CellMetrics.ChunkSizeCm - 1));
                start = end = -1;
                bool found = CanStand(from);
                destination = found ? LastLegalPoint(from, bounded) : from;
                long best = found ? SquareDistance(bounded, destination) : long.MaxValue;
                long bestTravel = found ? SquareDistance(from, destination) : long.MaxValue;
                if (best == 0 || starts.IsEmpty) return found;

                long bestStart = long.MaxValue;
                for (int b = 0; b < _components.Length; b++)
                {
                    if (_components[b] == 0) continue;
                    int offset = _map.HasFineTerrain ? size / 2 : 0;
                    int x = b % Width * size - offset, z = b / Width * size - offset;
                    var near = new Vector2Int(Math.Clamp(bounded.x, x, x + size - 1), Math.Clamp(bounded.y, z, z + size - 1));
                    if (SquareDistance(bounded, near) > best) continue;
                    int link = -1;
                    long access = long.MaxValue;
                    foreach (int a in starts)
                    {
                        if (_components[a] != _components[b]) continue;
                        long d = SquareDistance(from, Center(a));
                        if (d >= access) continue;
                        link = a;
                        access = d;
                    }
                    if (link < 0) continue;
                    var point = LastLegalPoint(Center(b), near);
                    long distance = SquareDistance(bounded, point), travel = SquareDistance(from, point);
                    // A shoreline may quantize to 200cm on one side and 199cm on the other.
                    // Don't route around the obstacle just to improve a direct stopping point by 1 cm.
                    if (end < 0 && destination != from && distance > 0 && distance < best
                        && RTSMovementSystem.SqrtI(distance) + 1 >= RTSMovementSystem.SqrtI(best)) continue;
                    if (distance > best || (distance == best && (travel > bestTravel
                        || (travel == bestTravel && (end < 0 || access >= bestStart))))) continue;
                    best = distance;
                    bestTravel = travel;
                    bestStart = access;
                    start = link;
                    end = b;
                    destination = point;
                    found = true;
                }
                return found;
            }

            private Vector2Int LastLegalPoint(Vector2Int from, Vector2Int target)
            {
                if (CanTravel(from, target)) return target;
                var delta = target - from;
                int extent = Math.Max(Math.Abs(delta.x), Math.Abs(delta.y));
                int low = 0, high = extent;
                var last = from;
                // The anchor is legal. Only retain points whose entire approach passes the same sweep.
                while (high - low > 1)
                {
                    int mid = low + (high - low) / 2;
                    var point = from + new Vector2Int((int)((long)delta.x * mid / extent),
                        (int)((long)delta.y * mid / extent));
                    if (CanTravel(from, point))
                    {
                        low = mid;
                        last = point;
                    }
                    else high = mid;
                }
                return last;
            }

            private static long SquareDistance(Vector2Int a, Vector2Int b)
            {
                long dx = (long)a.x - b.x, dz = (long)a.y - b.y;
                return dx * dx + dz * dz;
            }
        }
    }
}
