using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    // 几何与颜色通道只服务表现层，逻辑格与判定高度由 BattleBoard 提供。
    internal sealed class BattleTerrainSurface
    {
        internal int Steps => _contour.Steps;
        private readonly float _worldPerTile;
        private const float ShallowBedDepth = 0.061f;
        private const float DeepBedDepth = 0.255f;
        private const float ShelfWidth = 1.65f;

        private enum Face { Meadow, Flagstone, Cobble, Earth, Bank, Sand, Snow, Frost, Bed, Count }
        private readonly BattleMapData _map;
        private readonly float _halfWidth;
        private readonly float _halfHeight;
        private readonly float _top;
        private readonly float _water;
        private readonly float _bankDrop;
        private readonly float _shallowDepth;
        private readonly int _latticeWidth;
        private readonly BattleTerrainContour _contour;
        private readonly float[] _heights;
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector4> _paint = new List<Vector4>();
        private readonly List<int>[] _faces = new List<int>[(int)Face.Count];

        internal BattleTerrainSurface(BattleMapData map, float top, float water, float waterWavePeak = 0.03f)
        {
            _map = map;
            _worldPerTile = 1f / map.TerrainSubdivision;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            _top = top;
            _water = water;
            _bankDrop = Mathf.Min(0.11f, Mathf.Max(0f, top - water - waterWavePeak - 0.017f));
            _shallowDepth = Mathf.Max(ShallowBedDepth, waterWavePeak + 0.018f);
            _contour = new BattleTerrainContour(map);
            _latticeWidth = _contour.Width;
            _heights = new float[_latticeWidth * _contour.Height];
            for (int z = 0; z < _contour.Height; z++)
            for (int x = 0; x < _latticeWidth; x++)
            {
                int index = z * _latticeWidth + x;
                if (x % Steps == Steps / 2 && z % Steps == Steps / 2)
                {
                    _heights[index] = _top;
                    continue;
                }
                var p = _contour.Point(x, z);
                float shore = 1f - Mathf.SmoothStep(0f, 1f, _contour.Shore(x, z) / 0.36f);
                float rim = 1f - Mathf.SmoothStep(0f, 1f, _contour.Outside(x, z) / 0.30f);
                float bank = _bankDrop * (0.86f + 0.14f * Mathf.Sin((p.x * 2.28f + p.y * 2.13f) * _worldPerTile));
                _heights[index] = _top - Mathf.Max(bank * shore, 0.065f * rim);
            }
        }

        internal static bool IsMeadow(TileType tile) => tile == TileType.Grassland || tile == TileType.Plain;

        internal static bool IsWater(TileType tile) => tile == TileType.Water || tile == TileType.Swamp || tile == TileType.ThinIce;

        private static bool IsLand(TileType tile) => tile != TileType.None && !IsWater(tile);

        // Continuous color field shared with BattleTerrainCommon.hlsl for density and paint.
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

        internal float MeadowEdge(float gx, float gz)
        {
            float limit = 0.48f / _worldPerTile;
            gx /= _worldPerTile; gz /= _worldPerTile;
            float nearest = limit * limit;
            for (int z = Mathf.FloorToInt(gz - limit); z <= Mathf.FloorToInt(gz + limit); z++)
            for (int x = Mathf.FloorToInt(gx - limit); x <= Mathf.FloorToInt(gx + limit); x++)
                if (!IsMeadow(_map.GetBaseTerrain(x, z))) nearest = Mathf.Min(nearest, RectDistanceSquared(gx, gz, x, z));
            return Mathf.Sqrt(nearest) * _worldPerTile;
        }

        internal bool CanGrowMeadow(int x, int z)
        {
            if (!_map.InBounds(x, z)) return false;
            int stride = _map.TerrainSubdivision;
            for (int j = z * stride; j < (z + 1) * stride; j++)
            for (int i = x * stride; i < (x + 1) * stride; i++)
            {
                var tile = _map.GetBaseTerrain(i, j);
                if (IsMeadow(tile) || IsVerge(tile) || (_map.HasFineTerrain && tile == TileType.Sand)) return true;
            }
            return false;
        }

        internal static bool IsVerge(TileType tile) => tile == TileType.StonePath || tile == TileType.Cobblestone || tile == TileType.Dirt;

        internal bool NearWater(float gx, float gz, float distance)
        {
            gx /= _worldPerTile; gz /= _worldPerTile;
            float r = distance / _worldPerTile;
            for (int z = Mathf.FloorToInt(gz - r); z <= Mathf.FloorToInt(gz + r); z++)
            for (int x = Mathf.FloorToInt(gx - r); x <= Mathf.FloorToInt(gx + r); x++)
                if (IsWater(_map.GetBaseTerrain(x, z)) && RectDistanceSquared(gx, gz, x, z) < r * r) return true;
            return false;
        }

        internal float GrassShoulder(float gx, float gz) => Shoulder(gx / _worldPerTile, gz / _worldPerTile,
            TileType.Grassland, Mathf.Lerp(0.32f, 0.71f, ShoulderWave(gx, gz)) / _worldPerTile);

        internal Vector3 LatticePosition(int x, int z, float height)
        {
            var p = _contour.Point(x, z);
            return new Vector3(p.x * _worldPerTile - _halfWidth, height, p.y * _worldPerTile - _halfHeight);
        }

        private float TopHeight(int x, int z) => _heights[z * _latticeWidth + x];

        internal float BedHeight(int x, int z) => _water - Mathf.Lerp(_shallowDepth, Mathf.Max(_shallowDepth, DeepBedDepth), Depth01(x, z));

        private float Depth01(int x, int z) => Mathf.SmoothStep(0f, 1f, _contour.Shore(x, z) / ShelfWidth);

        internal Vector3 GrassAnchor(float gx, float gz)
        {
            float sx = gx * Steps / _worldPerTile, sz = gz * Steps / _worldPerTile;
            int ix = Mathf.Clamp(Mathf.FloorToInt(sx), 0, _latticeWidth - 2);
            int iz = Mathf.Clamp(Mathf.FloorToInt(sz), 0, _contour.Height - 2);
            float u = sx - ix, v = sz - iz;
            var a = LatticePosition(ix, iz, TopHeight(ix, iz));
            var c = LatticePosition(ix + 1, iz + 1, TopHeight(ix + 1, iz + 1));
            // Use the same triangle and diagonal as the ground mesh, so blades never float on a bevel.
            if (u >= v)
                return a * (1f - u) + LatticePosition(ix + 1, iz, TopHeight(ix + 1, iz)) * (u - v) + c * v;
            return a * (1f - v) + LatticePosition(ix, iz + 1, TopHeight(ix, iz + 1)) * (v - u) + c * u;
        }

        internal Vector4 LakePaint(int subX, int subZ, Func<int, int, TileType> iceSource)
        {
            float gx = (float)subX / Steps, gz = (float)subZ / Steps;
            float shore = _contour.Shore(subX, subZ);
            float iceRim = 1f;
            int sx = Mathf.FloorToInt(gx - 0.5f), sz = Mathf.FloorToInt(gz - 0.5f);
            float swamp = 0f, weight = 0f;
            for (int j = sz; j <= sz + 1; j++)
            for (int i = sx; i <= sx + 1; i++)
            {
                var tile = _map.GetBaseTerrain(i, j);
                if (!IsWater(tile)) continue;
                // Bilinear weights across water/marsh cells; no color jump on the grid edge.
                float w = Mathf.Max(0f, 1f - Mathf.Abs(gx - i - 0.5f)) * Mathf.Max(0f, 1f - Mathf.Abs(gz - j - 0.5f));
                weight += w;
                if (tile == TileType.Swamp) swamp += w;
            }
            if (iceSource != null)
            {
                int x = Mathf.FloorToInt(gx), z = Mathf.FloorToInt(gz);
                for (int j = z - 1; j <= z + 1 && iceRim > 0f; j++)
                for (int i = x - 1; i <= x + 1 && iceRim > 0f; i++)
                    if (iceSource(i, j) != TileType.ThinIce)
                        iceRim = Mathf.Min(iceRim, Mathf.Sqrt(RectDistanceSquared(gx, gz, i, j)));
            }
            return new Vector4(shore, weight > 0f ? swamp / weight : 0f, iceRim * _worldPerTile, Depth01(subX, subZ));
        }

        #region Ground mesh

        internal Mesh BuildGround(Transform parent, Material[] materials)
        {
            for (int i = 0; i < _faces.Length; i++) _faces[i] = new List<int>();
            for (int z = 0; z < _map.TerrainHeight; z++)
            for (int x = 0; x < _map.TerrainWidth; x++)
            {
                TileType tile = _map.GetBaseTerrain(x, z);
                if (tile == TileType.None) continue;
                if (IsWater(tile))
                {
                    AddBed(x, z);
                    continue;
                }
                AddTop(x, z, FaceOf(tile));
                AddBank(x, z, x, z - 1, 1, 0);
                AddBank(x + 1, z, x + 1, z, 0, 1);
                AddBank(x + 1, z + 1, x, z + 1, -1, 0);
                AddBank(x, z + 1, x - 1, z, 0, -1);
            }
            if (_positions.Count == 0) return null;

            var active = new List<Material>(materials.Length);
            var mesh = new Mesh { name = "Painted Battle Terrain", indexFormat = _positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(_positions);
            mesh.SetNormals(_normals);
            mesh.SetUVs(1, _paint);
            var uv = new List<Vector2>(_positions.Count);
            foreach (var p in _positions) uv.Add(new Vector2(p.x, p.z));
            mesh.SetUVs(0, uv);
            int submeshes = 0;
            foreach (var indices in _faces)
                if (indices.Count > 0) submeshes++;
            mesh.subMeshCount = submeshes;
            for (int i = 0; i < _faces.Length; i++)
            {
                if (_faces[i].Count == 0) continue;
                mesh.SetTriangles(_faces[i], active.Count, false);
                active.Add(materials[i]);
            }
            mesh.RecalculateBounds();
            // Release staging lists; the shoreline sampler stays alive for water, ice and meadow.
            _positions.Clear(); _positions.Capacity = 0;
            _normals.Clear(); _normals.Capacity = 0;
            _paint.Clear(); _paint.Capacity = 0;
            Array.Clear(_faces, 0, _faces.Length);

            var go = new GameObject("PaintedTerrain");
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = active.ToArray();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private static Face FaceOf(TileType tile)
        {
            switch (tile)
            {
                case TileType.StonePath: return Face.Flagstone;
                case TileType.Cobblestone: return Face.Cobble;
                case TileType.Dirt: return Face.Earth;
                case TileType.Sand: return Face.Sand;
                case TileType.Snow: return Face.Snow;
                case TileType.Ice: return Face.Frost;
                default: return Face.Meadow;
            }
        }

        private void AddTop(int x, int z, Face face)
        {
            int start = _positions.Count;
            for (int j = 0; j <= Steps; j++)
            for (int i = 0; i <= Steps; i++)
            {
                int sx = x * Steps + i, sz = z * Steps + j;
                float gx = (float)sx / Steps, gz = (float)sz / Steps;
                float y = TopHeight(sx, sz);
                float wet = 1f - Mathf.Clamp01(_contour.Shore(sx, sz) / 0.70f);
                float shoulder = 0f, track = 0f;
                if (face == Face.Flagstone || face == Face.Cobble || face == Face.Earth)
                    shoulder = GrassShoulder(gx * _worldPerTile, gz * _worldPerTile);
                if (face == Face.Cobble)
                    track = Shoulder(gx, gz, TileType.Dirt, Mathf.Lerp(0.25f, 0.48f, ShoulderWave(gx * _worldPerTile, gz * _worldPerTile)) / _worldPerTile);
                // W > 0 使用侧壁投影；W < 0 表示圆石间的土色，不影响顶面的 UV。
                AddVertex(LatticePosition(sx, sz, y), SurfaceNormal(sx, sz),
                    new Vector4(wet, shoulder, Mathf.Clamp01((_top - y) * 12f), -track));
            }
            for (int j = 0; j < Steps; j++)
            for (int i = 0; i < Steps; i++)
            {
                int a = start + j * (Steps + 1) + i;
                AddQuad(face, a, a + 1, a + Steps + 2, a + Steps + 1);
            }
        }

        private Vector3 SurfaceNormal(int x, int z)
        {
            int x0 = Mathf.Max(x - 1, 0), x1 = Mathf.Min(x + 1, _latticeWidth - 1);
            int z0 = Mathf.Max(z - 1, 0), z1 = Mathf.Min(z + 1, _contour.Height - 1);
            var tangent = LatticePosition(x1, z, TopHeight(x1, z)) - LatticePosition(x0, z, TopHeight(x0, z));
            var bitangent = LatticePosition(x, z1, TopHeight(x, z1)) - LatticePosition(x, z0, TopHeight(x, z0));
            return Vector3.Cross(bitangent, tangent).normalized;
        }

        private void AddBank(int x, int z, int acrossX, int acrossZ, int dx, int dz)
        {
            var outside = _map.GetBaseTerrain(acrossX, acrossZ);
            if (IsLand(outside)) return;
            bool shore = IsWater(outside);
            int sx = x * Steps, sz = z * Steps;
            for (int s = 0; s < Steps; s++)
            {
                int ax = sx + dx * s, az = sz + dz * s, bx = ax + dx, bz = az + dz;
                var topA = LatticePosition(ax, az, TopHeight(ax, az));
                var topB = LatticePosition(bx, bz, TopHeight(bx, bz));
                var bottomA = LatticePosition(ax, az, shore ? BedHeight(ax, az) : 0f);
                var bottomB = LatticePosition(bx, bz, shore ? BedHeight(bx, bz) : 0f);
                var normal = Vector3.Cross(topA - bottomA, topB - topA).normalized;
                float wet = shore ? 1f : 0f;
                int a = _positions.Count;
                AddVertex(bottomA, normal, new Vector4(wet, 0f, 1f, 1f));
                AddVertex(bottomB, normal, new Vector4(wet, 0f, 1f, 1f));
                AddVertex(topB, normal, new Vector4(wet, 0f, 0f, 1f));
                AddVertex(topA, normal, new Vector4(wet, 0f, 0f, 1f));
                AddQuad(Face.Bank, a, a + 1, a + 2, a + 3);
            }
            if (shore) AddShoreStones(x, z, dx, dz, acrossX, acrossZ);
        }

        private void AddBed(int x, int z)
        {
            int start = _positions.Count;
            for (int j = 0; j <= Steps; j++)
            for (int i = 0; i <= Steps; i++)
            {
                int sx = x * Steps + i, sz = z * Steps + j;
                float depth = Depth01(sx, sz);
                AddVertex(LatticePosition(sx, sz, BedHeight(sx, sz)), Vector3.up, new Vector4(depth * 0.82f, 0f, depth * 0.70f, 0f));
            }
            for (int j = 0; j < Steps; j++)
            for (int i = 0; i < Steps; i++)
            {
                int a = start + j * (Steps + 1) + i;
                AddQuad(Face.Bed, a, a + 1, a + Steps + 2, a + Steps + 1);
            }
        }

        private void AddShoreStones(int x, int z, int dx, int dz, int acrossX, int acrossZ)
        {
            int nx = dz, nz = -dx;
            int salt = nx * 13 + nz * 29;
            // 以每米岸线控制石子密度，细分不能让每段岸线多出四倍石子。
            if (Hash01(x, z, 35 + salt) > 0.64f * _worldPerTile) return;
            int count = 2 + (int)(Hash01(x, z, 91 + salt) * 3f);
            for (int index = 0; index < count; index++)
            {
                float t = 0.20f + index * (0.60f / count) + Hash01(x, z, salt + index * 5 + 100) * 0.12f;
                float radius = 0.043f + Hash01(x, z, salt + index * 5 + 101) * 0.092f;
                float inset = radius * 1.25f + 0.042f + Hash01(x, z, salt + index * 5 + 102) * 0.18f;
                float gx = Mathf.Clamp(x + t * dx + nx * inset / _worldPerTile, acrossX + 0.04f, acrossX + 0.96f);
                float gz = Mathf.Clamp(z + t * dz + nz * inset / _worldPerTile, acrossZ + 0.04f, acrossZ + 0.96f);
                var center = BedAnchor(gx, gz) - Vector3.up * 0.009f;
                var tip = center + new Vector3(radius * 0.13f, 0.017f + radius * 0.71f, -radius * 0.15f);
                float rotation = Hash01(x, z, salt + index * 5 + 103) * 6.28f;
                for (int k = 0; k < 5; k++)
                {
                    float u = rotation + k * (2f * Mathf.PI / 5f), v = u + 2f * Mathf.PI / 5f;
                    var a = center + new Vector3(Mathf.Cos(u) * radius, 0f, Mathf.Sin(u) * radius * 0.72f);
                    var b = center + new Vector3(Mathf.Cos(v) * radius, 0f, Mathf.Sin(v) * radius * 0.72f);
                    int first = _positions.Count;
                    var normal = Vector3.Cross(tip - a, b - a).normalized;
                    var paint = new Vector4(0.38f, 0f, 0.05f, 0f);
                    AddVertex(a, normal, paint);
                    AddVertex(tip, normal, paint);
                    AddVertex(b, normal, paint);
                    _faces[(int)Face.Bank].Add(first);
                    _faces[(int)Face.Bank].Add(first + 1);
                    _faces[(int)Face.Bank].Add(first + 2);
                }
            }
        }

        private Vector3 BedAnchor(float gx, float gz)
        {
            float sx = gx * Steps, sz = gz * Steps;
            int x = Mathf.FloorToInt(sx), z = Mathf.FloorToInt(sz);
            float u = sx - x, v = sz - z;
            var a = At(x, z); var c = At(x + 1, z + 1);
            return u >= v ? a * (1f - u) + At(x + 1, z) * (u - v) + c * v
                : a * (1f - v) + At(x, z + 1) * (v - u) + c * u;

            Vector3 At(int ix, int iz) => LatticePosition(ix, iz, BedHeight(ix, iz));
        }

        private void AddVertex(Vector3 position, Vector3 normal, Vector4 paint)
        {
            _positions.Add(position);
            _normals.Add(normal);
            _paint.Add(paint);
        }

        private void AddQuad(Face face, int a, int b, int c, int d)
        {
            var indices = _faces[(int)face];
            indices.Add(a); indices.Add(c); indices.Add(b);
            indices.Add(a); indices.Add(d); indices.Add(c);
        }

        #endregion

        private static float ShoulderWave(float gx, float gz) => 0.5f + 0.29f * Mathf.Sin(gx * 2.34f - gz * 1.8f)
            + 0.21f * Mathf.Sin(gz * 4.1f + gx * 3.38f);

        // 两侧都临草/土时叠加强度，圆化视觉上的道路转角；直边不受沿线同类格的数量影响。
        private float Shoulder(float gx, float gz, TileType target, float width)
        {
            float across = 0f, along = 0f, nearest = 0f;
            for (int z = Mathf.FloorToInt(gz - width); z <= Mathf.FloorToInt(gz + width); z++)
            for (int x = Mathf.FloorToInt(gx - width); x <= Mathf.FloorToInt(gx + width); x++)
            {
                var tile = _map.GetBaseTerrain(x, z);
                if (target == TileType.Grassland ? !IsMeadow(tile) : tile != target) continue;
                float dx = Mathf.Max(0f, Mathf.Max(x - gx, gx - x - 1f));
                float dz = Mathf.Max(0f, Mathf.Max(z - gz, gz - z - 1f));
                float sum = dx + dz;
                if (sum <= 0.00001f) return 1f;
                float influence = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz) / width);
                float weighted = influence / sum;
                across = Mathf.Max(across, weighted * dx);
                along = Mathf.Max(along, weighted * dz);
                nearest = Mathf.Max(nearest, influence);
            }
            return Mathf.Max(nearest, 1f - (1f - across) * (1f - along));
        }

        private static float RectDistanceSquared(float gx, float gz, int x, int z)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x - gx, gx - x - 1f));
            float dz = Mathf.Max(0f, Mathf.Max(z - gz, gz - z - 1f));
            return dx * dx + dz * dz;
        }
    }
}
