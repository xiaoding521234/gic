using GIC.Data;
using UnityEngine;

namespace GIC.UI
{
    internal static class BattleMapPreviewTerrain
    {
        private const int MaxSide = 512;
        private const int Left = 1, Right = 2, Down = 4, Up = 8;
        private static readonly Color32 Shore = new Color32(0xa5, 0xc0, 0xc7, 255);
        private static readonly Color32 Shallow = new Color32(0x74, 0x9d, 0xb4, 255);
        private static readonly Color32 Grid = new Color32(0x2e, 0x3e, 0x54, 255);

        // The room atlas is generated from the fine terrain, independent of battle materials.
        internal static Color32[] Rasterize(BattleMapData map, out int width, out int height)
        {
            int columns = map.TerrainWidth, rows = map.TerrainHeight;
            float scale = Mathf.Min(8f, (float)MaxSide / Mathf.Max(columns, rows));
            width = Mathf.Max(1, Mathf.RoundToInt(columns * scale));
            height = Mathf.Max(1, Mathf.RoundToInt(rows * scale));
            int split = map.TerrainSubdivision;

            var tiles = new TileType[columns * rows];
            var coast = new byte[tiles.Length];
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int cell = y * columns + x;
                TileType tile = map.GetBaseTerrain(x, y);
                tiles[cell] = tile;
                if (!BattleMapData.IsWater(tile)) continue;
                coast[cell] = (byte)((IsLand(x - 1, y) ? Left : 0) | (IsLand(x + 1, y) ? Right : 0)
                    | (IsLand(x, y - 1) ? Down : 0) | (IsLand(x, y + 1) ? Up : 0));
            }

            var pixels = new Color32[width * height];
            for (int py = 0; py < height; py++)
            {
                float gy = (py + 0.5f) * rows / height;
                int y = (int)gy;
                float v = gy - y;
                float gridY = GridDistance(gy / split);
                for (int px = 0; px < width; px++)
                {
                    float gx = (px + 0.5f) * columns / width;
                    int x = (int)gx;
                    float u = gx - x;
                    int cell = y * columns + x;
                    TileType tile = tiles[cell];
                    Color color = TileColor(tile);
                    if (BattleMapData.IsWater(tile))
                    {
                        byte edges = coast[cell];
                        float distance = 1f;
                        if ((edges & Left) != 0) distance = Mathf.Min(distance, u);
                        if ((edges & Right) != 0) distance = Mathf.Min(distance, 1f - u);
                        if ((edges & Down) != 0) distance = Mathf.Min(distance, v);
                        if ((edges & Up) != 0) distance = Mathf.Min(distance, 1f - v);
                        color = Color.Lerp(color, Shallow, (1f - distance) * 0.8f);
                        color = Color.Lerp(color, Shore, Mathf.Clamp01(1f - distance * 3.5f));
                        float ripple = Mathf.Sin(gy * 3.6f + Mathf.Sin(gx * 0.54f) * 0.8f);
                        color = Color.Lerp(color, Shore, Mathf.Clamp01((ripple - 0.78f) * 4f) * 0.12f);
                    }
                    if (tile != TileType.None)
                    {
                        float grid = Mathf.Min(gridY, GridDistance(gx / split));
                        color = Color.Lerp(color, Grid, Mathf.Clamp01(1f - grid * 15f) * 0.18f);
                        float grain = (((px * 23 ^ py * 41) & 31) - 15.5f) * 0.0011f;
                        float light = 0.98f + gy * (0.06f / rows) + grain;
                        color = new Color(color.r * light, color.g * light, color.b * light, 1f);
                    }
                    pixels[py * width + px] = color;
                }
            }
            return pixels;

            bool IsLand(int x, int y)
            {
                TileType tile = map.GetBaseTerrain(x, y);
                return tile != TileType.None && !BattleMapData.IsWater(tile);
            }
        }

        private static float GridDistance(float p)
        {
            float f = p - Mathf.Floor(p);
            return Mathf.Min(f, 1f - f);
        }

        private static Color32 TileColor(TileType tile) => tile switch
        {
            TileType.Water => new Color32(0x4d, 0x78, 0x9e, 255),
            TileType.Swamp => new Color32(0x58, 0x7e, 0x89, 255),
            TileType.Grassland => new Color32(0xba, 0xc4, 0xc0, 255),
            TileType.Plain => new Color32(0xc8, 0xcb, 0xbc, 255),
            TileType.Sand => new Color32(0xd7, 0xca, 0xac, 255),
            TileType.StonePath => new Color32(0xe1, 0xdd, 0xce, 255),
            TileType.Dirt => new Color32(0xa9, 0x9d, 0x8d, 255),
            TileType.Cobblestone => new Color32(0x99, 0xa5, 0xac, 255),
            TileType.Snow or TileType.Ice or TileType.ThinIce => new Color32(0xd5, 0xe2, 0xe8, 255),
            _ => new Color32(0x24, 0x33, 0x4b, 255),
        };
    }
}
