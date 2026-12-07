using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    internal static class BattleTerrainPaletteBrush
    {
        // 补齐鼠标事件之间的格子，快速拖动也不会出现断点。
        internal static RectInt Apply(BattleMapData map, BattleTerrainStamp[] cells, Vector2Int from, Vector2Int to,
            int radius, BattleTerrainStamp brush, bool finish, bool tint, bool erase)
        {
            var changed = new RectInt();
            if (erase) brush = default;
            int steps = Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
            for (int step = 0; step <= steps; step++)
            {
                float t = steps == 0 ? 0f : (float)step / steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(from.x, to.x, t));
                int z = Mathf.RoundToInt(Mathf.Lerp(from.y, to.y, t));
                for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int i = x + dx, j = z + dz;
                    if (dx * dx + dz * dz > radius * radius || !map.TerrainInBounds(i, j)) continue;
                    var tile = map.GetBaseTerrain(i, j);
                    if (!erase && tile == TileType.None) continue;
                    int index = j * map.TerrainWidth + i;
                    var stamp = cells[index];
                    if (finish && (erase || BattleTerrainSurface.IsLand(tile)))
                    {
                        stamp.finish = brush.finish;
                        stamp.coverage = brush.coverage;
                    }
                    if (tint) stamp.tint = brush.tint;
                    stamp = stamp.Canonical();
                    if (stamp.Equals(cells[index])) continue;
                    cells[index] = stamp;
                    changed = Union(changed, new RectInt(i, j, 1, 1));
                }
            }
            return changed;
        }

        internal static RectInt Union(RectInt a, RectInt b)
        {
            if (a.width == 0) return b;
            if (b.width == 0) return a;
            int x = Mathf.Min(a.xMin, b.xMin), z = Mathf.Min(a.yMin, b.yMin);
            return new RectInt(x, z, Mathf.Max(a.xMax, b.xMax) - x, Mathf.Max(a.yMax, b.yMax) - z);
        }
    }
}
