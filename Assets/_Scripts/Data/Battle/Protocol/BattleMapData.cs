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

        /// <summary>平铺地形类型（TileType 的 int 值，行优先：index = y * width + x）</summary>
        public List<int> tiles = new List<int>();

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
            spawnCenters = spawnCenters == null ? null : new List<BattleCell>(spawnCenters),
            resourceNodes = resourceNodes?.ConvertAll(node => node?.Clone()),
            faction = faction,
        };

        public bool InBounds(int x, int y) => x >= 0 && x < width && y >= 0 && y < height;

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
        internal int TerrainRevision => _terrainRevision;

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
        {
            if (!HasTile(x, y)) return false; // 虚空不可通行

            PassabilityByTile.TryGetValue(GetTile(x, y), out var flags);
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
