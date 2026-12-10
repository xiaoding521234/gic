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
            VerifyGeometry();
            var shader = Resources.Load<Shader>("Materials/SkillAimInk");
            Require(shader != null && shader.isSupported, "Aim shader is unavailable");
            Debug.Log("[SkillAimArt] Geometry and resource checks passed");
        }

        internal static void VerifyGeometry()
        {
            var batch = new Batch();
            foreach (float length in new[] { 0.006f, 0.45f, 6f })
            foreach (float width in new[] { 0.18f, 1f, 2.4f })
            {
                batch.Clear();
                Path(batch, length, length, width, Neutral, PathKind.BurstArea);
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
            Path(batch, contact, end, 0.43f, Neutral, PathKind.Projectile);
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
                Seal(batch, radius, Neutral, kind);
                VerifyMesh(batch);
                VerifyRadius(batch, radius);
            }

            batch.Clear();
            Range(batch, 6f, Neutral);
            VerifyMesh(batch);
            float range = 0f;
            foreach (var p in batch.Points)
            {
                Require(p.sqrMagnitude > 5.7f * 5.7f, "Maximum reach is a ring, not an area fill");
                range = Mathf.Max(range, p.magnitude);
            }
            Require(range >= 6f && range < 6.03f, "Reach must match the maximum distance");

            batch.Clear();
            Compass(batch, 238f, 56f, Neutral, portraits: false);
            Thumb(batch, 238f, 56f, new Vector2(0f, 182f), HitGold, live: true, cancel: false);
            VerifyMesh(batch);
            VerifyRadius(batch, 238f);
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
