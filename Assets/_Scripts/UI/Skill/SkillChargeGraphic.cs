using GIC.Battle;
using GIC.Data;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>Ready-state art only; the battle HUD owns the resource and cooldown checks.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SkillChargeGraphic : MaskableGraphic
    {
        private readonly AimIndicatorArt.Batch _wave = new AimIndicatorArt.Batch();
        private Color _element;
        private ElementType _elementType;
        private SkillType _type;
        private float _startedAt, _nextFrame;

        internal static SkillChargeGraphic Create(RectTransform badge, Transform circle)
        {
            var go = new GameObject("EnergyReady", typeof(RectTransform));
            go.layer = badge.gameObject.layer;
            go.SetActive(false);
            var rt = (RectTransform)go.transform;
            rt.SetParent(badge.parent, false);
            rt.SetSiblingIndex((circle != null && circle.parent == badge.parent ? circle : badge).GetSiblingIndex() + 1);
            rt.anchorMin = badge.anchorMin;
            rt.anchorMax = badge.anchorMax;
            rt.offsetMin = badge.offsetMin;
            rt.offsetMax = badge.offsetMax;
            var graphic = go.AddComponent<SkillChargeGraphic>();
            graphic.raycastTarget = false;
            return graphic;
        }

        internal void SetCharge(SkillType type, ElementType elementType, Color element)
        {
            if (gameObject.activeSelf && type == _type && elementType == _elementType && element == _element) return;
            _type = type;
            _elementType = elementType;
            _element = element;
            _startedAt = Time.unscaledTime;
            SetVerticesDirty();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _nextFrame = Time.unscaledTime;
        }

        private void Update()
        {
            if (canvasRenderer.cull || Time.unscaledTime < _nextFrame) return;
            _nextFrame = Time.unscaledTime + 1f / 30f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (radius <= 0f) return;
            float time = Mathf.Max(0f, Time.unscaledTime - _startedAt);
            if (_type == SkillType.Enso) DrawOrbit(mesh, rect.center, radius, time);
            else if (_type == SkillType.Burst) BurstReadyArt.Draw(mesh, rect.center, radius, time, _elementType, _element);
        }

        private void DrawOrbit(VertexHelper mesh, Vector2 center, float r, float time)
        {
            _wave.Clear();
            ResonanceWaveArt.Ring(_wave, center, r * (1.16f + 0.014f * Mathf.Sin(time * 3.7f)), time, 0.94f,
                _element, compact: true);
            for (int i = 0; i < _wave.Points.Count; i++) mesh.AddVert(_wave.Points[i], _wave.Colors[i], Vector2.zero);
            for (int i = 0; i < _wave.Indices.Count; i += 3)
                mesh.AddTriangle(_wave.Indices[i], _wave.Indices[i + 1], _wave.Indices[i + 2]);
        }
    }
}
