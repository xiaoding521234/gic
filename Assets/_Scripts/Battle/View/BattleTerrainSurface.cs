using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>岸坡、湖床和绘制权重只服务表现层，不写回地图或碰撞。</summary>
    internal sealed class BattleTerrainSurface
    {
        internal int Steps => _contour.Steps;
        private const float ShoreSlopeWidth = 0.82f;
        // 与 Painted Lake 的岸边波幅衰减一致。浪在坡脚收平，不需要水边挡墙。
        private const float WaveFadeWidth = 0.62f;
        private const byte Land = 1, Lake = 2;
        private readonly BattleMapData _map;
        private readonly float _worldPerTile, _halfWidth, _halfHeight;
        private readonly BattleTerrainContour _contour;
        private readonly float[] _heights;
        private readonly Vector4[] _low, _high;
        private readonly Vector4[] _finishes, _tint, _waterTint;
        private readonly Vector4[] _scenery;
        internal BattleLandscape Landscape { get; }
        internal float HighestGround { get; }
        internal float WaterLevel { get; }

        internal BattleTerrainSurface(BattleMapData map, float landLevel, float waterLevel,
            BattleTerrainStamp[] stamps = null, BattleMapData opening = null, BattleLandscape landscape = null)
        {
            _map = map;
            _worldPerTile = 1f / map.TerrainSubdivision;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            Landscape = landscape;
            WaterLevel = Mathf.Min(landLevel, waterLevel);
            _contour = new BattleTerrainContour(map, (landscape?.Apron ?? 0) > 0);
            _low = new Vector4[_contour.Width * _contour.Height];
            _high = new Vector4[_low.Length];
            _scenery = new Vector4[_low.Length];
            if (stamps != null)
            {
                _finishes = new Vector4[_low.Length];
                _tint = new Vector4[_low.Length];
                _waterTint = new Vector4[_low.Length];
            }
            _heights = new float[_low.Length];
            var usage = new byte[_low.Length];
            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
            {
                var type = map.GetBaseTerrain(x, z);
                if (type == TileType.None) continue;
                byte region = IsWater(type) ? Lake : Land;
                for (int j = 0; j <= Steps; j++)
                for (int i = 0; i <= Steps; i++) usage[Index(x * Steps + i, z * Steps + j)] |= region;
            }

            var brush = new BattleGroundPaint(map, stamps, opening);
            float highest = landLevel;
            for (int z = 0; z < _contour.Height; z++)
            for (int x = 0; x < _contour.Width; x++)
            {
                int index = Index(x, z);
                if (usage[index] == 0) { _heights[index] = landLevel; continue; }
                var p = LatticePosition(x, z, 0f);
                float gx = p.x + _halfWidth, gz = p.z + _halfHeight;
                var paint = brush.Sample(p.x, p.z);
                _low[index] = paint.Low;
                _high[index] = paint.High;
                if (_finishes != null)
                {
                    _finishes[index] = paint.Finishes;
                    _tint[index] = paint.Tint;
                    _waterTint[index] = paint.WaterTint;
                }
                float shore = usage[index] == (Land | Lake) ? 0f : _contour.Shore(x, z);
                bool underWater = usage[index] == Lake;
                // 细格没有画沙的地方也有断续的冲刷带；草丛读取的同样是这份最终权重。
                float sandFromGrass = _low[index].x * ShoreSand(p.x, p.z, shore);
                _low[index].x -= sandFromGrass;
                _low[index].z += sandFromGrass;
                _high[index].w = underWater ? -shore : shore;
                // 陆地连成缓坡，湾底沿同一条线下沉。别把每个 25cm 格的中心钉成一个坡顶。
                var relief = Landscape?.Sample(gx, gz, false) ?? default;
                float upland = Mathf.Max(WaterLevel, Landscape?.LandHeight(gx, gz, landLevel, relief)
                    ?? landLevel + 0.125f * MeadowField(p.x + 2.5f, p.z - 1.8f) - 0.055f);
                float rise = Mathf.SmoothStep(0f, 1f, shore / ShoreSlopeWidth);
                float depth = Landscape?.BedDepth(gx, gz, shore) ?? 0.34f * BattleLandscape.Smooth(0f, 1.88f, shore);
                float y = underWater ? WaterLevel - depth : Mathf.Lerp(WaterLevel, upland, rise);
                _heights[index] = y;
                if (!underWater && Landscape != null)
                {
                    relief.Rock *= rise;
                    relief.Trail *= rise;
                }
                _scenery[index] = BattleLandscape.Grade(underWater ? default : relief,
                    Landscape?.Shadow(gx, gz) ?? 0f, Landscape?.Clarity ?? 0.68f, underWater);
                highest = Mathf.Max(highest, y);
            }
            HighestGround = highest;
        }

        internal static bool IsWater(TileType tile) => BattleMapData.IsWater(tile) || tile == TileType.ThinIce;

        internal static bool IsLand(TileType tile) => tile != TileType.None && !IsWater(tile);

        internal static float ShoreSand(float x, float z, float shore)
        {
            float scallop = 0.08f * Mathf.Sin(x * 4.1f + z * 3.8f) + 0.045f * Mathf.Sin(z * 8.6f - x * 6.9f);
            return (1f - Mathf.SmoothStep(0f, 1f, (shore + scallop - 0.060f) / 0.49f)) * 0.91f;
        }

        internal static float MeadowField(float x, float z)
        {
            return Mathf.Clamp01(0.53f + 0.25f * Mathf.Sin(x * 0.57f + z * 0.31f + 0.42f * Mathf.Sin(z * 0.7f))
                + 0.19f * Mathf.Sin(z * 0.78f - x * 0.28f + 1.2f) + 0.09f * Mathf.Sin(x * 1.6f + z * 1.15f + 0.8f));
        }

        internal static float Hash01(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u ^ (uint)salt * 0xC2B2AE3Du;
                h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                return (h & 0xFFFFFF) * (1f / 16777216f);
            }
        }

        internal bool CanGrowMeadow(int x, int z)
        {
            if (!_map.InBounds(x, z)) return false;
            int stride = _map.TerrainSubdivision;
            for (int j = z * stride; j < (z + 1) * stride; j++)
            for (int i = x * stride; i < (x + 1) * stride; i++)
                if (IsLand(_map.GetBaseTerrain(i, j))) return true;
            return false;
        }

        internal Vector3 LatticePosition(int x, int z, float height)
        {
            var p = _contour.Point(x, z);
            return new Vector3(p.x * _worldPerTile - _halfWidth, height, p.y * _worldPerTile - _halfHeight);
        }

        private int Index(int x, int z) => z * _contour.Width + x;

        internal float GroundHeight(int x, int z) => _heights[Index(x, z)];

        internal float ShoreDistance(int x, int z) => Mathf.Abs(_high[Index(x, z)].w);

        internal Vector4 WaterTint(int x, int z) => _waterTint?[Index(x, z)] ?? Vector4.zero;

        internal static float WaveFade(float shore) => Mathf.SmoothStep(0f, 1f, shore / WaveFadeWidth);

        // 米制候选点与地面三角形用同一个映射及权重；草丛密度不再按所属格的枚举跳变。
        internal Vector3 SampleGround(float gx, float gz, out float grass, out float shore)
            => SampleGround(gx, gz, out grass, out shore, out _, out _);

        internal Vector3 SampleGround(float gx, float gz, out float grass, out float shore, out Vector4 finishes, out Vector4 tint)
        {
            float sx = gx * Steps / _worldPerTile, sz = gz * Steps / _worldPerTile;
            int x = Mathf.Clamp(Mathf.FloorToInt(sx), 0, _contour.Width - 2);
            int z = Mathf.Clamp(Mathf.FloorToInt(sz), 0, _contour.Height - 2);
            float u = Mathf.Clamp01(sx - x), v = Mathf.Clamp01(sz - z);
            int bx = u >= v ? x + 1 : x;
            int bz = u >= v ? z : z + 1;
            float a = 1f - Mathf.Max(u, v), b = Mathf.Abs(u - v), c = Mathf.Min(u, v);
            int ia = Index(x, z), ib = Index(bx, bz), ic = Index(x + 1, z + 1);
            grass = _low[ia].x * a + _low[ib].x * b + _low[ic].x * c;
            finishes = _finishes == null ? Vector4.zero : _finishes[ia] * a + _finishes[ib] * b + _finishes[ic] * c;
            tint = _tint == null ? Vector4.zero : _tint[ia] * a + _tint[ib] * b + _tint[ic] * c;
            grass += finishes.w * 0.70f;
            var landscape = _scenery[ia] * a + _scenery[ib] * b + _scenery[ic] * c;
            grass *= (1f - landscape.x * 0.94f) * (1f - landscape.y * 0.87f);
            shore = Mathf.Abs(_high[ia].w * a + _high[ib].w * b + _high[ic].w * c);
            var p = _contour.Point(x, z) * a + _contour.Point(bx, bz) * b + _contour.Point(x + 1, z + 1) * c;
            return new Vector3(p.x * _worldPerTile - _halfWidth, _heights[ia] * a + _heights[ib] * b + _heights[ic] * c,
                p.y * _worldPerTile - _halfHeight);
        }

        // 单位和鼠标从实际的 XZ 取样，不做岸线的横向弯曲。反查附近面片只用于贴合画面。
        internal bool TrySampleWorld(float gx, float gz, out float ground, out float shore, out bool water)
        {
            var p = new Vector2(gx / _worldPerTile, gz / _worldPerTile);
            int x0 = Mathf.FloorToInt(p.x * Steps), z0 = Mathf.FloorToInt(p.y * Steps);
            if (Sample(x0, z0, out ground, out shore, out water)) return true;
            int reach = Mathf.CeilToInt(BattleTerrainContour.MaxOffset * Steps);
            for (int z = z0 - reach; z <= z0 + reach; z++)
            for (int x = x0 - reach; x <= x0 + reach; x++)
                if ((x != x0 || z != z0) && Sample(x, z, out ground, out shore, out water)) return true;
            return false;

            bool Sample(int x, int z, out float y, out float d, out bool isWater)
            {
                y = d = 0f;
                isWater = false;
                if (x < 0 || z < 0 || x >= _contour.Width - 1 || z >= _contour.Height - 1) return false;
                var tile = _map.GetBaseTerrain(x / Steps, z / Steps);
                if (tile == TileType.None) return false;
                var a = _contour.Point(x, z);
                var c = _contour.Point(x + 1, z + 1) - a;
                var offset = p - a;
                bool east = Cross(c, offset) <= 0f;
                int bx = east ? x + 1 : x, bz = east ? z : z + 1;
                var b = _contour.Point(bx, bz) - a;
                float scale = 1f / Cross(b, c);
                float wb = Cross(offset, c) * scale, wc = Cross(b, offset) * scale;
                float wa = 1f - wb - wc;
                const float tolerance = -1e-4f;
                if (wa < tolerance || wb < tolerance || wc < tolerance) return false;
                int ia = Index(x, z), ib = Index(bx, bz), ic = Index(x + 1, z + 1);
                y = _heights[ia] * wa + _heights[ib] * wb + _heights[ic] * wc;
                d = Mathf.Abs(_high[ia].w * wa + _high[ib].w * wb + _high[ic].w * wc);
                isWater = IsWater(tile);
                return true;
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        // 交显示面只解决屏幕视差。返回的 XZ 仍交给 Board 按未弯曲的厘米逻辑坐标查询。
        internal bool TryPick(Ray localRay, out Vector3 point)
        {
            point = default;
            if (localRay.direction.y >= -1e-4f) return false;
            float entry = Mathf.Max(0f, (HighestGround - localRay.origin.y) / localRay.direction.y);
            float exit = (WaterLevel - localRay.origin.y) / localRay.direction.y;
            if (exit < entry) return false;
            var near = localRay.GetPoint(entry);
            var far = localRay.GetPoint(exit);
            float factor = Steps / _worldPerTile;
            float pad = BattleTerrainContour.MaxOffset * Steps;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(near.x, far.x) + _halfWidth) * factor - pad));
            int x1 = Mathf.Min(_contour.Width - 2, Mathf.FloorToInt((Mathf.Max(near.x, far.x) + _halfWidth) * factor + pad));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(near.z, far.z) + _halfHeight) * factor - pad));
            int z1 = Mathf.Min(_contour.Height - 2, Mathf.FloorToInt((Mathf.Max(near.z, far.z) + _halfHeight) * factor + pad));
            float closest = float.PositiveInfinity;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var tile = _map.GetBaseTerrain(x / Steps, z / Steps);
                if (tile == TileType.None) continue;
                bool lake = IsWater(tile);
                var a = Vertex(x, z, lake);
                var c = Vertex(x + 1, z + 1, lake);
                CheckTriangle(a, c, Vertex(x + 1, z, lake));
                CheckTriangle(a, Vertex(x, z + 1, lake), c);
            }
            if (float.IsPositiveInfinity(closest)) return false;
            point = localRay.GetPoint(closest);
            return true;

            Vector3 Vertex(int x, int z, bool lake) => LatticePosition(x, z, lake ? WaterLevel : GroundHeight(x, z));

            void CheckTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                var e = b - a;
                var f = c - a;
                var p = Vector3.Cross(localRay.direction, f);
                float det = Vector3.Dot(e, p);
                if (det < 1e-7f) return;
                var s = localRay.origin - a;
                float u = Vector3.Dot(s, p) / det;
                if (u < -1e-5f || u > 1.00001f) return;
                var q = Vector3.Cross(s, e);
                float v = Vector3.Dot(localRay.direction, q) / det;
                if (v < -1e-5f || u + v > 1.00001f) return;
                float t = Vector3.Dot(f, q) / det;
                if (t >= 0f && t < closest) closest = t;
            }
        }

        internal Vector4 LakePaint(int subX, int subZ)
        {
            float gx = (float)subX / Steps, gz = (float)subZ / Steps;
            float shore = ShoreDistance(subX, subZ);
            int sx = Mathf.FloorToInt(gx - 0.5f), sz = Mathf.FloorToInt(gz - 0.5f);
            float swamp = 0f, weight = 0f;
            for (int j = sz; j <= sz + 1; j++)
            for (int i = sx; i <= sx + 1; i++)
            {
                var tile = _map.GetBaseTerrain(i, j);
                if (!IsWater(tile)) continue;
                float w = Mathf.Max(0f, 1f - Mathf.Abs(gx - i - 0.5f)) * Mathf.Max(0f, 1f - Mathf.Abs(gz - j - 0.5f));
                weight += w;
                if (tile == TileType.Swamp) swamp += w;
            }
            return new Vector4(shore, weight > 0f ? swamp / weight : 0f, _scenery[Index(subX, subZ)].z,
                Mathf.Max(0f, WaterLevel - GroundHeight(subX, subZ)));
        }

        #region Ground mesh

        internal Mesh BuildGroundMesh(Material blended, Func<TileType, Material> fallback, out Material[] drawMaterials)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var low = new List<Vector4>();
            var high = new List<Vector4>();
            var finishes = new List<Vector4>();
            var tint = new List<Vector4>();
            var scenery = new List<Vector4>();
            var indices = new int[_low.Length];
            var materials = new List<Material>();
            var faces = new List<List<int>>();
            var fallbackSlots = new Dictionary<TileType, int>();
            if (blended != null)
            {
                materials.Add(blended);
                faces.Add(new List<int>());
            }
            for (int z = 0; z < _map.TerrainHeight; z++)
            for (int x = 0; x < _map.TerrainWidth; x++)
            {
                TileType tile = _map.GetBaseTerrain(x, z);
                if (tile == TileType.None) continue;
                var triangles = faces[blended != null ? 0 : FallbackSlot(tile)];
                int sx = x * Steps, sz = z * Steps;
                for (int j = sz; j < sz + Steps; j++)
                for (int i = sx; i < sx + Steps; i++)
                {
                    int a = Corner(i, j), b = Corner(i + 1, j), c = Corner(i + 1, j + 1), d = Corner(i, j + 1);
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(a); triangles.Add(d); triangles.Add(c);
                }
            }
            drawMaterials = materials.ToArray();
            if (positions.Count == 0) return null;
            var mesh = new Mesh { name = "Battle Painted Ground", indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            if (blended != null)
            {
                mesh.SetUVs(1, low);
                mesh.SetUVs(2, high);
                mesh.SetUVs(3, finishes);
                mesh.SetUVs(4, tint);
                mesh.SetUVs(5, scenery);
            }
            mesh.subMeshCount = materials.Count;
            for (int i = 0; i < faces.Count; i++) mesh.SetTriangles(faces[i], i, false);
            mesh.RecalculateBounds();
            return mesh;

            int Corner(int x, int z)
            {
                int index = Index(x, z);
                if (indices[index] != 0) return indices[index] - 1;
                int next = positions.Count;
                indices[index] = next + 1;
                var p = LatticePosition(x, z, _heights[index]);
                positions.Add(p);
                normals.Add(GroundNormal(x, z));
                uv.Add(new Vector2(p.x, p.z));
                if (blended != null)
                {
                    low.Add(_low[index]); high.Add(_high[index]);
                    finishes.Add(_finishes?[index] ?? Vector4.zero);
                    tint.Add(_tint?[index] ?? Vector4.zero);
                    scenery.Add(_scenery[index]);
                }
                return next;
            }

            int FallbackSlot(TileType tile)
            {
                if (fallbackSlots.TryGetValue(tile, out int slot)) return slot;
                var material = fallback(tile);
                slot = materials.IndexOf(material);
                if (slot < 0)
                {
                    slot = materials.Count;
                    materials.Add(material);
                    faces.Add(new List<int>());
                }
                fallbackSlots.Add(tile, slot);
                return slot;
            }
        }

        private Vector3 GroundNormal(int x, int z)
        {
            int x0 = Mathf.Max(0, x - 1), x1 = Mathf.Min(_contour.Width - 1, x + 1);
            int z0 = Mathf.Max(0, z - 1), z1 = Mathf.Min(_contour.Height - 1, z + 1);
            return Vector3.Cross(At(x, z1) - At(x, z0), At(x1, z) - At(x0, z)).normalized;

            Vector3 At(int i, int j) => LatticePosition(i, j, GroundHeight(i, j));
        }

        #endregion
    }
}
