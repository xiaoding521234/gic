using System;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    internal static class BattleTerrainPaletteSelfTest
    {
        internal static void VerifyBrush()
        {
            var map = MakeMap();
            map.ApplyTerrainChange(6, 8, TileType.Water);
            map.ApplyTerrainChange(10, 8, TileType.None);
            var cells = new BattleTerrainStamp[map.TerrainWidth * map.TerrainHeight];
            var stamp = new BattleTerrainStamp { finish = BattleTerrainFinish.Granite, coverage = 224, tint = new Color32(194, 208, 214, 237) };
            var cell = new Vector2Int(8, 8);
            var changed = BattleTerrainPaletteBrush.Apply(map, cells, cell, cell, 0, stamp, true, false, false);
            Require(changed.x == 8 && changed.y == 8 && changed.width == 1 && changed.height == 1
                && Get(8, 8).HasFinish && Get(8, 8).tint.a == 0 && Get(9, 8).IsEmpty, "A finish-only dot must not tint or write its neighbours.");
            BattleTerrainPaletteBrush.Apply(map, cells, new Vector2Int(4, 8), new Vector2Int(11, 8), 0, stamp, true, true, false);
            for (int x = 4; x <= 11; x++)
            {
                var actual = Get(x, 8);
                Require(x == 10 ? actual.IsEmpty : actual.tint.Equals(stamp.tint) && actual.HasFinish == (x != 6),
                    "The stroke skipped a cell or wrote finish into water/void.");
            }
            BattleTerrainPaletteBrush.Apply(map, cells, cell, cell, 1, stamp, false, true, false);
            Require(Get(8, 7).tint.a > 0 && Get(8, 9).tint.a > 0 && Get(7, 7).IsEmpty && Get(9, 9).IsEmpty,
                "Brush radius should follow a disc in cell coordinates.");
            BattleTerrainPaletteBrush.Apply(map, cells, cell, cell, 0, default, false, true, true);
            Require(Get(8, 8).HasFinish && Get(8, 8).tint.a == 0 && Get(9, 8).tint.a == stamp.tint.a,
                "Erasing tint must not erase finish or neighbouring tint.");
            BattleTerrainPaletteBrush.Apply(map, cells, cell, cell, 0, default, true, true, true);
            Require(Get(8, 8).IsEmpty, "Erasing both channels did not restore the original surface.");

            BattleTerrainStamp Get(int x, int z) => cells[z * map.TerrainWidth + x];
        }

        internal static void VerifySampler()
        {
            var live = MakeMap();
            live.ApplyTerrainChange(11, 8, TileType.Water);
            var opening = live.Clone();
            var stamps = new BattleTerrainStamp[live.TerrainWidth * live.TerrainHeight];
            stamps[8 * live.TerrainWidth + 8] = new BattleTerrainStamp
                { finish = BattleTerrainFinish.Granite, coverage = 255, tint = new Color32(151, 174, 209, 255) };
            stamps[8 * live.TerrainWidth + 11] = new BattleTerrainStamp
                { finish = BattleTerrainFinish.DryMeadow, coverage = 255, tint = new Color32(72, 217, 205, 240) };
            var brush = new BattleGroundPaint(live, stamps, opening);
            var centre = At(brush, 8, 8);
            var neighbour = At(brush, 9, 8);
            Require(centre.Tint.w > 0.67f && centre.Finishes.x > 0.67f && neighbour.Tint.w < 0.24f
                && centre.WaterTint.w == 0f && At(brush, 6, 8).Tint.w == 0f,
                "A single-cell tint must have a recognisable centre without recolouring distant cells or the lake surface.");
            var left = brush.Sample(0.2499f, 0.125f);
            var right = brush.Sample(0.2501f, 0.125f);
            Require(left.Tint.w > 0.04f && right.Tint.w > 0.04f && Mathf.Abs(left.Tint.w - right.Tint.w) < 0.004f,
                "The authoring brush still shows a hard grid line.");
            var lake = At(brush, 11, 8);
            Require(lake.WaterTint.w > 0.62f && lake.Tint.w == 0f && lake.Finishes.w == 0f,
                "Water dye leaked into the dry-land/vegetation channel or water gained a land finish.");
            live.ApplyTerrainChange(11, 8, TileType.ThinIce);
            Require(Mathf.Approximately(At(new BattleGroundPaint(live, stamps, opening), 11, 8).WaterTint.w, lake.WaterTint.w),
                "The ice overlay destroyed the authored water colour below it.");
            live.ApplyTerrainChange(11, 8, TileType.Sand);
            live.ApplyTerrainChange(8, 8, TileType.Dirt);
            brush = new BattleGroundPaint(live, stamps, opening);
            Require(At(brush, 11, 8).WaterTint.w == 0f && At(brush, 11, 8).Tint.w == 0f
                && At(brush, 8, 8).Tint.w == 0f && At(brush, 8, 8).Finishes.x == 0f,
                "Replacing gameplay terrain must stop using the opening paint on that cell.");
            live.ApplyTerrainChange(8, 8, TileType.Grassland);
            Require(Mathf.Approximately(At(new BattleGroundPaint(live, stamps, opening), 8, 8).Tint.w, centre.Tint.w),
                "Restoring the opening terrain should restore the corresponding art.");

            for (int i = 0; i < stamps.Length; i++) stamps[i] = new BattleTerrainStamp
                { finish = (BattleTerrainFinish)(i % (int)BattleTerrainFinish.DryMeadow + 1), coverage = 255, tint = new Color32(141, 149, 128, 255) };
            brush = new BattleGroundPaint(live, stamps);
            for (int z = 0; z <= 48; z++)
            for (int x = 0; x <= 48; x++)
            {
                var paint = brush.Sample(x / 12f - 2f, z / 12f - 2f);
                Require(Mathf.Abs(Weight(paint.Low, paint.High, paint.Finishes) - 1f) < 1e-5f
                    && Mathf.Abs(paint.Tint.w - 1f) < 1e-5f, "Mixed original and new finish weights are not normalised, including at map edges.");
            }

            static BattleGroundPaint.Paint At(BattleGroundPaint paint, int x, int z) => paint.Sample((x + 0.5f) / 4f - 2f, (z + 0.5f) / 4f - 2f);
        }

        internal static void VerifySpanRoundTrip()
        {
            var art = ScriptableObject.CreateInstance<BattleTerrainArt>();
            try
            {
                var cells = new BattleTerrainStamp[8 * 4];
                cells[5] = cells[6] = cells[7] = cells[8] = new BattleTerrainStamp { finish = BattleTerrainFinish.Moss, coverage = 197 };
                cells[19] = new BattleTerrainStamp { tint = new Color32(105, 172, 143, 75) };
                art.SetCells(8, 4, cells);
                bool valid = art.TryExpand(8, 4, out var restored);
                Require(!art.TryExpand(4, 8, out _) && valid && restored.Length == cells.Length, "A span grid must not be silently transposed.");
                for (int i = 0; i < cells.Length; i++) Require(cells[i].Equals(restored[i]), "Sparse span round-trip changed a cell.");

                using var serialized = new SerializedObject(art);
                var spans = serialized.FindProperty("_spans");
                Require(spans != null && spans.arraySize == 2, "Identical contiguous paint should be stored as one span.");
                spans.GetArrayElementAtIndex(1).FindPropertyRelative("first").intValue = 5;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Require(!art.TryExpand(8, 4, out _), "Overlapping spans should be rejected, not applied in an arbitrary order.");
                spans.GetArrayElementAtIndex(1).FindPropertyRelative("first").intValue = 32;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Require(!art.TryExpand(8, 4, out _), "Out-of-bounds spans should be rejected before expanding.");
            }
            finally { UnityEngine.Object.DestroyImmediate(art); }
        }

        internal static BattleTerrainStamp[] VerifyArtAsset(BattleMapConfig config, BattleMapData map)
        {
            if (config.terrainArt == null || !config.terrainArt.TryExpand(map.TerrainWidth, map.TerrainHeight, out var stamps))
                throw new InvalidOperationException("Starfell Lake's imported terrain art is missing or malformed.");
            VerifyStarfellComposition(map, stamps);
            var unpainted = UnityEngine.Object.Instantiate(config);
            try
            {
                unpainted.terrainArt = null;
                Require(BattleJsonSerializer.Instance.Serialize(unpainted.BuildData()) == BattleJsonSerializer.Instance.Serialize(map),
                    "Removing the presentation asset changed the opening network/replay map.");
            }
            finally { UnityEngine.Object.DestroyImmediate(unpainted); }
            return stamps;
        }

        internal static void VerifyStarfellComposition(BattleMapData map, BattleTerrainStamp[] stamps)
        {
            var use = new int[(int)BattleTerrainFinish.DryMeadow + 1];
            int waterTints = 0, dryTints = 0;
            for (int i = 0; i < stamps.Length; i++)
            {
                var tile = map.GetBaseTerrain(i % map.TerrainWidth, i / map.TerrainWidth);
                var stamp = stamps[i];
                if (BattleTerrainSurface.IsWater(tile))
                {
                    Require(!stamp.HasFinish, "An authored land finish was applied to a lake cell.");
                    if (stamp.tint.a != 0) waterTints++;
                }
                else if (stamp.tint.a != 0) dryTints++;
                if (stamp.HasFinish) use[(int)stamp.finish]++;
            }
            Require(waterTints > 30 && dryTints > 60, "Starfell needs both underwater and dry-land pigment.");
            for (int i = (int)BattleTerrainFinish.Granite; i < use.Length; i++)
                Require(use[i] > 12, "One of the authored shoreline/meadow finishes is missing.");
        }

        internal static float Weight(Vector4 low, Vector4 high, Vector4 finish)
            => low.x + low.y + low.z + low.w + high.x + high.y + high.z + finish.x + finish.y + finish.z + finish.w;

        private static BattleMapData MakeMap()
        {
            var map = new BattleMapData { width = 4, height = 4, terrainTiles = new System.Collections.Generic.List<int>() };
            for (int i = 0; i < 16; i++) map.tiles.Add((int)TileType.Grassland);
            for (int i = 0; i < 256; i++) map.terrainTiles.Add((int)TileType.Grassland);
            return map;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
