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
        private readonly BattleTerrainSurface _surface;
        private readonly BattleLandscape _layout;
        private readonly Transform _parent;
        private readonly float _halfWidth, _halfHeight;
        private readonly Quaternion _standeeRotation;
        private readonly Material _propMaterial;
        private readonly List<Batch> _batches = new List<Batch>();
        private readonly Geometry _geometry = new Geometry();

        private sealed class Batch
        {
            internal readonly List<BattleLandscape.Prop> Props = new List<BattleLandscape.Prop>();
            internal ulong Visible;
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
        }

        internal BattleScenery(Transform parent, BattleMapData map, BattleTerrainSurface surface, Quaternion standeeRotation)
        {
            _parent = parent;
            _surface = surface;
            _layout = surface.Landscape;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            _standeeRotation = standeeRotation;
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
                    if (includeCell == null || includeCell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)))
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

        #region 植被、裸岩和地标

        private void AddProp(Geometry geo, BattleLandscape.Prop prop)
        {
            var p = prop.Position;
            bool river = prop.Kind == BattleSceneryKind.RiverStone;
            if (!_surface.TrySampleWorld(p.x, p.y, out float y, out float shore, out bool lake) || lake != river
                || (river && shore < 0.075f)) return;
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
                    AddTree(geo, new Card(root - Vector3.up * 0.005f, _standeeRotation), prop);
                    break;
                case BattleSceneryKind.Scrub:
                {
                    var card = new Card(root - Vector3.up * 0.008f, _standeeRotation);
                    for (int i = 0; i < 4; i++)
                    {
                        float h = Mathf.Lerp(0.13f, 0.30f, Roll(i + 4));
                        geo.CardCrown(card, new Vector2((i - 1.5f) * 0.28f, h * 0.62f) * s, new Vector2(0.24f, h) * s,
                            Color32.Lerp(new Color32(47, 105, 78, 255), new Color32(116, 161, 98, 255), Roll(i)), seed + i, i * 0.0015f);
                    }
                    break;
                }
                case BattleSceneryKind.Boulder:
                case BattleSceneryKind.RiverStone:
                {
                    Color32 rock = river ? new Color32(116, 172, 162, 255) : new Color32(178, 180, 171, 255);
                    for (int i = 0; i < (river ? 2 : 3); i++)
                    {
                        float r = i == 0 ? s : s * (0.27f + Roll(i + 6) * 0.26f);
                        var pos = root + Dir(prop.Angle + i * 2.49f) * (i == 0 ? 0f : s * (0.62f + Roll(i + 12) * 0.23f));
                        if (i > 0)
                        {
                            if (!_surface.TrySampleWorld(pos.x + _halfWidth, pos.z + _halfHeight, out pos.y, out _, out bool wet) || wet != river) continue;
                        }
                        float relief = river ? Mathf.Min(r * 0.38f, Mathf.Max(0.015f, _surface.WaterLevel - pos.y - 0.006f) * 0.52f) : r * 0.48f;
                        geo.Lobe(pos + Vector3.up * (relief * 0.50f), new Vector3(r * 0.65f, relief, r * (0.43f + Roll(i) * 0.27f)),
                            rock, seed + i * 17, prop.Angle + i, 7);
                    }
                    break;
                }
                case BattleSceneryKind.Waystone:
                {
                    var baseTone = new Color32(165, 178, 175, 255);
                    geo.Beam(root - Vector3.up * (s * 0.05f), root + Vector3.up * (s * 0.17f), s * 0.66f, s * 0.55f, baseTone, 10);
                    geo.Beam(root + Vector3.up * (s * 0.17f), root + Vector3.up * (s * 0.28f), s * 0.47f, s * 0.38f, baseTone, 10);
                    geo.Lobe(root + Vector3.up * s * 0.63f, new Vector3(s * 0.19f, s * 0.45f, s * 0.18f),
                        new Color32(148, 172, 182, 255), seed, prop.Angle, 6);
                    geo.Lobe(root + Vector3.up * s * 0.96f, new Vector3(s * 0.13f, s * 0.18f, s * 0.13f),
                        new Color32(151, 226, 211, 255), seed, prop.Angle, 6);
                    break;
                }
            }
        }

        private static void AddTree(Geometry geo, Card card, BattleLandscape.Prop prop)
        {
            bool gold = prop.Kind == BattleSceneryKind.GoldenGrove;
            float s = prop.Size;
            float mirror = Roll(0) < 0.5f ? -1f : 1f;
            float spread = (gold ? 1.10f : 0.89f) * Mathf.Lerp(0.83f, 1.10f, Roll(1));
            float height = Mathf.Lerp(0.90f, 1.11f, Roll(2));
            var shade = gold ? new Color32(148, 119, 48, 255) : new Color32(45, 100, 72, 255);
            var leaf = gold ? new Color32(210, 169, 60, 255) : new Color32(70, 137, 83, 255);
            var light = gold ? new Color32(237, 197, 91, 255) : new Color32(110, 169, 98, 255);
            var bark = new Color32(112, 90, 62, 255);
            var fork = At(0.045f, 0.46f);
            geo.CardStroke(card, fork, At(-0.31f, 0.89f), s * 0.040f, s * 0.011f, bark, 0f);
            geo.CardStroke(card, fork, At(0.30f, 0.96f), s * 0.039f, s * 0.011f, bark, 0.0015f);
            geo.CardStroke(card, At(0, 0), At(0.046f, 0.53f), s * 0.067f, s * 0.035f, bark, 0.003f);
            geo.CardStroke(card, fork, At(-0.05f, 1.10f), s * 0.039f, s * 0.012f, bark, 0.0045f);
            Crown(0, -0.30f, 0.87f, 0.26f, 0.24f, shade);
            Crown(1, 0.28f, 0.91f, 0.29f, 0.26f, shade);
            Crown(2, 0.05f, 0.88f, 0.32f, 0.27f, Color32.Lerp(shade, leaf, 0.35f));
            Crown(3, -0.26f, 1.01f, 0.28f, 0.25f, leaf);
            Crown(4, 0.23f, 1.07f, 0.25f, 0.27f, Color32.Lerp(leaf, light, 0.24f));
            Crown(5, -0.06f, 1.20f, 0.28f, 0.27f, Color32.Lerp(leaf, light, 0.50f));
            Crown(6, -0.19f, 1.21f, 0.16f, 0.16f, light);
            Crown(7, 0.13f, 1.13f, 0.12f, 0.14f, Color32.Lerp(leaf, light, 0.62f));

            float Roll(int i) => BattleTerrainSurface.Hash01(prop.Seed, i, 48);
            Vector2 At(float x, float y) => new Vector2(x * spread * mirror, y * height) * s;
            void Crown(int i, float x, float y, float w, float h, Color32 color)
                => geo.CardCrown(card, At(x + (Roll(i + 10) - 0.5f) * 0.13f, y + (Roll(i + 20) - 0.5f) * 0.12f),
                    new Vector2(w * spread, h * height) * s, color, prop.Seed + i * 43, 0.006f + i * 0.0015f);
        }

        private readonly struct Card
        {
            private readonly Vector3 _root, _right, _up;
            internal readonly Vector3 Normal;

            internal Card(Vector3 root, Quaternion rotation)
            {
                _root = root;
                _right = rotation * Vector3.right;
                _up = rotation * Vector3.up;
                Normal = rotation * Vector3.back;
            }

            // 纸层仅沿法线错开几毫米，避免互相闪烁；所有枝叶仍与角色立牌平行。
            internal Vector3 Point(Vector2 p, float layer) => _root + _right * p.x + _up * p.y + Normal * layer;
        }

        private sealed class Geometry
        {
            private readonly List<Vector3> _points = new List<Vector3>(), _normals = new List<Vector3>();
            private readonly List<Color32> _colors = new List<Color32>();
            private readonly List<int> _faces = new List<int>();
            internal float Shade;

            internal void CardStroke(Card card, Vector2 from, Vector2 to, float baseWidth, float tipWidth, Color32 color, float layer)
            {
                var axis = to - from;
                var side = new Vector2(-axis.y, axis.x).normalized;
                var a = card.Point(from + side * baseWidth, layer);
                var b = card.Point(from - side * baseWidth, layer);
                var c = card.Point(to - side * tipWidth, layer);
                var d = card.Point(to + side * tipWidth, layer);
                Triangle(a, c, b, card.Normal, color, 0.93f);
                Triangle(a, d, c, card.Normal, color, 1.06f);
            }

            internal void CardCrown(Card card, Vector2 center, Vector2 size, Color32 color, int seed, float layer)
            {
                const int sides = 12;
                var hub = card.Point(center + new Vector2(-0.13f * size.x, 0.16f * size.y), layer);
                for (int i = 0; i < sides; i++)
                {
                    float gain = 0.90f + 0.18f * BattleTerrainSurface.Hash01(seed, i, 649);
                    Triangle(hub, Edge((i + 1) % sides), Edge(i), card.Normal, color, gain);
                }

                Vector3 Edge(int i)
                {
                    float angle = (i + BattleTerrainSurface.Hash01(seed, i, 680) * 0.36f) * (2f * Mathf.PI / sides);
                    float r = Mathf.Lerp(0.80f, 1.09f, BattleTerrainSurface.Hash01(seed, i, 715));
                    return card.Point(center + new Vector2(Mathf.Cos(angle) * size.x, Mathf.Sin(angle) * size.y) * r, layer);
                }
            }

            internal void Lobe(Vector3 center, Vector3 scale, Color32 color, int seed, float yaw, int sides)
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
                    float r = Gain(i + (upper ? 3 : 0), upper ? 0.67f : 0.96f, 0.29f);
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
                Triangle(a, b, c, n, color, gain);
            }

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color32 color, float gain)
            {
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
