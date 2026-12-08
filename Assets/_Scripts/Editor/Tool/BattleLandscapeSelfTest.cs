using System;
using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    internal static class BattleLandscapeSelfTest
    {
        internal static void VerifyAuthoring(BattleMapConfig star, BattleMapData map)
        {
            Check(star.landscape != null && star.landscape.backdropMetres > 0, "Starfell has no landscape profile.");
            var layout = new BattleLandscape(map, star.landscape);
            var surface = new BattleTerrainSurface(map, 0.5f, 0.36f, landscape: layout);
            int shallow = 0, deep = 0, wet = 0;
            float max = 0f;
            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
            {
                if (!BattleTerrainSurface.IsWater(map.GetBaseTerrain(x, z))) continue;
                int a = x * surface.Steps + surface.Steps / 2, b = z * surface.Steps + surface.Steps / 2;
                float depth = surface.LakePaint(a, b).w;
                wet++;
                if (depth < 0.25f) shallow++;
                if (depth > 0.42f) deep++;
                max = Mathf.Max(max, depth);
                Check(depth >= 0.0255f * BattleTerrainSurface.WaveFade(surface.ShoreDistance(a, b)) - 1e-5f,
                    "A wave trough intersects the new lake bed.");
            }
            Check(wet > 0 && shallow >= wet / 2 && deep > 0 && deep < wet / 3 && max < 1.02f,
                $"Starfell should be mostly shoal with localized channels; {shallow}/{wet} shallow, {deep} deeper (max {max:F2}m).");
            var rim = surface.LatticePosition(0, map.TerrainHeight, surface.GroundHeight(0, map.TerrainHeight));
            float rimZ = rim.z + map.height * 0.5f;
            float apronHeight = layout.LandHeight(0f, rimZ, 0.5f, layout.Sample(0f, rimZ, false));
            Check(Mathf.Abs(rim.x + map.width * 0.5f) < 1e-5f && Mathf.Abs(rim.y - apronHeight) < 1e-5f,
                "The dry board edge must meet the apron, without moving logical cell centres.");
            Check(!surface.TryPick(new Ray(new Vector3(-map.width * 0.5f - 1f, 15f, 0f), Vector3.down), out _),
                "The backdrop is not a playable location.");
            var start = map.spawnCenters[0];
            float gx = start.x + 0.5f, gz = start.y + 0.5f;
            Check(surface.TrySampleWorld(gx, gz, out float floor, out _, out bool lake) && !lake,
                "The landscape moved an opening spawn into water.");
            var ground = new Vector3(gx - map.width * 0.5f, floor, gz - map.height * 0.5f);
            Check(surface.TryPick(new Ray(ground + new Vector3(0f, 3f, 0f), Vector3.down), out var hit)
                && (hit - ground).sqrMagnitude < 1e-7f, "Authored relief broke visual picking.");
            bool submerged = false, backdrop = false, landmark = false;
            foreach (var p in layout.Props)
            {
                submerged |= p.Kind == BattleSceneryKind.RiverStone;
                backdrop |= !layout.IsPlayable(p.Position);
                landmark |= p.Kind == BattleSceneryKind.Waystone;
            }
            Check(submerged && backdrop && landmark, "Missing Starfell river stones, outlying props or the island landmark.");

            var custom = ScriptableObject.CreateInstance<BattleMapConfig>();
            try
            {
                BattleMapWorkshopData.MakeTemplate(custom, "Different dimensions", 21, 12, true);
                var draft = custom.BuildData();
                Check(draft.width == 21 && draft.height == 12 && draft.TerrainHeight == 48, "The workshop transposed or resized its template.");
                var message = BattleMapWorkshopData.Validate(draft);
                Check(message == null, "Template is not playable: " + message);
                var json = BattleJsonSerializer.Instance.Serialize(draft);
                custom.landscape = star.landscape;
                _ = new BattleLandscape(draft, custom.landscape);
                Check(json == BattleJsonSerializer.Instance.Serialize(custom.BuildData()), "Landscape data leaked into battle simulation or protocol.");
                var cells = BattleMapWorkshopData.EditableRows(custom, draft);
                Check(BattleMapWorkshopData.Paint(cells, new Vector2Int(8, 3), new Vector2Int(13, 3), 0, 'A', null)
                    && cells[3][8] == 'A' && cells[3][10] == 'A' && cells[3][13] == 'A' && cells[4][10] != 'A',
                    "Brush skipped across cells or changed an unpainted row.");
            }
            finally { UnityEngine.Object.DestroyImmediate(custom); }
        }

        internal static void VerifyIce(BattleMapData source)
        {
            var map = source.Clone();
            var cell = default(BattleCell);
            bool found = false;
            for (int z = 0; !found && z < map.TerrainHeight; z++)
            for (int x = 0; !found && x < map.TerrainWidth; x++)
                if (BattleMapData.IsWater(map.GetBaseTerrain(x, z))) { cell = new BattleCell(x, z); found = true; }
            Check(found, "Cannot test water ice without a water cell.");

            using var fx = new BattleLakeIce(map);
            var tile = map.GetTerrain(cell.x, cell.y);
            map.ApplyTerrainChange(cell.x, cell.y, TileType.ThinIce);
            fx.SetCell(cell.x, cell.y, true, 10);
            fx.Advance(10);
            Check(map.IsTerrainPassable(cell.x, cell.y, ForceType.Walk) && fx.SampleCell(cell.x, cell.y).r == 0,
                "Support must update before visual crystallization.");
            fx.Advance(10.16);
            var frozen = fx.SampleCell(cell.x, cell.y);
            Check(frozen.r > 0 && frozen.r < 255 && frozen.g > 0 && frozen.b == 0, "Freeze did not animate any coverage or flash.");

            map.ApplyTerrainChange(cell.x, cell.y, map.MeltedTerrain(cell.x, cell.y));
            fx.SetCell(cell.x, cell.y, false, 10.16);
            fx.Advance(10.16);
            Check(Mathf.Abs(fx.SampleCell(cell.x, cell.y).r - frozen.r) <= 1 && map.GetTerrain(cell.x, cell.y) == tile,
                "Reversing a transition jumped or changed the water underneath.");
            fx.Advance(10.34);
            var melting = fx.SampleCell(cell.x, cell.y);
            Check(melting.r < frozen.r && melting.b > 0 && melting.g == 0, "Thaw must break up partially frozen coverage.");
            fx.Advance(11.2);
            Check(!fx.HasIce && fx.SampleCell(cell.x, cell.y).r == 0, "Late fragments remained on clear water.");

            map.ApplyTerrainChange(cell.x, cell.y, TileType.ThinIce);
            fx.SnapTo(map);
            Check(fx.HasIce && fx.SampleCell(cell.x, cell.y).r == 255 && fx.SampleCell(cell.x, cell.y).g == 0,
                "Loading existing ice should not replay an impact.");
            fx.SnapTo(source);
            Check(!fx.HasIce && map.GetTerrain(cell.x, cell.y) == TileType.ThinIce,
                "Switching views must not modify main-world ice.");
        }

        private static void Check(bool ok, string context)
        {
            if (!ok) throw new InvalidOperationException(context);
        }
    }
}
