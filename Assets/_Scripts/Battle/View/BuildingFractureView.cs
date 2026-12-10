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
        internal IReadOnlyList<Vector3> Positions;
        internal IReadOnlyList<Vector2> PaintUvs;
        internal IReadOnlyList<Vector4> Surfaces;
        internal IReadOnlyList<Color32> Colors;
        internal IReadOnlyList<int> Triangles;
        internal bool Layered => Triangles != null;

        internal Vector3 Point(Vector2 uv) => Vector3.LerpUnclamped(
            Vector3.LerpUnclamped(Corners[0], Corners[1], uv.x),
            Vector3.LerpUnclamped(Corners[3], Corners[2], uv.x), uv.y);
    }

    /// <summary>用当前建筑画面绘制碎片；一个动态网格，无碰撞体或刚体。</summary>
    internal sealed class BuildingFractureView : MonoBehaviour
    {
        internal const float CornerSize = 0.22f;
        internal const int DesktopShardLimit = 84, MobileShardLimit = 60;
        private const float Gravity = 7.4f;
        private const float SettleSeconds = .26f;

        private struct Piece
        {
            internal Vector3 Center, Velocity, Axis;
            internal Quaternion FlatRotation;
            internal int Start, Count;
            internal float Delay, Flight, Spin, Shade;
        }

        private readonly struct Facet
        {
            internal readonly int A, B, C;
            internal readonly Vector2 Origin, EdgeU, EdgeV;
            internal readonly float InverseArea;
            internal readonly Rect Bounds;

            internal Facet(int a, int b, int c, IReadOnlyList<Vector3> positions)
            {
                A = a; B = b; C = c;
                Origin = positions[a];
                Vector2 p = positions[b], q = positions[c];
                EdgeU = p - Origin;
                EdgeV = q - Origin;
                float area = Cross(EdgeU, EdgeV);
                InverseArea = Mathf.Abs(area) > 1e-8f ? 1f / area : 0f;
                Vector2 min = Vector2.Min(Origin, Vector2.Min(p, q));
                Vector2 max = Vector2.Max(Origin, Vector2.Max(p, q));
                Bounds = new Rect(min, max - min);
            }
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<Vector3> _offsets = new List<Vector3>();
        private readonly List<Color32> _paint = new List<Color32>();
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private BuildingEffectSite _site;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private RenderTexture _frame;
        private float _age, _lifetime, _motionEnd;
        private bool _settled;

        internal static bool Spawn(BuildingEffectSite site, BuildingFractureSource source,
            int addedMask, bool collapse, Vector3 push, int seed)
        {
            if (!site.CanSpawn(collapse) || (site.Visible != null && !site.Visible()) || source.Texture == null
                || source.Material == null || source.Material.shader == null || !source.Material.shader.isSupported || source.Corners == null)
                return false;
            var go = new GameObject(collapse ? "Building shatter" : "Building edge shards") { layer = site.Layer };
            go.transform.SetParent(site.Parent, false);
            go.transform.position = site.Floor;
            var view = go.AddComponent<BuildingFractureView>();
            view._site = site;
            view._lifetime = collapse ? 3.45f : 2.0f;
            if (view.Build(source, addedMask, collapse, push, seed)) return true;
            Destroy(go);
            return false;
        }

        private bool Build(BuildingFractureSource source, int addedMask, bool collapse, Vector3 push, int seed)
        {
            var random = new System.Random(seed);
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var surfaceUvs = source.Layered ? new List<Vector4>() : null;
            var origin = transform.InverseTransformPoint(source.Corners[0]);
            var right = transform.InverseTransformVector(source.Corners[1] - source.Corners[0]);
            var up = transform.InverseTransformVector(source.Corners[3] - source.Corners[0]);
            var normal = Vector3.Cross(right, up).normalized;
            var radialCenter = origin + right * 0.5f;
            var visible = new Rect(0f, 0f, 1f, Mathf.Clamp01(source.VisibleHeight));
            var facets = source.Layered ? ReadFacets(source, out visible) : null;
            var polygons = collapse ? ShardPolygons(seed, visible, right.magnitude / Mathf.Max(.001f, up.magnitude), Application.isMobilePlatform)
                : CornersForMask(addedMask);
            var polygon = new List<Vector2>(12);
            var scratch = new List<Vector2>(12);
            push = transform.InverseTransformDirection(push);
            foreach (var original in polygons)
            {
                if (original.Length < 3) continue;
                int start = _offsets.Count;
                if (facets != null)
                {
                    var bounds = PolygonBounds(original);
                    // A single shard can cross several painted parts. Preserve their painter order and UVs.
                    foreach (var facet in facets)
                    {
                        if (!bounds.Overlaps(facet.Bounds)) continue;
                        Vector2 a = facet.Origin, b = a + facet.EdgeU, c = a + facet.EdgeV;
                        ClipFacet(a, b, c, original, ref polygon, ref scratch);
                        if (polygon.Count < 3 || PolygonArea(polygon) < 1e-7f) continue;
                        int first = _offsets.Count;
                        foreach (var point in polygon)
                        {
                            var relative = point - a;
                            float wb = Cross(relative, facet.EdgeV) * facet.InverseArea;
                            float wc = Cross(facet.EdgeU, relative) * facet.InverseArea;
                            float wa = 1f - wb - wc;
                            _offsets.Add(origin + right * point.x + up * point.y);
                            uvs.Add(source.PaintUvs[facet.A] * wa + source.PaintUvs[facet.B] * wb + source.PaintUvs[facet.C] * wc);
                            var surface = source.Surfaces[facet.A] * wa + source.Surfaces[facet.B] * wb + source.Surfaces[facet.C] * wc;
                            surface.z = 0f; // Windows and mechanisms go dark at the instant of fracture.
                            surfaceUvs.Add(surface);
                            _paint.Add((Color)source.Colors[facet.A] * wa + (Color)source.Colors[facet.B] * wb + (Color)source.Colors[facet.C] * wc);
                        }
                        Triangulate(first, polygon.Count);
                    }
                }
                else
                {
                    var clipped = VisiblePolygon(original, source.VisibleHeight, collapse ? source.DamageCorners : Vector4.zero);
                    if (clipped.Count < 3 || PolygonArea(clipped) < 1e-7f) continue;
                    foreach (var uv in clipped)
                    {
                        _offsets.Add(transform.InverseTransformPoint(source.Point(uv)));
                        _paint.Add(new Color32(255, 255, 255, 255));
                    }
                    uvs.AddRange(clipped);
                    Triangulate(start, clipped.Count);
                }

                int count = _offsets.Count - start;
                if (count == 0) continue;
                var center = Vector3.zero;
                for (int i = start; i < start + count; i++) center += _offsets[i];
                center /= count;
                for (int i = start; i < start + count; i++) _offsets[i] -= center;

                float elevation = Mathf.Clamp01(center.y / Mathf.Max(0.1f, up.y));
                var radial = center - radialCenter;
                radial.y = 0f;
                var scatter = new Vector3(Range(random, -1, 1), 0f, Range(random, -1, 1));
                // Keep low-speed pieces in the footprint instead of emptying the center in two uniform waves.
                var drift = collapse
                    ? Vector3.ClampMagnitude(.66f * Vector3.ClampMagnitude(radial / Mathf.Max(.01f, _site.Radius), 1f)
                        + .68f * scatter + .28f * push, 1f)
                    : (radial.normalized + scatter.normalized * .55f + push * .85f).normalized;
                var velocity = drift * _site.Radius * Range(random, 0.72f, collapse ? 1.94f : 1.55f);
                velocity.y = Range(random, 0.18f, collapse ? 0.72f : 0.62f) * Mathf.Sqrt(_site.Radius);
                float flight = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2f * Gravity * Mathf.Max(0f, center.y))) / Gravity;
                var axis = new Vector3(Range(random, -1, 1), Range(random, -0.55f, 0.55f), Range(random, -1, 1)).normalized;
                var piece = new Piece
                {
                    Center = center, Start = start, Count = count, Axis = axis, Velocity = velocity, Flight = flight,
                    Delay = collapse ? 0.012f + (1f - elevation) * 0.124f + Range(random, 0f, 0.038f) : 0f,
                    FlatRotation = Quaternion.AngleAxis(Range(random, -75, 75), Vector3.up)
                        * Quaternion.AngleAxis(Range(random, -14, 14), Vector3.right)
                        * Quaternion.FromToRotation(normal, Vector3.up),
                    Spin = Range(random, 135f, 415f) * (random.Next(2) == 0 ? 1 : -1),
                    Shade = Range(random, 0.67f, 0.91f),
                };
                _pieces.Add(piece);
                _motionEnd = Mathf.Max(_motionEnd, piece.Delay + Mathf.Max(piece.Flight + SettleSeconds, 1f / 3f));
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
            _material.SetVector("_PaperdollUvPerHeight", source.Layered ? Vector4.zero : new Vector4(0f, 1f, 0f, 0f));
            if (_material.HasProperty("_BuildingLayered")) _material.SetFloat("_BuildingLayered", source.Layered ? 1f : 0f);
            _material.SetVector("_BuildingCornerMask", Vector4.zero);
            _material.SetVector("_BuildingSurface", new Vector4(1f, 0f, 0f, 0f));
            _material.SetFloat("_BuildingFragmentMode", 1f);
            _material.SetFloat("_FrozenAmount", 0f);
            _material.color = Color.white;

            _mesh = new Mesh { name = "Building shard batch" };
            _mesh.MarkDynamic();
            WriteVertices();
            _mesh.SetUVs(0, uvs);
            if (surfaceUvs != null) _mesh.SetUVs(1, surfaceUvs);
            _mesh.SetTriangles(triangles, 0);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = _site.Visible == null || _site.Visible();
            return true;

            void Triangulate(int first, int count)
            {
                for (int i = 1; i + 1 < count; i++)
                {
                    triangles.Add(first); triangles.Add(first + i + 1); triangles.Add(first + i);
                }
            }
        }

        private static List<Facet> ReadFacets(BuildingFractureSource source, out Rect bounds)
        {
            var facets = new List<Facet>(source.Triangles.Count / 3);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < source.Triangles.Count; i += 3)
            {
                var facet = new Facet(source.Triangles[i], source.Triangles[i + 1], source.Triangles[i + 2], source.Positions);
                if (facet.InverseArea == 0f) continue;
                min = Vector2.Min(min, facet.Bounds.min);
                max = Vector2.Max(max, facet.Bounds.max);
                facets.Add(facet);
            }
            bounds = facets.Count > 0 ? new Rect(min, max - min) : default;
            return facets;
        }

        private void LateUpdate()
        {
            if (_renderer == null) return;
            _age += Time.deltaTime;
            if (_age >= _lifetime) { Destroy(gameObject); return; }
            _renderer.enabled = _site.Visible == null || _site.Visible();
            if (!_renderer.enabled) return;
            if (!_settled)
            {
                WriteVertices();
                _settled = _age >= _motionEnd;
            }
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
                float settle = Mathf.Clamp01(roll / SettleSeconds);
                float remaining = 1f - settle;
                float travel = airTime + (1f - remaining * remaining * remaining) * 0.047f;
                var center = piece.Center + piece.Velocity * travel;
                center.y = piece.Center.y + piece.Velocity.y * airTime - Gravity * airTime * airTime * 0.5f;
                float hop = Mathf.Clamp01(roll / 0.16f);
                if (roll > 0f) center.y = 0.043f * (4f * hop * (1f - hop));
                var rotation = Quaternion.Slerp(Quaternion.AngleAxis(piece.Spin * (airTime + hop * 0.07f), piece.Axis),
                    piece.FlatRotation, BuildingMotion.Smooth(settle));
                float minY = float.PositiveInfinity;
                int index = _vertices.Count;
                float shade = Mathf.Lerp(1f, piece.Shade, Mathf.Clamp01(time * 3f));
                for (int i = piece.Start; i < piece.Start + piece.Count; i++)
                {
                    var p = center + rotation * _offsets[i];
                    minY = Mathf.Min(minY, p.y);
                    _vertices.Add(p);
                    var color = _paint[i];
                    _colors.Add(new Color32((byte)(shade * color.r), (byte)(shade * color.g), (byte)(shade * color.b), color.a));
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

        internal static IEnumerable<Vector2[]> ShardPolygons(int seed, Rect bounds, float aspect, bool mobile)
        {
            if (bounds.width <= 1e-5f || bounds.height <= 1e-5f) yield break;
            float ratio = Mathf.Clamp(bounds.width * aspect / bounds.height, .25f, 5f);
            int limit = mobile ? MobileShardLimit : DesktopShardLimit;
            int budget = Mathf.Clamp(Mathf.RoundToInt(limit * Mathf.Sqrt(Mathf.Clamp01(bounds.height))), 16, limit);
            int cols = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(budget * ratio)), 2, budget / 2);
            int rows = budget / cols;
            var random = new System.Random(seed);
            var sites = new Vector2[cols * rows];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                    sites[y * cols + x] = new Vector2(
                        (x + Range(random, .07f, .93f)) / cols, (y + Range(random, .07f, .93f)) / rows);

            var cell = new List<Vector2>(12);
            var scratch = new List<Vector2>(12);
            // Bisect neighboring seeds in physical canvas proportions, independent of construction joints.
            foreach (var site in sites)
            {
                cell.Clear();
                cell.Add(Vector2.zero); cell.Add(Vector2.right); cell.Add(Vector2.one); cell.Add(Vector2.up);
                foreach (var other in sites)
                {
                    if (site.x == other.x && site.y == other.y) continue;
                    var normal = site - other;
                    normal.x *= ratio * ratio;
                    ClipHalfPlane(normal, -Vector2.Dot(normal, (site + other) * .5f), ref cell, ref scratch);
                }
                var piece = cell.ToArray();
                for (int i = 0; i < piece.Length; i++) piece[i] = bounds.min + Vector2.Scale(piece[i], bounds.size);
                yield return piece;
            }
        }

        internal static void ClipFacet(Vector2 a, Vector2 b, Vector2 c, IReadOnlyList<Vector2> shard,
            ref List<Vector2> polygon, ref List<Vector2> scratch)
        {
            polygon.Clear();
            polygon.Add(a);
            if (Cross(b - a, c - a) < 0f) { polygon.Add(c); polygon.Add(b); }
            else { polygon.Add(b); polygon.Add(c); }
            for (int i = 0; i < shard.Count && polygon.Count != 0; i++)
            {
                var start = shard[i];
                var edge = shard[(i + 1) % shard.Count] - start;
                var normal = new Vector2(-edge.y, edge.x);
                ClipHalfPlane(normal, -Vector2.Dot(normal, start), ref polygon, ref scratch);
            }
        }

        internal static List<Vector2> VisiblePolygon(Vector2[] points, float height, Vector4 corners)
        {
            var polygon = new List<Vector2>(points);
            var scratch = new List<Vector2>(8);
            ClipHalfPlane(Vector2.down, height, ref polygon, ref scratch);
            if (corners.x > 0f) ClipHalfPlane(new Vector2(1, -1), 1f - CornerSize * corners.x, ref polygon, ref scratch);
            if (corners.y > 0f) ClipHalfPlane(new Vector2(-1, -1), 2f - CornerSize * corners.y, ref polygon, ref scratch);
            if (corners.z > 0f) ClipHalfPlane(new Vector2(-1, 1), 1f - CornerSize * corners.z, ref polygon, ref scratch);
            if (corners.w > 0f) ClipHalfPlane(Vector2.one, -CornerSize * corners.w, ref polygon, ref scratch);
            return polygon;
        }

        private static void ClipHalfPlane(Vector2 normal, float bias, ref List<Vector2> polygon, ref List<Vector2> scratch)
        {
            if (polygon.Count == 0) return;
            scratch.Clear();
            var previous = polygon[polygon.Count - 1];
            float before = Vector2.Dot(normal, previous) + bias;
            foreach (var next in polygon)
            {
                float after = Vector2.Dot(normal, next) + bias;
                if ((before < 0f) != (after < 0f)) scratch.Add(Vector2.LerpUnclamped(previous, next, before / (before - after)));
                if (after >= 0f) scratch.Add(next);
                previous = next; before = after;
            }
            (polygon, scratch) = (scratch, polygon);
        }

        private static Rect PolygonBounds(IReadOnlyList<Vector2> polygon)
        {
            var lo = polygon[0];
            var hi = lo;
            for (int i = 1; i < polygon.Count; i++)
            {
                lo = Vector2.Min(lo, polygon[i]);
                hi = Vector2.Max(hi, polygon[i]);
            }
            return new Rect(lo, hi - lo);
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
