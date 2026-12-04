using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>玩家头像专用圆形网格；中心裁切，不新增遮罩材质，不影响角色圆角头像。</summary>
    [AddComponentMenu("GIC/UI/Circular Portrait")]
    public sealed class CircularPortraitImage : Image
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = GetPixelAdjustedRect();
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (radius <= 0f) return;
            var image = overrideSprite != null ? overrideSprite : sprite;
            Vector4 uv = image != null ? DataUtility.GetOuterUV(image) : new Vector4(0f, 0f, 1f, 1f);
            if (image != null)
            {
                float aspect = image.rect.width / Mathf.Max(1f, image.rect.height);
                if (aspect > 1f) { float inset = (uv.z - uv.x) * (1f - 1f / aspect) * 0.5f; uv.x += inset; uv.z -= inset; }
                else { float inset = (uv.w - uv.y) * (1f - aspect) * 0.5f; uv.y += inset; uv.w -= inset; }
            }
            var centerUV = new Vector2((uv.x + uv.z) * 0.5f, (uv.y + uv.w) * 0.5f);
            vh.AddVert(rect.center, color, centerUV);
            const int segments = 96;
            float inner = Mathf.Max(0f, radius - 0.8f);
            Color clear = color; clear.a = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var edgeUV = centerUV + Vector2.Scale(direction, new Vector2(uv.z - uv.x, uv.w - uv.y)) * 0.5f;
                vh.AddVert(rect.center + direction * inner, color, edgeUV);
                vh.AddVert(rect.center + direction * radius, clear, edgeUV);
                if (i == 0) continue;
                int current = 1 + i * 2, previous = current - 2;
                vh.AddTriangle(0, current, previous);
                vh.AddTriangle(previous, current, current + 1);
                vh.AddTriangle(previous, current + 1, previous + 1);
            }
        }
    }
}
