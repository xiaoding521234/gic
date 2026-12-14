using UnityEngine;
using UnityEngine.UI;

namespace GIC.Battle
{
    /// <summary>发牌区的铜边、炼金刻盘与燃烧粒子。使用同一 UI 网格，不创建运行时材质。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class BattleDeckArt : MaskableGraphic
    {
        internal enum Style { Plate, Rail, Crucible, Cards, Combustion }
        private Style _style;
        private Color _tone;
        private float _amount, _light;

        internal void Setup(Style style, Color tone)
        {
            _style = style;
            _tone = tone;
            SetVerticesDirty();
        }

        internal void Pose(float amount, float light)
        {
            if (Mathf.Abs(_amount - amount) + Mathf.Abs(_light - light) < 0.003f) return;
            _amount = amount;
            _light = light;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            Vector2 c = r.center;
            switch (_style)
            {
                case Style.Plate:
                    Plate(mesh, r, 13f, new Color(0.10f, 0.22f, 0.26f, 0.98f), new Color(0.038f, 0.073f, 0.105f, 0.98f), true);
                    break;
                case Style.Rail:
                    Line(mesh, c + Vector2.left * r.width * 0.5f, c + Vector2.right * r.width * 0.5f, 1.2f, Alpha(_tone, 0.42f));
                    for (int i = -2; i <= 2; i++) Diamond(mesh, c + Vector2.right * (i * 13f), i == 0 ? 6f : 2.8f, Alpha(_tone, 0.7f));
                    break;
                case Style.Crucible:
                    Crucible(mesh, c, Mathf.Min(r.width, r.height) * 0.46f);
                    break;
                case Style.Cards:
                    for (int i = -1; i < 2; i++)
                        Plate(mesh, new Rect(c.x - 13 + i * 10, c.y - 20 - i * 4, 26, 40), 3,
                            new Color(0.13f, 0.29f, 0.3f), new Color(0.04f, 0.10f, 0.14f), true);
                    break;
                case Style.Combustion:
                    Combustion(mesh, r);
                    break;
            }
        }

        private void Plate(VertexHelper mesh, Rect r, float cut, Color top, Color bottom, bool trim)
        {
            float w = r.width, h = r.height;
            cut = Mathf.Min(cut, Mathf.Min(w, h) * 0.25f);
            Vector2 Corner(int i) => i switch
            {
                0 => new Vector2(r.xMin + cut, r.yMin), 1 => new Vector2(r.xMax - cut, r.yMin),
                2 => new Vector2(r.xMax, r.yMin + cut), 3 => new Vector2(r.xMax, r.yMax - cut),
                4 => new Vector2(r.xMax - cut, r.yMax), 5 => new Vector2(r.xMin + cut, r.yMax),
                6 => new Vector2(r.xMin, r.yMax - cut), _ => new Vector2(r.xMin, r.yMin + cut),
            };
            int origin = mesh.currentVertCount;
            mesh.AddVert(r.center, Color.Lerp(bottom, top, 0.45f), Vector2.zero);
            for (int i = 0; i < 8; i++)
            {
                var point = Corner(i);
                mesh.AddVert(point, Color.Lerp(bottom, top, Mathf.InverseLerp(r.yMin, r.yMax, point.y)), Vector2.zero);
            }
            for (int i = 0; i < 8; i++) mesh.AddTriangle(origin, origin + 1 + i, origin + 1 + (i + 1) % 8);
            if (!trim) return;
            for (int i = 0; i < 8; i++) Line(mesh, Corner(i), Corner((i + 1) % 8), 1.6f, Alpha(_tone, 0.68f));
            float cornerSize = Mathf.Clamp(w * 0.03f, 3f, 6f);
            Diamond(mesh, r.center + Vector2.up * (h * 0.5f), cornerSize, _tone);
            Diamond(mesh, r.center - Vector2.up * (h * 0.5f), cornerSize, _tone);
        }

        private void Crucible(VertexHelper mesh, Vector2 c, float r)
        {
            if (_light > 0) Glow(mesh, c, r * 1.09f, Alpha(_tone, _light * 0.18f));
            Arc(mesh, c, r, 1.8f, 1f, Alpha(_tone, 0.32f + 0.46f * _light));
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 0.25f;
                var dir = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                Line(mesh, c + dir * (r - 3.5f), c + dir * (r - 7f), 1.2f, Alpha(_tone, 0.62f));
                if (i % 2 == 0) Diamond(mesh, c + dir * r, 2.6f, _tone);
            }
            if (_amount > 0f)
            {
                Arc(mesh, c, r - 4.5f, 3.5f, Mathf.Clamp01(_amount), _tone);
                return;
            }
            Vector2 P(float x, float y) => c + new Vector2(x, y) * (r / 32f);
            Color gold = Alpha(_tone, 0.86f + 0.14f * _light);
            Line(mesh, P(-16, -1), P(16, -1), 2f, gold);
            Line(mesh, P(-14, -2), P(-8, -12), 2f, gold);
            Line(mesh, P(-8, -12), P(8, -12), 2f, gold);
            Line(mesh, P(8, -12), P(14, -2), 2f, gold);
            Line(mesh, P(-7, -17), P(7, -17), 1.5f, gold);
            Line(mesh, P(0, -12), P(0, -17), 1.5f, gold);
            Diamond(mesh, P(0, 9), 6f, gold);
            Diamond(mesh, P(10, 15), 2.6f, gold);
            Diamond(mesh, P(-9, 17), 1.8f, gold);
        }

        private void Combustion(VertexHelper mesh, Rect r)
        {
            float p = Mathf.Clamp01(_amount), ash = Mathf.Clamp01(_light);
            float opacity = (1f - ash) * Mathf.Clamp01(p * 7f);
            var c = r.center + new Vector2(0, Mathf.Lerp(-112, 115, p));
            var hot = new Color(1f, 0.60f, 0.19f);
            var core = new Color(1f, 0.94f, 0.53f);
            if (p < 1f)
            {
                for (int i = 0; i < 10; i++)
                {
                    var at = c + Vector2.right * ((i - 4.5f) * 16);
                    at.y += Mathf.Sin(i * 3.4f + p * 35) * 5;
                    Glow(mesh, at, 20 + 6 * Mathf.Sin(i * 0.7f + p * 24f), Alpha(hot, opacity * 0.78f));
                    Line(mesh, at - Vector2.right * 9f, at + Vector2.right * 9f, 2.7f, Alpha(core, opacity));
                }
            }
            float surge = Mathf.Sin(Mathf.Clamp01(p * 1.35f) * Mathf.PI) * opacity;
            Arc(mesh, r.center - Vector2.up * 116, 50f + p * 56f, 2f, 1f, Alpha(hot, surge * 0.56f));
            for (int i = 0; i < 40; i++)
            {
                float delay = (i % 11) * 0.059f;
                float life = Mathf.Clamp01((p + ash * 0.43f - delay) / 0.72f);
                if (life <= 0f || life >= 1f) continue;
                float seed = Mathf.Repeat(i * 0.618034f, 1f);
                float wind = (seed - 0.41f) * 162f;
                var at = r.center + new Vector2(Mathf.Lerp(-70f, 70f, seed) + wind * life,
                    Mathf.Lerp(-108, 64, delay) + (100f + seed * 120f) * life);
                var ember = Color.Lerp(core, new Color(0.24f, 0.20f, 0.22f), life);
                float a = Mathf.Sin(life * Mathf.PI) * (1f - ash);
                if (life < 0.36f) Glow(mesh, at, 6 + seed * 9f, Alpha(hot, a * 0.5f));
                Diamond(mesh, at, (1.7f + seed * 4f) * (1f - life * 0.72f), Alpha(ember, a));
            }
        }

        private static void Arc(VertexHelper mesh, Vector2 c, float radius, float width, float fraction, Color tone)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(48 * fraction));
            Vector2 prev = c + Vector2.up * radius;
            for (int i = 1; i <= n; i++)
            {
                float angle = fraction * i / n * Mathf.PI * 2f;
                var p = c + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                Line(mesh, prev, p, width, tone);
                prev = p;
            }
        }

        private static void Glow(VertexHelper mesh, Vector2 c, float radius, Color tone)
        {
            const int n = 16;
            int start = mesh.currentVertCount;
            mesh.AddVert(c, tone, Vector2.zero);
            for (int i = 0; i < n; i++)
            {
                float angle = i * Mathf.PI * 2f / n;
                mesh.AddVert(c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, Alpha(tone, 0), Vector2.zero);
            }
            for (int i = 0; i < n; i++) mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % n);
        }

        private static void Diamond(VertexHelper mesh, Vector2 p, float r, Color tone)
            => Quad(mesh, p + Vector2.up * r, p + Vector2.right * r, p - Vector2.up * r, p - Vector2.right * r, tone);

        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color tone)
        {
            var d = b - a;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            Quad(mesh, a + n, b + n, b - n, a - n, tone);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tone)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(a, tone, Vector2.zero);
            mesh.AddVert(b, tone, Vector2.zero);
            mesh.AddVert(c, tone, Vector2.zero);
            mesh.AddVert(d, tone, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        private static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
    }
}
