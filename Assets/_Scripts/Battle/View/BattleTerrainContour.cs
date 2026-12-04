using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Warps the shared rendering lattice without moving the logical cell centers.</summary>
    internal sealed class BattleTerrainContour
    {
        internal readonly int Steps;
        private readonly float _worldPerTile;
        internal const float ShoreRange = 2.25f;
        private const float OutsideRange = 0.44f;
        private const float CornerCut = 0.235f;
        private const float MaxOffset = 0.39f;

        private enum Boundary : byte { None, Shore, LandRim, LakeRim }
        private enum Region : byte { Void, Land, Lake }

        private struct Knot
        {
            internal Vector2 Offset;
            internal Vector2 First;
            internal Vector2 Second;
            internal bool Smooth;

            internal Vector2 Tangent(Vector2 along)
            {
                if (!Smooth) return along;
                return (along - (Vector2.Dot(along, First) > 0.5f ? Second : First)) * 0.5f;
            }
        }

        private readonly BattleMapData _map;
        internal readonly int Width, Height;
        private readonly Vector2[] _points;
        private readonly float[] _shore;
        private readonly float[] _outside;

        internal BattleTerrainContour(BattleMapData map)
        {
            _map = map;
            Steps = map.HasFineTerrain ? 2 : 4;
            _worldPerTile = 1f / map.TerrainSubdivision;
            Width = map.TerrainWidth * Steps + 1;
            Height = map.TerrainHeight * Steps + 1;
            _points = new Vector2[Width * Height];
            _shore = new float[_points.Length];
            _outside = new float[_points.Length];
            var knots = new Knot[(map.TerrainWidth + 1) * (map.TerrainHeight + 1)];
            for (int z = 0; z <= map.TerrainHeight; z++)
            for (int x = 0; x <= map.TerrainWidth; x++)
                knots[z * (map.TerrainWidth + 1) + x] = MakeKnot(x, z);

            for (int z = 0; z <= map.TerrainHeight; z++)
            for (int x = 0; x <= map.TerrainWidth; x++)
            {
                int index = z * (map.TerrainWidth + 1) + x;
                _points[z * Steps * Width + x * Steps] = knots[index].Offset;
                if (x < map.TerrainWidth) SetEdge(x, z, 1, 0, Horizontal(x, z), knots[index], knots[index + 1]);
                if (z < map.TerrainHeight) SetEdge(x, z, 0, 1, Vertical(x, z), knots[index], knots[index + map.TerrainWidth + 1]);
            }

            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
                FillCell(x * Steps, z * Steps);

            // Check both diagonals before accepting the warp, including islands and checkerboard corners.
            float warp = 1f;
            while (warp > 0.125f && HasFold(warp)) warp *= 0.75f;
            if (HasFold(warp)) warp = 0f;
            for (int z = 0; z < Height; z++)
            for (int x = 0; x < Width; x++)
            {
                int i = z * Width + x;
                _points[i] = Deformed(x, z, warp);
                _shore[i] = (ShoreRange / _worldPerTile) * (ShoreRange / _worldPerTile);
                _outside[i] = (OutsideRange / _worldPerTile) * (OutsideRange / _worldPerTile);
            }

            for (int z = 0; z <= map.TerrainHeight; z++)
            for (int x = 0; x <= map.TerrainWidth; x++)
            {
                if (x < map.TerrainWidth) StampEdge(x, z, 1, 0, Horizontal(x, z));
                if (z < map.TerrainHeight) StampEdge(x, z, 0, 1, Vertical(x, z));
            }
            for (int i = 0; i < _points.Length; i++)
            {
                _shore[i] = Mathf.Sqrt(_shore[i]) * _worldPerTile;
                _outside[i] = Mathf.Sqrt(_outside[i]) * _worldPerTile;
            }
        }

        internal Vector2 Point(int x, int z) => _points[z * Width + x];
        internal float Shore(int x, int z) => _shore[z * Width + x];
        internal float Outside(int x, int z) => _outside[z * Width + x];

        private Knot MakeKnot(int x, int z)
        {
            var knot = new Knot();
            Boundary type = Boundary.None;
            int count = 0;
            bool mixed = false;
            Add(Horizontal(x, z), 1f, 0f);
            Add(Vertical(x, z), 0f, 1f);
            Add(Horizontal(x - 1, z), -1f, 0f);
            Add(Vertical(x, z - 1), 0f, -1f);
            // A pinned junction cannot turn two diagonal cells into a bridge.
            if (count != 2 || mixed) return default;

            knot.Smooth = true;
            float scale = type == Boundary.Shore ? 1f : 0.73f;
            var tangent = knot.First - knot.Second;
            var normal = new Vector2(-tangent.y, tangent.x).normalized;
            float pulse = 0.053f * Mathf.Sin(x * 1.71f + z * 1.14f) + 0.026f * Mathf.Sin(x * 2.91f - z * 2.8f);
            knot.Offset = Limit(((knot.First + knot.Second) * CornerCut + normal * pulse) * scale);
            return knot;

            void Add(Boundary boundary, float dx, float dz)
            {
                if (boundary == Boundary.None) return;
                if (count == 0) { knot.First = new Vector2(dx, dz); type = boundary; }
                else if (count == 1) knot.Second = new Vector2(dx, dz);
                mixed |= boundary != type;
                count++;
            }
        }

        private Boundary Horizontal(int x, int z) => BoundaryOf(RegionAt(x, z - 1), RegionAt(x, z));
        private Boundary Vertical(int x, int z) => BoundaryOf(RegionAt(x - 1, z), RegionAt(x, z));

        private Region RegionAt(int x, int z)
        {
            var tile = _map.GetBaseTerrain(x, z);
            if (tile == TileType.None) return Region.Void;
            return BattleTerrainSurface.IsWater(tile) ? Region.Lake : Region.Land;
        }

        private static Boundary BoundaryOf(Region a, Region b)
        {
            if (a == b) return Boundary.None;
            if (a != Region.Void && b != Region.Void) return Boundary.Shore;
            return a == Region.Land || b == Region.Land ? Boundary.LandRim : Boundary.LakeRim;
        }

        private void SetEdge(int x, int z, int dx, int dz, Boundary type, Knot from, Knot to)
        {
            int start = z * Steps * Width + x * Steps, stride = dz * Width + dx;
            if (type == Boundary.None)
            {
                for (int s = 1; s < Steps; s++)
                    _points[start + stride * s] = Vector2.Lerp(from.Offset, to.Offset, (float)s / Steps);
                return;
            }

            var axis = new Vector2(dx, dz);
            var m0 = from.Tangent(axis) - axis;
            var m1 = to.Tangent(axis * -1f) * -1f - axis;
            float ripple = 0.051f * Mathf.Sin(x * 2.5f + z * 2.1f + dx * 0.87f)
                + 0.027f * Mathf.Sin(x * 5.47f - z * 4.6f);
            if (type != Boundary.Shore) ripple *= 0.64f;
            for (int s = 1; s < Steps; s++)
            {
                float t = (float)s / Steps;
                float u = 1f - t, ease = t * u;
                var offset = Vector2.Lerp(from.Offset, to.Offset, t * t * (3f - 2f * t))
                    + m0 * (ease * u) - m1 * (ease * t)
                    + new Vector2(-dz, dx) * (ripple * 16f * ease * ease);
                _points[start + stride * s] = Limit(offset);
            }
        }

        private void FillCell(int x, int z)
        {
            // Coons interpolation joins the four curves, then a bubble term pins the center.
            var center = Interior(Steps / 2, Steps / 2);
            for (int j = 1; j < Steps; j++)
            for (int i = 1; i < Steps; i++)
            {
                float u = (float)i / Steps, v = (float)j / Steps;
                _points[(z + j) * Width + x + i] = Limit(Interior(i, j) - center * (16f * u * (1f - u) * v * (1f - v)));
            }

            Vector2 Interior(int i, int j)
            {
                float u = (float)i / Steps, v = (float)j / Steps;
                var horizontal = Vector2.Lerp(Point(x + i, z), Point(x + i, z + Steps), v);
                var vertical = Vector2.Lerp(Point(x, z + j), Point(x + Steps, z + j), u);
                var corners = Vector2.Lerp(Vector2.Lerp(Point(x, z), Point(x + Steps, z), u),
                    Vector2.Lerp(Point(x, z + Steps), Point(x + Steps, z + Steps), u), v);
                return horizontal + vertical - corners;
            }
        }

        private Vector2 Deformed(int x, int z, float warp) => new Vector2((float)x / Steps, (float)z / Steps) + Point(x, z) * warp;

        private bool HasFold(float warp)
        {
            float minCross = 0.12f / (Steps * Steps);
            for (int z = 0; z < Height - 1; z++)
            for (int x = 0; x < Width - 1; x++)
            {
                var a = Deformed(x, z, warp); var b = Deformed(x + 1, z, warp);
                var c = Deformed(x + 1, z + 1, warp); var d = Deformed(x, z + 1, warp);
                if (Cross(b - a, c - b) < minCross || Cross(c - b, d - c) < minCross
                    || Cross(d - c, a - d) < minCross || Cross(a - d, b - a) < minCross)
                    return true;
            }
            return false;
        }

        private void StampEdge(int x, int z, int dx, int dz, Boundary type)
        {
            if (type != Boundary.Shore && type != Boundary.LandRim) return;
            float reach = (type == Boundary.Shore ? ShoreRange : OutsideRange) / _worldPerTile + MaxOffset;
            var destination = type == Boundary.Shore ? _shore : _outside;
            int sx = x * Steps, sz = z * Steps;
            for (int s = 0; s < Steps; s++)
            {
                var a = Point(sx + dx * s, sz + dz * s);
                var b = Point(sx + dx * (s + 1), sz + dz * (s + 1));
                var ab = b - a;
                float invLength = 1f / ab.sqrMagnitude;
                int minX = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach) * Steps));
                int maxX = Mathf.Min(Width - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach) * Steps));
                int minZ = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach) * Steps));
                int maxZ = Mathf.Min(Height - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach) * Steps));
                for (int j = minZ; j <= maxZ; j++)
                for (int i = minX; i <= maxX; i++)
                {
                    int index = j * Width + i;
                    var delta = _points[index] - a;
                    var projection = ab * Mathf.Clamp01(Vector2.Dot(delta, ab) * invLength);
                    destination[index] = Mathf.Min(destination[index], (delta - projection).sqrMagnitude);
                }
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        private static Vector2 Limit(Vector2 offset) => Vector2.ClampMagnitude(offset, MaxOffset);
    }
}
