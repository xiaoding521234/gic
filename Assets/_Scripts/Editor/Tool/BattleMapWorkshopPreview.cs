using System;
using System.Collections.Generic;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>隔离预览，复用真实棋盘网格、材质和冻融时间线。</summary>
    internal sealed class BattleMapWorkshopPreview : IDisposable
    {
        private readonly PreviewRenderUtility _view;
        private readonly BattleBoard _board;
        private readonly List<BattleCell> _testIce = new List<BattleCell>();
        private double _animateUntil;
        private bool _lastFrame;
        private readonly float _fit;

        internal BattleMapWorkshopPreview(BattleMapConfig config, BattleMapData data)
        {
            _fit = Mathf.Max(data.width, data.height) * (config.landscape != null && config.landscape.backdropMetres > 0 ? 0.76f : 0.56f);
            _view = new PreviewRenderUtility();
            var root = new GameObject("Battle workshop preview") { hideFlags = HideFlags.HideAndDontSave };
            _view.AddSingleGO(root);
            _board = root.AddComponent<BattleBoard>();
            _board.UseTileVisuals(Resources.Load<TileVisualsConfig>("Configs/TileVisualsConfig"));
            _board.UseTerrainArt(config.terrainArt, config.landscape);
            _board.Build(data.Clone());
            _board.BuildGrassDecor(_view.camera);
            _view.camera.clearFlags = CameraClearFlags.SolidColor;
            _view.camera.backgroundColor = new Color(0.30f, 0.43f, 0.44f);
            _view.camera.orthographic = true;
            _view.camera.nearClipPlane = 0.1f;
            _view.camera.farClipPlane = 200f;
        }

        internal bool Animating => _lastFrame || EditorApplication.timeSinceStartup < _animateUntil;

        internal void Draw(Rect rect, bool overhead, float zoom)
        {
            double now = EditorApplication.timeSinceStartup;
            _board.AdvanceWaterIce(now);
            _lastFrame = now < _animateUntil;
            var camera = _view.camera;
            camera.orthographicSize = Mathf.Max(1.2f, _fit * zoom);
            var rotation = Quaternion.Euler(overhead ? 89.7f : 55f, 0f, 0f);
            camera.transform.SetPositionAndRotation(Vector3.up * 0.42f - rotation * Vector3.forward * 60f, rotation);
            _view.BeginPreview(rect, GUIStyle.none);
            _view.Render(true);
            var texture = _view.EndPreview();
            if (texture != null) GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
        }

        internal void ChangeIce(bool freeze)
        {
            var map = _board.Map;
            double now = EditorApplication.timeSinceStartup;
            if (!freeze)
            {
                foreach (var cell in _testIce) _board.ApplyTerrainChangeAt(cell, map.MeltedTerrain(cell.x, cell.y), now);
                _testIce.Clear();
            }
            else if (_testIce.Count == 0 && FindTestShore(map, out var shore))
            {
                float gx = (shore.x + 0.5f) / map.TerrainSubdivision, gz = (shore.y + 0.5f) / map.TerrainSubdivision;
                var origin = _board.ContinuousCellToWorld(gx, gz);
                int radius = Mathf.Max(1, Mathf.RoundToInt(0.94f * map.TerrainSubdivision));
                for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                {
                    if (x * x + z * z > radius * radius || !BattleMapData.IsWater(map.GetBaseTerrain(shore.x + x, shore.y + z))) continue;
                    var cell = new BattleCell(shore.x + x, shore.y + z);
                    _testIce.Add(cell);
                    _board.ApplyTerrainChangeAt(cell, TileType.ThinIce, now, origin);
                }
            }
            _animateUntil = now + 0.77;
            _lastFrame = true;
        }

        private static bool FindTestShore(BattleMapData map, out BattleCell found)
        {
            found = default;
            float best = float.PositiveInfinity;
            var wanted = new Vector2(map.TerrainWidth * 0.34f, map.TerrainHeight * 0.36f);
            for (int z = 0; z < map.TerrainHeight; z++)
            for (int x = 0; x < map.TerrainWidth; x++)
            {
                if (!BattleMapData.IsWater(map.GetBaseTerrain(x, z))) continue;
                bool shore = BattleTerrainSurface.IsLand(map.GetBaseTerrain(x - 1, z)) || BattleTerrainSurface.IsLand(map.GetBaseTerrain(x, z - 1))
                    || BattleTerrainSurface.IsLand(map.GetBaseTerrain(x + 1, z)) || BattleTerrainSurface.IsLand(map.GetBaseTerrain(x, z + 1));
                float score = (new Vector2(x, z) - wanted).sqrMagnitude + (shore ? 0f : map.TerrainWidth * map.TerrainHeight);
                if (score >= best) continue;
                best = score;
                found = new BattleCell(x, z);
            }
            return !float.IsPositiveInfinity(best);
        }

        public void Dispose() => _view.Cleanup();
    }
}
