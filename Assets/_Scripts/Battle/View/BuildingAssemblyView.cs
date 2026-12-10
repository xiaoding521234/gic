using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>建筑构件合批；所有铰点位于同一立牌画布，不生成物理件或独立单位。</summary>
    internal sealed class BuildingAssemblyView : MonoBehaviour
    {
        private static readonly int PaintId = Shader.PropertyToID("_MainTex");
        private static readonly int LightId = Shader.PropertyToID("_BuildingEmissionMap");
        private static readonly int MotionId = Shader.PropertyToID("_BuildingLayered");
        private static readonly Color32 Bronze = new Color32(92, 58, 43, 248);
        private static readonly Color32 Gilt = new Color32(250, 221, 148, 255);
        private static readonly Bounds CanvasBounds = new Bounds(new Vector3(.5f, .5f, 0), new Vector3(2f, 2f, .1f));
        private readonly List<Vector3> _vertices = new List<Vector3>(192);
        private readonly List<Vector2> _uvs = new List<Vector2>(192);
        private readonly List<Vector4> _surface = new List<Vector4>(192);
        private readonly List<Color32> _colors = new List<Color32>(192);
        private readonly List<int> _triangles = new List<int>(420);
        private BuildingMotion _motion;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private float _aspect, _time, _frameDelay, _progress = 1f, _night, _wear, _hit, _repair, _activity, _opening;
        private float _pulseAge = 10f, _doorAge = 10f, _finishAge = 10f;
        private bool _waking;
        private int _upgrades;
        private bool _drawOnReveal;

        internal float CanvasTop { get; private set; } = 1f;
        internal bool IsVisible => _renderer != null && _renderer.enabled;

        internal static BuildingAssemblyView Create(Transform parent, Bounds sprite, Material material, BuildingMotion motion, int layer, int seed)
        {
            if (motion == null || material == null || material.shader == null || !material.shader.isSupported
                || !material.HasProperty(MotionId) || sprite.size.x <= 0f || sprite.size.y <= 0f) return null;
            var go = new GameObject("Articulated building") { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = sprite.min;
            go.transform.localScale = new Vector3(sprite.size.x, sprite.size.y, 1f);
            var view = go.AddComponent<BuildingAssemblyView>();
            view._motion = motion;
            view._time = (seed & 255) * .036f;
            view._aspect = sprite.size.x / sprite.size.y;
            view._mesh = new Mesh { name = "Building parts batch" };
            view._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = view._mesh;
            view._renderer = go.AddComponent<MeshRenderer>();
            view._renderer.sharedMaterial = material;
            view._renderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
            view._renderer.shadowCastingMode = ShadowCastingMode.Off;
            view._renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetTexture(PaintId, motion.Paint);
            block.SetTexture(LightId, motion.Light);
            block.SetFloat(MotionId, 1f);
            view._renderer.SetPropertyBlock(block);
            view._renderer.enabled = false;
            return view;
        }

        internal void SetVisible(bool visible)
        {
            if (visible == _renderer.enabled) return;
            _renderer.enabled = visible;
            _drawOnReveal = visible;
        }

        internal void SetUpgrades(int count)
        {
            count = Mathf.Clamp(count, 0, 3);
            if (_upgrades == count) return;
            _upgrades = count;
            _drawOnReveal = true;
        }
        internal void Pulse(bool door = false) { _pulseAge = 0f; if (door) _doorAge = 0f; }
        internal void Finish(bool wakeCore = false) { _finishAge = 0f; _waking = wakeCore; }
        internal Vector3 FeaturePoint => _motion.FeatureIndex < 0 ? transform.TransformPoint(new Vector3(.5f, .46f))
            : transform.TransformPoint(_motion.Art.parts[_motion.FeatureIndex].Canvas.center);
        internal Vector3 PartJoint(BuildingMotion.Part part) => transform.TransformPoint(part.Pin);
        internal BuildingMotion.Part[] Parts => _motion.Art.parts;

        internal void Advance(float delta, float progress, float night, float wear, float hit, float repair, bool force = false)
        {
            _time += delta;
            _pulseAge += delta;
            _doorAge += delta;
            _finishAge += delta;
            _frameDelay -= delta;
            _progress = progress;
            _night = night;
            _wear = wear;
            _hit = hit;
            _repair = repair;
            _activity = Mathf.Max(1f - BuildingMotion.Smooth(_pulseAge / .78f), 1f - BuildingMotion.Smooth(_finishAge / .57f));
            _opening = BuildingMotion.Smooth(_doorAge / .15f) * (1f - BuildingMotion.Smooth((_doorAge - .46f) / .38f));
            if (!IsVisible || (!_drawOnReveal && !force && _frameDelay > 0f)) return;
            _frameDelay = progress >= 1f && _activity <= 0f && hit <= 0f && repair <= 0f ? (Application.isMobilePlatform ? .05f : .024f) : 0f;
            Draw();
        }

        internal bool TryGetFractureSource(out BuildingFractureSource source)
        {
            source = default;
            if (!IsVisible) return false;
            if (_drawOnReveal) Draw();
            if (_triangles.Count == 0) return false;
            // Fracture consumes these buffers synchronously, while this frame is still alive.
            source = new BuildingFractureSource
            {
                Texture = _motion.Paint, Material = _renderer.sharedMaterial,
                Corners = new[] { transform.TransformPoint(Vector3.zero), transform.TransformPoint(Vector3.right),
                    transform.TransformPoint(new Vector3(1f, 1f)), transform.TransformPoint(Vector3.up) },
                Positions = _vertices, PaintUvs = _uvs, Surfaces = _surface, Colors = _colors, Triangles = _triangles,
            };
            return true;
        }

        private void Draw()
        {
            _drawOnReveal = false;
            _vertices.Clear(); _uvs.Clear(); _surface.Clear(); _colors.Clear(); _triangles.Clear();
            bool shell = _motion.ShellIndex >= 0 && _progress >= 1f && _wear < .14f && _hit <= .015f && _repair <= .015f;
            CanvasTop = 0f;
            if (shell) DrawPart(_motion.ShellIndex);
            for (int i = 0; i < Parts.Length; i++)
            {
                if (i == _motion.ShellIndex || (shell && !Parts[i].IdleOverlay)) continue;
                DrawPart(i);
            }
            if (_progress >= 1f)
                for (int i = 0; i < _upgrades; i++)
                {
                    // 铭钉固定在底座，不参与选中或面积显示。
                    var position = new Vector2(.63f + .049f / _aspect * i, .063f);
                    Mark(position, .031f, Bronze);
                    Mark(position, .020f + .003f * _activity, Gilt);
                }
            _mesh.Clear(false);
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetUVs(1, _surface);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0, false);
            _mesh.bounds = CanvasBounds;
        }

        private void DrawPart(int index)
        {
            var part = Parts[index];
            var pose = BuildingMotion.Sample(part, index, _progress, _time, _night, _wear, _activity, _opening);
            if (_waking && _finishAge < .83f)
            {
                float lockIn = 1f - BuildingMotion.Smooth((_finishAge - index * .07f) / .49f);
                if (part.motion == "crystal") pose.Shift.y -= lockIn * .16f;
                pose.Lamp *= 1f - lockIn;
            }
            if (pose.Alpha <= .002f) return;
            var rect = part.Canvas;
            var p = part.Pin;
            float radians = pose.Roll * Mathf.Deg2Rad;
            float s = Mathf.Sin(radians), c = Mathf.Cos(radians);
            float wear = pose.Damage;
            float gain = Mathf.Clamp01(1f - wear * .26f + _hit * .025f);
            var tint = new Color(gain, gain * (1f - _hit * .10f) + _repair * .045f, gain * (1f - _hit * .19f), pose.Alpha);
            bool fabric = part.motion == "cloth" || part.motion == "canopy";
            int cols = fabric ? 4 : 1, rows = fabric ? 6 : 1;
            int first = _vertices.Count;
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= cols; x++)
                {
                    float u = x / (float)cols, v = y / (float)rows;
                    Vector2 local = new Vector2((Mathf.Lerp(rect.xMin, rect.xMax, u) - p.x) * _aspect,
                        Mathf.Lerp(rect.yMin, rect.yMax, v) - p.y);
                    local = Vector2.Scale(local, pose.Scale);
                    if (fabric)
                    {
                        float loose = (1f - v) * (1f - v) * pose.Wind;
                        local.x += Mathf.Sin(_time * 4.35f + v * 6.1f - u * 2.4f) * loose * .048f;
                        local.y += Mathf.Sin(_time * 3.7f + u * 4.7f + v * 2f) * loose * .017f;
                    }
                    float px = p.x + (c * local.x - s * local.y + pose.Shift.x) / _aspect;
                    float py = p.y + s * local.x + c * local.y + pose.Shift.y;
                    CanvasTop = Mathf.Max(CanvasTop, py);
                    Vertex(new Vector3(px, py), new Vector2(part.uv[0] + u * part.uv[2], part.uv[1] + v * part.uv[3]),
                        new Vector4(u, v, pose.Lamp, wear), tint);
                }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int a = first + y * (cols + 1) + x, b = a + cols + 1;
                    Quad(a, a + 1, b + 1, b);
                }
        }

        private void Mark(Vector2 center, float size, Color32 tint)
        {
            int first = _vertices.Count;
            var data = new Vector4(0f, 0f, 0f, -1f);
            Vertex(center + Vector2.left * (size / _aspect * .55f), Vector2.zero, data, tint);
            Vertex(center + Vector2.down * size * .44f, Vector2.zero, data, tint);
            Vertex(center + Vector2.right * (size / _aspect * .55f), Vector2.zero, data, tint);
            Vertex(center + Vector2.up * size * .44f, Vector2.zero, data, tint);
            Quad(first, first + 1, first + 2, first + 3);
        }

        private void Vertex(Vector3 point, Vector2 uv, Vector4 surface, Color32 tint)
        {
            _vertices.Add(point); _uvs.Add(uv); _surface.Add(surface); _colors.Add(tint);
        }

        private void Quad(int a, int b, int c, int d)
        {
            _triangles.Add(a); _triangles.Add(c); _triangles.Add(b);
            _triangles.Add(a); _triangles.Add(d); _triangles.Add(c);
        }

        private void OnDestroy() => Release(_mesh);

        private static void Release(UnityEngine.Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
