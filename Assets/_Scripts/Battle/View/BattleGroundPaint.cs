using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>由离散底材生成连续的米制绘制权重，不参与通行判定。</summary>
    internal sealed class BattleGroundPaint
    {
        // 顺序与 Blend Ground shader 的两个权重通道一致。水下用沙色作平面的底稿。
        internal enum Layer { Meadow, Earth, Sand, Flagstone, Cobble, Snow, Frost, Count }
        internal const float BrushRadius = 0.22f;
        private readonly int _width, _height;
        private readonly float _cellsPerMetre, _halfWidth, _halfHeight;
        private readonly Layer[] _layers;

        internal BattleGroundPaint(BattleMapData map)
        {
            _width = map.TerrainWidth;
            _height = map.TerrainHeight;
            _cellsPerMetre = map.TerrainSubdivision;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            _layers = new Layer[_width * _height];
            for (int z = 0; z < _height; z++)
            for (int x = 0; x < _width; x++) _layers[z * _width + x] = LayerOf(map.GetBaseTerrain(x, z));
        }

        internal static Layer LayerOf(TileType type) => type switch
        {
            TileType.None => Layer.Count,
            TileType.Dirt => Layer.Earth,
            TileType.Sand or TileType.Water or TileType.Swamp or TileType.ThinIce => Layer.Sand,
            TileType.StonePath => Layer.Flagstone,
            TileType.Cobblestone => Layer.Cobble,
            TileType.Snow => Layer.Snow,
            TileType.Ice => Layer.Frost,
            _ => Layer.Meadow
        };

        // 先弯曲刷子的取样坐标，再积分邻格覆盖面积。直边会起伏，直角和短尖角被圆化；
        // 不对格中心做阈值分类，也不把同一色只混在格线的一侧。
        internal void Sample(float x, float z, out Vector4 low, out Vector4 high)
        {
            float dx = 0.105f * Mathf.Sin(x * 3.2f + z * 3.7f + 0.55f * Mathf.Sin(x * 0.8f - z * 1.8f))
                + 0.027f * Mathf.Sin(x * 8.7f - z * 10.2f);
            float dz = 0.105f * Mathf.Sin(z * 2.8f - x * 3.3f + 1.7f + 0.61f * Mathf.Sin(x * 1.3f + z * 1.7f))
                + 0.025f * Mathf.Sin(x * 9.6f + z * 9.2f + 0.8f);
            float gx = (x + dx + _halfWidth) * _cellsPerMetre;
            float gz = (z + dz + _halfHeight) * _cellsPerMetre;
            float reach = BrushRadius * _cellsPerMetre;
            float inverseDiameter = 0.5f / reach;
            int minX = Mathf.Max(0, Mathf.FloorToInt(gx - reach)), maxX = Mathf.Min(_width - 1, Mathf.FloorToInt(gx + reach));
            int minZ = Mathf.Max(0, Mathf.FloorToInt(gz - reach)), maxZ = Mathf.Min(_height - 1, Mathf.FloorToInt(gz + reach));
            low = high = Vector4.zero;
            for (int j = minZ; j <= maxZ; j++)
            {
                float wz = Integral(j + 1 - gz, inverseDiameter) - Integral(j - gz, inverseDiameter);
                for (int i = minX; i <= maxX; i++)
                {
                    var layer = _layers[j * _width + i];
                    if (layer == Layer.Count) continue;
                    float w = wz * (Integral(i + 1 - gx, inverseDiameter) - Integral(i - gx, inverseDiameter));
                    if ((int)layer < 4) low[(int)layer] += w;
                    else high[(int)layer - 4] += w;
                }
            }

            // 保留窄路和小块裸沙的色芯，而不是把整条过渡混成低饱和色。
            for (int i = 0; i < 4; i++) low[i] *= 0.55f + low[i];
            for (int i = 0; i < 3; i++) high[i] *= 0.55f + high[i];
            float sum = low.x + low.y + low.z + low.w + high.x + high.y + high.z;
            // 地图外延或虚空不提供底材。仅未绘制的虚空中心可能得到零权重。
            if (sum <= 0f) low.x = 1f;
            else { low /= sum; high /= sum; }
        }

        private static float Integral(float distance, float inverseDiameter)
        {
            float t = Mathf.Clamp01(0.5f + distance * inverseDiameter);
            return t * t * (3f - 2f * t);
        }
    }
}
