using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>成批生成贴地的弯叶草甸；迷雾仅重建探索状态变动的区块。</summary>
    internal sealed class BattleMeadow : IDisposable
    {
        private const int ChunkSize = 5;
        // 对应草甸材质的顶点分类；芦苇、碎石和花瓣复用同一批次。
        private const byte DistantBlade = 1, ReedStem = 4;
        private static readonly Vector3 WindDirection = new Vector3(0.87f, 0f, 0.50f);

        private sealed class Chunk
        {
            internal int X, Z;
            internal Vector3 Center;
            internal GameObject Root;
            internal Mesh NearMesh, FarMesh;
            internal uint MeadowCells, VisibleCells;
        }

        private sealed class Geometry
        {
            internal readonly List<Vector3> Positions = new List<Vector3>();
            internal readonly List<Vector3> Normals = new List<Vector3>();
            internal readonly List<Vector4> Wind = new List<Vector4>();
            internal readonly List<Vector4> Tint = new List<Vector4>();
            internal readonly List<Color32> Paint = new List<Color32>();
            internal readonly List<int> Triangles = new List<int>();

            internal int Count => Positions.Count;

            internal void Vertex(Vector3 p, Vector3 n, Vector2 anchor, float flexibility, float phase, Color32 color, Vector4 tint = default)
            {
                Positions.Add(p);
                Normals.Add(n);
                Wind.Add(new Vector4(anchor.x, anchor.y, flexibility, phase));
                Tint.Add(tint);
                Paint.Add(color);
            }

            internal void Triangle(int a, int b, int c)
            {
                Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
            }

            internal void Apply(Mesh mesh)
            {
                mesh.Clear();
                mesh.indexFormat = Positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(Positions);
                mesh.SetNormals(Normals);
                mesh.SetUVs(0, Wind);
                mesh.SetUVs(1, Tint);
                mesh.SetColors(Paint);
                mesh.SetTriangles(Triangles, 0, false);
                mesh.RecalculateBounds();
                var bounds = mesh.bounds;
                bounds.Expand(0.24f); // 顶点风摆余量。
                mesh.bounds = bounds;
                Positions.Clear(); Normals.Clear(); Wind.Clear(); Tint.Clear(); Paint.Clear(); Triangles.Clear();
            }
        }

        private readonly Transform _parent;
        private readonly BattleMapData _map;
        private readonly BattleTerrainSurface _surface;
        private readonly float _tileHeight;
        private readonly Material _material;
        private readonly int _density;
        private readonly List<Chunk> _chunks = new List<Chunk>();
        private readonly Geometry _near = new Geometry();
        private readonly Geometry _far = new Geometry();

        internal BattleMeadow(Transform parent, BattleMapData map, BattleTerrainSurface surface,
            TileVisualsConfig config, Material material)
        {
            _parent = parent;
            _map = map;
            _surface = surface;
            _tileHeight = surface.LandLevel;
            _material = material;
            _density = Mathf.Clamp(config.草甸采样密度, 0, 10);
            if (_density == 0) return;

            for (int z = 0; z < map.height; z += ChunkSize)
            for (int x = 0; x < map.width; x += ChunkSize)
            {
                uint cells = 0u;
                for (int j = 0; j < ChunkSize; j++)
                for (int i = 0; i < ChunkSize; i++)
                    if (_surface.CanGrowMeadow(x + i, z + j)) cells |= 1u << (j * ChunkSize + i);
                if (cells != 0u)
                    _chunks.Add(new Chunk { X = x, Z = z, MeadowCells = cells, Center =
                        new Vector3(x + (ChunkSize - map.width) * 0.5f, 0f, z + (ChunkSize - map.height) * 0.5f) });
            }
        }

        internal void SetVisibleCells(Func<int, int, bool> includeCell)
        {
            foreach (var chunk in _chunks)
            {
                uint next = chunk.MeadowCells;
                if (includeCell != null)
                    for (int bit = 0; bit < ChunkSize * ChunkSize; bit++)
                    {
                        uint flag = 1u << bit;
                        if ((next & flag) != 0u && !includeCell(chunk.X + bit % ChunkSize, chunk.Z + bit / ChunkSize)) next &= ~flag;
                    }
                if (next == chunk.VisibleCells) continue;
                chunk.VisibleCells = next;
                if (next == 0u)
                {
                    if (chunk.Root != null) chunk.Root.SetActive(false);
                    continue;
                }
                if (chunk.Root == null) Initialize(chunk);
                for (int bit = 0; bit < ChunkSize * ChunkSize; bit++)
                    if ((next & (1u << bit)) != 0u) AddCell(chunk, chunk.X + bit % ChunkSize, chunk.Z + bit / ChunkSize);
                bool visible = _near.Count > 0;
                _near.Apply(chunk.NearMesh);
                _far.Apply(chunk.FarMesh);
                chunk.Root.SetActive(visible);
            }
        }

        private void Initialize(Chunk chunk)
        {
            chunk.Root = new GameObject($"Meadow_{chunk.X}_{chunk.Z}");
            chunk.Root.transform.SetParent(_parent, false);
            chunk.Root.transform.localPosition = chunk.Center;
            chunk.Root.layer = _parent.gameObject.layer;
            chunk.NearMesh = new Mesh { name = "Meadow ribbons" };
            chunk.FarMesh = new Mesh { name = "Distant meadow blades" };
            chunk.NearMesh.MarkDynamic();
            chunk.FarMesh.MarkDynamic();
            var near = CreateRenderer(chunk.Root.transform, chunk.NearMesh, "Blades");
            var far = CreateRenderer(chunk.Root.transform, chunk.FarMesh, "Blades LOD");
            var group = chunk.Root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(new[] { new LOD(0.145f, new Renderer[] { near }), new LOD(0.022f, new Renderer[] { far }) });
            group.size = ChunkSize;
            group.localReferencePoint = new Vector3(0f, _tileHeight, 0f);
        }

        private MeshRenderer CreateRenderer(Transform parent, Mesh mesh, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void AddCell(Chunk chunk, int x, int z)
        {
            AddShoreDetails(chunk, x, z);
            float coverage = _surface.Landscape?.GrassCoverage ?? 1f;
            if (coverage <= 0f) return;
            float scale = _surface.Landscape?.GrassScale ?? 1f;
            int sub = _map.TerrainSubdivision;
            // 独立分层取样，不从一个根点张开几片扇形。每米仍有固定的近景网格预算。
            int density = _density * 2;
            float step = 1f / density;
            for (int j = 0; j < density; j++)
            for (int i = 0; i < density; i++)
            {
                int keyX = x * density + i, keyZ = z * density + j;
                float gx = x + (i + 0.06f + 0.88f * Sample(keyX, keyZ, 201)) * step;
                float gz = z + (j + 0.06f + 0.88f * Sample(keyX, keyZ, 202)) * step;
                if (!BattleTerrainSurface.IsLand(_map.GetBaseTerrain((int)(gx * sub), (int)(gz * sub)))) continue;

                var point = _surface.SampleGround(gx, gz, out float grass, out float shore, out var finishes, out var tint, out float shade);
                float fringe = BattleLandscape.Smooth(0.19f, 0.89f, grass);
                float dry = BattleLandscape.Smooth(0.08f, 0.46f, shore);
                float field = BattleTerrainSurface.MeadowField(point.x, point.z);
                float edge = fringe * dry;
                if (Sample(keyX, keyZ, 203) >= Mathf.Lerp(0.72f, 0.98f, field) * edge * coverage) continue;

                var anchor = new Vector2(point.x, point.z);
                var root = point - chunk.Center - Vector3.up * 0.004f;
                float phase = Sample(keyX, keyZ, 204);
                float yaw = Sample(keyX, keyZ, 205) * (2f * Mathf.PI);
                var heading = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var across = new Vector3(heading.z, 0f, -heading.x);
                var normal = (Vector3.up + heading * 0.54f).normalized;
                float heightSeed = Sample(keyX, keyZ, 206);
                float height = Mathf.Lerp(0.095f, 0.235f, heightSeed * heightSeed) * scale
                    * Mathf.Lerp(0.82f, 1.10f, field) * Mathf.Lerp(0.27f, 1f, edge) * (1f - 0.31f * finishes.w);
                float width = Mathf.Lerp(0.016f, 0.034f, Sample(keyX, keyZ, 207))
                    * Mathf.Lerp(0.56f, 1f, edge) * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(scale));
                var rise = Vector3.up * height;
                var bend = (heading * Mathf.Lerp(0.33f, 0.85f, Sample(keyX, keyZ, 208)) + WindDirection * 0.25f) * height;
                var paint = new Color32(Byte(field), Byte(Sample(keyX, keyZ, 209)), Byte(shade), 0);
                float dryTint = Mathf.Max(0.40f * finishes.w, (1f - edge) * 0.16f);
                tint += new Vector4(0.44f, 0.35f, 0.08f, 1f) * (dryTint * (1f - tint.w));
                AddBlade(_near, root, rise, bend, across, normal, width, anchor, phase, paint, heightSeed > 0.87f ? 3 : 2, tint);
                if (Sample(keyX, keyZ, 210) < 0.44f)
                {
                    var distantPaint = paint;
                    distantPaint.a = DistantBlade;
                    AddBlade(_far, root, rise, bend, across, normal, width * 1.53f, anchor, phase, distantPaint, 1, tint);
                }

                if (edge < 0.92f || shore < 0.48f || Sample(keyX, keyZ, 211) >= 0.042f) continue;
                float flowers = BattleTerrainSurface.MeadowField(point.x * 2.2f - 7f, point.z * 2.2f + 3f);
                if (Sample(keyX, keyZ, 212) < BattleLandscape.Smooth(0.66f, 0.93f, flowers))
                    AddFlower(root, anchor, heading, across, phase, paint, tint, scale);
            }
        }

        private void AddShoreDetails(Chunk chunk, int x, int z)
        {
            float step = 1f / _density;
            int sub = _map.TerrainSubdivision;
            for (int j = 0; j < _density; j++)
            for (int i = 0; i < _density; i++)
            {
                int keyX = x * _density + i, keyZ = z * _density + j;
                float gx = x + (i + 0.12f + 0.76f * Sample(keyX, keyZ, 1)) * step;
                float gz = z + (j + 0.12f + 0.76f * Sample(keyX, keyZ, 2)) * step;
                var tile = _map.GetBaseTerrain(Mathf.FloorToInt(gx * sub), Mathf.FloorToInt(gz * sub));
                if (!BattleTerrainSurface.IsLand(tile)) continue;
                var point = _surface.SampleGround(gx, gz, out float grass, out float shore, out var finishes, out var tint, out _);
                var anchor = new Vector2(point.x, point.z);
                float field = BattleTerrainSurface.MeadowField(point.x, point.z);
                float fringe = Mathf.SmoothStep(0f, 1f, (grass - 0.17f) / 0.66f);
                float rocky = finishes.x + finishes.z * 0.55f;
                float rocks = shore > 0.13f && shore < 0.52f && grass < 0.82f ? 0.036f : 0f;
                rocks += Mathf.SmoothStep(0f, 1f, (rocky - 0.30f) / 0.52f) * 0.060f;
                if (shore > 0.13f && Sample(keyX, keyZ, 100) < rocks)
                {
                    AddRockCluster(point, chunk.Center, keyX, keyZ, shore, rocky, tint);
                    continue;
                }
                if (shore > 0.080f && shore < 0.46f && fringe < 0.88f && _surface.Landscape != null
                    && Sample(keyX, keyZ, 136) < _surface.Landscape.Pebbles * (0.055f + 0.09f * rocky))
                    AddRockCluster(point, chunk.Center, keyX, keyZ, shore, rocky, tint, 0.42f);
                if (_map.HasFineTerrain && (tile == TileType.Sand || fringe > 0.20f)
                    && shore > 0.095f && shore < 0.41f && Sample(keyX, keyZ, 68) < 0.12f * field)
                    AddReeds(point - chunk.Center, anchor, keyX, keyZ);
            }
        }

        private void AddRockCluster(Vector3 point, Vector3 center, int x, int z, float shore, float rocky, Vector4 tint, float size = 1f)
        {
            float halfWidth = _map.width * 0.5f, halfHeight = _map.height * 0.5f;
            float angle = Sample(x, z, 101) * 2f * Mathf.PI;
            var along = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float radius = Mathf.Min(shore * 0.73f, Mathf.Lerp(0.08f, 0.23f + 0.09f * rocky, Sample(x, z, 102))) * size;
            tint *= 0.62f;
            for (int k = 0; k < 3; k++)
            {
                var p = point + along * ((k == 0 ? 0f : k == 1 ? -1.2f : 1.4f) * radius);
                if (!_surface.TrySampleWorld(p.x + halfWidth, p.z + halfHeight, out p.y, out _, out bool water) || water) continue;
                float r = radius * (k == 0 ? 1f : k == 1 ? 0.57f : 0.41f);
                float yaw = angle + k * 1.39f;
                var anchor = new Vector2(p.x, p.z);
                var root = p - center - Vector3.up * (0.018f + r * 0.27f);
                float profile = Mathf.Lerp(0.65f, 0.93f, Sample(x, z, 103 + k));
                var top = root + new Vector3(0.25f * r, profile * r, -0.18f * r);
                for (int side = 0; side < 6; side++)
                {
                    var a = Foot(side);
                    var b = Foot((side + 1) % 6);
                    var crown = Crown(a, side);
                    var next = Crown(b, (side + 1) % 6);
                    Face(a, crown, b, side);
                    Face(b, crown, next, side);
                    Face(crown, top, next, side + 7);
                }

                Vector3 Foot(int side)
                {
                    float t = yaw + side * (Mathf.PI / 3f);
                    float girth = r * Mathf.Lerp(0.74f, 1.12f, Sample(x, z, 109 + side + k * 6));
                    return root + new Vector3(girth * Mathf.Cos(t), 0f, girth * Mathf.Sin(t) * 0.77f);
                }

                Vector3 Crown(Vector3 foot, int side) => Vector3.Lerp(foot, top, 0.55f)
                    + Vector3.up * (r * Mathf.Lerp(0.12f, 0.24f, Sample(x, z, 155 + side + k * 6)));

                void Face(Vector3 a, Vector3 b, Vector3 c, int side)
                {
                    var n = Vector3.Cross(b - a, c - a).normalized;
                    var color = new Color32(0, Byte(Sample(x, z, 127 + side + k * 14)), 0, 24);
                    Add(_near);
                    Add(_far);

                    void Add(Geometry mesh)
                    {
                        int first = mesh.Count;
                        mesh.Vertex(a, n, anchor, 0f, 0f, color, tint);
                        mesh.Vertex(b, n, anchor, 0f, 0f, color, tint);
                        mesh.Vertex(c, n, anchor, 0f, 0f, color, tint);
                        mesh.Triangle(first, first + 1, first + 2);
                    }
                }
            }
        }

        private void AddReeds(Vector3 origin, Vector2 anchor, int keyX, int keyZ)
        {
            // 芦苇是米制装饰，只贴干岸，不改变站位或产生碰撞。
            float angle = Sample(keyX, keyZ, 69) * (2f * Mathf.PI);
            for (int i = 0; i < 5; i++)
            {
                int salt = 70 + i * 3;
                float yaw = angle + i * 2.4f;
                var forward = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var across = new Vector3(forward.z, 0f, -forward.x);
                var normal = (Vector3.up + forward * 0.54f).normalized;
                float height = Mathf.Lerp(0.20f, 0.39f, Sample(keyX, keyZ, salt));
                float phase = Sample(keyX, keyZ, salt + 1);
                var rise = Vector3.up * height;
                var bend = forward * (0.044f + phase * 0.065f);
                var root = origin - forward * 0.035f - Vector3.up * 0.004f;
                var stem = new Color32(195, Byte(phase), 16, ReedStem);
                var seed = new Color32(195, Byte(phase), 255, 255);
                var tip = root + rise + bend;
                var seedRise = Vector3.up * 0.065f;
                AddBlade(_near, root, rise, bend, across, normal, 0.018f, anchor, phase, stem, 3);
                AddBlade(_near, tip, seedRise, bend * 0.36f, across, normal, 0.029f, anchor, phase, seed, 2, baseFlex: 1f);
                AddBlade(_far, root, rise, bend, across, normal, 0.02f, anchor, phase, stem, 1);
                AddBlade(_far, tip, seedRise, bend * 0.36f, across, normal, 0.029f, anchor, phase, seed, 1, baseFlex: 1f);
            }
        }

        private static void AddBlade(Geometry mesh, Vector3 root, Vector3 rise, Vector3 bend, Vector3 across, Vector3 normal,
            float width, Vector2 anchor, float phase, Color32 paint, int segments, Vector4 tint = default, float baseFlex = 0f)
        {
            Row(0f, 0.39f);
            if (segments > 1) Connect(0.46f, 0.46f);
            if (segments > 2) Connect(0.78f, 0.23f);
            int end = mesh.Count;
            mesh.Vertex(root + rise + bend, normal, anchor, 1f, phase, paint, tint);
            mesh.Triangle(end - 2, end, end - 1);

            void Connect(float t, float halfWidth)
            {
                int next = mesh.Count;
                Row(t, halfWidth);
                mesh.Triangle(next - 2, next, next - 1);
                mesh.Triangle(next - 1, next, next + 1);
            }

            void Row(float t, float halfWidth)
            {
                var p = root + rise * t + bend * (t * t);
                var wing = across * (width * halfWidth);
                float flex = Mathf.Lerp(baseFlex, 1f, t);
                mesh.Vertex(p - wing, normal, anchor, flex, phase, paint, tint);
                mesh.Vertex(p + wing, normal, anchor, flex, phase, paint, tint);
            }
        }

        private void AddFlower(Vector3 root, Vector2 anchor, Vector3 heading, Vector3 across, float phase, Color32 paint, Vector4 tint, float scale)
        {
            var rise = Vector3.up * ((0.15f + phase * 0.12f) * scale);
            var bend = heading * (0.018f + phase * 0.023f);
            var normal = (Vector3.up - heading * 0.46f).normalized;
            var petalUp = Vector3.Cross(across, normal);
            AddBlade(_near, root, rise, bend, across, normal, 0.009f, anchor, phase, paint, 2, tint);
            var center = root + rise + bend;
            float radius = (0.019f + phase * 0.012f) * scale;
            paint.b = 0;
            for (int i = 0; i < 5; i++)
            {
                float theta = (phase * 2f + i * 0.4f) * Mathf.PI;
                float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
                var ray = across * c + petalUp * s;
                var wing = (petalUp * c - across * s) * (radius * 0.43f);
                int start = _near.Count;
                paint.a = 255;
                _near.Vertex(center + ray * 0.002f, normal, anchor, 1f, phase, paint);
                paint.a = 127;
                _near.Vertex(center + ray * (radius * 0.66f) - wing, normal, anchor, 1f, phase, paint);
                _near.Vertex(center + ray * radius, normal, anchor, 1f, phase, paint);
                _near.Vertex(center + ray * (radius * 0.66f) + wing, normal, anchor, 1f, phase, paint);
                _near.Triangle(start, start + 2, start + 1);
                _near.Triangle(start, start + 3, start + 2);
            }
        }

        private static float Sample(int x, int z, int salt) => BattleTerrainSurface.Hash01(x, z, salt);
        private static byte Byte(float value) => (byte)Mathf.RoundToInt(value * 255f);

        public void Dispose()
        {
            foreach (var chunk in _chunks)
            {
                DestroyGenerated(chunk.NearMesh);
                DestroyGenerated(chunk.FarMesh);
            }
            _chunks.Clear();
        }

        private static void DestroyGenerated(UnityEngine.Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(asset);
            else UnityEngine.Object.DestroyImmediate(asset);
        }
    }
}
