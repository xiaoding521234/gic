using System;
using System.Collections.Generic;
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
            var config = Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName);
            var map = config?.BuildData();
            Require(map != null, "Starfell Lake map is missing or invalid.");
            VerifyContour(map, isStarfell: true);
            VerifyStarfellScale(map);
            VerifyFineRules();
            VerifyUnitGrounding();
            VerifyJunctions();
            VerifyPaintBlend();
            BattleTerrainPaletteSelfTest.VerifyBrush();
            BattleTerrainPaletteSelfTest.VerifySampler();
            BattleTerrainPaletteSelfTest.VerifySpanRoundTrip();
            var stamps = BattleTerrainPaletteSelfTest.VerifyArtAsset(config, map);
            VerifyPaintedMesh(map, VerifySurfaceMaterials(), stamps);
            BattleLandscapeSelfTest.VerifyAuthoring(config, map);
            BattleLandscapeSelfTest.VerifyVegetation();
            BattleLandscapeSelfTest.VerifyIce(map);
            Debug.Log("[GIC.Terrain] PASS: 平面战场、草甸与树立牌、单位贴地、水深、地图工坊、视觉拾取及薄冰冻融。");
        }

        internal static void VerifyStarfellScale(BattleMapData map)
        {
            Require(map.width == 20 && map.height == 20 && map.TerrainWidth == 80 && map.TerrainHeight == 80,
                "Starfell must stay on the 20m battlefield with an 80x80 fine grid.");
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
            const float water = ground - BattleTerrainSurface.MaxWaterDrop;
            var contour = new BattleTerrainContour(map);
            var surface = new BattleTerrainSurface(map, ground, 0.36f); // 旧存档的深水面也必须被钳到浅水高度。
            int n = contour.Steps, scale = map.TerrainSubdivision;
            float maxDepth = 0f, largestTurn = 0f;
            Require(Mathf.Abs(surface.WaterLevel - water) < 1e-5f, "Water level was not clamped to the shallow surface.");
            for (int z = 0; z < contour.Height; z++)
            for (int x = 0; x < contour.Width; x++)
            {
                var p = contour.Point(x, z);
                Vector2 logical = new Vector2((float)x / n, (float)z / n);
                float shift = (p - logical).sqrMagnitude;
                Require(shift <= 0.391f * 0.391f, "Warp exceeds the visual border allowance.");
                if (x % n == n / 2 && z % n == n / 2)
                {
                    Require(shift < 1e-10f, "The rendering surface moved a logical cell centre in XZ.");
                    var tile = map.GetBaseTerrain(x / n, z / n);
                    if (tile != TileType.None)
                    {
                        var at = surface.SampleGround(logical.x / scale, logical.y / scale, out _, out var shore);
                        Require(surface.TrySampleWorld(logical.x / scale, logical.y / scale, out float y, out float d, out bool lake)
                            && lake == BattleTerrainSurface.IsWater(tile) && Mathf.Abs(y - at.y) < 1e-5f && Mathf.Abs(d - shore) < 1e-5f,
                            "Position and vegetation sampling must agree with the selected mesh triangle.");
                        if (lake) at.y = water;
                        var dir = new Vector3(0.12f, -1f, 0.7f).normalized;
                        Require(surface.TryPick(new Ray(at - dir * 4f, dir), out var hit) && (hit - at).sqrMagnitude < 1e-8f,
                            "A projected click drifted from its XZ position.");
                    }
                }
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
                if (TouchesWater(x, z))
                {
                    var paint = surface.LakePaint(x, z);
                    maxDepth = Mathf.Max(maxDepth, paint.w);
                    Require(surface.GroundHeight(x, z) <= water - BattleTerrainSurface.WaveFade(paint.x) * 0.0255f + 1e-5f,
                        "A wave trough can pass below the bed.");
                }
                else
                {
                    float y = surface.GroundHeight(x, z);
                    Require(y >= water - 1e-5f && y <= ground + 1e-5f, "Dry ground goes outside the shallow shore band.");
                    if (contour.Shore(x, z) > 0.5f)
                        Require(Mathf.Abs(y - ground) < 1e-5f, "Inland ground must stay flat.");
                }
            }

            bool TouchesWater(int x, int z)
            {
                int x0 = (x - 1) / n, z0 = (z - 1) / n;
                for (int j = z0; j <= z / n; j++)
                for (int i = x0; i <= x / n; i++)
                    if (BattleTerrainSurface.IsWater(map.GetBaseTerrain(i, j))) return true;
                return false;
            }

            if (isStarfell)
            {
                Require(largestTurn > 0.20f * 0.20f, "Starfell Lake is still showing its square shoreline.");
                Require(maxDepth > 0.22f, "The underlying lake bed has no depth variation.");
            }

            void VerifyShoreEdge(int x, int z, int dx, int dz, TileType before, TileType after)
            {
                if (before == TileType.None || after == TileType.None
                    || BattleTerrainSurface.IsWater(before) == BattleTerrainSurface.IsWater(after)) return;
                for (int s = 0; s <= 1; s++)
                {
                    int ix = x + dx * s, iz = z + dz * s;
                    var paint = surface.LakePaint(ix, iz);
                    Require(paint.x < 1e-5f && paint.w < 1e-5f, "Foam/depth field does not follow the shared shore.");
                    var top = surface.SampleGround((float)ix / (n * scale), (float)iz / (n * scale), out _, out _);
                    var level = surface.LatticePosition(ix, iz, water);
                    Require((top - level).sqrMagnitude < 1e-10f && BattleTerrainSurface.WaveFade(paint.x) < 1e-6f,
                        "Dry bank, submerged bed and water must meet with no vertical wall or animated seam.");
                }
            }
        }

        internal static void VerifyUnitGrounding()
        {
            var map = new BattleMapData { width = 3, height = 1,
                tiles = { (int)TileType.Grassland, (int)TileType.Swamp, (int)TileType.Grassland } };
            var owner = new GameObject("Shallow water grounding check");
            try
            {
                var board = owner.AddComponent<BattleBoard>();
                board.UseTileVisuals(Resources.Load<TileVisualsConfig>("Configs/TileVisualsConfig"));
                board.Build(map);
                var bank = board.FlatCellToWorld(0.5f, 0.5f);
                var water = board.FlatCellToWorld(1.5f, 0.5f);
                float step = board.GetUnitSurfaceHeightAtWorld(water.x, water.z, true);
                Require(board.UsesPaintedSurface && bank.y == water.y
                    && Mathf.Abs(board.GetUnitSurfaceHeightAtWorld(bank.x, bank.z, true) - bank.y) < 1e-5f
                    && Mathf.Abs(bank.y - step - BattleTerrainSurface.MaxWaterDrop) < 1e-5f
                    && board.GetUnitSurfaceHeightAtWorld(water.x, water.z, false) == bank.y,
                    "Only walking presentation should descend to the still-water height.");
                Require(!map.IsTerrainPassable(1, 0, ForceType.Walk), "Presentation mistakenly allowed walking on swamp.");
                board.ApplyTerrainChangeAt(new BattleCell(1, 0), TileType.ThinIce, 0);
                Require(map.IsTerrainPassable(1, 0, ForceType.Walk)
                    && Mathf.Abs(board.GetUnitSurfaceHeightAtWorld(water.x, water.z, true) - step) < 1e-5f,
                    "Thin ice should change support without changing the walking render plane.");
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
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

        internal static void VerifyPaintBlend()
        {
            var map = new BattleMapData { width = 4, height = 4, terrainTiles = new List<int>() };
            for (int i = 0; i < map.width * map.height; i++) map.tiles.Add((int)TileType.Grassland);
            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
                map.terrainTiles.Add((int)(x < 6 ? TileType.Grassland : x < 10 ? TileType.Dirt : TileType.Sand));
            var brush = new BattleGroundPaint(map);
            float min = 1f, max = 0f;
            for (int i = -12; i <= 12; i++)
            {
                float z = i * 0.09f;
                brush.Sample(-0.5001f, z, out var a, out _);
                brush.Sample(-0.4999f, z, out var b, out _);
                Require(a.x > 0.03f && a.y > 0.03f && b.x > 0.03f && b.y > 0.03f && Mathf.Abs(a.x - b.x) < 0.004f,
                    "Grass and dirt still meet along a one-sided step.");
                min = Mathf.Min(min, a.x);
                max = Mathf.Max(max, a.x);
                brush.Sample(0.50f, z, out var c, out _);
                Require(c.y > 0.03f && c.z > 0.03f, "Dirt and sand did not blend across their shared edge.");
            }
            Require(max - min > 0.3f, "The blurred boundary still tracks a straight grid line.");
            brush.Sample(-1.25f, 0f, out var meadow, out _);
            brush.Sample(0f, 0f, out var earth, out _);
            brush.Sample(1.25f, 0f, out var sand, out _);
            Require(meadow.x == 1f && earth.y == 1f && sand.z == 1f, "Large surfaces lost their material identity.");
            var coast = map.Clone();
            for (int i = 0; i < coast.terrainTiles.Count; i++)
                if (coast.terrainTiles[i] == (int)TileType.Dirt) coast.terrainTiles[i] = (int)TileType.Sand;
            var shore = new BattleGroundPaint(coast);
            shore.Sample(-0.501f, 0.36f, out var bank, out _);
            shore.Sample(-0.499f, 0.36f, out var beach, out _);
            Require(bank.z > 0.04f && beach.x > 0.04f && Mathf.Abs(bank.x - beach.x) < 0.02f,
                "The visible grass-to-sand boundary does not blend both ways.");
            map.ApplyTerrainChange(3, 8, TileType.Sand);
            var changed = new BattleGroundPaint(map);
            changed.Sample(-1.125f, 0.125f, out var patch, out _);
            Require(patch.z > 0.10f && map.GetBaseTerrain(2, 8) == TileType.Grassland,
                "A single terrain edit must repaint the fringe without changing its logical neighbours.");
        }

        internal static void VerifyPaintedMesh(BattleMapData map, Material material, BattleTerrainStamp[] stamps = null)
        {
            var surface = new BattleTerrainSurface(map, 0.5f, 0.45f, stamps);
            var mesh = surface.BuildGroundMesh(material, null, out var materials);
            Require(mesh != null, "Starfell has no painted ground.");
            try
            {
                int width = map.TerrainWidth * surface.Steps + 1;
                int height = map.TerrainHeight * surface.Steps + 1;
                Require(mesh.vertexCount == width * height && mesh.subMeshCount == 1 && materials[0] == material,
                    "Starfell terrain is not welded into one continuously shaded surface.");
                Require(Mathf.Abs(mesh.bounds.size.x - map.width) < 1e-5f && Mathf.Abs(mesh.bounds.size.z - map.height) < 1e-5f,
                    "The ground mesh must end exactly at the board edge.");
                var positions = mesh.vertices;
                var uv = mesh.uv;
                var low = new List<Vector4>(); mesh.GetUVs(1, low);
                var high = new List<Vector4>(); mesh.GetUVs(2, high);
                var finishes = new List<Vector4>(); mesh.GetUVs(3, finishes);
                var tint = new List<Vector4>(); mesh.GetUVs(4, tint);
                Require(low.Count == positions.Length && high.Count == positions.Length && finishes.Count == positions.Length
                    && tint.Count == positions.Length, "Terrain paint UV streams do not match the mesh.");
                float maxFinish = 0f, maxTint = 0f;
                for (int i = 0; i < positions.Length; i++)
                {
                    Require(uv[i].x == positions[i].x && uv[i].y == positions[i].z, "A texture restarted at a tile boundary.");
                    var f = finishes[i];
                    maxFinish = Mathf.Max(maxFinish, Mathf.Max(Mathf.Max(f.x, f.y), Mathf.Max(f.z, f.w)));
                    maxTint = Mathf.Max(maxTint, tint[i].w);
                    Require(Mathf.Abs(BattleTerrainPaletteSelfTest.Weight(low[i], high[i], f) - 1f) < 1e-5f,
                        "Material coverage turned into a dark seam.");
                }
                if (stamps != null) Require(maxFinish > 0.5f && maxTint > 0.1f, "The authored paint was not baked into the runtime mesh.");
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        private static Material VerifySurfaceMaterials()
        {
            var config = Resources.Load<TileVisualsConfig>("Configs/TileVisualsConfig");
            Require(config != null && config.HasPaintedTerrain, "The painted terrain material set is not active.");
            var material = config.连续地表;
            VerifyTop(material, "Meadow", "battle_grass_top_v2.png", 0.62f);
            VerifyTop(material, "Earth", "battle_dirt_top_v2.png", 0.74f);
            VerifyTop(material, "Sand", "stellarlake_silt_mask.png", 0.56f);
            VerifyTop(material, "Flagstone", "battle_brick_top_v3.png", 0.69f);
            VerifyTop(material, "Cobble", "stellarlake_cobble_mask.png", 0.46f);
            const string geology = "stellarlake_geology_mask.png";
            VerifyTop(material, "Geology", geology, 0.57f);
            Require(AssetImporter.GetAtPath("Assets/Art/Battle/Textures/" + geology) is TextureImporter importer
                && !importer.sRGBTexture && !importer.alphaIsTransparency && importer.wrapMode == TextureWrapMode.Repeat && importer.mipmapEnabled,
                "The packed geology mask must be imported as a linear, repeatable data texture.");
            return material;
        }

        private static void VerifyTop(Material material, string layer, string file, float repeatsPerMetre)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Battle/Textures/" + file);
            Require(texture != null && material.GetTexture($"_{layer}Map") == texture
                && Mathf.Approximately(material.GetFloat($"_{layer}Scale"), repeatsPerMetre), "Incorrect metre-based material: " + layer);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
