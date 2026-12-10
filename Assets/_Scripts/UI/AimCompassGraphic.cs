using GIC.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>Draws the skill compass without participating in pointer picking.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class AimCompassGraphic : MaskableGraphic
    {
        private readonly AimIndicatorArt.Batch _face = new AimIndicatorArt.Batch();
        private readonly AimIndicatorArt.Batch _thumb = new AimIndicatorArt.Batch();
        private AimIndicatorStyle.Settings _style = AimIndicatorStyle.Default;
        private Color _tint = AimIndicatorStyle.Default.Neutral;
        private float _dead;
        private bool _portraits;
        private float _faceRadius;
        private Vector2 _offset;
        private bool _activeAim, _hit, _cancel;

        internal void SetStyle(AimIndicatorStyle.Settings style, Color tint, float dead, bool portraits)
        {
            if (_style == style && _tint == tint && _dead == dead && _portraits == portraits) return;
            _style = style;
            _tint = tint;
            _dead = dead;
            _portraits = portraits;
            _faceRadius = 0f;
            SetVerticesDirty();
        }

        internal void SetAim(Vector2 offset, bool activeAim, bool hit, bool cancel)
        {
            if (_portraits && _cancel == cancel) return;
            if (_offset == offset && _activeAim == activeAim && _hit == hit && _cancel == cancel) return;
            if (_portraits) _faceRadius = 0f;
            _offset = offset;
            _activeAim = activeAim;
            _hit = hit;
            _cancel = cancel;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float r = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (r <= 0f) return;
            if (_faceRadius != r)
            {
                _faceRadius = r;
                _face.Clear();
                AimIndicatorArt.Compass(_face, _style, r, _dead, _portraits && _cancel ? _style.Cancel : _tint, _portraits);
            }
            Append(mesh, _face, rect.center);
            if (_portraits || _dead <= 0f) return;
            _thumb.Clear();
            var tint = _cancel ? _style.Cancel : _hit ? _style.Hit : _tint;
            AimIndicatorArt.Thumb(_thumb, _style, r, _dead, _offset, tint, _activeAim, _cancel);
            Append(mesh, _thumb, rect.center);
        }

        private static void Append(VertexHelper mesh, AimIndicatorArt.Batch batch, Vector2 center)
        {
            int first = mesh.currentVertCount;
            for (int i = 0; i < batch.Points.Count; i++)
                mesh.AddVert(batch.Points[i] + (Vector3)center, batch.Colors[i], Vector2.zero);
            for (int i = 0; i < batch.Indices.Count; i += 3)
                mesh.AddTriangle(first + batch.Indices[i], first + batch.Indices[i + 1], first + batch.Indices[i + 2]);
        }
    }
}
