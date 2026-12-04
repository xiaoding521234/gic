using System;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    public static class BattleTerrainGeometrySelfTest
    {
        [MenuItem("Tools/TG/Check terrain geometry")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before checking terrain geometry.");
            var map = Resources.Load<BattleMapConfig>("Configs/BattleMap_FirstMap")?.BuildData();
            Require(map != null, "Starfell Lake map is missing or invalid.");
            VerifyContour(map, isStarfell: true);
            VerifyStarfellScale(map);
            VerifyFineRules();
            VerifyJunctions();
            VerifySurfaceMaterials();
            Debug.Log("[GIC.Terrain] PASS: contour, shared shoreline, fixed centers, depth, and top materials.");
        }

        internal static void VerifyStarfellScale(BattleMapData map)
        {
            Require(map.width == 15 && map.height == 15 && map.TerrainWidth == 60 && map.TerrainHeight == 60,
                "Increasing terrain precision must not change the 15m battlefield dimensions.");
            var graph = new BattleNavigation.Graph(map, ForceType.Walk, 25, new());
            foreach (var node in map.resourceNodes)
            {
                var point = new Vector2Int(node.cell.CenterXCm, node.cell.CenterYCm);
                Require(graph.CanStand(point), "An opening resource position lost its dry footprint.");
                bool reachable = false;
                foreach (var start in map.spawnCenters)
                    if (graph.TryRoute(new Vector2Int(start.CenterXCm, start.CenterYCm), point, false, out _, out _, out _))
                    { reachable = true; break; }
                Require(reachable, "An opening resource position became unreachable.");
            }
        }

        internal static void VerifyJunctions()
        {
            var types = new[] { TileType.None, TileType.Grassland, TileType.Water };
            // All 2x2 combinations exercise holes, concave and convex turns, and three-way junctions.
            for (int combination = 0; combination < 81; combination++)
            {
                var map = new BattleMapData { width = 2, height = 2 };
                for (int i = 0, value = combination; i < 4; i++, value /= 3)
                    map.tiles.Add((int)types[value % 3]);
                VerifyContour(map, isStarfell: false);
            }
        }

        internal static void VerifyContour(BattleMapData map, bool isStarfell)
        {
            const float ground = 0.5f;
            const float water = 0.36f;
            const float peak = 0.0255f;
            var contour = new BattleTerrainContour(map);
            var surface = new BattleTerrainSurface(map, ground, water, peak);
            int n = contour.Steps, scale = map.TerrainSubdivision;
            float maxDepth = 0f, largestTurn = 0f;
            for (int z = 0; z < contour.Height; z++)
            for (int x = 0; x < contour.Width; x++)
            {
                var p = contour.Point(x, z);
                Vector2 logical = new Vector2((float)x / n, (float)z / n);
                float shift = (p - logical).sqrMagnitude;
                Require(shift <= 0.391f * 0.391f, "Warp exceeds the visual border allowance.");
                if (x % n == n / 2 && z % n == n / 2)
                    Require(shift < 1e-10f && surface.GrassAnchor(logical.x / scale, logical.y / scale).y == ground,
                        "A logical cell center moved or lost its nominal ground height.");
                if (x % n == 0 && z % n == 0 && contour.Shore(x, z) < 1e-5f)
                    largestTurn = Mathf.Max(largestTurn, shift);

                if (x + 1 < contour.Width && z + 1 < contour.Height)
                {
                    var b = contour.Point(x + 1, z);
                    var c = contour.Point(x + 1, z + 1);
                    var d = contour.Point(x, z + 1);
                    Require(Cross(b - p, c - b) > 0f && Cross(c - b, d - c) > 0f
                        && Cross(d - c, p - d) > 0f && Cross(p - d, b - p) > 0f,
                        "A shoreline quad folded or became degenerate.");
                }
                if (x + 1 < contour.Width && z % n == 0)
                    VerifyShoreEdge(x, z, 1, 0, map.GetBaseTerrain(x / n, z / n - 1), map.GetBaseTerrain(x / n, z / n));
                if (z + 1 < contour.Height && x % n == 0)
                    VerifyShoreEdge(x, z, 0, 1, map.GetBaseTerrain(x / n - 1, z / n), map.GetBaseTerrain(x / n, z / n));
                if (BattleTerrainSurface.IsWater(map.GetBaseTerrain(x / n, z / n)))
                    maxDepth = Mathf.Max(maxDepth, surface.LakePaint(x, z, null).w);
            }

            if (isStarfell)
            {
                Require(largestTurn > 0.20f * 0.20f, "Starfell Lake is still showing its square shoreline.");
                Require(maxDepth > 0.8f, "Starfell Lake has lost its deeper basin.");
            }

            void VerifyShoreEdge(int x, int z, int dx, int dz, TileType before, TileType after)
            {
                if (before == TileType.None || after == TileType.None
                    || BattleTerrainSurface.IsWater(before) == BattleTerrainSurface.IsWater(after)) return;
                for (int s = 0; s <= 1; s++)
                {
                    int ix = x + dx * s, iz = z + dz * s;
                    var paint = surface.LakePaint(ix, iz, null);
                    Require(paint.x < 1e-5f && paint.w < 1e-5f, "Foam/depth field does not follow the shared shore.");
                    var top = surface.GrassAnchor((float)ix / (n * scale), (float)iz / (n * scale));
                    var level = surface.LatticePosition(ix, iz, water);
                    Require(top.x == level.x && top.z == level.z, "Ground and lake edge coordinates disagree.");
                    Require(top.y > water + peak && surface.BedHeight(ix, iz) < water - peak,
                        "A wave could expose a gap above or below the shoreline wall.");
                }
            }
        }

        internal static void VerifyFineRules()
        {
            var map = new BattleMapData { width = 4, height = 2 };
            for (int i = 0; i < 8; i++) map.tiles.Add((int)TileType.Grassland);
            map.terrainTiles = new System.Collections.Generic.List<int>();
            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
                map.terrainTiles.Add((int)(x == 5 ? TileType.Swamp : x == 6 && z >= 4 ? TileType.Water : TileType.Grassland));
            const ForceType walk = ForceType.Walk;
            var near = new Vector2Int(100, 50);
            var far = new Vector2Int(175, 50);
            var graph = new BattleNavigation.Graph(map, walk, 25, new());
            Require(map.HasValidTerrainLayout() && map.GetTerrainAtCm(-1, 50) == TileType.None, "Invalid coordinate/layout conversion.");
            Require(BattleTerrainRules.TryCrossing(map, near, 1, 0, 25, 25, out var crossing)
                && crossing.Takeoff == near && crossing.Landing == far, "A 25cm channel must link the banks for a 25cm stride.");
            Require(graph.CanTravel(near, far) && graph.CanTravel(far, near), "Narrow crossings must be symmetric.");
            Require(!graph.CanTravel(near, new Vector2Int(175, 51)), "A diagonal must not inherit a bank stride.");
            Require(!BattleTerrainRules.TryCrossing(map, near, 1, 0, 24, 24, out _), "A strictly smaller stride cannot cross.");
            Require(!BattleTerrainRules.TryCrossing(map, new Vector2Int(100, 150), 1, 0, 25, 25, out _),
                "A 50cm channel must remain blocked for a 25cm stride.");
            Require(!BattleTerrainRules.TryCrossing(map, new Vector2Int(100, 81), 1, 0, 25, 25, out _),
                "A clipped landing cannot be used just because its center is dry.");
            Require(BattleTerrainRules.CheckFootprint(map, new Vector2Int(101, 50), 25, walk)
                == BattleTerrainRules.Placement.Unsupported, "A dry center does not permit a circle pressed into water.");
            Require(BattleTerrainRules.CheckFootprint(map, new Vector2Int(199, 50), 25, walk)
                == BattleTerrainRules.Placement.Allowed, "Deployment may straddle a block line.");
            Require(BattleTerrainRules.CheckFootprint(map, new Vector2Int(24, 50), 25, walk)
                == BattleTerrainRules.Placement.OutsideMap, "A footprint may not straddle the outer map edge.");

            int revision = map.TerrainRevision;
            map.ApplyTerrainChange(5, 2, TileType.ThinIce);
            Require(map.GetTerrain(5, 2) == TileType.ThinIce && map.GetTerrain(5, 3) == TileType.Swamp
                && map.TerrainRevision == revision + 1 && map.GetBaseTerrain(5, 2) == TileType.Swamp,
                "Freeze changes exactly one cell without overwriting its base.");
            Require(BattleTerrainRules.CheckFootprint(map, new Vector2Int(137, 62), 10, walk, requireStable: true)
                == BattleTerrainRules.Placement.Unstable, "Buildings cannot use temporary ice.");
            var copy = map.Clone();
            var json = BattleJsonSerializer.Instance.Serialize(map);
            Require(BattleJsonSerializer.Instance.Deserialize<BattleMapData>(json).GetTerrain(5, 2) == TileType.ThinIce,
                "Fine terrain and its overlays must survive the opening packet.");
            map.ApplyTerrainChange(5, 2, map.MeltedTerrain(5, 2));
            Require(map.GetTerrain(5, 2) == TileType.Swamp && copy.GetTerrain(5, 2) == TileType.ThinIce,
                "Melting restores the original marsh and does not write back to a copy.");
            Require(map.BaseTerrainRevision == 0, "Freeze/melt must not invalidate the base surface mesh.");
            map.ApplyTerrainChange(5, 2, TileType.Sand);
            Require(map.GetBaseTerrain(5, 2) == TileType.Sand && map.BaseTerrainRevision == 1
                && map.GetTile(1, 0) == TileType.Grassland, "Base edits must change only the intended fine cell.");

            var spans = new System.Collections.Generic.List<TickSkillGeometry.CellSpan>();
            TickSkillGeometry.Trace(map, new Vector2Int(1000, 620), new Vector2Int(1500, 620), spans);
            Require(spans.Count == 2 && spans[1].Cell.Equals(new BattleCell(5, 2)) && map.ChunksAlongTerrain(
                spans.ConvertAll(s => s.Cell)).Count == 1, "Skill tracing is fine-grained but fog remains block-grained.");
        }

        private static void VerifySurfaceMaterials()
        {
            var config = Resources.Load<TileVisualsConfig>("Configs/TileVisualsConfig");
            Require(config != null && config.HasPaintedTerrain, "The painted terrain material set is not active.");
            var grass = VerifyTop(config.手绘草地, "battle_grass_top_v2.png");
            VerifyTop(config.手绘石砖, "battle_brick_top_v3.png");
            var soil = VerifyTop(config.手绘土地, "battle_dirt_top_v2.png");
            foreach (var material in new[] { config.手绘石砖, config.手绘土地, config.手绘圆石 })
            {
                Require(material.GetTexture("_MeadowMap") == grass && material.GetFloat("_Verge") == 1f,
                    "A shoulder must use the same grass texture as the meadow.");
                Require(Mathf.Approximately(material.GetFloat("_MeadowScale"), config.手绘草地.GetFloat("_PaintScale")),
                    "Grass UV scale differs across a transition.");
            }
            Require(config.手绘圆石.GetTexture("_DirtMap") == soil && config.手绘圆石.GetFloat("_DirtShoulder") == 1f
                && Mathf.Approximately(config.手绘圆石.GetFloat("_DirtScale"), config.手绘土地.GetFloat("_PaintScale")),
                "Stone-to-dirt transition should use the same dirt texture and scale.");
            Require(config.手绘岩岸.GetFloat("_SourceTop") == 0f, "Bank faces must not use screenshot top textures.");
        }

        private static Texture2D VerifyTop(Material material, string file)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Battle/Textures/" + file);
            Require(texture != null && material.GetTexture("_BaseMap") == texture && material.GetFloat("_SourceTop") == 1f,
                "Incorrect source top texture: " + file);
            return texture;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
