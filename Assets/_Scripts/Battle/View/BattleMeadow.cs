using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>Builds opaque, curved grass blades in chunks; fog only refreshes chunks whose cell mask changed.</summary>
    internal sealed class BattleMeadow : IDisposable
    {
        private const int ChunkSize = 5;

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
            internal readonly List<Color32> Paint = new List<Color32>();
            internal readonly List<int> Triangles = new List<int>();

            internal int Count => Positions.Count;

            internal void Vertex(Vector3 p, Vector3 n, Vector2 anchor, float flexibility, float phase, Color32 color)
            {
                Positions.Add(p);
                Normals.Add(n);
                Wind.Add(new Vector4(anchor.x, anchor.y, flexibility, phase));
                Paint.Add(color);
            }

            internal void Triangle(int a, int b, int c)
            {
                Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
            }

            internal void Apply(Mesh mesh, float tileHeight)
            {
                mesh.Clear();
                mesh.SetVertices(Positions);
                mesh.SetNormals(Normals);
                mesh.SetUVs(0, Wind);
                mesh.SetColors(Paint);
                mesh.SetTriangles(Triangles, 0, false);
                // 固定块边界保留长草斜伸与顶点风摆余量；揭雾不改变 LOD 参考点。
                mesh.bounds = new Bounds(new Vector3(0f, tileHeight + 0.21f, 0f),
                    new Vector3(ChunkSize + 1.24f, 0.72f, ChunkSize + 1.24f));
                Positions.Clear(); Normals.Clear(); Wind.Clear(); Paint.Clear(); Triangles.Clear();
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
            TileVisualsConfig config, float tileHeight)
        {
            _parent = parent;
            _map = map;
            _surface = surface;
            _tileHeight = tileHeight;
            _material = config.手绘草叶;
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
                _near.Apply(chunk.NearMesh, _tileHeight);
                _far.Apply(chunk.FarMesh, _tileHeight);
                chunk.Root.SetActive(visible);
            }
        }

        private void Initialize(Chunk chunk)
        {
            chunk.Root = new GameObject($"Meadow_{chunk.X}_{chunk.Z}");
            chunk.Root.transform.SetParent(_parent, false);
            chunk.Root.transform.localPosition = chunk.Center;
            chunk.Root.layer = _parent.gameObject.layer;
            chunk.NearMesh = new Mesh { name = "Curved meadow blades" };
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
            float halfWidth = _map.width * 0.5f, halfHeight = _map.height * 0.5f;
            float step = 1f / _density;
            for (int j = 0; j < _density; j++)
            for (int i = 0; i < _density; i++)
            {
                int keyX = x * _density + i, keyZ = z * _density + j;
                float gx = x + (i + 0.12f + 0.76f * Sample(keyX, keyZ, 1)) * step;
                float gz = z + (j + 0.12f + 0.76f * Sample(keyX, keyZ, 2)) * step;
                int tx = Mathf.FloorToInt(gx * _map.TerrainSubdivision), tz = Mathf.FloorToInt(gz * _map.TerrainSubdivision);
                var type = _map.GetBaseTerrain(tx, tz);
                bool verge = !BattleTerrainSurface.IsMeadow(type);
                float wx = gx - halfWidth, wz = gz - halfHeight;
                if (_map.HasFineTerrain && (!verge || type == TileType.Sand) && Sample(keyX, keyZ, 68) < 0.058f
                    && _surface.NearWater(gx, gz, 0.25f))
                {
                    var root = _surface.GrassAnchor(gx, gz) - chunk.Center;
                    AddReeds(root, new Vector2(wx, wz), keyX, keyZ);
                }
                if (verge && !BattleTerrainSurface.IsVerge(type)) continue;
                float field = BattleTerrainSurface.MeadowField(wx, wz);
                float edge = verge ? 0f : _surface.MeadowEdge(gx, gz);
                float fringe = verge ? Mathf.SmoothStep(0f, 1f, (_surface.GrassShoulder(gx, gz) - 0.55f) / 0.45f)
                    : Mathf.SmoothStep(0f, 1f, (edge - 0.045f) / 0.24f);
                float coverage = (verge ? 0.29f : Mathf.Lerp(0.33f, 0.90f, field)) * fringe;
                if (Sample(keyX, keyZ, 3) >= coverage) continue;

                float scale = verge ? Mathf.Lerp(0.25f, 0.54f, fringe)
                    : Mathf.Lerp(0.72f, 1.20f, field) * Mathf.Lerp(0.42f, 1f, fringe);
                float phase = Sample(keyX, keyZ, 5);
                float angle = Sample(keyX, keyZ, 4) * (2f * Mathf.PI);
                int count = verge ? 2 : field > 0.75f ? 4 : 3;
                for (int blade = 0; blade < count; blade++)
                {
                    int salt = blade * 8 + 11;
                    bool canopy = blade == 0;
                    // 高草顺风形成整片轮廓，低层草叶保留不同朝向。
                    float yaw = canopy ? 0.57f + (Sample(keyX, keyZ, salt) - 0.5f) * 3.2f
                        : angle + blade * 2.40f + Sample(keyX, keyZ, salt) * 0.7f;
                    var pointing = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                    float offset = 0.009f + 0.034f * Sample(keyX, keyZ, salt + 1);
                    // Anchor the blade to its ownership cell; only the tips are allowed to lean across it.
                    float sub = _map.TerrainSubdivision;
                    float rx = Mathf.Clamp(gx + pointing.x * offset, (tx + 0.005f) / sub, (tx + 0.995f) / sub);
                    float rz = Mathf.Clamp(gz + pointing.z * offset, (tz + 0.005f) / sub, (tz + 0.995f) / sub);
                    float heightSeed = Sample(keyX, keyZ, salt + 2);
                    float height = (canopy ? Mathf.Lerp(0.22f, 0.42f, heightSeed) : Mathf.Lerp(0.085f, 0.28f, heightSeed)) * scale;
                    float width = Mathf.Lerp(0.027f, canopy ? 0.066f : 0.054f, Sample(keyX, keyZ, salt + 3));
                    width *= Mathf.Lerp(0.66f, 1f, fringe);
                    float reach = height * Mathf.Lerp(0.46f, 0.85f, Sample(keyX, keyZ, salt + 4));
                    var anchor = new Vector2(wx, wz);
                    var root = _surface.GrassAnchor(rx, rz) - chunk.Center - Vector3.up * 0.004f;
                    var paint = new Color32(Byte(field), Byte(Sample(keyX, keyZ, salt + 5)), Byte(phase), 0);
                    AddBlade(_near, root, pointing, height, width, reach, anchor, phase, paint, canopy ? 3 : 2);
                    if (canopy) AddBlade(_far, root, pointing, height * 0.86f, width * 1.32f, reach, anchor, phase, paint, 1);
                }

                if (field > 0.56f && edge > 0.38f && Sample(keyX, keyZ, 60) < 0.018f)
                {
                    var root = _surface.GrassAnchor(gx, gz) - chunk.Center - Vector3.up * 0.004f;
                    AddFlower(root, new Vector2(wx, wz), angle, phase, field);
                }
            }
        }

        private void AddReeds(Vector3 origin, Vector2 anchor, int keyX, int keyZ)
        {
            // 芦苇是米制装饰，只贴干岸，不改变站位或产生碰撞。
            float angle = Sample(keyX, keyZ, 69) * (2f * Mathf.PI);
            for (int i = 0; i < 3; i++)
            {
                int salt = 70 + i * 3;
                float yaw = angle + i * 2.4f;
                var forward = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                float height = Mathf.Lerp(0.31f, 0.49f, Sample(keyX, keyZ, salt));
                float phase = Sample(keyX, keyZ, salt + 1);
                float reach = 0.082f + phase * 0.068f;
                var root = origin - forward * 0.035f;
                var stem = new Color32(195, Byte(phase), 16, 0);
                var seed = new Color32(195, Byte(phase), 16, 255);
                var tip = root + Vector3.up * (height * 0.9f) + forward * (reach * 0.9f);
                AddBlade(_near, root, forward, height, 0.018f, reach, anchor, phase, stem, 3);
                AddBlade(_near, tip, forward, 0.075f, 0.036f, 0.045f, anchor, phase, seed, 2);
                AddBlade(_far, root, forward, height, 0.02f, reach, anchor, phase, stem, 1);
                AddBlade(_far, tip, forward, 0.075f, 0.036f, 0.045f, anchor, phase, seed, 1);
            }
        }

        private static void AddBlade(Geometry mesh, Vector3 root, Vector3 forward, float height, float width,
            float reach, Vector2 anchor, float phase, Color32 paint, int segments)
        {
            int start = mesh.Count;
            var across = new Vector3(-forward.z, 0f, forward.x);
            var normal = (forward * 0.74f + Vector3.up * 0.52f).normalized;
            mesh.Vertex(root - across * (width * 0.43f), normal, anchor, 0f, phase, paint);
            mesh.Vertex(root + across * (width * 0.43f), normal, anchor, 0f, phase, paint);
            var tip = root + Vector3.up * (height * 0.97f) + forward * reach;
            if (segments == 1)
            {
                mesh.Vertex(tip, normal, anchor, 1f, phase, paint);
                mesh.Triangle(start, start + 2, start + 1);
                return;
            }

            var mid = root + Vector3.up * (height * 0.45f) + forward * (reach * 0.18f);
            var neck = root + Vector3.up * (height * 0.79f) + forward * (reach * 0.53f);
            mesh.Vertex(mid - across * (width * 0.58f), normal, anchor, 0.44f, phase, paint);
            mesh.Vertex(mid + across * (width * 0.47f), normal, anchor, 0.44f, phase, paint);
            mesh.Triangle(start, start + 2, start + 1);
            mesh.Triangle(start + 1, start + 2, start + 3);
            var tipNormal = (forward * 0.52f + Vector3.up * 0.85f).normalized;
            if (segments == 2)
            {
                mesh.Vertex(tip, tipNormal, anchor, 1f, phase, paint);
                mesh.Triangle(start + 2, start + 4, start + 3);
                return;
            }
            mesh.Vertex(neck - across * (width * 0.25f), tipNormal, anchor, 0.77f, phase, paint);
            mesh.Vertex(neck + across * (width * 0.32f), tipNormal, anchor, 0.77f, phase, paint);
            mesh.Vertex(tip, tipNormal, anchor, 1f, phase, paint);
            mesh.Triangle(start + 2, start + 4, start + 3);
            mesh.Triangle(start + 3, start + 4, start + 5);
            mesh.Triangle(start + 4, start + 6, start + 5);
        }

        private void AddFlower(Vector3 root, Vector2 anchor, float angle, float phase, float field)
        {
            var forward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float height = 0.20f + phase * 0.10f;
            var paint = new Color32(Byte(field), Byte(phase), 0, 0);
            AddBlade(_near, root, forward, height, 0.012f, 0.038f, anchor, phase, paint, 2);
            var center = root + Vector3.up * (height * 0.97f) + forward * 0.038f;
            float radius = 0.028f + phase * 0.012f;
            for (int i = 0; i < 5; i++)
            {
                float theta = angle + i * Mathf.PI * 0.4f;
                var ray = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                var wing = new Vector3(-ray.z, 0f, ray.x) * (radius * 0.43f);
                int start = _near.Count;
                paint.a = 255;
                _near.Vertex(center + ray * 0.004f, Vector3.up, anchor, 1f, phase, paint);
                paint.a = phase < 0.72f ? (byte)127 : (byte)191;
                _near.Vertex(center + ray * (radius * 0.66f) - wing, Vector3.up, anchor, 1f, phase, paint);
                _near.Vertex(center + ray * radius + Vector3.up * (radius * 0.24f), Vector3.up, anchor, 1f, phase, paint);
                _near.Vertex(center + ray * (radius * 0.66f) + wing, Vector3.up, anchor, 1f, phase, paint);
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
