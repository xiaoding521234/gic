using System.Collections.Generic;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Vector artwork shared by ground previews and the touch compass.</summary>
    internal static class AimIndicatorArt
    {
        internal enum PathKind { Projectile, BurstAxis, BurstArea, Move, Tether }
        internal enum SealKind { Splash, Aura, Contact, Destination, Lock }

        private const float Tau = 2f * Mathf.PI;

        #region Primitives

        // Keep authored colors in sRGB. Each renderer applies its own color-space conversion.
        internal sealed class Batch
        {
            internal readonly List<Vector3> Points = new List<Vector3>(1024);
            internal readonly List<Color> Colors = new List<Color>(1024);
            internal readonly List<int> Indices = new List<int>(1536);

            internal void Clear() { Points.Clear(); Colors.Clear(); Indices.Clear(); }

            internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color tint)
            {
                int n = Points.Count;
                Vertex(a, tint); Vertex(b, tint); Vertex(c, tint);
                Face(n, n + 1, n + 2);
            }

            internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ac, Color bc, Color cc, Color dc)
            {
                int n = Points.Count;
                Vertex(a, ac); Vertex(b, bc); Vertex(c, cc); Vertex(d, dc);
                Face(n, n + 1, n + 2);
                Face(n, n + 2, n + 3);
            }

            internal void Face(int a, int b, int c) { Indices.Add(a); Indices.Add(b); Indices.Add(c); }

            internal void Vertex(Vector2 p, Color tint)
            {
                Points.Add(new Vector3(p.x, p.y, 0f));
                Colors.Add(tint);
            }
        }

        private static Color Alpha(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);
        private static Color Rim(Color c, AimIndicatorStyle.Settings style) => Color.Lerp(c, style.Highlight, 0.55f);
        private static Vector2 P(float x, float y) => new Vector2(x, y);
        private static Vector2 Polar(float angle) => P(Mathf.Cos(angle), Mathf.Sin(angle));
        private static Vector2 Perp(Vector2 direction) => P(-direction.y, direction.x);

        private static void Arc(Batch b, Vector2 center, float inner, float outer, float start, float sweep,
            Color inside, Color outside)
        {
            inner = Mathf.Max(0f, inner);
            if (outer <= inner || sweep <= 0f) return;
            int segments = Mathf.Max(2, Mathf.CeilToInt(sweep * (outer > 6f ? 18f : 13f)));
            int first = b.Points.Count;
            float step = sweep / segments;
            if (inner == 0f)
            {
                b.Vertex(center, inside);
                for (int i = 0; i <= segments; i++)
                {
                    b.Vertex(center + Polar(start + i * step) * outer, outside);
                    if (i > 0) b.Face(first, first + i, first + i + 1);
                }
                return;
            }
            for (int i = 0; i <= segments; i++)
            {
                var axis = Polar(start + i * step);
                b.Vertex(center + axis * inner, inside);
                b.Vertex(center + axis * outer, outside);
                if (i == 0) continue;
                int n = first + i * 2;
                b.Face(n - 2, n - 1, n + 1);
                b.Face(n - 2, n + 1, n);
            }
        }

        private static void Ring(Batch b, Vector2 center, float radius, float width, Color tint)
            => Arc(b, center, Mathf.Max(0f, radius - width), radius, 0f, Tau, tint, tint);

        private static void Stroke(Batch b, Vector2 a, Vector2 z, float width, Color start, Color end)
        {
            if (width <= 0f || (z - a).sqrMagnitude <= 0.00000001f) return;
            var side = Perp((z - a).normalized) * (width * 0.5f);
            b.Quad(a - side, z - side, z + side, a + side, start, end, end, start);
        }

        private static void Diamond(Batch b, Vector2 p, Vector2 forward, float length, float width, Color light, Color dark)
        {
            var along = forward * length;
            var side = Perp(forward) * width;
            b.Triangle(p - along, p + along, p + side, light);
            b.Triangle(p - along, p - side, p + along, dark);
        }

        private static void Star(Batch b, Vector2 p, float radius, Color tint, AimIndicatorStyle.Settings style)
        {
            var light = Rim(tint, style);
            for (int i = 0; i < 4; i++)
            {
                var axis = Polar(i * Mathf.PI * 0.5f);
                var side = Perp(axis) * (radius * 0.24f);
                var stem = p + axis * (radius * 0.18f);
                var tip = p + axis * (radius * (i % 2 == 0 ? 1f : 0.84f));
                b.Triangle(stem - side, tip, p + axis * (radius * 0.45f), Alpha(light, 0.96f));
                b.Triangle(stem + side, p + axis * (radius * 0.45f), tip, Alpha(tint, 0.78f));
            }
            Diamond(b, p, Vector2.right, radius * 0.14f, radius * 0.14f, light, tint);
        }

        #endregion

        #region Ground Seals

        internal static void Range(Batch b, AimIndicatorStyle.Settings style, float r, Color tint)
        {
            float w = Mathf.Min(style.EdgeStroke, r * 0.15f);
            var rim = Rim(tint, style);
            var p = Vector2.zero;
            Ring(b, p, r + w * 0.45f, w * 1.65f, Alpha(style.Ink, 0.46f));
            Ring(b, p, r, w * 0.75f, Alpha(rim, 0.55f));
            if (r < 0.35f) return;
            for (int i = 0; i < 8; i++)
            {
                var u = Polar(Tau * i / 8f);
                if (i % 2 == 0)
                    Diamond(b, u * (r - w * 1.15f), Perp(u), w * 2.1f, w * 1.15f, Alpha(rim, 0.78f), Alpha(tint, 0.6f));
                else
                    Stroke(b, u * (r - w * 2.8f), u * (r - w), w * 0.57f, Alpha(tint, 0.12f), Alpha(rim, 0.54f));
            }
        }

        internal static void Seal(Batch b, AimIndicatorStyle.Settings style, float r, Color tint, SealKind kind)
        {
            var p = Vector2.zero;
            var rim = Rim(tint, style);
            var ink = style.Ink;
            float w = Mathf.Min(style.SealStroke, r * 0.13f);
            bool area = kind is SealKind.Splash or SealKind.Aura;
            bool locked = kind == SealKind.Lock;
            float band = r * 0.81f;
            if (area)
            {
                var water = Color.Lerp(ink, tint, 0.68f);
                float fill = style.AreaFill;
                Arc(b, p, 0f, band, 0f, Tau, Alpha(water, 0.12f * fill), Alpha(water, 0.17f * fill));
                Arc(b, p, band, r, 0f, Tau, Alpha(tint, 0.13f * fill), Alpha(tint, 0.27f * fill));
                Ring(b, p, r, w * 1.65f, Alpha(ink, 0.54f));
                Ring(b, p, r, w * 0.69f, Alpha(rim, 0.93f));
            }
            else if (!locked)
            {
                Arc(b, p, 0f, r, 0f, Tau, Alpha(tint, 0.04f), Alpha(tint, 0.22f));
                Ring(b, p, r, w * 1.7f, Alpha(ink, 0.7f));
                Ring(b, p, r, w * 0.79f, Alpha(rim, 0.86f));
            }

            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                var axis = Polar(a);
                if (area)
                {
                    Arc(b, p, band - w * 0.51f, band, a + 0.15f, 1.27f, Alpha(tint, 0.14f), Alpha(rim, 0.44f));
                    Diamond(b, axis * band, axis, Mathf.Min(w * 1.6f, (r - band) * 0.92f), w * 0.72f,
                        Alpha(rim, 0.83f), Alpha(tint, 0.67f));
                }
                else
                {
                    float span = locked ? 0.38f : 0.24f;
                    Arc(b, p, r - w * 1.85f, r, a - span, 2f * span, Alpha(ink, 0.78f), Alpha(tint, 0.58f));
                    Arc(b, p, r - w * 0.73f, r, a - span, 2f * span, Alpha(rim, 0.92f), Alpha(rim, 0.95f));
                    Diamond(b, axis * (r - w * 1.22f), axis, w * 1.2f, w * 0.75f, rim, tint);
                }
            }
            if (kind == SealKind.Aura) return; // Leave the caster's base unobstructed.
            if (!locked)
            {
                float starR = area ? Mathf.Min(0.53f, r * 0.43f) : r * 0.54f;
                Arc(b, p, 0f, starR * 1.25f, 0f, Tau, Alpha(ink, 0.64f), Alpha(ink, 0f));
                Star(b, p, starR, tint, style);
            }
        }

        #endregion

        #region Paths

        internal static void Sector(Batch b, AimIndicatorStyle.Settings style, IReadOnlyList<Vector2> rim, Color tint)
        {
            if (rim.Count < 2) return;
            float w = style.EdgeStroke;
            var ink = Alpha(style.Ink, 0.63f);
            var edge = Alpha(Rim(tint, style), 0.95f);
            var center = Alpha(tint, 0.14f * style.AreaFill);
            var fill = Alpha(tint, 0.37f * style.AreaFill);
            for (int i = 1; i < rim.Count; i++)
            {
                var a = rim[i - 1];
                var z = rim[i];
                int n = b.Points.Count;
                b.Vertex(Vector2.zero, center); b.Vertex(a, fill); b.Vertex(z, fill);
                b.Face(n, n + 1, n + 2);
                Stroke(b, a, z, w * 1.8f, ink, ink);
                Stroke(b, a, z, w * 0.72f, edge, edge);
            }
            for (int i = 0; i < rim.Count; i += rim.Count - 1)
            {
                Stroke(b, Vector2.zero, rim[i], w * 1.8f, ink, ink);
                Stroke(b, Vector2.zero, rim[i], w * 0.72f, Alpha(tint, 0.36f), edge);
            }
            var axis = rim[rim.Count / 2];
            if (axis.sqrMagnitude > 0.12f)
                Diamond(b, axis * 0.78f, axis.normalized, w * 2.2f, w * 1.1f, edge, tint);
        }

        // +X is the forward axis. Only the reachable segment gets a solid stroke.
        internal static void Path(Batch b, AimIndicatorStyle.Settings style, float length, float reach,
            float width, Color tint, PathKind kind)
        {
            length = Mathf.Clamp(length, 0f, reach);
            var rim = Rim(tint, style);
            if (kind != PathKind.Tether && reach - length > 0.08f)
                Dashes(b, length + 0.1f, reach, 0.029f, Alpha(rim, 0.34f));
            if (length < 0.003f) return;

            if (kind is PathKind.Tether or PathKind.Move)
            {
                float gap = Mathf.Min(0.3f, length * 0.25f);
                Dashes(b, gap, length - gap, kind == PathKind.Move ? 0.050f : 0.043f, Alpha(rim, 0.69f));
                return;
            }

            float half = width * 0.5f;
            float cap = Mathf.Min(0.68f, length * 0.38f);
            float rimWidth = Mathf.Min(style.EdgeStroke, half * 0.20f);
            var ink = style.Ink;
            var core = Color.Lerp(ink, tint, 0.48f);
            bool area = kind == PathKind.BurstArea;
            if (area)
            {
                float fill = style.AreaFill;
                var center = Alpha(core, 0.17f * fill);
                var lip = Alpha(tint, 0.33f * fill);
                for (int s = -1; s <= 1; s += 2)
                {
                    float side = s * half;
                    b.Quad(Vector2.zero, P(length, 0f), P(length, side), P(0f, side), center, center, lip, lip);
                    var edge = Alpha(ink, 0.69f);
                    var line = Alpha(rim, 0.88f);
                    Stroke(b, P(0f, side - s * rimWidth), P(length, side - s * rimWidth), rimWidth * 2f, edge, edge);
                    Stroke(b, P(0f, side - s * rimWidth * 0.43f), P(length, side - s * rimWidth * 0.43f), rimWidth * 0.86f, line, line);
                    // The facets point forward without tapering the actual rectangle.
                    var a = P(length - cap, side * 0.81f);
                    var tip = P(length - cap * 0.12f, side * 0.31f);
                    b.Triangle(a, P(length - cap * 0.62f, side * 0.81f), tip, Alpha(tint, 0.61f));
                    b.Triangle(P(length - cap * 0.62f, side * 0.81f), P(length - cap * 0.13f, side * 0.81f), tip, Alpha(rim, 0.77f));
                }
                float capStroke = Mathf.Min(rimWidth, length * 0.24f);
                Stroke(b, P(capStroke * 0.5f, -half), P(capStroke * 0.5f, half), capStroke, Alpha(rim, 0.44f), Alpha(rim, 0.44f));
                Stroke(b, P(length - capStroke * 0.62f, -half), P(length - capStroke * 0.62f, half), capStroke * 1.24f, rim, rim);
            }
            else
            {
                // The feather has no parallel rails: its silhouette is directional, not a hit width.
                var axisLight = Alpha(tint, 0.24f);
                var edge = Alpha(tint, 0f);
                float shoulder = length - cap * 0.87f;
                float root = length - cap * 0.46f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float wing = half * side;
                    b.Quad(Vector2.zero, P(root, 0f), P(shoulder, wing), P(length * 0.14f, wing * 0.17f),
                        edge, axisLight, edge, edge);
                    var crest = P(shoulder, wing * 0.94f);
                    var tip = P(length, 0f);
                    var fold = P(root, wing * 0.28f);
                    b.Triangle(crest, tip, P(root, 0f), Alpha(core, 0.66f));
                    b.Triangle(crest, tip, fold, Alpha(tint, 0.76f));
                    b.Triangle(crest, tip, P(shoulder + cap * 0.11f, wing * 0.80f), Alpha(rim, side > 0 ? 0.98f : 0.79f));
                    b.Triangle(fold, P(root, 0f), tip, Alpha(rim, side > 0 ? 0.86f : 0.58f));
                }
            }

            float spine = Mathf.Min(area ? 0.059f : 0.077f, width * 0.22f);
            var dark = Alpha(ink, 0.71f);
            var light = Alpha(rim, area ? 0.42f : 0.87f);
            var spineFrom = P(length * 0.05f, 0f);
            var spineTo = P(length - cap * 0.49f, 0f);
            Stroke(b, spineFrom, spineTo, spine * 2.12f, Alpha(dark, 0.14f), dark);
            Stroke(b, spineFrom, spineTo, spine, Alpha(light, 0.21f), light);
            float pitch = Mathf.Max(1.48f, length / 8f);
            for (float x = pitch * 0.60f; x < length - cap - 0.12f; x += pitch)
                Diamond(b, P(x, 0f), Vector2.right, Mathf.Min(0.12f, pitch * 0.18f), Mathf.Min(0.057f, half * 0.35f),
                    Alpha(rim, area ? 0.55f : 0.78f), Alpha(tint, 0.56f));
        }

        private static void Dashes(Batch b, float from, float to, float width, Color tint)
        {
            float pitch = Mathf.Max(0.32f, (to - from) / 30f);
            for (float x = from; x < to; x += pitch)
                Stroke(b, P(x, 0f), P(Mathf.Min(to, x + pitch * 0.45f), 0f), width, Alpha(tint, 0.40f), tint);
        }

        #endregion

        #region Touch Compass

        internal static void Compass(Batch b, AimIndicatorStyle.Settings style, float r, float dead, Color tint, bool portraits)
        {
            var p = Vector2.zero;
            var rim = Rim(tint, style);
            var ink = style.Ink;
            float u = r / 100f;
            Arc(b, p, r * 0.32f, r, 0f, Tau, Alpha(ink, portraits ? 0.55f : 0.09f), Alpha(ink, 0.54f));
            Arc(b, p, 0f, r * 0.32f, 0f, Tau, Alpha(ink, 0.06f), Alpha(ink, portraits ? 0.55f : 0.09f));
            Arc(b, p, r * 0.86f, r, 0f, Tau, Alpha(tint, 0.015f), Alpha(tint, 0.20f));
            Ring(b, p, r, 2.4f * u, Alpha(ink, 0.84f));
            Ring(b, p, r, 0.75f * u, Alpha(rim, 0.72f));
            if (!portraits) Ring(b, p, dead, 0.59f * u, Alpha(rim, 0.30f));
            for (int i = 0; i < 12; i++)
            {
                var axis = Polar(Tau * i / 12f);
                if (i % 3 == 0)
                    Diamond(b, axis * (r * 0.973f), axis, 2.6f * u, 2.2f * u, rim, tint);
                else
                    Stroke(b, axis * (r * 0.94f), axis * (r * 0.969f),
                        0.63f * u, Alpha(tint, 0.18f), Alpha(rim, 0.60f));
            }
        }

        internal static void Thumb(Batch b, AimIndicatorStyle.Settings style, float r, float size,
            Vector2 offset, Color tint, bool live, bool cancel)
        {
            var rim = Rim(tint, style);
            if (live && !cancel && offset.sqrMagnitude > 1f)
            {
                var dir = offset.normalized;
                float angle = Mathf.Atan2(dir.y, dir.x);
                Arc(b, Vector2.zero, r * 0.926f, r * 0.947f, angle - 0.13f, 0.26f, Alpha(tint, 0.52f), Alpha(rim, 0.84f));
            }
            float opacity = live || cancel ? 1f : 0.48f;
            Arc(b, offset, 0f, size, 0f, Tau, Alpha(style.Ink, 0.29f * opacity), Alpha(style.Ink, 0.78f * opacity));
            Arc(b, offset, size * 0.65f, size, 0f, Tau, Alpha(tint, 0.04f), Alpha(tint, 0.47f * opacity));
            Ring(b, offset, size, size * 0.05f, Alpha(rim, 0.89f * opacity));
            if (cancel)
            {
                var a = P(size * 0.25f, size * 0.25f);
                var z = P(a.x, -a.y);
                Stroke(b, offset - a, offset + a, size * 0.078f, rim, rim);
                Stroke(b, offset - z, offset + z, size * 0.078f, rim, rim);
            }
            else if (live) Star(b, offset, size * 0.56f, tint, style);
        }

        #endregion
    }
}
