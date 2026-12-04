using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>无贴图的真圆填充/圆环，尺寸取短边，避免圆角矩形素材随缩放变形。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class AimWheelGraphic : MaskableGraphic
    {
        [SerializeField] private bool _filled;
        [SerializeField, Range(0.001f, 0.5f)] private float _ringWidth = 0.016f;
        private const int Segments = 128;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float outer = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (outer <= 0f) return;
            float inner = _filled ? 0f : Mathf.Max(0f, outer - Mathf.Max(1f, outer * _ringWidth));
            for (int i = 0; i <= Segments; i++)
            {
                float angle = i * (Mathf.PI * 2f / Segments);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(rect.center + direction * inner, color, Vector2.zero);
                mesh.AddVert(rect.center + direction * outer, color, Vector2.zero);
                if (i == 0) continue;
                int n = i * 2;
                mesh.AddTriangle(n - 2, n + 1, n - 1);
                if (!_filled) mesh.AddTriangle(n - 2, n, n + 1);
            }
        }
    }
}
