using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    internal enum BuildingCue { Foundation, Work, Complete, Hit, Repair, Collapse, Operate, Upgrade, Dispatch }

    internal readonly struct BuildingEffectSite
    {
        internal readonly Transform Parent;
        internal readonly int Layer;
        internal readonly Vector3 Floor;
        internal readonly float Radius;
        internal readonly Func<bool> Visible;

        internal BuildingEffectSite(Transform parent, int layer, Vector3 floor, float radius, Func<bool> visible)
        {
            Parent = parent;
            Layer = layer;
            Floor = floor;
            Radius = radius;
            Visible = visible;
        }

        // Repeated hits yield first; a collapse still gets a slot in a busy siege.
        internal bool CanSpawn(bool major) => Parent != null && Parent.childCount < (major ? 24 : 14);
    }

    /// <summary>Short-lived dust and debris, with one mesh per cue and no physics components.</summary>
    internal sealed class BuildingSiteVfx : MonoBehaviour
    {
        private const int VertexCapacity = 256;
        private static Material _sharedMaterial;
        private static readonly Color Gold = new Color(1f, 0.75f, 0.33f);
        private static readonly Color Mint = new Color(0.55f, 1f, 0.74f);
        private static readonly Color Earth = new Color(0.65f, 0.52f, 0.39f);
        private static readonly Color Stone = new Color(0.63f, 0.59f, 0.52f);

        private enum MoteShape { Dust, Chip, Glint, Rubble, Seal }

        private struct Mote
        {
            internal Vector3 Offset, Velocity;
            internal Color Color;
            internal float Size, Delay, Duration, Spin, Phase;
            internal MoteShape Shape;
        }

        private readonly List<Vector3> _positions = new List<Vector3>(VertexCapacity);
        private readonly List<Vector4> _shapeUvs = new List<Vector4>(VertexCapacity);
        private readonly List<Color32> _colors = new List<Color32>(VertexCapacity);
        private readonly List<int> _triangles = new List<int>(VertexCapacity * 2);
        private readonly List<Mote> _motes = new List<Mote>(36);
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private BuildingEffectSite _site;
        private Camera _camera;
        private float _age, _duration;
        private BuildingCue _cue;
        private Color _accent;

        private static Material GetMaterial()
        {
            if (_sharedMaterial != null) return _sharedMaterial;
            var shader = Shader.Find("GIC/Battle/Building Site");
            if (shader == null || !shader.isSupported) return null;
            _sharedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return _sharedMaterial;
        }

        internal static void Spawn(BuildingEffectSite site, BuildingCue cue, Vector3 origin, Vector3 push,
            float strength, int seed, Camera camera, Color accent = default)
        {
            if (!site.CanSpawn(cue == BuildingCue.Collapse || cue == BuildingCue.Complete || cue == BuildingCue.Dispatch)
                || (site.Visible != null && !site.Visible())) return;
            var material = GetMaterial();
            if (material == null) return;
            var go = new GameObject("Building " + cue) { layer = site.Layer };
            go.transform.SetParent(site.Parent, false);
            go.transform.position = site.Floor;
            var view = go.AddComponent<BuildingSiteVfx>();
            view._site = site;
            view._camera = camera;
            view._cue = cue;
            view._accent = accent.a > 0f ? accent : Gold;
            view._mesh = new Mesh { name = "Building cue mesh" };
            view._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = view._mesh;
            view._renderer = go.AddComponent<MeshRenderer>();
            view._renderer.sharedMaterial = material;
            view._renderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
            view._renderer.shadowCastingMode = ShadowCastingMode.Off;
            view._renderer.receiveShadows = false;
            view.Emit(cue, origin - site.Floor, push, strength, new System.Random(seed));
            view.Draw();
        }

        private void Emit(BuildingCue cue, Vector3 origin, Vector3 push, float strength, System.Random random)
        {
            bool collapse = cue == BuildingCue.Collapse, hit = cue == BuildingCue.Hit;
            bool repair = cue == BuildingCue.Repair, complete = cue == BuildingCue.Complete;
            bool foundation = cue == BuildingCue.Foundation;
            bool dispatch = cue == BuildingCue.Dispatch, upgrade = cue == BuildingCue.Upgrade, operation = cue == BuildingCue.Operate;
            bool construction = foundation || cue == BuildingCue.Work || complete;
            bool mobile = Application.isMobilePlatform;
            int dust = collapse ? (mobile ? 8 : 14) : foundation ? 7 : hit || complete ? 4 : operation ? 2 : construction || dispatch ? 3 : 0;
            // Supplement textured pieces with small rubble; a missing source uses a denser rubble-only burst.
            int chips = collapse ? (strength > 1f ? (mobile ? 18 : 26) : (mobile ? 8 : 14))
                : hit ? 3 + Mathf.RoundToInt(4 * strength) : construction ? 3 : 0;
            int sparks = repair ? 7 : dispatch || upgrade ? 6 : complete ? 5 : hit || operation ? 2 : 0;
            if (upgrade || dispatch || foundation || complete) _duration = .74f;

            float radius = _site.Radius;
            for (int i = 0; i < dust + chips + sparks; i++)
            {
                var shape = i < dust ? MoteShape.Dust : i < dust + chips
                    ? collapse ? MoteShape.Rubble : MoteShape.Chip : MoteShape.Glint;
                bool cloud = shape == MoteShape.Dust;
                bool grit = shape == MoteShape.Chip || shape == MoteShape.Rubble;
                float angle = Range(random, 0f, 2f * Mathf.PI);
                var axis = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (hit) axis = (axis * 0.58f + push * 0.88f).normalized;
                var offset = cloud && collapse
                    ? axis * radius * Range(random, 0.12f, 0.72f) : origin;
                if (!hit) offset += axis * radius * Range(random, 0.07f, construction && !foundation ? 0.24f : 0.55f);
                if (foundation && grit) offset.y += radius * Range(random, 0.14f, 0.27f);
                float pace = construction ? (foundation && cloud ? 0.72f : 0.32f)
                    : grit ? 2.35f : !cloud ? 0.88f : collapse ? 1.45f : 0.73f;
                float upward = construction ? (cloud ? 0.28f : 0.06f)
                    : grit ? 1.85f : !cloud ? (repair ? 1.6f : 1.0f) : 0.41f;
                float size = cloud ? (collapse ? 0.54f : construction ? 0.23f : 0.29f)
                    : grit ? (collapse ? (strength > 1f ? .16f : .08f) : construction ? 0.077f : 0.105f) : 0.077f;
                float duration = cloud ? (collapse ? 1.6f : 0.62f) : grit ? (collapse ? 2.2f : 0.86f) : 0.51f;
                float delay = collapse && cloud ? Range(random, 0.045f, 0.31f) : Range(random, 0f, 0.14f);
                Color color = cloud ? operation ? Color.Lerp(Stone, _accent, .28f) : Color.Lerp(Earth, Stone, Range(random, 0.12f, 0.72f))
                    : grit ? Color.Lerp(Stone, Earth * 0.68f, Range(random, 0f, 1f)) : repair ? Mint : _accent;
                color.a = cloud ? Range(random, 0.24f, 0.41f) : Range(random, 0.57f, 0.98f);
                var mote = new Mote
                {
                    Offset = offset, Shape = shape, Color = color, Delay = delay,
                    Duration = duration * Range(random, 0.69f, 1.17f), Size = size * radius * Range(random, 0.62f, 1.48f),
                    Velocity = (axis * pace + Vector3.up * upward) * radius * Range(random, 0.46f, 1.17f),
                    Spin = Range(random, -8f, 8f), Phase = Range(random, -Mathf.PI, Mathf.PI),
                };
                _motes.Add(mote);
                _duration = Mathf.Max(_duration, mote.Delay + mote.Duration);
            }
        }

        private void LateUpdate()
        {
            _age += Time.deltaTime;
            if (_age >= _duration) { Destroy(gameObject); return; }
            Draw();
        }

        private void Draw()
        {
            _renderer.enabled = _site.Visible == null || _site.Visible();
            if (!_renderer.enabled) return;
            _positions.Clear(); _shapeUvs.Clear(); _colors.Clear(); _triangles.Clear();
            Vector3 right = _camera != null ? _camera.transform.right : Vector3.right;
            Vector3 up = _camera != null ? _camera.transform.up : Vector3.up;
            if ((_cue == BuildingCue.Foundation || _cue == BuildingCue.Complete || _cue == BuildingCue.Upgrade || _cue == BuildingCue.Dispatch)
                && _age < .73f)
            {
                float t = _age / .73f;
                float size = _site.Radius * Mathf.Lerp(.69f, 1.19f, 1f - (1f - t) * (1f - t));
                var color = _accent;
                color.a = (1f - BuildingMotion.Smooth(t)) * Mathf.Min(1f, _age * 24f) * .58f;
                Quad(Vector3.up * .012f, Vector3.right * size, Vector3.forward * size, color, MoteShape.Seal, t);
            }
            for (int i = 0; i < _motes.Count; i++)
            {
                var m = _motes[i];
                float t = _age - m.Delay;
                if (t < 0f || t >= m.Duration) continue;
                float n = t / m.Duration;
                bool rubble = m.Shape == MoteShape.Rubble;
                bool heavy = rubble || m.Shape == MoteShape.Chip;
                float flight = heavy ? (m.Velocity.y + Mathf.Sqrt(m.Velocity.y * m.Velocity.y + 9.4f * Mathf.Max(0f, m.Offset.y))) / 4.7f : t;
                float roll = Mathf.Max(0f, t - flight);
                float airTime = Mathf.Min(t, flight);
                float ease = heavy ? airTime / (1f + airTime * 0.64f) + 0.065f * (1f - Mathf.Exp(-roll * 11f))
                    : t / (1f + t * 0.82f);
                Vector3 p = m.Offset + m.Velocity * ease;
                if (heavy)
                {
                    float bounce = Mathf.Clamp01(roll / 0.145f);
                    p.y = m.Offset.y + m.Velocity.y * airTime - 2.35f * airTime * airTime + 0.12f * bounce * (1f - bounce);
                }
                float angle = m.Phase + m.Spin * Mathf.Min(t, flight + 0.19f);
                float s = Mathf.Sin(angle), c = Mathf.Cos(angle);
                float size = m.Size * (m.Shape == MoteShape.Dust ? Mathf.Lerp(0.62f, 1.65f, n) : 1f - 0.27f * n);
                var color = m.Color;
                color.a *= Mathf.SmoothStep(0f, 1f, t * 32f) * (1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(heavy ? 0.57f : 0.21f, 1f, n)));
                if (rubble)
                {
                    Rock(p, size, Quaternion.Euler(angle * 52f, m.Phase * 67f, angle * 27f), color);
                    continue;
                }
                var x = (right * c + up * s) * size;
                var y = (up * c - right * s) * size * (m.Shape == MoteShape.Glint ? 1.55f : 0.76f);
                p.y = Mathf.Max(Mathf.Abs(x.y) + Mathf.Abs(y.y), p.y);
                Quad(p, x, y, color, m.Shape, m.Phase);
            }
            _mesh.Clear(false);
            if (_positions.Count == 0) return;
            _mesh.SetVertices(_positions);
            _mesh.SetUVs(0, _shapeUvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);

            void Rock(Vector3 p, float size, Quaternion rotation, Color tint)
            {
                var a = rotation * new Vector3(-1f, -0.36f, -0.47f) * size;
                var b = rotation * new Vector3(0.84f, -0.44f, -0.20f) * size;
                var c = rotation * new Vector3(0.24f, -0.43f, 0.81f) * size;
                var d = rotation * new Vector3(-0.35f, 0.79f, 0.09f) * size;
                p.y = Mathf.Max(p.y, 0.002f - Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)));
                Face(a, b, c); Face(a, d, b); Face(b, d, c); Face(c, d, a);

                void Face(Vector3 i, Vector3 j, Vector3 k)
                {
                    var normal = Vector3.Cross(j - i, k - i).normalized;
                    float light = Mathf.Clamp01(normal.y * 0.65f - normal.x * 0.35f + normal.z * 0.20f);
                    var color = tint * Mathf.Lerp(0.56f, 1.22f, light);
                    color.a = tint.a;
                    int index = _positions.Count;
                    var uv = new Vector4(0, 0, (int)MoteShape.Rubble, 0);
                    Vertex(p + i, uv, color);
                    Vertex(p + j, uv, color);
                    Vertex(p + k, uv, color);
                    _triangles.Add(index); _triangles.Add(index + 1); _triangles.Add(index + 2);
                }
            }

            void Quad(Vector3 p, Vector3 x, Vector3 y, Color tint, MoteShape shape, float phase)
            {
                int start = _positions.Count;
                Corner(-1, -1); Corner(1, -1); Corner(1, 1); Corner(-1, 1);
                _triangles.Add(start); _triangles.Add(start + 2); _triangles.Add(start + 1);
                _triangles.Add(start); _triangles.Add(start + 3); _triangles.Add(start + 2);

                void Corner(int u, int v) => Vertex(p + x * u + y * v, new Vector4(u, v, (int)shape, phase), tint);
            }

            void Vertex(Vector3 p, Vector4 uv, Color tint)
            {
                _positions.Add(transform.InverseTransformPoint(_site.Floor + p));
                _shapeUvs.Add(uv);
                _colors.Add(tint);
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        private static float Range(System.Random random, float from, float to)
            => Mathf.Lerp(from, to, (float)random.NextDouble());
    }
}
