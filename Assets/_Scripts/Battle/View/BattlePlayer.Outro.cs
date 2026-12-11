using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private readonly List<OutroCue> _outroCues = new List<OutroCue>();
        private Material _outroInk;

        private void PlayOutroCue(BattleCommand cast)
        {
            if (_currentDimension != BattleDimension.MainWorld || _viewRoot == null
                || !_views.TryGetValue(cast.targetUnitId, out var recipient) || recipient == null
                || !_views.TryGetValue(cast.actorUnitId, out var source) || source == null) return;
            if (_outroInk == null)
            {
                var shader = Resources.Load<Shader>("Materials/SkillAimInk");
                if (shader == null || !shader.isSupported) return;
                _outroInk = new Material(shader) { name = "Outro Resonance Ink" };
            }

            // Repeated casts on the same recipient restart its ring; a different source keeps its own brief link.
            for (int i = _outroCues.Count - 1; i >= 0; i--)
            {
                var cue = _outroCues[i];
                if (cue.Recipient != recipient) continue;
                if (cue.Source != source && cue.HasTimeForLink(Time.unscaledTime)) cue.SuppressRing();
                else RemoveOutroCue(i);
            }
            _outroCues.Add(new OutroCue(_viewRoot, _outroInk, source, recipient,
                OutroElementColor(source.UnitId), OutroElementColor(recipient.UnitId)));
        }

        private Color OutroElementColor(string unitId)
        {
            // Use the character's own element, just like SkillIconView; ignore team colors and auras.
            var element = _unitConfig != null && _unitNames.TryGetValue(unitId, out var name)
                && _unitConfig.TryGetUnitData(name, out var data) ? data.selfElement : ElementType.Physical;
            return ElementFactionConfig.Instance?.GetElementColor(element) ?? Color.white;
        }

        private void UpdateOutroCues()
        {
            if (_outroCues.Count == 0) return;
            float now = Time.unscaledTime;
            var camera = ViewCamera;
            for (int i = _outroCues.Count - 1; i >= 0; i--)
                if (!_outroCues[i].Draw(now, camera, _board, _currentDimension == BattleDimension.MainWorld))
                    RemoveOutroCue(i);
        }

        private void RemoveOutroCue(int index)
        {
            _outroCues[index].Release();
            _outroCues.RemoveAt(index);
        }

        private void ClearOutroCues()
        {
            for (int i = _outroCues.Count - 1; i >= 0; i--) RemoveOutroCue(i);
            if (_outroInk != null) Destroy(_outroInk);
            _outroInk = null;
        }

        private sealed class OutroCue
        {
            internal const float BurstSeconds = 1f;
            private const float LinkSeconds = 0.32f;
            internal UnitView Source { get; }
            internal UnitView Recipient { get; }
            private readonly float _start = Time.unscaledTime;
            private readonly Mesh _mesh;
            private readonly MeshRenderer _renderer;
            private readonly Color _sourceColor, _recipientColor;
            private readonly List<Vector3> _vertices = new List<Vector3>(1024);
            private readonly List<Color> _colors = new List<Color>(1024);
            private readonly List<int> _indices = new List<int>(2048);
            private readonly AimIndicatorArt.Batch _wave = new AimIndicatorArt.Batch();
            private readonly bool _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            private bool _ring = true;

            internal OutroCue(Transform parent, Material ink, UnitView source, UnitView recipient,
                Color sourceColor, Color recipientColor)
            {
                Source = source;
                Recipient = recipient;
                _sourceColor = sourceColor;
                _recipientColor = recipientColor;
                var go = new GameObject("Outro Resonance");
                BattleViewFactory.SetMainWorldLayer(go);
                go.transform.SetParent(parent, false);
                _mesh = new Mesh { name = "Outro Resonance" };
                _mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = go.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = ink;
                _renderer.sortingOrder = BattleMetrics.AimOverlayTopSortingOrder + 1;
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
                _renderer.enabled = false;
            }

            internal bool HasTimeForLink(float now) => Source != Recipient && now - _start < LinkSeconds;
            internal void SuppressRing() => _ring = false;

            internal bool Draw(float now, Camera camera, BattleBoard board, bool mainWorld)
            {
                float elapsed = now - _start;
                if (Recipient == null || elapsed >= (_ring ? BurstSeconds : LinkSeconds)) return false;
                if (!mainWorld || !Recipient.TryGetVisibleDiscCenter(out var to))
                {
                    _renderer.enabled = false;
                    return true;
                }
                _vertices.Clear(); _colors.Clear(); _indices.Clear();
                if (HasTimeForLink(now) && Source != null && Source.TryGetVisibleDiscCenter(out var from))
                    Link(from, to, elapsed / LinkSeconds, camera);
                if (_ring) Ring(to, Recipient.CylinderDiameter, elapsed / BurstSeconds, board);
                _renderer.enabled = _vertices.Count > 0;
                if (_renderer.enabled)
                {
                    _mesh.Clear();
                    _mesh.SetVertices(_vertices);
                    _mesh.SetColors(_colors);
                    _mesh.SetTriangles(_indices, 0);
                }
                return true;
            }

            private void Link(Vector3 from, Vector3 to, float p, Camera camera)
            {
                var delta = to - from;
                float length = delta.magnitude;
                if (length < 0.01f) return;
                var forward = camera != null ? camera.transform.forward : Vector3.down;
                var across = Vector3.Cross(forward, delta).normalized;
                float arch = Mathf.Min(0.28f, length * 0.14f);
                _wave.Clear();
                ResonanceWaveArt.Link(_wave, length, Recipient.CylinderDiameter * 1.05f, p, _sourceColor, _recipientColor);
                int first = _vertices.Count;
                for (int i = 0; i < _wave.Points.Count; i++)
                {
                    var point = _wave.Points[i];
                    float t = point.x / length;
                    float lift = 0.032f + arch * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                    Vertex(from + delta * t + across * point.y + Vector3.up * lift, _wave.Colors[i]);
                }
                AppendFaces(first);
            }

            private void Ring(Vector3 center, float diameter, float p, BattleBoard board)
            {
                float radius = diameter * (0.56f + (1f - Mathf.Pow(1f - p, 3f)) * 0.89f);
                float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.24f, 1f, p));
                if (board?.Map != null)
                    center.y = Mathf.Max(center.y, board.GetFootprintHeight(center.x, center.z, radius * 1.25f));
                center.y += 0.027f;
                _wave.Clear();
                float flare = 1f - Mathf.SmoothStep(0f, 1f, p / 0.46f);
                if (flare > 0f) ResonanceWaveArt.Flash(_wave, diameter * (0.48f + p * 0.59f), flare, _recipientColor);
                ResonanceWaveArt.Ring(_wave, Vector2.zero, radius, p * BurstSeconds, a, _recipientColor, compact: false);
                int first = _vertices.Count;
                for (int i = 0; i < _wave.Points.Count; i++)
                {
                    var point = _wave.Points[i];
                    Vertex(center + new Vector3(point.x, 0f, point.y), _wave.Colors[i]);
                }
                AppendFaces(first);
            }

            private void AppendFaces(int first)
            {
                foreach (int index in _wave.Indices) _indices.Add(first + index);
            }

            private void Vertex(Vector3 point, Color color)
            {
                _vertices.Add(point);
                _colors.Add(_linear ? color.linear : color);
            }

            internal void Release()
            {
                if (_renderer != null)
                {
                    _renderer.enabled = false;
                    Object.Destroy(_renderer.gameObject);
                }
                Object.Destroy(_mesh);
            }
        }
    }
}
