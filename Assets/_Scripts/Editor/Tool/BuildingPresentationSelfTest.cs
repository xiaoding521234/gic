using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Battle;
using GIC.Data;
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
            VerifyVitalCapacityPresentation();
            VerifyAssemblyMotion();
            VerifyDamage();
            VerifyShards();
            VerifyLighting();
            VerifyBuildingArtwork();
            VerifyArticulatedBuildings();
            Debug.Log("[GIC.Buildings] PASS: construction, fracture, daylight, building artwork and footprints.");
        }

        private static void VerifyVitalCapacityPresentation()
        {
            Require(BattleOverheadBars.TickSegments(1000, 100, 2000) == 10,
                "HP must use 100 points per tick below the high-capacity threshold.");
            Require(BattleOverheadBars.TickSegments(2000, 100, 2000) == 2,
                "HP must switch to 10x tick values at 2000.");
            Require(BattleOverheadBars.TickSegments(100, 10, 200) == 10,
                "Energy must use 10 points per tick below the high-capacity threshold.");
            Require(BattleOverheadBars.TickSegments(200, 10, 200) == 2,
                "Energy must switch to 10x tick values at 200.");

            var config = AssetDatabase.LoadAssetAtPath<UnitConfig>("Assets/Resources/Configs/UnitConfig.asset");
            Require(config != null, "Missing unit asset for default defense check.");
            var building = config.unitDataList.First(x => x != null && x.unitType == UnitType.Building);
            var character = config.unitDataList.First(x => x != null && x.unitType == UnitType.Character);
            Require(building.GetEffectiveDefense() == 50 && character.GetEffectiveDefense() == 20,
                "Building and character default defenses must be 50 and 20.");
        }

        private static void VerifyLighting()
        {
            var dawn = BattleDaylight.Sample(360f);
            var day = BattleDaylight.Sample(720f);
            var sunset = BattleDaylight.Sample(1110f);
            var night = BattleDaylight.Sample(1380f);
            Require(BattleDaylight.MinutesAtSecond(0) == 360f && BattleDaylight.MinutesAtSecond(1080) == 0f,
                "Lighting must follow the 06:00 battle clock through midnight.");
            Require(dawn.Lamps > 0f && dawn.Lamps < 1f && day.Lamps == 0f && sunset.Lamps > 0f && night.Lamps == 1f,
                "Windows must dim at dawn and switch on gradually at dusk.");
            Require(dawn.Ambient.x > dawn.Ambient.z && day.Ambient == Vector3.one
                && night.Ambient.z > night.Ambient.x && night.KeyStrength < day.KeyStrength
                && Vector3.Dot(day.Key, night.Key) < 0.9f,
                "The board needs a warm dawn, clear day and a cooler, weaker moon from another direction.");
            for (float m = 0f; m < 1440f; m += 0.5f)
            {
                var a = BattleDaylight.Sample(m);
                var b = BattleDaylight.Sample(m + 0.5f);
                Require(a.Lamps >= 0f && a.Lamps <= 1f && Near(a.Key.sqrMagnitude, 1f)
                    && (a.Ambient - b.Ambient).sqrMagnitude < 0.00015f && Mathf.Abs(a.Lamps - b.Lamps) < 0.014f,
                    "Light must interpolate continuously, including across midnight.");
            }
            Require(BattleDaylight.LampPower(1f, true, 0f, false) == 0f && BattleDaylight.LampPower(1f, false, 0f, true) == 0f
                && BattleDaylight.LampPower(0f, false, 0f, false) == 0f && BattleDaylight.LampPower(1f, false, 0f, false) == 1f
                && BattleDaylight.LampPower(1f, false, 0.7f, false) < 1f,
                "Building lamps must be off during construction/collapse and weaken with damage.");
        }

        private static void VerifyBuildingArtwork()
        {
            var config = AssetDatabase.LoadAssetAtPath<UnitConfig>("Assets/Resources/Configs/UnitConfig.asset");
            Require(config != null, "Missing unit asset.");
            var buildings = config.unitDataList.Where(x => x != null && x.unitType == UnitType.Building).ToArray();
            Require(buildings.Length >= 6, "Building art check must cover the playable set.");
            foreach (var data in buildings)
            {
                string label = data.unitName.ToString();
                Require(data.建筑模型 == null && data.立牌图 != null && data.立牌动画视频 == null
                    && data.avatar != null && data.nameCard != null && data.cards?.Count > 0 && data.cards.All(x => x != null),
                    $"{label}: missing a static standee, avatar, card art or namecard.");
                var emission = data.buildingEmission;
                Require(emission != null && emission.width == data.立牌图.rect.width && emission.height == data.立牌图.rect.height,
                    $"{label}: lamp texture must align to the full standee rect.");
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(emission)) as TextureImporter;
                Require(importer != null && importer.sRGBTexture && importer.npotScale == TextureImporterNPOTScale.None,
                    $"{label}: lamp texture must preserve its painted colors and dimensions.");
            }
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

        private static void VerifyArticulatedBuildings()
        {
            var config = AssetDatabase.LoadAssetAtPath<UnitConfig>("Assets/Resources/Configs/UnitConfig.asset");
            foreach (var unit in config.unitDataList.Where(u => u != null && BuildingMotion.Key(u.unitName) != null))
            {
                var art = BuildingMotion.Get(unit.unitName);
                Require(art != null && art.FeatureIndex >= 0, $"{unit.unitName}: missing the shared artwork and joint layout.");
                VerifyPaintedFootprint(unit, art);
                for (int i = 0; i < art.Art.parts.Length; i++)
                {
                    var part = art.Art.parts[i];
                    if (part.id == "shell") continue;
                    BuildingMotion.Pose At(float progress, float night, float wear = 0f, float opening = 0f)
                        => BuildingMotion.Sample(part, i, progress, 0f, night, wear, 0f, opening);
                    string label = $"{unit.unitName} / {part.id}";
                    float lastHeight = float.PositiveInfinity;
                    for (int step = 0; step <= 64; step++)
                    {
                        var pose = At(Mathf.Lerp(part.start, part.end, step / 64f), 1f, wear: .74f);
                        Require(pose.Shift.x == 0f && pose.Roll == 0f && pose.Scale.x == 1f && pose.Wind == 0f,
                            $"{label}: assembly must stay aligned with the installed joint.");
                        Require(pose.Shift.y >= 0f && pose.Shift.y <= lastHeight + 1e-6f,
                            $"{label}: a part must settle without bouncing.");
                        if (part.id == "base") Require(pose.Shift.y == 0f && pose.Scale.y == 1f, $"{label}: the footing must reveal in place.");
                        lastHeight = pose.Shift.y;
                    }
                    Require(Near(lastHeight, 0f), $"{label}: a seated part must reach its installed height.");
                    Require(At(.1f, 1f).Lamp == 0f, "An unfinished building must not leak window light.");
                    Require(At(1f, 1f).Lamp > 0f, "An intact building should respond to night light.");
                    if (part.id != "base")
                        Require(At(part.start, 0f).Alpha == 0f, $"{label}: unrealized parts must not enter the rendered mesh.");
                    if (part.motion == "door") Require(At(1f, 0f, opening: 1f).Scale.x < .25f, "The gate must hinge open.");
                    if (!part.IdleOverlay && part.motion != "crystal")
                    {
                        var damaged = At(1f, 1f, wear: .74f);
                        Require(damaged.Shift == Vector2.zero && damaged.Roll == 0f, $"{label}: damage must not shift a standing frame.");
                    }
                    if (part.wear > .3f)
                        Require(At(1f, 1f, .74f).Damage > At(1f, 1f, .23f).Damage && At(1f, 1f).Damage == 0f,
                            "Damage must accumulate and then clear with HP restoration.");
                }
            }
        }

        private static void VerifyPaintedFootprint(UnitConfig.UnitData unit, BuildingMotion art)
        {
            var footing = art.Art.parts.Single(part => part.id == "base");
            var spriteSize = unit.立牌图.bounds.size;
            float height = UnitView.StandeeCanvasHeight(BattlePlayer.DefaultFullBodyStandeeScale * unit.额外缩放, unit.立牌主体占比);
            float paintedWidth = footing.Canvas.width * spriteSize.x / spriteSize.y * height;
            float diameter = unit.受击圆柱直径;
            // Allow the painted steps to extend past the contact circle, but keep the two comparable.
            Require(diameter > 0f && diameter >= paintedWidth * .80f && diameter <= paintedWidth * 1.12f,
                $"{unit.unitName}: collision diameter {diameter:F2} does not match the painted footing ({paintedWidth:F2} wide).");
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

            var polygon = new List<Vector2>();
            var scratch = new List<Vector2>();
            // The input triangles represent separate painted parts in a half-built layered frame.
            var a = new Vector2(-.012f, .18f);
            var b = new Vector2(.27f, .62f);
            var c = new Vector2(.91f, .27f);
            var upper = new Vector2(.57f, .745f);
            float layeredArea = BuildingFractureView.PolygonArea(new[] { a, b, c })
                + BuildingFractureView.PolygonArea(new[] { c, b, upper });
            var visible = new Rect(-.012f, .18f, .94f, .565f);
            for (int seed = -32; seed < 96; seed++)
            {
                var shards = BuildingFractureView.ShardPolygons(seed, new Rect(0f, 0f, 1f, 1f), .9f, false).ToArray();
                Require(shards.Length >= 70 && shards.Length <= BuildingFractureView.DesktopShardLimit, "Expected dozens of independent shards.");
                Require(shards.All(shard => BuildingFractureView.PolygonArea(shard) > .0001f)
                    && Near(shards.Sum(shard => BuildingFractureView.PolygonArea(shard)), 1f),
                    "Shards must cover the canvas without gaps or overlap.");
                float revealed = shards.Sum(shard => BuildingFractureView.PolygonArea(
                    BuildingFractureView.VisiblePolygon(shard, height, cuts)));
                Require(Near(revealed, height - chipArea), "A collapse must not rebuild corners or show unbuilt wall.");

                var layered = BuildingFractureView.ShardPolygons(seed, visible, .7f, true).ToArray();
                Require(layered.Length >= 30 && layered.Length <= BuildingFractureView.MobileShardLimit,
                    "A partially built standee must still fragment within the mobile budget.");
                float paintedArea = 0f;
                int split = 0;
                foreach (var shard in layered)
                {
                    BuildingFractureView.ClipFacet(a, b, c, shard, ref polygon, ref scratch);
                    float lower = BuildingFractureView.PolygonArea(polygon);
                    BuildingFractureView.ClipFacet(c, b, upper, shard, ref polygon, ref scratch);
                    float higher = BuildingFractureView.PolygonArea(polygon);
                    paintedArea += lower + higher;
                    if (lower > .00001f && higher > .00001f) split++;
                }
                Require(split > 0 && Near(paintedArea, layeredArea), "Shards must cut across parts yet only cover the geometry already on screen.");
            }
        }

        private static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.00003f;
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
