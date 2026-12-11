using UnityEngine;

namespace GIC.Battle
{
    /// <summary>The same moving waveform lattice wraps the HUD and carries the world-space Outro.</summary>
    internal static class ResonanceWaveArt
    {
        private const float Tau = 2f * Mathf.PI;
        private const int ColumnSize = 8;

        private static Color Alpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
        private static Color Core(Color element) => Color.Lerp(element, Color.white, 0.55f);

        internal static void Ring(AimIndicatorArt.Batch b, Vector2 center, float radius, float time, float opacity,
            Color element, bool compact)
        {
            int steps = compact ? 48 : 72;
            int first = b.Points.Count;
            for (int i = 0; i <= steps; i++)
            {
                int sample = i % steps;
                float a = sample * Tau / steps + time * 0.22f;
                float wave = a - time * 1.92f;
                float lo = 0.5f + 0.5f * Mathf.Cos(5f * wave + 0.75f * Mathf.Sin(3f * a + time));
                float hi = 0.5f + 0.5f * Mathf.Sin(8f * wave + 0.9f + 0.5f * Mathf.Cos(2f * a - time * 1.2f));
                float peak = Mathf.Pow(lo, 7f) + 0.62f * Mathf.Pow(hi, 9f);
                float tooth = sample % 4 == 0 ? 1f : sample % 2 == 0 ? 0.60f : 0.42f;
                float drift = 1f + 0.017f * Mathf.Sin(6f * a - time * 2f) + 0.013f * Mathf.Sin(11f * a + time * 2.3f);
                float inner = radius * (drift - 0.020f - 0.100f * peak * tooth);
                float outer = radius * (drift + 0.022f + 0.149f * peak * tooth);
                var axis = Polar(a);
                Column(b, center + axis * inner, center + axis * outer, axis, radius,
                    opacity * (0.62f + 0.25f * lo + 0.13f * hi), element);
            }
            Stitch(b, first, steps, radius, opacity, closed: true);
        }

        internal static void Link(AimIndicatorArt.Batch b, float length, float scale, float progress,
            Color source, Color recipient)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(length * 21f), 24, 88);
            int first = b.Points.Count;
            float fade = Mathf.Pow(1f - progress, 0.64f);
            for (int i = 0; i <= steps; i++)
            {
                float x = i / (float)steps;
                float ends = Mathf.Sin(x * Mathf.PI);
                float packet = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(x - progress) * 3.3f);
                float wave = x * 27f - progress * 17f;
                float peak = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(wave), 4f);
                float tooth = (i & 1) == 0 ? 1f : 0.56f;
                float y = Mathf.Sin(wave * 0.62f) * 0.13f * scale * ends;
                float half = scale * (0.029f + ends * (0.075f + 0.26f * peak * tooth)) * (0.65f + 0.5f * packet);
                Column(b, new Vector2(x * length, y - half), new Vector2(x * length, y + half), Vector2.up, scale,
                    fade * (0.48f + 0.52f * packet), Color.Lerp(source, recipient, x));
            }
            Stitch(b, first, steps, scale, fade, closed: false);
        }

        private static void Column(AimIndicatorArt.Batch b, Vector2 inner, Vector2 outer, Vector2 normal, float scale,
            float a, Color element)
        {
            // The bright rails taper into a falloff of the same element hue.
            var lip = normal * Mathf.Min(scale * 0.020f, (outer - inner).magnitude * 0.33f);
            var haze = normal * (scale * 0.135f);
            var core = Core(element);
            b.Vertex(inner - haze, Alpha(element, 0f));
            b.Vertex(inner - lip, Alpha(element, a * 0.41f));
            b.Vertex(inner, Alpha(core, a * 0.94f));
            b.Vertex(inner + lip, Alpha(element, a * 0.18f));
            b.Vertex(outer - lip, Alpha(element, a * 0.18f));
            b.Vertex(outer, Alpha(core, a));
            b.Vertex(outer + lip, Alpha(element, a * 0.46f));
            b.Vertex(outer + haze, Alpha(element, 0f));
        }

        private static void Stitch(AimIndicatorArt.Batch b, int first, int steps, float scale, float a, bool closed)
        {
            for (int i = 0; i <= steps; i++)
            {
                int n = first + i * ColumnSize;
                int k = n + ColumnSize;
                if (i < steps)
                    for (int j = 0; j < ColumnSize - 1; j++)
                    {
                        b.Face(n + j, k + j, k + j + 1);
                        b.Face(n + j, k + j + 1, n + j + 1);
                    }

                if (closed && i == steps) continue;
                var inner = (Vector2)b.Points[n + 2];
                var outer = (Vector2)b.Points[n + 5];
                var core = b.Colors[n + 5];
                Stroke(b, inner, outer, 0.025f * scale, Alpha(core, core.a * 0.84f));
                if (i < steps && (i & 1) == 0 && (inner - outer).sqrMagnitude > scale * scale * 0.0144f)
                    Stroke(b, outer, (Vector2)b.Points[k + 2], 0.019f * scale, Alpha(b.Colors[n + 6], a * 0.66f));
            }
        }

        private static void Stroke(AimIndicatorArt.Batch b, Vector2 from, Vector2 to, float width, Color tint)
        {
            var delta = (to - from).normalized;
            var side = new Vector2(-delta.y, delta.x) * width;
            var clear = Alpha(tint, 0f);
            b.Quad(from - side, to - side, to, from, clear, clear, tint, tint);
            b.Quad(from, to, to + side, from + side, tint, tint, clear, clear);
        }

        internal static void Flash(AimIndicatorArt.Batch b, float radius, float opacity, Color element)
        {
            const int steps = 32;
            int center = b.Points.Count;
            var core = Core(element);
            var clear = Alpha(element, 0f);
            b.Vertex(Vector2.zero, Alpha(core, opacity));
            for (int i = 0; i <= steps; i++)
            {
                var axis = Polar(i * Tau / steps);
                b.Vertex(axis * (radius * 0.24f), Alpha(element, opacity * 0.55f));
                b.Vertex(axis * radius, clear);
                if (i == 0) continue;
                int n = center + i * 2;
                b.Face(center, n - 1, n + 1);
                b.Face(n - 1, n, n + 2);
                b.Face(n - 1, n + 2, n + 1);
            }
            for (int i = 0; i < 8; i++)
            {
                var axis = Polar(i * Tau / 8f + 0.16f);
                var side = new Vector2(-axis.y, axis.x) * (radius * 0.044f);
                float length = i % 4 == 0 ? 1.35f : i % 2 == 0 ? 0.86f : 0.57f;
                int n = b.Points.Count;
                b.Vertex(-side, clear); b.Vertex(Vector2.zero, Alpha(core, opacity * 0.93f)); b.Vertex(side, clear);
                b.Vertex(axis * (radius * length), clear);
                b.Face(n, n + 1, n + 3);
                b.Face(n + 1, n + 2, n + 3);
            }
        }

        private static Vector2 Polar(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }
}
