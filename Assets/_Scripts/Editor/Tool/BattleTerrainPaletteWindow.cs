using System.IO;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>在不打开战斗场景的情况下，逐细格编辑地图美术层。</summary>
    internal sealed class BattleTerrainPaletteWindow : EditorWindow
    {
        private const int CanvasHint = 1860215;
        private const string UndoLabel = "绘制战场地表";
        private static readonly string[] Views = { "美术色稿", "玩法底材" };
        private static readonly string[] Tools = { "选格", "绘制", "吸管", "擦除" };
        private static readonly string[] Channels = { "材质与颜色", "仅材质", "仅颜色" };
        private static readonly string[] Finishes = { "原底材", "草地", "泥土", "浅沙", "石板", "圆石", "浅灰岩面", "滩涂碎石", "苔藓岩", "暖色干草" };
        private static readonly Color SelectionColor = new Color(1f, 0.85f, 0.54f, 1f);
        private static readonly GUIContent TintLabel = new GUIContent("笔刷色", "sRGB 颜色；染色强度可独立调整。色稿不含实机光照。");
        private static readonly (Color32 Color, GUIContent Label)[] Swatches =
        {
            (new Color32(217, 198, 147, 255), new GUIContent("", "日照暖沙 · #D9C693")),
            (new Color32(166, 185, 197, 255), new GUIContent("", "冷灰岩 · #A6B9C5")),
            (new Color32(126, 196, 105, 255), new GUIContent("", "雨后嫩草 · #7EC469")),
            (new Color32(197, 177, 100, 255), new GUIContent("", "暖色草穗 · #C5B164")),
            (new Color32(81, 221, 210, 255), new GUIContent("", "浅滩青 · #51DDD2"))
        };
        private enum Tool { Select, Paint, Pick, Erase }
        private enum Channel { Both, Finish, Tint }

        [SerializeField] private BattleMapConfig _config;
        [SerializeField] private Tool _tool;
        [SerializeField] private Channel _channel;
        [SerializeField] private BattleTerrainFinish _finish = BattleTerrainFinish.Granite;
        [SerializeField] private Color _color = new Color32(176, 195, 201, 255);
        [SerializeField] private float _strength = 80f, _tintStrength = 35f;
        [SerializeField] private int _radius;
        [SerializeField] private bool _grid = true, _logic;
        private BattleMapData _map;
        private BattleTerrainArt _art;
        private BattleTerrainStamp[] _cells;
        private BattleTerrainPalettePreview _preview;
        private int _configDirty, _artDirty, _canvasId;
        private float _zoom = 1f;
        private Vector2 _pan, _panelScroll;
        private Vector2Int? _selected, _hover, _lastCell;
        private bool _painting, _panning, _strokeChanged;

        private bool CanEdit => !EditorApplication.isPlayingOrWillChangePlaymode && _config != null && EditorUtility.IsPersistent(_config);
        private bool CanWrite => CanEdit && _art != null && _art == _config.terrainArt && _cells != null;
        private bool WriteFinish => _channel != Channel.Tint;
        private bool WriteTint => _channel != Channel.Finish;

        [MenuItem("Tools/TG/地表调色板")]
        private static void Open()
        {
            var window = GetWindow<BattleTerrainPaletteWindow>();
            if (Selection.activeObject is BattleMapConfig map && map != window._config) window.LoadMap(map);
            window.Show();
        }

        #region 生命周期和资产

        private void OnEnable()
        {
            titleContent = new GUIContent("地表调色板");
            minSize = new Vector2(730f, 430f);
            wantsMouseMove = true;
            wantsMouseEnterLeaveWindow = true;
            Undo.undoRedoPerformed += OnUndoRedo;
            LoadMap(_config != null ? _config : Selection.activeObject as BattleMapConfig
                ?? Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName));
        }

        private void OnDisable()
        {
            FinishStroke(true);
            Undo.undoRedoPerformed -= OnUndoRedo;
            _preview?.Dispose();
            _preview = null;
        }

        private void OnLostFocus()
        {
            FinishStroke(true);
            _hover = null;
            Repaint();
        }

        private void OnUndoRedo()
        {
            FinishStroke(false);
            if (_config != null && EditorUtility.GetDirtyCount(_config) != _configDirty) LoadMap(_config, false);
            else ReadArt();
            Repaint();
        }

        private void LoadMap(BattleMapConfig config, bool fit = true)
        {
            _config = config;
            _map = config != null ? config.BuildData() : null;
            if (_map != null && !_map.HasValidTerrainLayout()) _map = null;
            _configDirty = config != null ? EditorUtility.GetDirtyCount(config) : 0;
            _preview?.Dispose();
            _preview = null;
            if (fit) { _zoom = 1f; _pan = Vector2.zero; _selected = null; }
            if (_selected is Vector2Int cell && (_map == null || !_map.TerrainInBounds(cell.x, cell.y))) _selected = null;
            _hover = null;
            ReadArt();
        }

        private void ReadArt()
        {
            _art = _config != null ? _config.terrainArt : null;
            _artDirty = _art != null ? EditorUtility.GetDirtyCount(_art) : 0;
            _cells = null;
            if (_art != null && _map != null) _art.TryExpand(_map.TerrainWidth, _map.TerrainHeight, out _cells);
            _preview?.InvalidateAll();
        }

        private void CreateArt()
        {
            if (!CanEdit || _map == null || _cells != null) return;
            string path = EditorUtility.SaveFilePanelInProject("创建地表画板", _config.name + "_TerrainArt", "asset",
                "新建独立美术资产；不会覆盖已有画板。", "Assets/Art/Battle");
            if (string.IsNullOrEmpty(path) || !CanEdit) return;
            if (File.Exists(path) || File.Exists(path + ".meta") || AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                EditorUtility.DisplayDialog("地表调色板", "此路径已有资产，请选择一个新的文件名。", "确定");
                return;
            }
            var art = CreateInstance<BattleTerrainArt>();
            int columns = _map.TerrainWidth, rows = _map.TerrainHeight;
            art.SetCells(columns, rows, new BattleTerrainStamp[columns * rows]);
            AssetDatabase.CreateAsset(art, path);
            if (!AssetDatabase.Contains(art)) { DestroyImmediate(art); return; }

            Undo.RecordObject(_config, "关联地表画板");
            _config.terrainArt = art;
            EditorUtility.SetDirty(_config);
            _configDirty = EditorUtility.GetDirtyCount(_config);
            ReadArt();
        }

        private void SaveArt()
        {
            if (!CanWrite) return;
            FinishStroke(true);
            AssetDatabase.SaveAssetIfDirty(_art);
            AssetDatabase.SaveAssetIfDirty(_config);
        }

        #endregion

        #region 界面

        private void OnGUI()
        {
            if (_config != null && EditorUtility.GetDirtyCount(_config) != _configDirty)
            {
                FinishStroke(false);
                LoadMap(_config, false);
            }
            else if (_config != null && (_config.terrainArt != _art || (_art != null && EditorUtility.GetDirtyCount(_art) != _artDirty)))
            {
                FinishStroke(false);
                ReadArt();
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("战场", GUILayout.Width(38f));
                var config = (BattleMapConfig)EditorGUILayout.ObjectField(_config, typeof(BattleMapConfig), false, GUILayout.MinWidth(120f));
                if (config != _config) { FinishStroke(true); LoadMap(config); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("适应画布", EditorStyles.toolbarButton)) { _zoom = 1f; _pan = Vector2.zero; }
                _grid = GUILayout.Toggle(_grid, "格线", EditorStyles.toolbarButton);
                using (new EditorGUI.DisabledScope(!CanWrite))
                    if (GUILayout.Button("保存地图与画板", EditorStyles.toolbarButton)) SaveArt();
            }

            if (_map == null || _config == null)
            {
                EditorGUILayout.HelpBox("请选择一张有有效地形布局的战场地图。", MessageType.Info);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    _logic = GUILayout.Toolbar(_logic ? 1 : 0, Views) == 1;
                    DrawCanvas(GUILayoutUtility.GetRect(320f, 16000f, 180f, 16000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)));
                    EditorGUILayout.LabelField($"{_map.TerrainWidth} × {_map.TerrainHeight} 格  /  {_map.TerrainSizeCm} cm     " +
                        (_logic ? "玩法底材（只读）" : "编辑色稿（不含实机贴图、植被与光照）"), EditorStyles.miniLabel);
                }
                DrawTools();
            }
        }

        private void DrawTools()
        {
            using var column = new EditorGUILayout.VerticalScope(GUILayout.Width(270f), GUILayout.ExpandWidth(false));
            _panelScroll = EditorGUILayout.BeginScrollView(_panelScroll);
            EditorGUILayout.LabelField(_config.mapName, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("滚轮缩放 · 中键平移 · Alt+左键取样", EditorStyles.miniLabel);
            if (!CanEdit)
                EditorGUILayout.HelpBox("退出运行模式后才能保存和绘制。", MessageType.Info);
            else if (_cells == null)
            {
                EditorGUILayout.HelpBox(_art == null ? "此图还没有独立的地表画板。" : "现有画板的数据异常或尺寸不匹配，可以保留旧资产另建画板。",
                    _art == null ? MessageType.Info : MessageType.Warning);
                if (GUILayout.Button(_art == null ? "创建并关联画板…" : "另建画板…")) CreateArt();
            }

            EditorGUILayout.Space(8f);
            _tool = (Tool)GUILayout.Toolbar((int)_tool, Tools);
            using (new EditorGUI.DisabledScope(!CanWrite))
            {
                _channel = (Channel)EditorGUILayout.Popup("编辑通道", (int)_channel, Channels);
                _radius = EditorGUILayout.IntSlider("半径（格）", _radius, 0, 8);
                EditorGUILayout.LabelField(_radius == 0 ? "单格笔 · 不改周围格的存档" : "圆形笔 · 拖动连续填格", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!WriteFinish))
                {
                    _finish = (BattleTerrainFinish)EditorGUILayout.Popup("表面材质", (int)_finish, Finishes);
                    using (new EditorGUI.DisabledScope(_finish == BattleTerrainFinish.Inherit))
                        _strength = EditorGUILayout.Slider("材质覆盖 %", _strength, 0f, 100f);
                }
                using (new EditorGUI.DisabledScope(!WriteTint))
                {
                    _color = EditorGUILayout.ColorField(TintLabel, _color, true, false, false);
                    _tintStrength = EditorGUILayout.Slider("染色强度 %", _tintStrength, 0f, 100f);
                    DrawSwatches();
                }
            }

            EditorGUILayout.Space(12f);
            EditorGUILayout.LabelField("单格检视", EditorStyles.boldLabel);
            if (_selected is Vector2Int cell)
            {
                var tile = _map.GetBaseTerrain(cell.x, cell.y);
                var stamp = StampAt(cell);
                EditorGUILayout.LabelField($"X {cell.x:D2}   Z {cell.y:D2}", "底材：" + tile.GetDisplayName());
                EditorGUILayout.LabelField("当前材质", stamp.HasFinish && BattleTerrainSurface.IsLand(tile)
                    ? $"{Finishes[(int)stamp.finish]} · {Percent(stamp.coverage):0.#}%" : "继承");
                EditorGUILayout.LabelField("当前染色", stamp.tint.a == 0 ? "无" : $"#{stamp.tint.r:X2}{stamp.tint.g:X2}{stamp.tint.b:X2} · {Percent(stamp.tint.a):0.#}%");
                bool water = BattleTerrainSurface.IsWater(tile), erase = _tool == Tool.Erase;
                if (water) EditorGUILayout.HelpBox("水域只接受调色，不会被画成陆地。", MessageType.None);
                using (new EditorGUI.DisabledScope(!CanWrite || _logic || (!erase && (tile == TileType.None || (water && !WriteTint)))))
                    if (GUILayout.Button(erase ? "擦除此格" : "应用到此格")) { Write(cell, cell, 0, erase); FinishStroke(true); }
            }
            else EditorGUILayout.LabelField("在画布上点选 25 cm 小格。", EditorStyles.miniLabel);
            EditorGUILayout.EndScrollView();
        }

        private void DrawSwatches()
        {
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Label("星落湖色卡", EditorStyles.miniLabel, GUILayout.Width(92f));
            foreach (var entry in Swatches)
            {
                var rect = GUILayoutUtility.GetRect(20f, 18f, GUILayout.ExpandWidth(false));
                if (GUI.Button(rect, entry.Label)) _color = entry.Color;
                if (Event.current.type == EventType.Repaint)
                {
                    var chip = new Rect(rect.x + 3f, rect.y + 3f, rect.width - 6f, rect.height - 6f);
                    var color = (Color)entry.Color;
                    EditorGUI.DrawRect(chip, GUI.enabled ? color : Color.Lerp(color, Color.gray, 0.6f));
                    if (GUI.enabled && ((Color32)_color).Equals(entry.Color)) Outline(chip, Color.white, 1f);
                }
            }
        }

        private void DrawCanvas(Rect canvas)
        {
            _canvasId = GUIUtility.GetControlID(CanvasHint, FocusType.Passive);
            if (canvas.width < 50f || canvas.height < 50f) return;

            var viewport = new Rect(Vector2.zero, canvas.size);
            float cellSize = Mathf.Min((viewport.width - 24f) / _map.TerrainWidth, (viewport.height - 24f) / _map.TerrainHeight) * _zoom;
            var size = new Vector2(cellSize * _map.TerrainWidth, cellSize * _map.TerrainHeight);
            var limit = Vector2.Max(Vector2.zero, (size - viewport.size + Vector2.one * 24f) * 0.5f);
            _pan = new Vector2(Mathf.Clamp(_pan.x, -limit.x, limit.x), Mathf.Clamp(_pan.y, -limit.y, limit.y));
            var picture = new Rect((viewport.size - size) * 0.5f + _pan, size);

            GUI.BeginGroup(canvas);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(viewport, new Color32(34, 42, 42, 255));
                _preview ??= new BattleTerrainPalettePreview(_map, _config.landscape);
                GUI.DrawTexture(picture, _preview.Texture(_cells, _logic), ScaleMode.StretchToFill, false);
                if (_grid) DrawGrid(picture, cellSize);
                if (_hover is Vector2Int hover)
                {
                    if (CanWrite && !_logic && (_tool == Tool.Paint || _tool == Tool.Erase))
                    {
                        var ink = _tool == Tool.Erase ? new Color(0.95f, 0.56f, 0.39f, 0.27f) : new Color(1f, 0.92f, 0.72f, 0.20f);
                        for (int z = -_radius; z <= _radius; z++)
                        for (int x = -_radius; x <= _radius; x++)
                        {
                            var dest = hover + new Vector2Int(x, z);
                            var type = _map.GetBaseTerrain(dest.x, dest.y);
                            if (x * x + z * z <= _radius * _radius && _map.TerrainInBounds(dest.x, dest.y)
                                && (_tool == Tool.Erase || (type != TileType.None && (BattleTerrainSurface.IsLand(type) || WriteTint))))
                                EditorGUI.DrawRect(CellRect(picture, cellSize, dest), ink);
                        }
                    }
                    Outline(CellRect(picture, cellSize, hover), new Color(1f, 1f, 1f, 0.75f), 1f);
                }
                if (_selected is Vector2Int selected) Outline(CellRect(picture, cellSize, selected), SelectionColor, 1.5f);
            }
            else HandleCanvas(viewport, picture, cellSize);
            GUI.EndGroup();
        }

        private void DrawGrid(Rect picture, float size)
        {
            int step = _map.TerrainSubdivision;
            for (int x = 0; x <= _map.TerrainWidth; x++)
            {
                bool block = x % step == 0;
                if (block || size >= 12f) EditorGUI.DrawRect(new Rect(picture.x + size * x, picture.y, 1f, picture.height), GridColor(block));
            }
            for (int z = 0; z <= _map.TerrainHeight; z++)
            {
                bool block = z % step == 0;
                if (block || size >= 12f) EditorGUI.DrawRect(new Rect(picture.x, picture.y + size * z, picture.width, 1f), GridColor(block));
            }
        }

        private static Color GridColor(bool block) => new Color(0.04f, 0.07f, 0.06f, block ? 0.38f : 0.19f);

        private Rect CellRect(Rect picture, float size, Vector2Int cell)
            => new Rect(picture.x + cell.x * size, picture.yMax - (cell.y + 1) * size, size, size);

        private static void Outline(Rect r, Color color, float px)
        {
            px = Mathf.Min(px, r.width * 0.4f);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, px), color);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - px, r.width, px), color);
            EditorGUI.DrawRect(new Rect(r.x, r.y, px, r.height), color);
            EditorGUI.DrawRect(new Rect(r.xMax - px, r.y, px, r.height), color);
        }

        #endregion

        #region 画布输入和笔划提交

        private void HandleCanvas(Rect viewport, Rect picture, float cellSize)
        {
            var e = Event.current;
            bool overCanvas = viewport.Contains(e.mousePosition);
            Vector2Int? cell = null;
            if (overCanvas && picture.Contains(e.mousePosition))
            {
                int x = Mathf.FloorToInt((e.mousePosition.x - picture.x) / cellSize);
                int z = _map.TerrainHeight - 1 - Mathf.FloorToInt((e.mousePosition.y - picture.y) / cellSize);
                if (_map.TerrainInBounds(x, z)) cell = new Vector2Int(x, z);
            }
            if (e.type == EventType.MouseLeaveWindow) cell = null;
            if (_hover != cell) { _hover = cell; Repaint(); }

            if (overCanvas && e.type == EventType.ScrollWheel && !_painting && !_panning)
            {
                float zoom = Mathf.Clamp(_zoom * Mathf.Pow(1.16f, -e.delta.y), 1f, 16f);
                _pan += (e.mousePosition - picture.center) * (1f - zoom / _zoom);
                _zoom = zoom;
                e.Use(); Repaint();
                return;
            }
            if (overCanvas && e.type == EventType.MouseDown && GUIUtility.hotControl == 0)
            {
                GUIUtility.keyboardControl = 0;
                if (e.button == 2)
                {
                    _panning = true;
                    GUIUtility.hotControl = _canvasId;
                    e.Use();
                }
                else if (e.button == 0 && cell is Vector2Int start)
                {
                    _selected = start;
                    if (e.alt || _tool == Tool.Pick) Pick(start);
                    else if (CanWrite && !_logic && (_tool == Tool.Paint || _tool == Tool.Erase))
                    {
                        _painting = true;
                        _lastCell = start;
                        GUIUtility.hotControl = _canvasId;
                        Write(start, start, _radius, _tool == Tool.Erase);
                    }
                    e.Use(); Repaint();
                }
            }
            if (GUIUtility.hotControl != _canvasId) return;
            if (e.type == EventType.MouseDrag)
            {
                if (_panning) _pan += e.delta;
                else if (_painting)
                {
                    if (cell is Vector2Int to && to != _lastCell)
                    {
                        _selected = to;
                        Write(_lastCell ?? to, to, _radius, _tool == Tool.Erase);
                    }
                    _lastCell = cell;
                }
                e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseUp && (e.button == 0 && _painting || e.button == 2 && _panning))
            {
                FinishStroke(true);
                e.Use();
            }
            else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                FinishStroke(false);
                e.Use();
            }
        }

        private BattleTerrainStamp StampAt(Vector2Int cell) => _cells?[cell.y * _map.TerrainWidth + cell.x] ?? default;

        private void Pick(Vector2Int cell)
        {
            var stamp = StampAt(cell);
            bool land = BattleTerrainSurface.IsLand(_map.GetBaseTerrain(cell.x, cell.y));
            _finish = land ? stamp.finish : BattleTerrainFinish.Inherit;
            _strength = land ? Percent(stamp.coverage) : 0;
            if (stamp.tint.a != 0) { _color = stamp.tint; _color.a = 1f; }
            _tintStrength = Percent(stamp.tint.a);
        }

        private void Write(Vector2Int from, Vector2Int to, int radius, bool erase)
        {
            if (!CanWrite) return;
            Color32 color = _color;
            color.a = ToByte(_tintStrength);
            var stamp = new BattleTerrainStamp { finish = _finish, coverage = ToByte(_strength), tint = color };
            var area = BattleTerrainPaletteBrush.Apply(_map, _cells, from, to, radius, stamp, WriteFinish, WriteTint, erase);
            if (area.width == 0) return;
            _strokeChanged = true;
            _preview?.Invalidate(area);
        }

        private void FinishStroke(bool commit)
        {
            bool captured = _painting || _panning;
            if (captured && GUIUtility.hotControl == _canvasId) GUIUtility.hotControl = 0;
            _painting = _panning = false;
            _lastCell = null;
            if (!_strokeChanged) return;
            _strokeChanged = false;
            if (commit && CanWrite)
            {
                // 整条笔划只形成一条撤销记录；拖动时只更新内存色稿。
                Undo.RegisterCompleteObjectUndo(_art, UndoLabel);
                _art.SetCells(_map.TerrainWidth, _map.TerrainHeight, _cells);
                EditorUtility.SetDirty(_art);
                _artDirty = EditorUtility.GetDirtyCount(_art);
            }
            else ReadArt();
            Repaint();
        }

        private static byte ToByte(float percent) => (byte)Mathf.RoundToInt(Mathf.Clamp01(percent / 100f) * 255f);
        private static float Percent(byte amount) => amount * 100f / 255f;

        #endregion
    }
}
