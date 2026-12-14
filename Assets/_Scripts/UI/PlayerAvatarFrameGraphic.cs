using UnityEngine;
using UnityEngine.UI;
using GIC.Data;

namespace GIC.UI
{
    /// <summary>圆形玩家头像框；环带与星芒为原生 uGUI 网格，无贴图或额外着色器。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PlayerAvatarFrameGraphic : MaskableGraphic
    {
        [SerializeField] private string frameId = "traveler";
        [SerializeField] private Color gold = new Color32(193, 157, 87, 255);
        [SerializeField] private Color wind = new Color32(72, 152, 135, 255);
        [SerializeField] private Color tide = new Color32(81, 137, 186, 255);
        [SerializeField] private Color starlight = new Color32(133, 154, 193, 255);
        [SerializeField] private Color neutral = new Color32(182, 183, 179, 255);

        public void SetFrame(string id)
        {
            id = PlayerProfileCatalog.IsKnownFrame(id) ? id : "traveler";
            if (frameId == id) return;
            frameId = id;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = GetPixelAdjustedRect();
            float diameter = Mathf.Min(rect.width, rect.height);
            var tint = frameId == "wind" ? wind : frameId == "tide" ? tide : frameId == "starlight" ? starlight : gold;
            if (frameId == "none") { Ring(vh, rect.center, diameter * 0.469f, diameter * 0.458f, neutral); return; }
            if (frameId == "wind")
            {
                Ring(vh, rect.center, diameter * 0.49f, diameter * 0.47f, tint, 12f, 145f);
                Ring(vh, rect.center, diameter * 0.49f, diameter * 0.47f, tint, 192f, 145f);
            }
            else Ring(vh, rect.center, diameter * 0.49f, diameter * 0.47f, tint, wave: frameId == "tide" ? diameter * 0.006f : 0f);
            Ring(vh, rect.center, diameter * 0.451f, diameter * 0.444f, tint);
            int points = frameId == "starlight" ? 8 : frameId == "wind" ? 3 : frameId == "tide" ? 6 : 4;
            for (int i = 0; i < points; i++)
            {
                float angle = i * Mathf.PI * 2f / points;
                var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var tangent = new Vector2(-radial.y, radial.x);
                var center = rect.center + radial * diameter * 0.477f;
                float length = diameter * (frameId == "starlight" && i % 2 == 0 ? 0.046f : 0.034f);
                int start = vh.currentVertCount;
                vh.AddVert(center + radial * length, tint * color, Vector2.zero);
                vh.AddVert(center + tangent * length * 0.5f, tint * color, Vector2.zero);
                vh.AddVert(center - radial * length, tint * color, Vector2.zero);
                vh.AddVert(center - tangent * length * 0.5f, tint * color, Vector2.zero);
                vh.AddTriangle(start, start + 1, start + 2);
                vh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private void Ring(VertexHelper vh, Vector2 center, float outer, float inner, Color tint,
            float startDegrees = 0f, float sweepDegrees = 360f, float wave = 0f)
        {
            const int segments = 96;
            int start = vh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                float a = (startDegrees + i * sweepDegrees / segments) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float offset = Mathf.Sin(a * 6f) * wave;
                vh.AddVert(center + direction * (outer + offset), tint * color, Vector2.zero);
                vh.AddVert(center + direction * (inner + offset), tint * color, Vector2.zero);
                if (i == 0) continue;
                int n = start + i * 2;
                vh.AddTriangle(n - 2, n, n + 1);
                vh.AddTriangle(n - 2, n + 1, n - 1);
            }
        }
    }
}
