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
            VerifyJunctions();
            VerifySurfaceMaterials();
            Debug.Log("[GIC.Terrain] PASS: contour, shared shoreline, fixed centers, depth, and top materials.");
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
            const int n = BattleTerrainContour.Steps;
            const float ground = 0.5f;
            const float water = 0.36f;
            const float peak = 0.0255f;
            var contour = new BattleTerrainContour(map);
            var surface = new BattleTerrainSurface(map, ground, water, peak);
            float maxDepth = 0f, largestTurn = 0f;
            for (int z = 0; z < contour.Height; z++)
            for (int x = 0; x < contour.Width; x++)
            {
                var p = contour.Point(x, z);
                Vector2 logical = new Vector2((float)x / n, (float)z / n);
                float shift = (p - logical).sqrMagnitude;
                Require(shift <= 0.391f * 0.391f, "Warp exceeds the visual border allowance.");
                if (x % n == n / 2 && z % n == n / 2)
                    Require(shift < 1e-10f && surface.GrassAnchor(logical.x, logical.y).y == ground,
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
                    VerifyShoreEdge(x, z, 1, 0, map.GetTile(x / n, z / n - 1), map.GetTile(x / n, z / n));
                if (z + 1 < contour.Height && x % n == 0)
                    VerifyShoreEdge(x, z, 0, 1, map.GetTile(x / n - 1, z / n), map.GetTile(x / n, z / n));
                if (BattleTerrainSurface.IsWater(map.GetTile(x / n, z / n)))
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
                    var top = surface.GrassAnchor((float)ix / n, (float)iz / n);
                    var level = surface.LatticePosition(ix, iz, water);
                    Require(top.x == level.x && top.z == level.z, "Ground and lake edge coordinates disagree.");
                    Require(top.y > water + peak && surface.BedHeight(ix, iz) < water - peak,
                        "A wave could expose a gap above or below the shoreline wall.");
                }
            }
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
