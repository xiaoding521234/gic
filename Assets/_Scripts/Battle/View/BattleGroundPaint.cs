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
        private const float ArtRadius = 0.145f;
        private const float WarpX = 0.105f, WarpDetailX = 0.027f, WarpZ = 0.105f, WarpDetailZ = 0.025f, ArtWarp = 0.48f;
        internal const float AuthoredPaintReach = ArtRadius + (WarpX + WarpDetailX) * ArtWarp;
        private readonly int _width, _height;
        private readonly float _cellsPerMetre, _halfWidth, _halfHeight;
        private readonly Layer[] _layers;
        private readonly ArtCell[] _art;

        internal struct Paint
        {
            internal Vector4 Low, High, Finishes, Tint, WaterTint;
        }

        private struct ArtCell
        {
            internal BattleTerrainFinish Finish;
            internal float Coverage;
            internal Vector4 Tint;
            internal bool Water;
        }

        internal BattleGroundPaint(BattleMapData map, BattleTerrainStamp[] stamps = null, BattleMapData opening = null)
        {
            _width = map.TerrainWidth;
            _height = map.TerrainHeight;
            _cellsPerMetre = map.TerrainSubdivision;
            _halfWidth = map.width * 0.5f;
            _halfHeight = map.height * 0.5f;
            _layers = new Layer[_width * _height];
            if (stamps != null && stamps.Length == _layers.Length) _art = new ArtCell[_layers.Length];
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int z = 0; z < _height; z++)
            for (int x = 0; x < _width; x++)
            {
                int i = z * _width + x;
                var type = map.GetBaseTerrain(x, z);
                _layers[i] = LayerOf(type);
                if (_art == null || type == TileType.None || stamps[i].IsEmpty
                    || (opening != null && opening.GetBaseTerrain(x, z) != type)) continue;
                bool water = BattleTerrainSurface.IsWater(type);
                var stamp = stamps[i];
                Color tint = stamp.tint;
                if (linear) tint = tint.linear;
                _art[i] = new ArtCell
                {
                    Finish = stamp.finish,
                    Coverage = water || !stamp.HasFinish ? 0f : stamp.coverage / 255f,
                    Water = water,
                    Tint = new Vector4(tint.r * tint.a, tint.g * tint.a, tint.b * tint.a, tint.a)
                };
            }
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
        internal Paint Sample(float x, float z)
        {
            float dx = WarpX * Mathf.Sin(x * 3.2f + z * 3.7f + 0.55f * Mathf.Sin(x * 0.8f - z * 1.8f))
                + WarpDetailX * Mathf.Sin(x * 8.7f - z * 10.2f);
            float dz = WarpZ * Mathf.Sin(z * 2.8f - x * 3.3f + 1.7f + 0.61f * Mathf.Sin(x * 1.3f + z * 1.7f))
                + WarpDetailZ * Mathf.Sin(x * 9.6f + z * 9.2f + 0.8f);
            float gx = (x + dx + _halfWidth) * _cellsPerMetre;
            float gz = (z + dz + _halfHeight) * _cellsPerMetre;
            float reach = BrushRadius * _cellsPerMetre;
            float inverseDiameter = 0.5f / reach;
            int minX = Mathf.Max(0, Mathf.FloorToInt(gx - reach)), maxX = Mathf.Min(_width - 1, Mathf.FloorToInt(gx + reach));
            int minZ = Mathf.Max(0, Mathf.FloorToInt(gz - reach)), maxZ = Mathf.Min(_height - 1, Mathf.FloorToInt(gz + reach));
            Vector4 low = Vector4.zero, high = Vector4.zero;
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
            var paint = new Paint { Low = low, High = high };
            if (_art != null) AddAuthoredPaint(x + dx * ArtWarp, z + dz * ArtWarp, ref paint);
            return paint;
        }

        internal void Sample(float x, float z, out Vector4 low, out Vector4 high)
        {
            var paint = Sample(x, z);
            low = paint.Low;
            high = paint.High;
        }

        // 画笔的过渡比基础地层窄：一格仍能看出颜色，边缘不露出方框。
        private void AddAuthoredPaint(float x, float z, ref Paint paint)
        {
            float gx = (x + _halfWidth) * _cellsPerMetre, gz = (z + _halfHeight) * _cellsPerMetre;
            float reach = ArtRadius * _cellsPerMetre, inverseDiameter = 0.5f / reach;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(gx - reach)), x1 = Mathf.Min(_width - 1, Mathf.FloorToInt(gx + reach));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(gz - reach)), z1 = Mathf.Min(_height - 1, Mathf.FloorToInt(gz + reach));
            // 在地图外沿截断核并重新归一化，画到边缘不会露出一圈未染色底材。
            float domain = (Integral(_width - gx, inverseDiameter) - Integral(-gx, inverseDiameter))
                * (Integral(_height - gz, inverseDiameter) - Integral(-gz, inverseDiameter));
            if (domain <= 0f) return;
            float normalizer = 1f / domain;
            Vector4 low = Vector4.zero, high = Vector4.zero;
            float coverage = 0f;
            for (int j = z0; j <= z1; j++)
            {
                float wz = (Integral(j + 1 - gz, inverseDiameter) - Integral(j - gz, inverseDiameter)) * normalizer;
                for (int i = x0; i <= x1; i++)
                {
                    var art = _art[j * _width + i];
                    if (art.Coverage <= 0f && art.Tint.w <= 0f) continue;
                    float w = wz * (Integral(i + 1 - gx, inverseDiameter) - Integral(i - gx, inverseDiameter));
                    if (art.Water) paint.WaterTint += art.Tint * w;
                    else paint.Tint += art.Tint * w;
                    float fill = w * art.Coverage;
                    if (fill <= 0f) continue;
                    coverage += fill;
                    int slot = (int)art.Finish - 1;
                    if (slot < 4) low[slot] += fill;
                    else if (slot == 4) high.x += fill;
                    else paint.Finishes[slot - 5] += fill;
                }
            }
            float baseWeight = 1f - Mathf.Clamp01(coverage);
            paint.Low = paint.Low * baseWeight + low;
            paint.High = paint.High * baseWeight + high;
        }

        private static float Integral(float distance, float inverseDiameter)
        {
            float t = Mathf.Clamp01(0.5f + distance * inverseDiameter);
            return t * t * (3f - 2f * t);
        }
    }
}
