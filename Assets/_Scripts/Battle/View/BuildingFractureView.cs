using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    internal struct BuildingFractureSource
    {
        internal Texture Texture;
        internal Material Material;
        internal Vector4 UvRect, DamageCorners;
        internal Vector3[] Corners;
        internal float VisibleHeight;
        internal bool PackedAlpha;

        internal Vector3 Point(Vector2 uv) => Vector3.LerpUnclamped(
            Vector3.LerpUnclamped(Corners[0], Corners[1], uv.x),
            Vector3.LerpUnclamped(Corners[3], Corners[2], uv.x), uv.y);
    }

    /// <summary>用当前建筑画面绘制碎片；一个动态网格，无碰撞体或刚体。</summary>
    internal sealed class BuildingFractureView : MonoBehaviour
    {
        internal const float CornerSize = 0.22f;
        private const float Gravity = 7.4f;

        private sealed class Piece
        {
            internal Vector3 Center, Velocity, Axis;
            internal Vector3[] Offsets;
            internal Quaternion FlatRotation;
            internal float Delay, Flight, Spin, Shade;
        }

        private readonly List<Piece> _pieces = new List<Piece>(24);
        private readonly List<Vector3> _vertices = new List<Vector3>(112);
        private readonly List<Color32> _colors = new List<Color32>(112);
        private BuildingEffectSite _site;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private RenderTexture _frame;
        private float _age, _lifetime;

        internal static void Spawn(BuildingEffectSite site, BuildingFractureSource source,
            int addedMask, bool collapse, Vector3 push, int seed)
        {
            if (!site.CanSpawn(collapse) || source.Texture == null || source.Material == null || source.Corners == null) return;
            var go = new GameObject(collapse ? "Building collapse shards" : "Building edge shards") { layer = site.Layer };
            go.transform.SetParent(site.Parent, false);
            go.transform.position = site.Floor;
            var view = go.AddComponent<BuildingFractureView>();
            view._site = site;
            view._lifetime = collapse ? 3.8f : 2.0f;
            if (!view.Build(source, addedMask, collapse, push, seed)) Destroy(go);
        }

        private bool Build(BuildingFractureSource source, int addedMask, bool collapse, Vector3 push, int seed)
        {
            var random = new System.Random(seed);
            var uvs = new List<Vector2>(112);
            var triangles = new List<int>(180);
            var right = source.Corners[1] - source.Corners[0];
            var up = source.Corners[3] - source.Corners[0];
            var normal = Vector3.Cross(right, up).normalized;
            var polygons = collapse ? ShardPolygons(seed) : CornersForMask(addedMask);
            foreach (var original in polygons)
            {
                var polygon = VisiblePolygon(original, source.VisibleHeight, collapse ? source.DamageCorners : Vector4.zero);
                if (polygon.Count < 3 || PolygonArea(polygon) < 0.00008f) continue;
                var center = Vector3.zero;
                var offsets = new Vector3[polygon.Count];
                for (int i = 0; i < polygon.Count; i++)
                {
                    offsets[i] = transform.InverseTransformPoint(source.Point(polygon[i]));
                    center += offsets[i];
                }
                center /= offsets.Length;
                for (int i = 0; i < offsets.Length; i++) offsets[i] -= center;

                float elevation = Mathf.Clamp01(center.y / Mathf.Max(0.1f, up.y));
                var radial = source.Point(new Vector2(0.5f, 0.5f));
                radial = transform.InverseTransformPoint(radial);
                radial = new Vector3(center.x - radial.x, 0f, center.z - radial.z);
                var scatter = new Vector3(Range(random, -1, 1), 0f, Range(random, -1, 1)).normalized;
                radial = (radial.normalized + scatter * 0.55f + push * 0.85f).normalized;
                var velocity = radial * _site.Radius * Range(random, 0.84f, collapse ? 2.05f : 1.55f);
                // Roof lets go first; the footing gives way a little later instead of ejecting the whole drawing.
                velocity.y = Range(random, 0.22f, collapse ? 0.79f : 0.62f) * Mathf.Sqrt(_site.Radius);
                float flight = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2f * Gravity * Mathf.Max(0.012f, center.y))) / Gravity;
                var axis = new Vector3(Range(random, -1, 1), Range(random, -0.55f, 0.55f), Range(random, -1, 1)).normalized;
                _pieces.Add(new Piece
                {
                    Center = center, Offsets = offsets, Axis = axis, Velocity = velocity, Flight = flight,
                    Delay = collapse ? 0.025f + (1f - elevation) * 0.154f + Range(random, 0f, 0.045f) : 0f,
                    FlatRotation = Quaternion.AngleAxis(Range(random, -75, 75), Vector3.up)
                        * Quaternion.FromToRotation(normal, Vector3.up),
                    Spin = Range(random, 160f, 490f) * (random.Next(2) == 0 ? 1 : -1),
                    Shade = Range(random, 0.67f, 0.91f),
                });
                int start = uvs.Count;
                uvs.AddRange(polygon);
                for (int i = 1; i + 1 < polygon.Count; i++)
                {
                    triangles.Add(start); triangles.Add(start + i + 1); triangles.Add(start + i);
                }
            }
            if (_pieces.Count == 0) return false;

            var texture = source.Texture;
            if (texture is RenderTexture originalFrame)
            {
                // The decoder's frame can be returned to the pool in the same frame as death.
                float scale = Mathf.Min(1f, 512f / Mathf.Max(originalFrame.width, originalFrame.height));
                _frame = ActionRtPool.CreateTexture(Mathf.Max(1, Mathf.RoundToInt(originalFrame.width * scale)),
                    Mathf.Max(1, Mathf.RoundToInt(originalFrame.height * scale)));
                if (_frame == null || !ActionRtPool.CopyFrame(originalFrame, _frame)) return false;
                texture = _frame;
            }

            _material = new Material(source.Material) { name = "Building shard surface" };
            _material.mainTexture = texture;
            if (_material.HasProperty("_SpriteUvRect")) _material.SetVector("_SpriteUvRect", source.UvRect);
            if (_material.HasProperty("_PackedAlpha")) _material.SetFloat("_PackedAlpha", source.PackedAlpha ? 1f : 0f);
            _material.SetVector("_PaperdollWidths", Vector4.zero);
            _material.SetVector("_PaperdollUvPerHeight", new Vector4(0f, 1f, 0f, 0f));
            _material.SetVector("_BuildingCornerMask", Vector4.zero);
            _material.SetVector("_BuildingSurface", new Vector4(1f, 0f, 0f, 0f));
            _material.SetFloat("_BuildingFragmentMode", 1f);
            _material.SetFloat("_FrozenAmount", 0f);
            _material.color = Color.white;

            _mesh = new Mesh { name = "Building shard batch" };
            _mesh.MarkDynamic();
            WriteVertices();
            _mesh.SetUVs(0, uvs);
            _mesh.SetTriangles(triangles, 0);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = _site.Visible == null || _site.Visible();
            return true;
        }

        private void LateUpdate()
        {
            if (_renderer == null) return;
            _age += Time.deltaTime;
            if (_age >= _lifetime) { Destroy(gameObject); return; }
            _renderer.enabled = _site.Visible == null || _site.Visible();
            if (!_renderer.enabled) return;
            WriteVertices();
            var tint = Color.white;
            tint.a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f * _lifetime, _lifetime, _age));
            _material.color = tint;
        }

        private void WriteVertices()
        {
            _vertices.Clear(); _colors.Clear();
            foreach (var piece in _pieces)
            {
                float time = Mathf.Max(0f, _age - piece.Delay);
                float airTime = Mathf.Min(time, piece.Flight);
                float roll = Mathf.Max(0f, time - piece.Flight);
                float travel = airTime + (1f - Mathf.Exp(-roll * 7f)) * 0.047f;
                var center = piece.Center + piece.Velocity * travel;
                center.y = piece.Center.y + piece.Velocity.y * airTime - Gravity * airTime * airTime * 0.5f;
                float hop = Mathf.Clamp01(roll / 0.16f);
                if (roll > 0f) center.y = 0.043f * (4f * hop * (1f - hop));
                var rotation = Quaternion.Slerp(Quaternion.AngleAxis(piece.Spin * (airTime + hop * 0.07f), piece.Axis),
                    piece.FlatRotation, Mathf.SmoothStep(0f, 1f, roll / 0.26f));
                float minY = float.PositiveInfinity;
                int index = _vertices.Count;
                byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(1f, piece.Shade, Mathf.Clamp01(time * 3f)) * 255f);
                foreach (var offset in piece.Offsets)
                {
                    var p = center + rotation * offset;
                    minY = Mathf.Min(minY, p.y);
                    _vertices.Add(p);
                    _colors.Add(new Color32(shade, shade, shade, 255));
                }
                float lift = time > 0f ? Mathf.Max(0f, 0.007f - minY) : 0f;
                if (lift > 0f)
                    for (int i = index; i < _vertices.Count; i++) _vertices[i] += Vector3.up * lift;
            }
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_frame != null) ActionRtPool.DestroyTexture(_frame);
        }

        internal static Vector4 MaskVector(int mask) => new Vector4(
            mask & 1, (mask >> 1) & 1, (mask >> 2) & 1, (mask >> 3) & 1);

        private static IEnumerable<Vector2[]> CornersForMask(int mask)
        {
            for (int i = 0; i < 4; i++)
                if ((mask & (1 << i)) != 0) yield return CornerTriangle(i);
        }

        internal static Vector2[] CornerTriangle(int corner)
        {
            const float s = CornerSize;
            switch (corner)
            {
                case 0: return new[] { new Vector2(0, 1), new Vector2(0, 1 - s), new Vector2(s, 1) };
                case 1: return new[] { new Vector2(1, 1), new Vector2(1 - s, 1), new Vector2(1, 1 - s) };
                case 2: return new[] { new Vector2(1, 0), new Vector2(1, s), new Vector2(1 - s, 0) };
                default: return new[] { Vector2.zero, new Vector2(s, 0), new Vector2(0, s) };
            }
        }

        internal static IEnumerable<Vector2[]> ShardPolygons(int seed)
        {
            const int cols = 4, rows = 3;
            var random = new System.Random(seed);
            var point = new Vector2[cols + 1, rows + 1];
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= cols; x++)
                point[x, y] = new Vector2(
                    (x + (x > 0 && x < cols ? Range(random, -0.31f, 0.31f) : 0f)) / cols,
                    (y + (y > 0 && y < rows ? Range(random, -0.31f, 0.31f) : 0f)) / rows);
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                var a = point[x, y]; var b = point[x + 1, y];
                var c = point[x + 1, y + 1]; var d = point[x, y + 1];
                // Split along a compatible diagonal if a jittered cell is concave.
                bool useAC = Cross(b - a, c - a) > 0f && Cross(c - a, d - a) > 0f;
                bool useBD = Cross(b - a, d - a) > 0f && Cross(c - b, d - b) > 0f;
                int cut = random.Next(3);
                if (cut == 0 && useAC && useBD) yield return new[] { a, b, c, d };
                else if (useAC && (cut != 2 || !useBD)) { yield return new[] { a, b, c }; yield return new[] { a, c, d }; }
                else { yield return new[] { a, b, d }; yield return new[] { b, c, d }; }
            }
        }

        internal static List<Vector2> VisiblePolygon(Vector2[] points, float height, Vector4 corners)
        {
            var polygon = new List<Vector2>(points);
            var scratch = new List<Vector2>(8);
            Clip(0, -1, height);
            if (corners.x > 0f) Clip(1, -1, 1f - CornerSize * corners.x);
            if (corners.y > 0f) Clip(-1, -1, 2f - CornerSize * corners.y);
            if (corners.z > 0f) Clip(-1, 1, 1f - CornerSize * corners.z);
            if (corners.w > 0f) Clip(1, 1, -CornerSize * corners.w);
            return polygon;

            void Clip(float a, float b, float c)
            {
                if (polygon.Count == 0) return;
                scratch.Clear();
                var previous = polygon[polygon.Count - 1];
                float before = a * previous.x + b * previous.y + c;
                foreach (var next in polygon)
                {
                    float after = a * next.x + b * next.y + c;
                    if ((before < 0f) != (after < 0f)) scratch.Add(Vector2.LerpUnclamped(previous, next, before / (before - after)));
                    if (after >= 0f) scratch.Add(next);
                    previous = next; before = after;
                }
                (polygon, scratch) = (scratch, polygon);
            }
        }

        internal static float PolygonArea(IReadOnlyList<Vector2> polygon)
        {
            float twiceArea = 0f;
            for (int i = 0; i < polygon.Count; i++) twiceArea += Cross(polygon[i], polygon[(i + 1) % polygon.Count]);
            return Mathf.Abs(twiceArea) * 0.5f;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static float Range(System.Random random, float minimum, float maximum)
            => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());
    }
}
