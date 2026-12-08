using System;
using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>编辑用的平面色稿。重用实机的岸线和材质权重，不加载场景或读取贴图像素。</summary>
    internal sealed class BattleTerrainPalettePreview : IDisposable
    {
        private const int MaxPixels = 512;
        private static readonly Color32[] LayerColors =
        {
            new Color32(111, 145, 73, 255), new Color32(158, 125, 82, 255), new Color32(209, 193, 137, 255),
            new Color32(140, 143, 139, 255), new Color32(143, 156, 148, 255), new Color32(222, 239, 243, 255),
            new Color32(156, 197, 221, 255), new Color32(170, 181, 182, 255), new Color32(184, 174, 151, 255),
            new Color32(126, 148, 99, 255), new Color32(167, 164, 91, 255)
        };

        private readonly BattleMapData _map;
        private readonly Texture2D _painted, _logic;
        private readonly Color32[] _pixels;
        private readonly Point[] _points;
        private readonly Color[] _layers;
        private readonly bool _linear;
        private readonly Color _void, _shoal, _deep, _swamp;
        private RectInt _dirty;

        private struct Point
        {
            internal float X, Z, Shore, Depth;
            internal bool Visible, Water, Swamp;
        }

        internal BattleTerrainPalettePreview(BattleMapData map, BattleLandscapeProfile profile = null)
        {
            _map = map;
            _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            _layers = Array.ConvertAll(LayerColors, WorkingColor);
            _void = new Color32(32, 41, 40, 255);
            _shoal = WorkingColor(new Color32(111, 211, 190, 255));
            _deep = WorkingColor(new Color32(40, 146, 164, 255));
            _swamp = WorkingColor(new Color32(92, 132, 109, 255));
            int columns = map.TerrainWidth, rows = map.TerrainHeight;
            _logic = Create(columns, rows, FilterMode.Point);
            var logicPixels = new Color32[columns * rows];
            for (int z = 0; z < rows; z++)
            for (int x = 0; x < columns; x++)
            {
                var tile = map.GetBaseTerrain(x, z);
                logicPixels[z * columns + x] = tile switch
                {
                    TileType.None => (Color32)_void,
                    TileType.Water => new Color32(69, 142, 178, 255),
                    TileType.Swamp => new Color32(92, 132, 109, 255),
                    TileType.Plain => new Color32(139, 154, 105, 255),
                    _ => LayerColors[(int)BattleGroundPaint.LayerOf(tile)]
                };
            }
            _logic.SetPixels32(logicPixels);
            _logic.Apply(false, true);

            float density = Mathf.Min(6f, (float)MaxPixels / Mathf.Max(columns, rows));
            int width = Mathf.Max(1, Mathf.RoundToInt(columns * density)), height = Mathf.Max(1, Mathf.RoundToInt(rows * density));
            _painted = Create(width, height, FilterMode.Bilinear);
            _pixels = new Color32[width * height];
            _points = new Point[_pixels.Length];
            var contour = new BattleTerrainSurface(map, 0.5f, 0.36f,
                landscape: profile != null ? new BattleLandscape(map, profile) : null);
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                float gx = (x + 0.5f) * map.width / width, gz = (z + 0.5f) * map.height / height;
                var tile = map.GetBaseTerrain(Mathf.FloorToInt(gx * map.TerrainSubdivision), Mathf.FloorToInt(gz * map.TerrainSubdivision));
                bool visible = contour.TrySampleWorld(gx, gz, out float floor, out float shore, out bool water);
                _points[z * width + x] = new Point { X = gx - map.width * 0.5f, Z = gz - map.height * 0.5f,
                    Shore = shore, Depth = contour.WaterLevel - floor, Visible = visible, Water = water, Swamp = tile == TileType.Swamp };
            }
            InvalidateAll();
        }

        internal void InvalidateAll() => _dirty = new RectInt(0, 0, _map.TerrainWidth, _map.TerrainHeight);

        internal void Invalidate(RectInt region)
        {
            if (region.width == 0) return;
            int pad = Mathf.CeilToInt(BattleGroundPaint.AuthoredPaintReach * _map.TerrainSubdivision);
            _dirty = BattleTerrainPaletteBrush.Union(_dirty,
                new RectInt(region.x - pad, region.y - pad, region.width + pad * 2, region.height + pad * 2));
        }

        internal Texture2D Texture(BattleTerrainStamp[] cells, bool logic)
        {
            if (logic) return _logic;
            if (_dirty.width == 0) return _painted;
            int width = _painted.width, height = _painted.height;
            float sx = (float)width / _map.TerrainWidth, sz = (float)height / _map.TerrainHeight;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(_dirty.xMin * sx)), x1 = Mathf.Min(width, Mathf.CeilToInt(_dirty.xMax * sx));
            int z0 = Mathf.Max(0, Mathf.FloorToInt(_dirty.yMin * sz)), z1 = Mathf.Min(height, Mathf.CeilToInt(_dirty.yMax * sz));
            var brush = new BattleGroundPaint(_map, cells);
            for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
            {
                int index = z * width + x;
                var p = _points[index];
                if (!p.Visible) { _pixels[index] = _void; continue; }
                var paint = brush.Sample(p.X, p.Z);
                var color = p.Water ? WaterColor(p, paint.WaterTint) : GroundColor(p, paint);
                _pixels[index] = _linear ? color.gamma : color;
            }
            _painted.SetPixels32(_pixels);
            _painted.Apply(false, false);
            _dirty = default;
            return _painted;
        }

        private Color GroundColor(Point p, BattleGroundPaint.Paint paint)
        {
            float sand = paint.Low.x * BattleTerrainSurface.ShoreSand(p.X, p.Z, p.Shore);
            Color color = _layers[0] * (paint.Low.x - sand) + _layers[1] * paint.Low.y + _layers[2] * (paint.Low.z + sand)
                + _layers[3] * paint.Low.w + _layers[4] * paint.High.x + _layers[5] * paint.High.y + _layers[6] * paint.High.z;
            for (int i = 0; i < 4; i++) color += _layers[7 + i] * paint.Finishes[i];
            color *= Mathf.Lerp(0.86f, 1.06f, BattleTerrainSurface.MeadowField(p.X, p.Z));
            return Grade(color, paint.Tint);
        }

        private Color WaterColor(Point p, Vector4 tint)
        {
            var color = Color.Lerp(_shoal, _deep, BattleLandscape.Smooth(0.045f, 0.72f, p.Depth));
            if (p.Swamp) color = Color.Lerp(color, _swamp, 0.70f);
            return Grade(color, tint);
        }

        // 与 GicGradeGround 相同的预乘色混合；面板只省略材质笔触、真实光照和水面动画。
        private static Color Grade(Color color, Vector4 tint)
        {
            float luma = Mathf.Clamp01(0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b);
            color = color * (1f - tint.w) + new Color(tint.x, tint.y, tint.z, 0f) * (0.56f + 0.72f * luma);
            color.a = 1f;
            return color;
        }

        private Color WorkingColor(Color32 value) => _linear ? ((Color)value).linear : value;

        private static Texture2D Create(int width, int height, FilterMode filter) => new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave, filterMode = filter, wrapMode = TextureWrapMode.Clamp
        };

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(_painted);
            UnityEngine.Object.DestroyImmediate(_logic);
        }
    }
}
