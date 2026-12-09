using System;
using System.Linq;
using GIC.Battle;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    public static class BuildingPresentationSelfTest
    {
        [MenuItem("Tools/TG/Check building presentation")]
        public static void Run()
        {
            VerifyClock();
            VerifyAssemblyMotion();
            VerifyDamage();
            VerifyShards();
            Debug.Log("[GIC.Buildings] PASS: construction reconciliation, physical assembly, damage tiers and fracture geometry.");
        }

        private static void VerifyAssemblyMotion()
        {
            var building = new BuildingConstructionVisual();
            building.Sync(true, 100, 300, 0, 100f, true);
            float previous = building.BuiltHeight;
            Require(previous > 0f && previous < 0.12f, "A new site must show only its footing.");
            for (int tick = 101; tick <= 300; tick++)
            {
                building.Advance(tick, 0f);
                float height = building.BuiltHeight;
                Require(height >= previous && height - previous < 0.02f && height < 1f,
                    "Footing, walls and roof must grow without ticks or completing early.");
                previous = height;
            }
            building.Sync(false, 100, 300, 10, 300f, false);
            Require(building.BuiltHeight == 1f, "The last section must fit on authoritative completion.");

            Require(BuildingConstructionVisual.TryGetWorkFace(0.16f, 0.17f, out float left) && left < 0f
                && BuildingConstructionVisual.TryGetWorkFace(0.45f, 0.46f, out float right) && right > 0f,
                "Construction dust should appear locally, not around the whole site.");
            Require(!BuildingConstructionVisual.TryGetWorkFace(0.17f, 0.18f, out _)
                && !BuildingConstructionVisual.TryGetWorkFace(0.18f, 0.82f, out _),
                "A passed beat or a reconnect jump must not spray missed construction dust.");
        }

        private static void VerifyClock()
        {
            var live = new BuildingConstructionVisual();
            Require(!live.Active && live.Progress == 1f, "An opening core must start completed.");
            Require(live.Sync(true, 100, 300, 0, 100, true) == ConstructionCue.Started && live.Progress == 0f,
                "Live deployment must start its foundation once.");
            Require(live.Advance(167.5f, 0f) && Near(live.Progress, 0.3375f), "Progress must follow the fractional render tick.");
            Require(live.Sync(true, 100, 300, 2, 140, false) == ConstructionCue.None && Near(live.Progress, 0.3375f),
                "An older snapshot must not pull the construction backwards or replay the foundation.");
            Require(!live.Advance(166f, 1f), "A paused or correcting simulation clock must not advance on wall-clock time.");
            live.Advance(400f, 0f);
            Require(live.Active && live.Progress < 1f, "Visual time alone must not mark a building complete.");
            Require(live.Sync(false, 100, 300, 10, 300, false) == ConstructionCue.Completed && live.Progress == 1f,
                "Completion must be cued by the authoritative state.");
            Require(live.Sync(false, 100, 300, 10, 300, false) == ConstructionCue.None
                && live.Sync(true, 100, 300, 9, 290, false) == ConstructionCue.None && !live.Active,
                "Duplicate completion or a stale in-progress snapshot must not replay construction.");

            var joined = new BuildingConstructionVisual();
            Require(joined.Sync(true, 100, 300, 6, 215, false) == ConstructionCue.None && Near(joined.Progress, 0.6f),
                "A joining view must pick up the already-built height without a deployment burst.");
            Require(joined.Advance(null, 0.5f) && Near(joined.Progress, 0.65f), "A view without a simulation clock must still animate.");
            joined = default;
            Require(joined.Sync(false, 100, 300, 10, 350, false) == ConstructionCue.None && joined.Progress == 1f,
                "A building completed before joining must not play the completion cue.");
        }

        private static void VerifyDamage()
        {
            foreach (var sample in new[] { (76, 0), (75, 1), (51, 1), (50, 3), (26, 3), (25, 7), (0, 7) })
                Require(BuildingConstructionVisual.CornerMask(sample.Item1, 100) == sample.Item2,
                    $"Wrong corner threshold for {sample.Item1} HP.");
            Require(BuildingConstructionVisual.CornerMask(0, 0) == 0
                && BuildingConstructionVisual.CornerMask(int.MaxValue, int.MaxValue) == 0,
                "Corner thresholds must tolerate missing and very large capacity.");
            var cutting = BuildingFractureView.MaskVector(7);
            Require(cutting == new Vector4(1f, 1f, 1f, 0f), "Corner bit order must match the shader.");
        }

        private static void VerifyShards()
        {
            const float height = 0.54f;
            float chipArea = 0.5f * BuildingFractureView.CornerSize * BuildingFractureView.CornerSize;
            var cuts = new Vector4(1f, 0.5f, 1f, 0f);
            var canvas = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            Require(Near(BuildingFractureView.PolygonArea(BuildingFractureView.VisiblePolygon(canvas, 1f, cuts)),
                1f - (2f + 0.25f) * chipArea), "Repaired corner coverage does not match the rendered cut.");
            for (int i = 0; i < 4; i++)
                Require(Near(BuildingFractureView.PolygonArea(BuildingFractureView.CornerTriangle(i)), chipArea),
                    "A newly detached triangle must cover exactly the missing corner.");

            for (int seed = -32; seed < 96; seed++)
            {
                var shards = BuildingFractureView.ShardPolygons(seed).ToArray();
                Require(shards.Length >= 12 && shards.Length <= 24, "Shard count exceeded the visual budget.");
                Require(shards.All(shard => BuildingFractureView.PolygonArea(shard) > 0.002f)
                    && Near(shards.Sum(shard => BuildingFractureView.PolygonArea(shard)), 1f),
                    "Shards must cover the canvas without gaps or overlap.");
                float revealed = shards.Sum(shard => BuildingFractureView.PolygonArea(
                    BuildingFractureView.VisiblePolygon(shard, height, cuts)));
                Require(Near(revealed, height - chipArea), "A collapse must not rebuild corners or show unbuilt wall.");
            }
        }

        private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.00003f;
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
