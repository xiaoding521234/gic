using GIC.Data;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>Element-specific energy around a full Burst icon. This is HUD art, not a cast effect.</summary>
    internal static class BurstReadyArt
    {
        // Full-icon close-ups: BV1UC4y1q7E4 (Dendro), BV1KAx1efEtY (all seven elements).
        private const float Tau = 2f * Mathf.PI;
        private static readonly float[] MistProfile = { 0f, 0.48f, 0.93f, 1f, 0.77f, 0.39f, 0.12f, 0f };
        private static readonly float[] WispProfile = { 0f, 0.57f, 1f, 0.83f, 0.44f, 0.13f, 0f };

        internal static Color Rim(ElementType type, Color element) => Color.Lerp(element, type switch
        {
            ElementType.Pyro => new Color(1f, 0.65f, 0.34f),
            ElementType.Hydro => new Color(0.29f, 0.83f, 1f),
            ElementType.Anemo => new Color(0.40f, 1f, 0.86f),
            ElementType.Electro => new Color(0.83f, 0.64f, 1f),
            ElementType.Cryo => new Color(0.67f, 0.95f, 1f),
            ElementType.Dendro => new Color(0.83f, 1f, 0.32f),
            ElementType.Geo => new Color(1f, 0.83f, 0.39f),
            _ => Color.Lerp(element, Color.white, 0.52f),
        }, 0.86f);

        internal static void Draw(VertexHelper mesh, Vector2 center, float r, float time, ElementType type, Color element)
        {
            var ink = Color.Lerp(element, type switch
            {
                ElementType.Pyro => new Color(1f, 0.43f, 0.15f),
                ElementType.Hydro => new Color(0.12f, 0.59f, 1f),
                ElementType.Anemo => new Color(0.23f, 0.94f, 0.78f),
                ElementType.Electro => new Color(0.57f, 0.39f, 1f),
                ElementType.Cryo => new Color(0.44f, 0.80f, 1f),
                ElementType.Dendro => new Color(0.51f, 0.93f, 0.43f),
                ElementType.Geo => new Color(1f, 0.69f, 0.20f),
                _ => element,
            }, 0.76f);
            var light = Color.Lerp(Rim(type, element), Color.white, 0.38f);
            Mist(mesh, center, r, time, ink);

            switch (type)
            {
                case ElementType.Dendro: Growth(mesh, center, r, time, ink, light); break;
                case ElementType.Pyro: Fire(mesh, center, r, time, ink, light); break;
                case ElementType.Hydro: Water(mesh, center, r, time, ink, light); break;
                case ElementType.Cryo: Frost(mesh, center, r, time, ink, light); break;
                case ElementType.Electro: Lightning(mesh, center, r, time, ink, light); break;
                case ElementType.Geo: Stone(mesh, center, r, time, ink, light); break;
                case ElementType.Anemo:
                    Wisp(mesh, center, r, time * 1.59f, 2.35f, 0.33f, 0.07f, 0.31f, 0.55f, ink);
                    Wisp(mesh, center, r, time * 1.59f + 2.84f, 1.96f, 0.27f, 0.04f, 0.39f, 0.42f, ink);
                    break;
            }
        }

        private static void Mist(VertexHelper mesh, Vector2 center, float r, float time, Color tint)
        {
            const int steps = 32;
            float entry = 1f - Ease(0f, 0.38f, time);
            float expansion = Ease(0f, 0.24f, time) * entry;
            for (int i = 0; i <= steps; i++)
            {
                float angle = (i % steps) * Tau / steps;
                var axis = Polar(angle);
                float reach = 0.34f + expansion * 0.49f + 0.046f * Mathf.Cos(3f * angle - 1.4f * time);
                float alpha = 0.23f + entry * 0.28f + 0.04f * Mathf.Sin(2f * angle + time * 2f);
                int first = mesh.currentVertCount;
                for (int j = 0; j < MistProfile.Length; j++)
                {
                    float u = j / (MistProfile.Length - 1f);
                    Vertex(mesh, center + axis * (r * (0.93f + u * reach)), tint, alpha * MistProfile[j]);
                }
                if (i > 0) Join(mesh, first, MistProfile.Length);
            }
        }

        // A filled, feathered patch with a curled tail. The whole volume swells and dissipates;
        // no new outline is emitted at any radius.
        private static void Wisp(VertexHelper mesh, Vector2 center, float r, float start, float sweep,
            float breadth, float lift, float curl, float opacity, Color tint)
        {
            if (opacity <= 0.002f) return;
            const int steps = 16;
            for (int i = 0; i <= steps; i++)
            {
                float s = i / (float)steps;
                float belly = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(s * Mathf.PI)), 0.85f);
                float width = breadth * (0.15f + 0.85f * belly) * (0.93f + 0.07f * Mathf.Sin(15f * s + start));
                float inner = 0.94f + lift * (0.24f + s * s);
                int first = mesh.currentVertCount;
                for (int j = 0; j < WispProfile.Length; j++)
                {
                    float u = j / (WispProfile.Length - 1f);
                    float a = start + sweep * s + curl * (u * u) * (0.3f + 0.7f * s);
                    Vertex(mesh, center + Polar(a) * (r * (inner + width * u)), tint, opacity * belly * WispProfile[j]);
                }
                if (i > 0) Join(mesh, first, WispProfile.Length);
            }
        }

        private static void Growth(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            for (int i = 0; i < 3; i++)
            {
                float p = Phase(time, 2.15f, 0.21f + i * 0.30f);
                float a = 1.10f - i * 2.06f + 0.22f * p;
                float size = i == 0 ? 1f : i == 1 ? 0.79f : 0.60f;
                Wisp(mesh, center, r, a, 1.55f, size * (0.49f + p * 0.24f), p * 0.23f, 0.31f,
                    (0.11f + 0.65f * Bloom(p)) * size, tint);
                float sprout = Ease(0.29f, 0.48f, p) * (1f - Ease(0.49f, 0.74f, p));
                var axis = Polar(a + 0.83f);
                var root = center + axis * (r * (1.02f + 0.18f * p));
                Gem(mesh, root + axis * (r * 0.035f), Polar(a + 1.29f), r * 0.077f, r * 0.021f, light, sprout * 0.68f);
                Gem(mesh, root - Perp(axis) * (r * 0.034f), Polar(a + 0.13f), r * 0.065f, r * 0.020f, tint, sprout * 0.68f);
            }
        }

        private static void Fire(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            for (int i = 0; i < 3; i++)
            {
                float p = Phase(time, 1.34f, 0.18f + i * 0.36f);
                float a = 0.16f + i * 1.94f;
                float direction = Mathf.Cos(a + 0.40f) < 0f ? -1f : 1f;
                Wisp(mesh, center, r, a, direction * 1.43f, 0.36f + p * 0.19f, p * 0.18f,
                    direction * 0.38f, (0.19f + 0.49f * Bloom(p)), tint);
                var tip = center + Polar(a + direction * 0.80f) * (r * 1.13f) + Vector2.up * (r * (0.02f + p * 0.30f));
                Gem(mesh, tip, Vector2.up, r * 0.052f, r * 0.018f, light, Bloom(p) * 0.50f);
            }
        }

        private static void Water(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            float p = Phase(time, 1.72f, 0.22f);
            Wisp(mesh, center, r, 3.32f + p * 0.52f, 2.34f, 0.32f + 0.13f * p, 0.09f, 0.32f, 0.29f + 0.23f * Bloom(p), tint);
            for (int i = 0; i < 5; i++)
            {
                float q = Phase(time, 1.19f + 0.17f * (i % 3), i * 0.26f);
                float angle = i * 1.43f + 0.19f + q * 0.18f;
                float size = r * (0.032f + 0.012f * (i % 3)) * (0.66f + 0.60f * q);
                var pos = center + Polar(angle) * (r * (1.05f + 0.12f * q)) + Vector2.up * (q * r * 0.20f);
                if ((pos - center).sqrMagnitude > r * r)
                    Bubble(mesh, pos, size, light, Bloom(q) * 0.81f);
            }
        }

        private static void Frost(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            float p = Phase(time, 1.87f, 0.16f);
            Wisp(mesh, center, r, 3.57f, 2.30f, 0.25f, 0.10f * p, 0.24f, 0.35f, tint);
            for (int i = 0; i < 6; i++)
            {
                float q = Mathf.Repeat(p + i * 0.084f, 1f);
                float opacity = Bloom(q) * 0.57f;
                float a = i * Tau / 6f + 0.14f;
                var axis = Polar(a);
                float reach = (0.14f + 0.24f * Ease(0f, 0.63f, q)) * (i % 2 == 0 ? 1f : 0.79f);
                var basePoint = center + axis * (r * 0.98f);
                var joint = basePoint + axis * (r * reach * 0.54f);
                Thread(mesh, basePoint, basePoint + axis * (r * reach), r * 0.024f, light, opacity);
                Thread(mesh, joint, joint + Polar(a - 0.65f) * (r * reach * 0.53f), r * 0.016f, tint, opacity);
                Thread(mesh, joint, joint + Polar(a + 0.65f) * (r * reach * 0.51f), r * 0.016f, tint, opacity);
            }
        }

        private static void Lightning(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            Wisp(mesh, center, r, 3.15f + time * 0.72f, 2.82f, 0.39f, 0.07f, 0.23f, 0.47f, tint);
            for (int i = 0; i < 2; i++)
            {
                float cycle = time / 0.82f + i * 0.46f;
                float p = Mathf.Repeat(cycle, 1f);
                float a = Mathf.Floor(cycle) * 2.31f + i * 2.87f + 0.34f * p;
                float opacity = Ease(0f, 0.07f, p) * (1f - Ease(0.12f, 0.40f, p));
                if (opacity <= 0.002f) continue;
                var from = center + Polar(a) * (r * 1.01f);
                for (int j = 1; j <= 4; j++)
                {
                    float rad = j == 4 ? 1.25f : j % 2 == 0 ? 1.03f : 1.16f;
                    var to = center + Polar(a + j * 0.164f) * (r * rad);
                    Thread(mesh, from, to, r * 0.044f, tint, opacity * 0.71f);
                    Thread(mesh, from, to, r * 0.017f, light, opacity * 0.79f);
                    from = to;
                }
            }
        }

        private static void Stone(VertexHelper mesh, Vector2 center, float r, float time, Color tint, Color light)
        {
            Wisp(mesh, center, r, 0.92f, 2.61f, 0.34f, 0.03f, 0f, 0.32f, tint);
            for (int i = 0; i < 4; i++)
            {
                float p = Phase(time, 2.24f, 0.18f + i * 0.20f);
                var axis = Polar(0.8f + i * Tau / 4f);
                float size = r * (0.09f + 0.047f * Ease(0f, 0.58f, p));
                var pos = center + axis * (r * (1.06f + 0.12f * p));
                Gem(mesh, pos, axis, size, size * 0.74f, tint, Bloom(p) * 0.73f);
                Gem(mesh, pos - axis * (size * 0.33f), axis, size * 0.43f, size * 0.39f, light, Bloom(p) * 0.59f);
            }
        }

        private static void Gem(VertexHelper mesh, Vector2 p, Vector2 axis, float l, float w, Color tint, float alpha)
        {
            if (alpha <= 0.002f) return;
            var side = Perp(axis) * w;
            int n = mesh.currentVertCount;
            Vertex(mesh, p, tint, alpha);
            Vertex(mesh, p + axis * l, tint, 0f);
            Vertex(mesh, p + side, tint, 0f);
            Vertex(mesh, p - 0.65f * l * axis, tint, 0f);
            Vertex(mesh, p - side, tint, 0f);
            for (int i = 0; i < 4; i++) mesh.AddTriangle(n, n + 1 + i, n + 1 + (i + 1) % 4);
        }

        private static void Bubble(VertexHelper mesh, Vector2 p, float r, Color tint, float alpha)
        {
            for (int i = 0; i <= 10; i++)
            {
                var axis = Polar((i % 10) * Tau / 10f);
                int n = mesh.currentVertCount;
                Vertex(mesh, p, tint, 0.13f * alpha);
                Vertex(mesh, p + axis * (r * 0.72f), tint, (0.51f + axis.y * 0.30f) * alpha);
                Vertex(mesh, p + axis * r, tint, 0f);
                if (i > 0) Join(mesh, n, 3);
            }
        }

        private static void Thread(VertexHelper mesh, Vector2 start, Vector2 end, float width, Color tint, float alpha)
        {
            if (alpha <= 0.002f) return;
            var side = Perp((end - start).normalized) * width;
            int n = mesh.currentVertCount;
            Vertex(mesh, start - side, tint, 0f);
            Vertex(mesh, start, tint, alpha);
            Vertex(mesh, start + side, tint, 0f);
            Vertex(mesh, end - side * 0.42f, tint, 0f);
            Vertex(mesh, end, tint, alpha * 0.58f);
            Vertex(mesh, end + side * 0.42f, tint, 0f);
            Join(mesh, n + 3, 3);
        }

        private static void Join(VertexHelper mesh, int first, int row)
        {
            for (int j = 0; j < row - 1; j++)
            {
                int n = first + j;
                mesh.AddTriangle(n - row, n, n + 1);
                mesh.AddTriangle(n - row, n + 1, n - row + 1);
            }
        }

        private static void Vertex(VertexHelper mesh, Vector2 point, Color tint, float alpha)
        {
            tint.a = alpha;
            mesh.AddVert(point, tint, Vector2.zero);
        }

        private static float Phase(float t, float period, float offset) => Mathf.Repeat(t / period + offset, 1f);
        private static float Ease(float lo, float hi, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lo, hi, t));
        private static float Bloom(float p) => Ease(0f, 0.22f, p) * (1f - Ease(0.33f, 1f, p));
        private static Vector2 Polar(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        private static Vector2 Perp(Vector2 v) => new Vector2(-v.y, v.x);
    }
}
