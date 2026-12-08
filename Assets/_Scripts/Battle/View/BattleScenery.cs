using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GIC.Battle
{
    /// <summary>整批生成表现网格，不创建碰撞体；场内道具继承区块的探索显隐。</summary>
    internal sealed class BattleScenery : IDisposable
    {
        private readonly BattleMapData _map;
        private readonly BattleTerrainSurface _surface;
        private readonly BattleLandscape _layout;
        private readonly Transform _parent;
        private readonly float _rim, _halfWidth, _halfHeight;
        private readonly Material _propMaterial;
        private readonly List<Batch> _batches = new List<Batch>();
        private readonly Geometry _geometry = new Geometry();
        private readonly int _apronRate;
        private readonly int _seamRate;
        private Mesh _apron;

        private sealed class Batch
        {
            internal readonly List<BattleLandscape.Prop> Props = new List<BattleLandscape.Prop>();
            internal ulong Visible;
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
        }

        internal BattleScenery(Transform parent, BattleMapData map, BattleTerrainSurface surface, Material ground, float rim)
        {
            _parent = parent;
            _map = map;
            _surface = surface;
            _layout = surface.Landscape;
            _rim = rim;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            _apronRate = Mathf.Max(map.width, map.height) > 40 ? 1 : 2;
            _seamRate = map.TerrainSubdivision * surface.Steps;
            if (_layout.Apron > 0 && ground != null) BuildApron(ground);
            if (_layout.Props.Count == 0) return;
            var shader = Shader.Find("GIC/Battle/Landscape Props");
            if (shader == null || !shader.isSupported) return;
            _propMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            var buckets = new Dictionary<Vector2Int, Batch>();
            foreach (var prop in _layout.Props)
            {
                var key = new Vector2Int(Mathf.FloorToInt(prop.Position.x * 0.25f), Mathf.FloorToInt(prop.Position.y * 0.25f));
                if (!buckets.TryGetValue(key, out var batch) || batch.Props.Count == 64)
                {
                    buckets[key] = batch = new Batch();
                    _batches.Add(batch);
                }
                batch.Props.Add(prop);
            }
        }

        internal void SetVisibleCells(Func<int, int, bool> includeCell)
        {
            foreach (var batch in _batches)
            {
                ulong mask = 0;
                for (int i = 0; i < batch.Props.Count; i++)
                {
                    var p = batch.Props[i].Position;
                    if (includeCell == null || !_layout.IsPlayable(p) || includeCell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)))
                        mask |= 1ul << i;
                }
                if (mask == batch.Visible) continue;
                batch.Visible = mask;
                if (mask == 0)
                {
                    if (batch.Renderer != null) batch.Renderer.enabled = false;
                    continue;
                }
                if (batch.Mesh == null)
                {
                    batch.Mesh = new Mesh { name = "Landscape prop batch", hideFlags = HideFlags.DontSave };
                    batch.Mesh.MarkDynamic();
                    batch.Renderer = AddRenderer(batch.Mesh, _propMaterial, "Landscape props");
                }
                for (int i = 0; i < batch.Props.Count; i++)
                    if ((mask & (1ul << i)) != 0) AddProp(_geometry, batch.Props[i]);
                _geometry.Apply(batch.Mesh);
                batch.Renderer.enabled = batch.Mesh.vertexCount != 0;
            }
        }

        #region 外围地景

        private void BuildApron(Material material)
        {
            int margin = _layout.Apron * _apronRate;
            int innerW = _map.width * _seamRate, innerH = _map.height * _seamRate;
            int width = innerW + margin * 2 + 1, height = innerH + margin * 2 + 1;
            var indices = new int[width * height];
            var xyz = new List<Vector3>();
            var metres = new List<Vector2>();
            var weights = new List<Vector4>();
            var secondary = new List<Vector4>();
            var empty = new List<Vector4>();
            var grade = new List<Vector4>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int z = 0; z < height - 1; z++)
            for (int x = 0; x < width - 1; x++)
            {
                if (x >= margin && z >= margin && x < margin + innerW && z < margin + innerH) continue;
                int a = Corner(x, z), b = Corner(x + 1, z), c = Corner(x + 1, z + 1), d = Corner(x, z + 1);
                triangles.Add(a); triangles.Add(c); triangles.Add(b);
                triangles.Add(a); triangles.Add(d); triangles.Add(c);
            }
            _apron = new Mesh { name = "Landscape apron", hideFlags = HideFlags.DontSave,
                indexFormat = xyz.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _apron.SetVertices(xyz);
            _apron.SetNormals(normals);
            _apron.SetUVs(0, metres);
            _apron.SetUVs(1, weights);
            _apron.SetUVs(2, secondary);
            _apron.SetUVs(3, empty);
            _apron.SetUVs(4, empty);
            _apron.SetUVs(5, grade);
            _apron.SetTriangles(triangles, 0);
            _apron.UploadMeshData(true);
            AddRenderer(_apron, material, "Landscape apron");

            int Corner(int x, int z)
            {
                int i = z * width + x;
                if (indices[i] != 0) return indices[i] - 1;
                int at = xyz.Count;
                indices[i] = at + 1;
                float gx = Coordinate(x - margin, innerW), gz = Coordinate(z - margin, innerH);
                var paint = _layout.Sample(gx, gz, false);
                float field = BattleTerrainSurface.MeadowField(gx * 0.87f + 7.6f, gz * 0.87f - 11f);
                float border = BattleLandscape.Smooth(0f, 1.7f, -_layout.RimDistance(gx, gz));
                float dry = BattleLandscape.Smooth(0.54f, 0.91f, field) * 0.33f * border;
                xyz.Add(new Vector3(gx - _halfWidth, ApronVertexHeight(gx, gz, paint), gz - _halfHeight));
                metres.Add(new Vector2(gx - _halfWidth, gz - _halfHeight));
                weights.Add(new Vector4(1f - dry, dry * 0.55f, dry * 0.45f, 0f));
                secondary.Add(new Vector4(0f, 0f, 0f, 2.25f));
                empty.Add(Vector4.zero);
                grade.Add(BattleLandscape.Grade(paint, _layout.Shadow(gx, gz), 0f, false));
                const float step = 0.21f;
                float dx = Height(gx + step, gz) - Height(gx - step, gz);
                float dz = Height(gx, gz + step) - Height(gx, gz - step);
                normals.Add(new Vector3(-dx, step * 2f, -dz).normalized);
                return at;
            }

            // Match every fine board-edge vertex; continue at coarser spacing away from the fight.
            float Coordinate(int i, int inner) => i < 0 ? (float)i / _apronRate : i <= inner
                ? (float)i / _seamRate : (float)inner / _seamRate + (float)(i - inner) / _apronRate;
            float Height(float gx, float gz) => _layout.LandHeight(gx, gz, _rim, _layout.Sample(gx, gz, false));
        }

        private float ApronVertexHeight(float x, float z, BattleLandscape.Paint paint)
        {
            if (x >= 0f && z >= 0f && x <= _map.width && z <= _map.height && _layout.RimDistance(x, z) == 0f)
                return _surface.GroundHeight(Mathf.RoundToInt(x * _seamRate), Mathf.RoundToInt(z * _seamRate));
            return _layout.LandHeight(x, z, _rim, paint);
        }

        #endregion

        #region 植被、裸岩和地标

        private void AddProp(Geometry geo, BattleLandscape.Prop prop)
        {
            var p = prop.Position;
            bool inMap = _layout.IsPlayable(p);
            bool river = prop.Kind == BattleSceneryKind.RiverStone;
            float y;
            if (inMap)
            {
                if (!_surface.TrySampleWorld(p.x, p.y, out y, out float shore, out bool lake) || lake != river) return;
                if (river && shore < 0.075f) return;
            }
            else y = SampleApron(p.x, p.y);
            var root = new Vector3(p.x - _halfWidth, y, p.y - _halfHeight);
            float s = prop.Size;
            int seed = prop.Seed;
            float shade = _layout.Shadow(p.x, p.y) * 0.58f;
            geo.Shade = shade;
            float Roll(int n) => BattleTerrainSurface.Hash01(seed, n, 94);
            Vector3 Dir(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            switch (prop.Kind)
            {
                case BattleSceneryKind.JadeGrove:
                case BattleSceneryKind.GoldenGrove:
                {
                    bool gold = prop.Kind == BattleSceneryKind.GoldenGrove;
                    Color32 leaf = gold ? new Color32(180, 151, 35, 255) : new Color32(54, 133, 84, 255);
                    Color32 fresh = gold ? new Color32(240, 206, 76, 255) : new Color32(101, 166, 93, 255);
                    Color32 bark = new Color32(117, 101, 74, 255);
                    var trunk = root + Dir(prop.Angle) * (s * 0.12f) + Vector3.up * (s * 0.89f);
                    geo.Beam(root - Vector3.up * (s * 0.08f), trunk, s * 0.091f, s * 0.025f, bark);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = prop.Angle + i * 2.39996f;
                        var bough = trunk + Dir(a) * (i == 0 ? 0.04f : 0.29f + Roll(i + 3) * 0.17f) * s
                            + Vector3.up * (i == 0 ? s * 0.36f : (Roll(i + 19) - 0.49f) * s * 0.40f);
                        geo.Beam(Vector3.Lerp(root, trunk, i == 0 ? 0.62f : 0.48f), bough, s * 0.046f, s * 0.014f, bark);
                        var colour = Color32.Lerp(leaf, fresh, Roll(i + 50) * 0.73f);
                        float r = s * (0.25f + Roll(i + 9) * 0.12f);
                        geo.Lobe(bough, new Vector3(r * 1.16f, r * 0.79f, r), colour, seed + i * 8, a, 9, true);
                        for (int j = 0; j < 3; j++)
                        {
                            float tilt = a + j * 2.05f;
                            var tip = bough + Dir(tilt) * (r * (0.42f + Roll(i * 13 + j) * 0.44f)) + Vector3.up * (r * (0.37f + j * 0.11f));
                            geo.Lobe(tip, new Vector3(r * 0.55f, r * 0.44f, r * 0.61f),
                                Color32.Lerp(colour, fresh, 0.24f + Roll(i * 7 + j) * 0.38f), seed + i * 9 + j, tilt, 7, true);
                        }
                    }
                    break;
                }
                case BattleSceneryKind.Scrub:
                    for (int i = 0; i < 4; i++)
                    {
                        float a = prop.Angle + i * 2.4f;
                        geo.Lobe(root + Dir(a) * s * 0.21f + Vector3.up * s * 0.14f, new Vector3(s * 0.31f, s * 0.22f, s * 0.30f),
                            Color32.Lerp(new Color32(45, 118, 83, 255), new Color32(112, 164, 101, 255), Roll(i)), seed + i, a, 7, true);
                    }
                    break;
                case BattleSceneryKind.Boulder:
                case BattleSceneryKind.RiverStone:
                {
                    Color32 rock = river ? new Color32(116, 172, 162, 255) : new Color32(178, 180, 171, 255);
                    for (int i = 0; i < (river ? 2 : 3); i++)
                    {
                        float r = i == 0 ? s : s * (0.27f + Roll(i + 6) * 0.26f);
                        var pos = root + Dir(prop.Angle + i * 2.49f) * (i == 0 ? 0f : s * (0.62f + Roll(i + 12) * 0.23f));
                        if (i > 0 && inMap)
                        {
                            if (!_surface.TrySampleWorld(pos.x + _halfWidth, pos.z + _halfHeight, out pos.y, out _, out bool wet) || wet != river) continue;
                        }
                        float relief = river ? Mathf.Min(r * 0.38f, Mathf.Max(0.015f, _surface.WaterLevel - pos.y - 0.006f) * 0.52f) : r * 0.48f;
                        geo.Lobe(pos + Vector3.up * (relief * 0.50f), new Vector3(r * 0.65f, relief, r * (0.43f + Roll(i) * 0.27f)),
                            rock, seed + i * 17, prop.Angle + i, 7, false);
                    }
                    break;
                }
                case BattleSceneryKind.Waystone:
                {
                    var baseTone = new Color32(165, 178, 175, 255);
                    geo.Beam(root - Vector3.up * (s * 0.05f), root + Vector3.up * (s * 0.17f), s * 0.66f, s * 0.55f, baseTone, 10);
                    geo.Beam(root + Vector3.up * (s * 0.17f), root + Vector3.up * (s * 0.28f), s * 0.47f, s * 0.38f, baseTone, 10);
                    geo.Lobe(root + Vector3.up * s * 0.63f, new Vector3(s * 0.19f, s * 0.45f, s * 0.18f),
                        new Color32(148, 172, 182, 255), seed, prop.Angle, 6, false);
                    geo.Lobe(root + Vector3.up * s * 0.96f, new Vector3(s * 0.13f, s * 0.18f, s * 0.13f),
                        new Color32(151, 226, 211, 255), seed, prop.Angle, 6, false);
                    break;
                }
            }
        }

        private float SampleApron(float x, float z)
        {
            int rateX = x >= 0f && x < _map.width ? _seamRate : _apronRate;
            int rateZ = z >= 0f && z < _map.height ? _seamRate : _apronRate;
            float sx = x * rateX, sz = z * rateZ;
            int i = Mathf.FloorToInt(sx), j = Mathf.FloorToInt(sz);
            float u = sx - i, v = sz - j;
            return Height(i, j) * (1f - Mathf.Max(u, v)) + Height(i + 1, j + 1) * Mathf.Min(u, v)
                + (u > v ? Height(i + 1, j) : Height(i, j + 1)) * Mathf.Abs(u - v);

            float Height(int a, int b)
            {
                float gx = (float)a / rateX, gz = (float)b / rateZ;
                return ApronVertexHeight(gx, gz, _layout.Sample(gx, gz, false));
            }
        }

        private sealed class Geometry
        {
            private readonly List<Vector3> _points = new List<Vector3>(), _normals = new List<Vector3>();
            private readonly List<Color32> _colors = new List<Color32>();
            private readonly List<int> _faces = new List<int>();
            internal float Shade;

            internal void Lobe(Vector3 center, Vector3 scale, Color32 color, int seed, float yaw, int sides, bool foliage)
            {
                var bottom = center + Vector3.down * scale.y * 0.64f;
                var top = center + new Vector3(scale.x * 0.12f, scale.y * 0.98f, -scale.z * 0.10f);
                for (int i = 0; i < sides; i++)
                {
                    var a = Ring(i, false); var b = Ring(i + 1, false);
                    var c = Ring(i, true); var d = Ring(i + 1, true);
                    Face(bottom, a, b, center, color, Gain(i, 0.85f, 0.11f));
                    Face(a, c, b, center, color, Gain(i, 0.93f, 0.13f));
                    Face(b, c, d, center, color, Gain(i + 3, 0.94f, 0.13f));
                    Face(c, top, d, center, color, Gain(i + 13, 1.02f, 0.09f));
                }

                float Gain(int i, float value, float delta) => value + (BattleTerrainSurface.Hash01(seed, i, 287) - 0.5f) * delta * 2f;
                Vector3 Ring(int i, bool upper)
                {
                    i %= sides;
                    float r = Gain(i + (upper ? 3 : 0), upper ? 0.67f : 0.96f, foliage ? 0.19f : 0.29f);
                    float a = yaw + (i + (upper ? 0.24f : 0f)) * (2f * Mathf.PI / sides);
                    return center + new Vector3(Mathf.Cos(a) * r * scale.x,
                        scale.y * Gain(i + 32, upper ? 0.49f : -0.13f, 0.24f), Mathf.Sin(a) * r * scale.z);
                }
            }

            internal void Beam(Vector3 from, Vector3 to, float root, float end, Color32 color, int sides = 5)
            {
                var span = (to - from).normalized;
                var u = Vector3.Cross(span, Vector3.forward).normalized;
                var v = Vector3.Cross(u, span);
                var center = (from + to) * 0.5f;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = Axis(i), b = Axis(i + 1);
                    Face(from + a * root, to + a * end, from + b * root, center, color, 0.96f);
                    Face(from + b * root, to + a * end, to + b * end, center, color, 0.96f);
                    Face(to + a * end, to, to + b * end, center, color, 1.0f);
                }
                Vector3 Axis(int i)
                {
                    float a = i * (2f * Mathf.PI / sides);
                    return u * Mathf.Cos(a) + v * Mathf.Sin(a);
                }
            }

            private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 center, Color32 color, float gain)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, (a + b + c) / 3f - center) < 0f) { n = -n; (b, c) = (c, b); }
                int i = _points.Count;
                _points.Add(a); _points.Add(b); _points.Add(c);
                _normals.Add(n); _normals.Add(n); _normals.Add(n);
                var tint = new Color32(Byte(color.r * gain), Byte(color.g * gain), Byte(color.b * gain), Byte(Shade * 255f));
                _colors.Add(tint); _colors.Add(tint); _colors.Add(tint);
                _faces.Add(i); _faces.Add(i + 1); _faces.Add(i + 2);
            }

            private static byte Byte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);

            internal void Apply(Mesh mesh)
            {
                mesh.Clear();
                mesh.indexFormat = _points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(_points); mesh.SetNormals(_normals); mesh.SetColors(_colors); mesh.SetTriangles(_faces, 0);
                _points.Clear(); _normals.Clear(); _colors.Clear(); _faces.Clear();
            }
        }

        #endregion

        private MeshRenderer AddRenderer(Mesh mesh, Material material, string label)
        {
            var go = new GameObject(label) { layer = _parent.gameObject.layer };
            go.transform.SetParent(_parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        public void Dispose()
        {
            Release(_apron);
            Release(_propMaterial);
            foreach (var batch in _batches) Release(batch.Mesh);
            _batches.Clear();
        }

        private static void Release(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }
    }
}
