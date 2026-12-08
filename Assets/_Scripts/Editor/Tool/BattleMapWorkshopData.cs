using System;
using System.Collections.Generic;
using System.Text;
using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    internal static class BattleMapWorkshopData
    {
        internal const int MaxSize = 26; // 留出联机开局 JSON 中名册和快照的体积。
        internal const string Brushes = "GDAWSCPM.=";

        internal static void MakeTemplate(BattleMapConfig config, string name, int width, int height, bool lake)
        {
            config.mapName = name;
            config.width = Mathf.Clamp(width, 8, MaxSize);
            config.height = Mathf.Clamp(height, 8, MaxSize);
            config.rows = new List<string>();
            config.terrainRows = new List<string>();
            config.spawnZones = new List<SpawnZone>();
            AddSpawn(1, 1);
            AddSpawn(config.width - 2, config.height - 2);
            for (int z = 0; z < config.height; z++)
            {
                var row = new char[config.width];
                for (int x = 0; x < config.width; x++)
                    row[x] = Mathf.Abs(x - 1) <= 1 && Mathf.Abs(z - 1) <= 1
                         || Mathf.Abs(x - config.width + 2) <= 1 && Mathf.Abs(z - config.height + 2) <= 1 ? 'S' : 'G';
                if (z == config.height / 2) { row[0] = '$'; row[config.width - 1] = '$'; }
                config.rows.Add(new string(row));
            }
            if (!lake) return;
            int n = CellMetrics.TerrainCellsPerChunk;
            for (int z = 0; z < config.height * n; z++)
            {
                var row = new char[config.width * n];
                for (int x = 0; x < row.Length; x++)
                {
                    float u = ((x + 0.5f) / row.Length - 0.5f) / 0.29f;
                    float v = ((z + 0.5f) / (config.height * n) - 0.5f) / 0.26f;
                    float r = u * u + v * v + 0.11f * Mathf.Sin(u * 5.0f + v * 4.2f);
                    row[x] = r < 0.128f ? 'G' : r < 0.21f ? 'A' : r < 1f ? 'W' : r < 1.18f ? 'A' : '=';
                }
                config.terrainRows.Add(new string(row));
            }

            void AddSpawn(int x, int z) => config.spawnZones.Add(new SpawnZone
                { zoneIndex = config.spawnZones.Count + 1, center = new BattleCell(x, z) });
        }

        internal static char[][] EditableRows(BattleMapConfig config, BattleMapData map)
        {
            var rows = new char[map.TerrainHeight][];
            bool authored = config.terrainRows != null && config.terrainRows.Count == rows.Length;
            for (int z = 0; z < rows.Length; z++) rows[z] = (authored ? config.terrainRows[z] : new string('=', map.TerrainWidth)).ToCharArray();
            return rows;
        }

        internal static bool Paint(char[][] rows, Vector2Int from, Vector2Int to, int radius, char brush, Action<int, int> changed)
        {
            bool wrote = false;
            int steps = Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
            for (int i = 0; i <= steps; i++)
            {
                float t = steps == 0 ? 0f : i / (float)steps;
                int gx = Mathf.RoundToInt(Mathf.Lerp(from.x, to.x, t)), gz = Mathf.RoundToInt(Mathf.Lerp(from.y, to.y, t));
                for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = gx + dx, z = gz + dz;
                    if (dx * dx + dz * dz > radius * radius || z < 0 || z >= rows.Length || x < 0 || x >= rows[z].Length
                        || rows[z][x] == brush) continue;
                    rows[z][x] = brush;
                    wrote = true;
                    changed?.Invoke(x, z);
                }
            }
            return wrote;
        }

        internal static string Validate(BattleMapData map)
        {
            if (map == null || !map.HasValidTerrainLayout()) return "地形表尺寸不正确。";
            if (map.spawnCenters.Count < 2 || map.spawnCenters.Count > 8) return "需要 2–8 个出生点。";
            if (Encoding.UTF8.GetByteCount(BattleJsonSerializer.Instance.Serialize(map)) > 46000)
                return "细地形数据过大，联机开局需要为玩家及快照留出空间。";
            var graph = new BattleNavigation.Graph(map, ForceType.Walk, 25, new());
            var unique = new HashSet<BattleCell>();
            foreach (var spawn in map.spawnCenters)
            {
                var p = new Vector2Int(spawn.CenterXCm, spawn.CenterYCm);
                if (!unique.Add(spawn) || !graph.CanStand(p)) return $"出生点 ({spawn.x}, {spawn.y}) 重叠或没有干地支撑。";
                if (!graph.TryRoute(p, new Vector2Int(map.spawnCenters[0].CenterXCm, map.spawnCenters[0].CenterYCm), false, out _, out _, out _))
                    return $"出生点 ({spawn.x}, {spawn.y}) 和 1 号出生点步行不通。";
            }
            foreach (var node in map.resourceNodes)
            {
                var p = new Vector2Int(node.cell.CenterXCm, node.cell.CenterYCm);
                if (!graph.CanStand(p) || !graph.TryRoute(new Vector2Int(map.spawnCenters[0].CenterXCm, map.spawnCenters[0].CenterYCm),
                    p, false, out _, out _, out _)) return $"资源点 ({node.cell.x}, {node.cell.y}) 不可步行到达。";
            }
            return null;
        }
    }
}
