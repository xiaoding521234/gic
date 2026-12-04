using System;
using System.Collections.Generic;
namespace GIC.Data
{


    /// <summary>
    /// 战场地形运行时数据（对局开始全量下发一次；地形变化 B8 走增量命令）
    /// </summary>
    [Serializable]
    public class BattleMapData
    {
        public int width;
        public int height;

        /// <summary>100cm 区块原始布局（行优先）。细地图只用作区块元数据，不随游戏中地形改写。</summary>
        public List<int> tiles = new List<int>();

        /// <summary>每个 100cm 区块内有 4×4 个 25cm 地形格，全图按行平铺。空表仅用于旧地图数据。</summary>
        public List<int> terrainTiles;

        /// <summary>当前覆盖层，0 表示没有覆盖；保留冰面下是水还是沼泽。</summary>
        public List<int> terrainOverlays;

        internal bool HasFineTerrain => terrainTiles != null && terrainTiles.Count != 0;
        internal bool HasTerrainOverlays => terrainOverlays != null && terrainOverlays.Count != 0;
        internal int TerrainSubdivision => HasFineTerrain ? CellMetrics.TerrainCellsPerChunk : 1;
        internal int TerrainWidth => width * TerrainSubdivision;
        internal int TerrainHeight => height * TerrainSubdivision;
        internal int TerrainSizeCm => HasFineTerrain ? CellMetrics.TerrainSizeCm : CellMetrics.ChunkSizeCm;

        /// <summary>玩家出生区（3x3 石路中心格）</summary>
        public List<BattleCell> spawnCenters = new List<BattleCell>();

        /// <summary>开局资源点（docs/47，2026-10-27：非地形非单位不占体积——独立实体随地图协议
        /// 一次下发；每格至多一个；采集余量变化走 ResourceHarvest 命令增量+秒拍头快照自愈）</summary>
        public List<ResourceNodeState> resourceNodes = new List<ResourceNodeState>();

        /// <summary>地图所属势力（FactionType 的 int 值）：HUD 徽标等表现层取用（B7 客户端无 mapConfig 资产）</summary>
        public int faction;

        internal BattleMapData Clone() => new BattleMapData
        {
            width = width,
            height = height,
            tiles = new List<int>(tiles),
            terrainTiles = terrainTiles == null ? null : new List<int>(terrainTiles),
            terrainOverlays = terrainOverlays == null ? null : new List<int>(terrainOverlays),
            spawnCenters = spawnCenters == null ? null : new List<BattleCell>(spawnCenters),
            resourceNodes = resourceNodes?.ConvertAll(node => node?.Clone()),
            faction = faction,
        };

        public bool InBounds(int x, int y) => x >= 0 && x < width && y >= 0 && y < height;

        internal bool HasValidTerrainLayout()
        {
            if (width <= 0 || height <= 0 || tiles == null || tiles.Count != (long)width * height) return false;
            if (!HasFineTerrain) return !HasTerrainOverlays;
            long count = (long)tiles.Count * TerrainSubdivision * TerrainSubdivision;
            return terrainTiles.Count == count && (!HasTerrainOverlays || terrainOverlays.Count == count);
        }

        internal bool TerrainInBounds(int x, int z)
            => x >= 0 && x < TerrainWidth && z >= 0 && z < TerrainHeight;

        internal BattleCell TerrainCellAtCm(int x, int z)
            => new BattleCell(FloorDiv(x, TerrainSizeCm), FloorDiv(z, TerrainSizeCm));

        internal int TerrainCenterCm(int index) => index * TerrainSizeCm + TerrainSizeCm / 2;

        internal List<BattleCell> ChunksAlongTerrain(IReadOnlyList<BattleCell> cells)
        {
            var chunks = new List<BattleCell>();
            foreach (var cell in cells)
            {
                var chunk = new BattleCell(cell.x / TerrainSubdivision, cell.y / TerrainSubdivision);
                if (chunks.Count == 0 || !chunks[chunks.Count - 1].Equals(chunk)) chunks.Add(chunk);
            }
            return chunks;
        }

        internal static int FloorDiv(int value, int size) => value >= 0 ? value / size : (value + 1) / size - 1;

        internal TileType GetBaseTerrain(int x, int z)
            => !HasFineTerrain ? GetTile(x, z) : TerrainInBounds(x, z)
                ? (TileType)terrainTiles[z * TerrainWidth + x] : TileType.None;

        internal TileType GetTerrain(int x, int z)
        {
            if (!TerrainInBounds(x, z)) return TileType.None;
            int index = z * TerrainWidth + x;
            int overlay = HasTerrainOverlays ? terrainOverlays[index] : 0;
            return overlay != 0 ? (TileType)overlay : GetBaseTerrain(x, z);
        }

        internal TileType GetTerrainAtCm(int x, int z)
        {
            var cell = TerrainCellAtCm(x, z);
            return GetTerrain(cell.x, cell.y);
        }

        internal bool HasTerrain(int x, int z) => GetTerrain(x, z) != TileType.None;

        // 薄冰属于覆盖层。火融只移除薄冰，原来的水面/沼泽不回写成另一种地形。
        internal TileType MeltedTerrain(int x, int z)
            => HasFineTerrain && IsWater(GetBaseTerrain(x, z)) ? GetBaseTerrain(x, z) : TileType.Water;

        internal void ApplyTerrainChange(int x, int z, TileType next)
        {
            if (!HasFineTerrain) { SetTile(x, z, next); return; }
            if (!TerrainInBounds(x, z) || GetTerrain(x, z) == next) return;
            int index = z * TerrainWidth + x;
            if (next == TileType.ThinIce)
            {
                if (!IsWater(GetBaseTerrain(x, z))) return;
                if (!HasTerrainOverlays) terrainOverlays = new List<int>(new int[terrainTiles.Count]);
                terrainOverlays[index] = (int)next;
            }
            else
            {
                if (HasTerrainOverlays) terrainOverlays[index] = 0;
                if (terrainTiles[index] != (int)next)
                {
                    terrainTiles[index] = (int)next;
                    _baseTerrainRevision++;
                }
            }
            _terrainRevision++;
        }

        /// <summary>
        /// 获取地形类型；越界返回 TileType.None（2026-09-27 复审修复：原返回 Plain 属可通行型，
        /// 正确性全靠调用方先查 HasTile 兜着，属 API 陷阱）。调用方判定通行/放置前须经 HasTile/InBounds。
        /// </summary>
        public TileType GetTile(int x, int y)
        {
            if (!InBounds(x, y)) return TileType.None;
            return (TileType)tiles[y * width + x];
        }

        /// <summary>
        /// 该格是否有地形（无地形 = 虚空格）
        /// </summary>
        public bool HasTile(int x, int y) => InBounds(x, y) && tiles[y * width + x] > 0;

        [NonSerialized] private int _terrainRevision;
        [NonSerialized] private int _baseTerrainRevision;
        internal int TerrainRevision => _terrainRevision;
        internal int BaseTerrainRevision => _baseTerrainRevision;

        [Flags]
        private enum Passability : byte { Walk = 1, Fly = 2, Water = 4 }

        // Tile tags are attributes. Resolve them once, not at every grid edge of every swept route.
        private static readonly Dictionary<TileType, Passability> PassabilityByTile = BuildPassability();

        private static Dictionary<TileType, Passability> BuildPassability()
        {
            var result = new Dictionary<TileType, Passability>();
            foreach (TileType tile in Enum.GetValues(typeof(TileType)))
            {
                Passability flags = 0;
                foreach (var tag in tile.GetTags())
                {
                    if (tag == TileTag.AllowWalk) flags |= Passability.Walk;
                    else if (tag == TileTag.AllowFly) flags |= Passability.Fly;
                    else if (tag == TileTag.WaterTerrain) flags |= Passability.Water;
                }
                result[tile] = flags;
            }
            return result;
        }

        public void SetTile(int x, int y, TileType type)
        {
            if (!InBounds(x, y)) return;
            int index = y * width + x;
            if (tiles[index] == (int)type) return;
            tiles[index] = (int)type;
            _terrainRevision++;
        }

        /// <summary>
        /// 地形通行性判定（地形层）：按 ForceType 检查标签
        /// </summary>
        public bool IsPassable(int x, int y, ForceType forceType)
            => IsPassable(GetTile(x, y), forceType);

        internal bool IsTerrainPassable(int x, int z, ForceType forceType)
            => IsPassable(GetTerrain(x, z), forceType);

        internal static bool IsWater(TileType type) => type == TileType.Water || type == TileType.Swamp;

        internal static bool IsPassable(TileType type, ForceType forceType)
        {
            if (type == TileType.None) return false;

            PassabilityByTile.TryGetValue(type, out var flags);
            switch (forceType)
            {
                case ForceType.Walk:
                    return (flags & Passability.Walk) != 0;
                case ForceType.Fly:
                    return (flags & Passability.Fly) != 0;
                case ForceType.Amphibious:
                    return (flags & (Passability.Walk | Passability.Water)) != 0;
                case ForceType.Knockback:
                case ForceType.Pull:
                    return (flags & Passability.Walk) != 0; // 强制位移按地面路径判定
                case ForceType.Jump:
                case ForceType.Teleport:
                    return true; // 跳跃/瞬移落点校验由调用方做
                default:
                    return false;
            }
        }
    }
}
