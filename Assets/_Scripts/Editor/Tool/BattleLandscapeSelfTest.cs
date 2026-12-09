using System;
using System.Collections.Generic;
using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    internal static class BattleLandscapeSelfTest
    {
        internal static void VerifyAuthoring(BattleMapConfig star, BattleMapData map)
        {
            Check(star.landscape != null, "Starfell has no landscape profile.");
            var layout = new BattleLandscape(map, star.landscape);
            const float land = 0.5f, water = land - BattleTerrainSurface.MaxWaterDrop;
            var surface = new BattleTerrainSurface(map, land, water, landscape: layout);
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
            Check(!surface.TryPick(new Ray(new Vector3(-map.width * 0.5f - 1f, 15f, 0f), Vector3.down), out _),
                "A point outside the board must not hit terrain.");
            var start = map.spawnCenters[0];
            float gx = start.x + 0.5f, gz = start.y + 0.5f;
            Check(surface.TrySampleWorld(gx, gz, out float floor, out _, out bool lake) && !lake && Mathf.Abs(floor - land) < 1e-5f,
                "The opening spawn is not on the flat plane.");
            var ground = new Vector3(gx - map.width * 0.5f, floor, gz - map.height * 0.5f);
            Check(surface.TryPick(new Ray(ground + new Vector3(0f, 3f, 0f), Vector3.down), out var hit)
                && (hit - ground).sqrMagnitude < 1e-7f, "Landscape paint broke visual picking.");
            bool submerged = false, trees = false, landmark = false;
            foreach (var p in layout.Props)
            {
                Check(layout.IsPlayable(p.Position), "A decoration was placed outside the board.");
                submerged |= p.Kind == BattleSceneryKind.RiverStone;
                trees |= p.Kind == BattleSceneryKind.JadeGrove || p.Kind == BattleSceneryKind.GoldenGrove;
                landmark |= p.Kind == BattleSceneryKind.Waystone;
            }
            Check(submerged && trees && landmark, "Missing Starfell river stones, trees or the island landmark.");
            VerifyOldStamps(map, gx, gz, land, water);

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

        private static void VerifyOldStamps(BattleMapData map, float gx, float gz, float land, float water)
        {
            var profile = ScriptableObject.CreateInstance<BattleLandscapeProfile>();
            try
            {
                var point = new Vector2(gx, gz);
                var radius = new Vector2(5f, 5f);
                profile.landforms.Add(new BattleLandform { kind = BattleLandformKind.None, center = point, radii = radius, strength = 6f });
                profile.landforms.Add(new BattleLandform { kind = BattleLandformKind.Rock, center = point, radii = radius, strength = 6f });
                profile.scenery.Add(new BattleSceneryPatch { center = new Vector2(-1f, gz), radii = radius, count = 1, scale = 2f });
                var layout = new BattleLandscape(map, profile);
                var surface = new BattleTerrainSurface(map, land, water, landscape: layout);
                Check(layout.Props.Count == 0 && layout.Sample(gx, gz, false).Rock > 0.9f
                    && surface.TrySampleWorld(gx, gz, out float height, out _, out _) && Mathf.Abs(height - land) < 1e-5f,
                    "Legacy relief must not lift the land or restore props outside the board.");
            }
            finally { UnityEngine.Object.DestroyImmediate(profile); }
        }

        internal static void VerifyVegetation()
        {
            var map = new BattleMapData { width = 4, height = 3 };
            for (int z = 0; z < map.height; z++)
            for (int x = 0; x < map.width; x++)
                map.tiles.Add((int)(x == 3 ? TileType.Water : TileType.Grassland));
            var profile = ScriptableObject.CreateInstance<BattleLandscapeProfile>();
            var owner = new GameObject("Vegetation geometry check");
            try
            {
                profile.scenery.Add(new BattleSceneryPatch { kind = BattleSceneryKind.JadeGrove, center = new Vector2(1.5f, 1.5f),
                    radii = Vector2.one, count = 1, scale = 0.6f });
                var board = owner.AddComponent<BattleBoard>();
                var yaw = Quaternion.Euler(0f, 23f, 0f);
                const float tilt = 49f;
                board.UseStandeeOrientation(yaw, tilt);
                board.UseTerrainArt(null, profile);
                board.UseTileVisuals(Resources.Load<TileVisualsConfig>("Configs/TileVisualsConfig"));
                board.Build(map);
                board.RebuildGrassDecor((x, z) => x == 1 && z == 1, null);
                var normal = yaw * Quaternion.Euler(tilt, 0f, 0f) * Vector3.back;
                var tree = FindMesh("Landscape props");
                var grass = FindMesh("Blades");
                var far = FindMesh("Blades LOD");
                Check(tree != null && tree.vertexCount > 0 && grass != null && far != null, "Missing tree or meadow mesh.");
                foreach (var n in tree.normals)
                    Check(Vector3.Dot(n, normal) > 0.999f, "Trees did not keep the unit standee facing and tilt.");

                var lawn = grass.vertices;
                var inland = SampleGrass(grass);
                var distant = SampleGrass(far);
                Check(inland.roots > 10 && distant.roots > 0 && far.vertexCount < grass.vertexCount / 2,
                    "Lawn is empty or the distance mesh lost its vertex budget.");
                var facing = grass.normals;
                bool variety = false;
                foreach (var n in facing) variety |= Vector3.Dot(n, facing[0]) < 0.8f;
                Check(variety, "Grass must vary its facing instead of copying the standee plane.");

                board.RebuildGrassDecor((x, z) => x == 2 && z == 1, null);
                var bank = FindMesh("Blades");
                var dryBank = SampleGrass(bank, gx => gx < 2.42f);
                var wetBank = SampleGrass(bank, gx => gx > 2.58f);
                Check(wetBank.roots > 0 && wetBank.roots < dryBank.roots && wetBank.meanTip < dryBank.meanTip,
                    $"The shoreline did not thin and shorten the meadow ({wetBank} vs {dryBank}).");
                board.RebuildGrassDecor((x, z) => x == 3, null);
                Check(FindMesh("Blades") == null, "Water or hidden cells kept a visible meadow batch.");
                board.RebuildGrassDecor((x, z) => x == 1 && z == 1, null);
                Check(FindMesh("Blades") == grass && grass.vertexCount == lawn.Length, "Revealing the lawn did not reuse its batch.");
                var revealed = grass.vertices;
                for (int i = 0; i < revealed.Length; i++)
                    Check((revealed[i] - lawn[i]).sqrMagnitude < 1e-10f, "Grass placement changed when it was revealed again.");

                Mesh FindMesh(string name)
                {
                    foreach (var filter in owner.GetComponentsInChildren<MeshFilter>())
                        if (filter.gameObject.name == name) return filter.sharedMesh;
                    return null;
                }

                (int roots, float meanTip) SampleGrass(Mesh mesh, Func<float, bool> include = null)
                {
                    Check(mesh != null, "Missing meadow batch on land.");
                    var wind = new List<Vector4>();
                    mesh.GetUVs(0, wind);
                    var colors = mesh.colors32;
                    var vertices = mesh.vertices;
                    int roots = 0, tips = 0;
                    float height = 0f, rootY = 0f;
                    for (int i = 0; i < wind.Count; i++)
                    {
                        float gx = wind[i].x + map.width * 0.5f;
                        if (colors[i].a > 1 || (include != null && !include(gx))) continue;
                        if (wind[i].z == 0f)
                        {
                            roots++;
                            rootY = vertices[i].y;
                            Check(gx < 3f, "A blade took root in water.");
                        }
                        else if (wind[i].z == 1f)
                        {
                            tips++;
                            height += vertices[i].y - rootY;
                        }
                    }
                    Check(roots == 2 * tips, "Each leaf must have two fixed roots and one flexible tip.");
                    return (roots, height / Mathf.Max(1, tips));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(profile);
            }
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
