using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Framework;
namespace GIC.Data
{


    /// <summary>
    /// 玩家出生区（3x3 石路区域）。
    /// zoneIndex=出生区序号（1 起，列表序即序号）——房间内「出生位置」下拉按此序选点（RA2 式）；
    /// 以序号匹配而非 playerId 字符串，可承载多点与 N 玩家。
    /// </summary>
    [Serializable]
    public class SpawnZone
    {
        [InspectorName("出生区序号")]
        public int zoneIndex;

        [InspectorName("区域中心格")]
        public BattleCell center;
    }

    /// <summary>按格覆写资源点普通读条时间；未配置或值≤0时使用全局默认值。</summary>
    [Serializable]
    public class ResourceNodeHarvestOverride
    {
        [InspectorName("资源点格")]
        public BattleCell cell;

        [InspectorName("采集秒数")]
        public int harvestSeconds = ResourceNodeMetrics.DefaultHarvestSeconds;
    }

    /// <summary>
    /// 战场地图配置（字符行布局，可读可手编）
    /// 字符约定：G=草地 W=水 S=石路 P=平原 D=土地 C=圆石 .=虚空（无地形）
    /// $=摩拉堆（docs/47：该格地形回落草地 + 开局摩拉堆
    /// 〔ResourceNodeMetrics.MoraPileMaxCharges 次可采〕——非地形非单位不占体积）
    /// </summary>
    [CreateAssetMenu(fileName = "BattleMapConfig", menuName = "Game/BattleMapConfig")]
    public class BattleMapConfig : ScriptableObject
    {
        [Header("地图名")]
        public string mapName = "未命名战场";

        [Header("所属势力")]
        [Tooltip("地图所属势力：开局加载页按此显示对应势力徽标")]
        [InspectorName("所属势力")]
        public FactionType faction = FactionType.Mondstadt;

        [Header("绑定大地图位置")]
        [Tooltip("战斗地图对应的大地图锚点/位置：正式进入战斗地图后播放该位置配置的音乐（PositionConfig 昼夜曲池，按当前游戏内时段选池）")]
        [InspectorName("绑定位置")]
        public PositionName position = PositionName.StarfellLake;

        [Header("战斗音乐")]
        [Tooltip("当前地图对应的战斗音乐池（激斗值达到阈值时从环境曲淡切至此，脱战宽限超时后淡切回环境曲）；留空=该地图无战斗音乐，保持环境曲")]
        public AudioClipRandom battleAudios = new AudioClipRandom();

        [Header("尺寸")]
        public int width = 20;
        public int height = 20;

        [Header("100cm 区块布局（资源与出生点尺度不变）")]
        [TextArea]
        public List<string> rows = new List<string>();

        [Tooltip("25cm 地形；宽高为区块的 4 倍。空表继承区块地形。'=' 继承该点所在区块。资源仍在区块表登记。")]
        [TextArea]
        public List<string> terrainRows = new List<string>();

        [Tooltip("可选的地表画板资产：只改变本地战场的材质和颜色，不写入开局地图数据。")]
        public BattleTerrainArt terrainArt;
        [Tooltip("可选的地表纹理、视觉水深和场内装饰。不写入开局地图数据。")]
        public BattleLandscapeProfile landscape;

        [Header("资源点采集时间覆写（按格；空表=全部默认3秒）")]
        public List<ResourceNodeHarvestOverride> resourceNodeHarvestOverrides = new List<ResourceNodeHarvestOverride>();

        [Header("玩家出生区（3x3 石路中心格）")]
        public List<SpawnZone> spawnZones = new List<SpawnZone>();

        /// <summary>
        /// 解析为运行时地形数据；布局非法时返回 null 并报错
        /// </summary>
        public BattleMapData BuildData()
        {
            if (rows == null || rows.Count != height)
            {
                GICLog.Error($"[BattleMapConfig] {mapName} 行数 {rows?.Count ?? 0} != 高度 {height}");
                return null;
            }

            var data = new BattleMapData { width = width, height = height };
            data.tiles.Clear();
            for (int y = 0; y < height; y++)
            {
                var row = rows[y];
                if (row.Length != width)
                {
                    GICLog.Error($"[BattleMapConfig] {mapName} 第 {y} 行字符数 {row.Length} != 宽度 {width}");
                    return null;
                }
                for (int x = 0; x < width; x++)
                {
                    char c = row[x];
                    if (c == '$')
                    {
                        // '$'=摩拉堆（docs/47）：地形回落草地 + 资源点登记（每格至多一个；
                        // 采集余量变化走 ResourceHarvest 命令增量+秒拍头快照自愈）
                        data.tiles.Add((int)TileType.Grassland);
                        data.resourceNodes.Add(new ResourceNodeState
                        {
                            kind = (int)ResourceNodeKind.MoraPile,
                            cell = new BattleCell(x, y),
                            remainingCharges = ResourceNodeMetrics.MoraPileMaxCharges,
                            harvestSeconds = ResolveHarvestSeconds(x, y),
                        });
                        continue;
                    }
                    data.tiles.Add((int)CharToTile(c));
                }
            }

            if (!BuildTerrain(data)) return null;

            data.spawnCenters.Clear();
            foreach (var zone in spawnZones)
                data.spawnCenters.Add(zone.center);

            data.faction = (int)faction; // 协议携带势力：客户端 HUD 徽标等表现层取用（客户端无 mapConfig 资产）

            return data;
        }

        private bool BuildTerrain(BattleMapData data)
        {
            const int split = CellMetrics.TerrainCellsPerChunk;
            int columns = width * split, lines = height * split;
            bool authored = terrainRows != null && terrainRows.Count != 0;
            if (authored && terrainRows.Count != lines)
            {
                GICLog.Error($"[BattleMapConfig] {mapName} 细地形行数必须为 {lines}");
                return false;
            }
            data.terrainTiles = new List<int>(columns * lines);
            for (int z = 0; z < lines; z++)
            {
                var line = authored ? terrainRows[z] : null;
                if (authored && line?.Length != columns)
                {
                    GICLog.Error($"[BattleMapConfig] {mapName} 第 {z} 行细地形必须为 {columns} 字符");
                    return false;
                }
                for (int x = 0; x < columns; x++)
                {
                    char type = authored ? line[x] : '=';
                    data.terrainTiles.Add(type == '=' ? data.tiles[z / split * width + x / split] : (int)CharToTile(type));
                }
            }
            return true;
        }

        private int ResolveHarvestSeconds(int x, int y)
        {
            if (resourceNodeHarvestOverrides != null)
                foreach (var nodeOverride in resourceNodeHarvestOverrides)
                    if (nodeOverride != null && nodeOverride.cell.x == x && nodeOverride.cell.y == y
                        && nodeOverride.harvestSeconds > 0) return nodeOverride.harvestSeconds;
            return ResourceNodeMetrics.DefaultHarvestSeconds;
        }

        internal static TileType CharToTile(char c)
        {
            switch (c)
            {
                case 'G': return TileType.Grassland;
                case 'P': return TileType.Plain;
                case 'W': return TileType.Water;
                case 'S': return TileType.StonePath;
                case 'D': return TileType.Dirt;
                case 'C': return TileType.Cobblestone;
                case 'A': return TileType.Sand;
                case 'M': return TileType.Swamp;
                case '.': return TileType.None; // 虚空：无地形
                default:
                    GICLog.Warn($"[BattleMapConfig] 未知地形字符 '{c}'，按虚空处理");
                    return TileType.None;
            }
        }
    }
}
