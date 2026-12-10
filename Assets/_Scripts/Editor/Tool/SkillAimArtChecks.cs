using System;
using GIC.Battle;
using UnityEditor;
using UnityEngine;
using static GIC.Battle.AimIndicatorArt;

namespace GIC.Editor
{
    /// <summary>Checks visual geometry independently of the hit resolver.</summary>
    internal static class SkillAimArtChecks
    {
        [MenuItem("Tools/TG/Skill Aim Geometry Check")]
        private static void Run()
        {
            var profile = Resources.Load<AimIndicatorStyle>(AimIndicatorStyle.ResourcePath);
            Require(profile != null, "Default aim style resource is unavailable");
            VerifyGeometry(AimIndicatorStyle.Resolve(profile));
            VerifyStyleOverrides();
            var shader = Resources.Load<Shader>("Materials/SkillAimInk");
            Require(shader != null && shader.isSupported, "Aim shader is unavailable");
            Debug.Log("[SkillAimArt] Geometry, style and resource checks passed");
        }

        internal static void VerifyGeometry(AimIndicatorStyle.Settings style)
        {
            var batch = new Batch();
            var neutral = style.Neutral;
            foreach (float length in new[] { 0.006f, 0.45f, 6f })
            foreach (float width in new[] { 0.18f, 1f, 2.4f })
            {
                batch.Clear();
                Path(batch, style, length, length, width, neutral, PathKind.BurstArea);
                VerifyMesh(batch);
                float across = 0f, forward = 0f;
                foreach (var p in batch.Points)
                {
                    Require(p.x >= -0.0001f && p.x <= length + 0.0001f, "Rectangle extends past the clipped segment");
                    across = Mathf.Max(across, Mathf.Abs(p.y));
                    forward = Mathf.Max(forward, p.x);
                }
                Require(Mathf.Abs(across - width * 0.5f) < 0.0001f && Mathf.Abs(forward - length) < 0.0001f,
                    "Rectangle does not match the skill width or endpoint");
            }

            batch.Clear();
            const float contact = 1.73f, end = 5.86f;
            Path(batch, style, contact, end, style.DirectionGlyphWidth, neutral, PathKind.Projectile);
            VerifyMesh(batch);
            bool arrowTip = false, hint = false;
            for (int i = 0; i < batch.Points.Count; i++)
            {
                var p = batch.Points[i];
                Require(p.x >= 0f && p.x <= end + 0.0001f, "Feather extends past the clipped endpoint");
                arrowTip |= Mathf.Abs(p.x - contact) < 0.0001f && p.y == 0f && batch.Colors[i].a > 0.6f;
                if (p.x <= contact + 0.0001f) continue;
                Require(Mathf.Abs(p.y) < 0.016f && batch.Colors[i].a <= 0.35f, "Only the faint axis hint may extend past contact");
                hint = true;
            }
            Require(hint && arrowTip, "Contact must end the arrow and weaken the remaining reach");

            foreach (SealKind kind in Enum.GetValues(typeof(SealKind)))
            foreach (float radius in new[] { 0.25f, 1.5f, 6f })
            {
                batch.Clear();
                Seal(batch, style, radius, neutral, kind);
                VerifyMesh(batch);
                VerifyRadius(batch, radius);
            }

            batch.Clear();
            const float reach = 6f;
            float inner = reach - 3f * style.EdgeStroke;
            Range(batch, style, reach, neutral);
            VerifyMesh(batch);
            float range = 0f;
            foreach (var p in batch.Points)
            {
                Require(p.sqrMagnitude > inner * inner, "Maximum reach is a ring, not an area fill");
                range = Mathf.Max(range, p.magnitude);
            }
            Require(Mathf.Abs(range - (reach + style.EdgeStroke * 0.45f)) < 0.001f, "Range trim exceeds its visual allowance");

            batch.Clear();
            Compass(batch, style, 238f, 56f, neutral, portraits: false);
            Thumb(batch, style, 238f, 56f, new Vector2(0f, 182f), style.Hit, live: true, cancel: false);
            VerifyMesh(batch);
            VerifyRadius(batch, 238f);
        }

        private static void VerifyStyleOverrides()
        {
            var asset = ScriptableObject.CreateInstance<AimIndicatorStyle>();
            try
            {
                var original = AimIndicatorStyle.Resolve(asset);
                var ink = new Color(0.12f, 0.18f, 0.32f);
                using var serialized = new SerializedObject(asset);
                serialized.FindProperty("_settings._ink").colorValue = ink;
                serialized.FindProperty("_settings._edgeStroke").floatValue = 0.12f;
                serialized.FindProperty("_settings._areaFill").floatValue = 0f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var variant = AimIndicatorStyle.Resolve(asset);
                Require(original.Ink != variant.Ink && original.EdgeStroke != variant.EdgeStroke,
                    "Existing HUD settings should not change when the style asset is edited");
                VerifyGeometry(variant);

                var batch = new Batch();
                Path(batch, variant, 4f, 4f, 1f, variant.Neutral, PathKind.BurstArea);
                Require(batch.Colors[0].a == 0f, "The rectangle should honor the profile's area fill");
                batch.Clear();
                Compass(batch, variant, 238f, 56f, variant.Neutral, portraits: false);
                Require(batch.Colors[0].r == ink.r && batch.Colors[0].g == ink.g && batch.Colors[0].b == ink.b,
                    "The touch compass should honor the shared palette");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        private static void VerifyRadius(Batch batch, float radius)
        {
            float max = 0f;
            foreach (var p in batch.Points) max = Mathf.Max(max, p.magnitude);
            Require(Mathf.Abs(max - radius) < 0.001f, "Circle does not match its radius");
        }

        private static void VerifyMesh(Batch batch)
        {
            Require(batch.Points.Count > 0 && batch.Points.Count == batch.Colors.Count && batch.Points.Count < 4096,
                "Invalid vertex count or color channel");
            Require(batch.Indices.Count > 0 && batch.Indices.Count % 3 == 0, "Invalid triangle index count");
            foreach (int i in batch.Indices) Require(i >= 0 && i < batch.Points.Count, "Index outside vertex buffer");
            foreach (var p in batch.Points) Require(!float.IsNaN(p.sqrMagnitude) && !float.IsInfinity(p.sqrMagnitude), "Non-finite vertex");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
