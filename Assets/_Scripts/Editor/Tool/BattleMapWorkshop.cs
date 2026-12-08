using System;
using System.Collections.Generic;
using System.IO;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>创建、绘制和预览战场。预览不打开、不改动游戏场景。</summary>
    internal sealed class BattleMapWorkshop : EditorWindow
    {
        private enum Tab { Terrain, Landscape, Preview }
        private enum GroundTool { Paint, Spawn, Resource }
        private static readonly string[] Tabs = { "玩法地形", "地貌布景", "三维预览" };
        private static readonly string[] Brushes = { "草地", "泥土", "沙地", "水域", "石路", "圆石", "平原", "沼泽", "虚空", "继承区块" };
        private static readonly string[] Forms = { "丘坡", "岩崖", "泥沙小径", "浅滩", "深槽" };
        private static readonly string[] Props = { "青树群", "金树群", "灌木", "裸岩", "水下卵石", "地标石柱" };
        private const string MapFolder = "Assets/Resources/Configs";

        [SerializeField] private BattleMapConfig _config;
        [SerializeField] private Tab _tab;
        [SerializeField] private int _width = 15, _height = 15;
        [SerializeField] private bool _lakeTemplate = true;
        [SerializeField] private string _newName = "新战场";
        [SerializeField] private int _brush, _brushRadius = 2, _kind;
        [SerializeField] private float _radiusX = 1.8f, _radiusZ = 1f, _yaw, _strength = 0.3f;
        [SerializeField] private bool _placeScenery, _overhead = true;
        [SerializeField] private int _count = 7;
        [SerializeField] private float _propScale = 0.48f, _zoom = 1f;

        private BattleMapData _map;
        private int _mapRevision, _profileRevision, _artRevision;
        private BattleLandscapeProfile _profile;
        private BattleTerrainPalettePreview _plan;
        private Texture2D _planTexture;
        private Texture2D _paintGrid;
        private Color32[] _paintPixels;
        private char[][] _stroke;
        private Vector2Int? _last;
        private bool _changed;
        private Vector2 _scroll;
        private string _check;
        private bool _valid;
        private BattleMapWorkshopPreview _preview;

        [MenuItem("Tools/TG/战场工坊")]
        private static void Open()
        {
            var window = GetWindow<BattleMapWorkshop>();
            if (Selection.activeObject is BattleMapConfig map) window.SetMap(map);
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("战场工坊");
            minSize = new Vector2(810f, 490f);
            Undo.undoRedoPerformed += Refresh;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.update += Animate;
            SetMap(_config != null ? _config : Resources.Load<BattleMapConfig>("Configs/" + BattleLaunchConfig.DefaultMapName));
        }

        private void OnDisable()
        {
            FinishStroke(false);
            Undo.undoRedoPerformed -= Refresh;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            EditorApplication.update -= Animate;
            ReleaseViews();
        }

        private void OnLostFocus() => FinishStroke(true);

        private void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) { FinishStroke(false); ReleaseViews(); }
            Repaint();
        }

        private void Animate()
        {
            if (_tab == Tab.Preview && _preview?.Animating == true && !EditorApplication.isPlayingOrWillChangePlaymode) Repaint();
        }

        private void SetMap(BattleMapConfig config) { FinishStroke(false); _config = config; Refresh(); }

        private static int Revision(UnityEngine.Object asset) => asset != null ? EditorUtility.GetDirtyCount(asset) : 0;

        private void Refresh()
        {
            ReleaseViews();
            _map = _config != null ? _config.BuildData() : null;
            _profile = _config != null ? _config.landscape : null;
            _mapRevision = Revision(_config);
            _profileRevision = Revision(_profile);
            _artRevision = Revision(_config != null ? _config.terrainArt : null);
            _check = null;
            Repaint();
        }

        private void ReleaseViews()
        {
            _preview?.Dispose(); _preview = null;
            _plan?.Dispose(); _plan = null;
            _planTexture = null;
            if (_paintGrid != null) DestroyImmediate(_paintGrid);
            _paintGrid = null;
            _paintPixels = null;
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("退出运行模式后打开战场工坊。", MessageType.Info);
                return;
            }
            if (_config != null && (_mapRevision != Revision(_config) || _profile != _config.landscape
                || _profileRevision != Revision(_profile) || _artRevision != Revision(_config.terrainArt)))
            { FinishStroke(false); Refresh(); }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var selected = (BattleMapConfig)EditorGUILayout.ObjectField(_config, typeof(BattleMapConfig), false);
                if (selected != _config) SetMap(selected);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("校验路线", EditorStyles.toolbarButton))
                {
                    FinishStroke(true);
                    var error = BattleMapWorkshopData.Validate(_map);
                    _valid = error == null;
                    _check = error ?? "出生点、资源路线和地图数据体积已通过校验。";
                }
                if (GUILayout.Button("保存", EditorStyles.toolbarButton) && _config != null)
                {
                    FinishStroke(true);
                    AssetDatabase.SaveAssetIfDirty(_config);
                    if (_profile != null) AssetDatabase.SaveAssetIfDirty(_profile);
                }
            }

            var tab = (Tab)GUILayout.Toolbar((int)_tab, Tabs);
            if (tab != _tab) { FinishStroke(true); _tab = tab; }
            if (_check != null) EditorGUILayout.HelpBox(_check, _valid ? MessageType.Info : MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                var canvas = GUILayoutUtility.GetRect(350f, 2000f, 240f, 1600f, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
                if (_map != null && canvas.width > 32f && canvas.height > 32f)
                {
                    if (_tab == Tab.Preview) DrawPreview(canvas);
                    else DrawPlan(canvas);
                }
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(265f), GUILayout.ExpandWidth(false)))
                {
                    _scroll = EditorGUILayout.BeginScrollView(_scroll);
                    if (_config != null) EditorGUILayout.LabelField(_config.mapName, EditorStyles.boldLabel);
                    switch (_tab)
                    {
                        case Tab.Terrain: DrawTerrainTools(); break;
                        case Tab.Landscape: DrawLandscapeTools(); break;
                        case Tab.Preview: DrawPreviewTools(); break;
                    }
                    DrawCreateTools();
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        [SerializeField] private GroundTool _tool;

        private void DrawTerrainTools()
        {
            if (_map == null) return;
            EditorGUILayout.LabelField($"对战区 {_map.width} × {_map.height} 米 · 25 cm 细格");
            _tool = (GroundTool)GUILayout.Toolbar((int)_tool, new[] { "地形", "出生点", "摩拉堆" });
            if (_tool == GroundTool.Paint)
            {
                _brush = EditorGUILayout.Popup("地形笔", _brush, Brushes);
                _brushRadius = EditorGUILayout.IntSlider("半径（细格）", _brushRadius, 0, 12);
                EditorGUILayout.HelpBox("拖动涂画；Esc 取消当前笔划。继承区块可恢复粗网格的底材。", MessageType.None);
            }
            else EditorGUILayout.HelpBox("左键添加或删除标记。出生点按标记顺序编号；请放在可站立的干地。", MessageType.None);
        }

        private void DrawLandscapeTools()
        {
            if (_map == null) return;
            var profile = (BattleLandscapeProfile)EditorGUILayout.ObjectField("景观资产", _profile, typeof(BattleLandscapeProfile), false);
            if (profile != _profile) Attach(profile);
            if (_profile == null)
            {
                if (GUILayout.Button("创建景观资产…"))
                {
                    string path = EditorUtility.SaveFilePanelInProject("新建景观", _config.name + "_Landscape", "asset", "", "Assets/Art/Battle");
                    if (NewPath(path))
                    {
                        profile = CreateInstance<BattleLandscapeProfile>();
                        AssetDatabase.CreateAsset(profile, path);
                        if (AssetDatabase.Contains(profile)) Attach(profile);
                        else DestroyImmediate(profile);
                    }
                }
                return;
            }

            EditorGUI.BeginChangeCheck();
            int apron = EditorGUILayout.IntSlider("场外延伸（米）", _profile.backdropMetres, 0, 24);
            float clarity = EditorGUILayout.Slider("水体清澈度", _profile.waterClarity, 0f, 1f);
            float depth = EditorGUILayout.Slider("基础盆深（米）", _profile.maximumDepth, 0.18f, 1.2f);
            float shelf = EditorGUILayout.Slider("浅滩宽度（米）", _profile.shelfWidth, 0.6f, 5f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_profile, "调整景观参数");
                _profile.backdropMetres = apron; _profile.waterClarity = clarity; _profile.maximumDepth = depth; _profile.shelfWidth = shelf;
                LandscapeChanged();
            }

            bool scenery = GUILayout.Toolbar(_placeScenery ? 1 : 0, new[] { "地貌笔", "道具笔" }) == 1;
            if (scenery != _placeScenery) { _placeScenery = scenery; _kind = 0; }
            _kind = EditorGUILayout.Popup("类型", _kind, _placeScenery ? Props : Forms);
            _radiusX = EditorGUILayout.FloatField("横向半径（米）", _radiusX);
            _radiusZ = EditorGUILayout.FloatField("纵向半径（米）", _radiusZ);
            _yaw = EditorGUILayout.Slider("旋转", _yaw, -180f, 180f);
            if (_placeScenery)
            {
                _count = EditorGUILayout.IntSlider("数量", _count, 1, 64);
                _propScale = EditorGUILayout.Slider("尺寸", _propScale, 0.08f, 3f);
            }
            else _strength = EditorGUILayout.Slider(_kind == 2 ? "覆土强度" : "变化幅度（米）", _strength, 0.02f, _kind == 2 ? 1f : _kind < 2 ? 6f : 1.2f);
            EditorGUILayout.HelpBox("左键盖印，右键移除当前通道中最近的印记。浅滩和深槽不改地形类型。共享景观会同步修改；要独立调整请先复制资产。", MessageType.None);
            if (GUILayout.Button("在检视器编辑全部景观参数")) Selection.activeObject = _profile;
        }

        private void Attach(BattleLandscapeProfile profile)
        {
            Undo.RecordObject(_config, "关联战场景观");
            _config.landscape = profile;
            EditorUtility.SetDirty(_config);
            Refresh();
        }

        private void LandscapeChanged()
        {
            EditorUtility.SetDirty(_profile);
            _profileRevision = Revision(_profile);
            _preview?.Dispose(); _preview = null;
            _plan?.Dispose(); _plan = null;
            _planTexture = null;
            Repaint();
        }

        private void DrawCreateTools()
        {
            EditorGUILayout.Space(14f);
            EditorGUILayout.LabelField("从模板新建", EditorStyles.boldLabel);
            _newName = EditorGUILayout.TextField("显示名", _newName);
            _width = EditorGUILayout.IntSlider("宽（米）", _width, 8, BattleMapWorkshopData.MaxSize);
            _height = EditorGUILayout.IntSlider("长（米）", _height, 8, BattleMapWorkshopData.MaxSize);
            _lakeTemplate = EditorGUILayout.Popup("底稿", _lakeTemplate ? 1 : 0, new[] { "草甸", "湖心岛" }) == 1;
            if (!GUILayout.Button("新建可对战地图…")) return;
            string path = EditorUtility.SaveFilePanelInProject("创建战场地图", "BattleMap_Custom", "asset", "保存在 Configs 根目录以出现在房间选图里。", MapFolder);
            if (string.IsNullOrEmpty(path)) return;
            if (Path.GetDirectoryName(path)?.Replace('\\', '/') != MapFolder || !NewPath(path))
            {
                EditorUtility.DisplayDialog("战场工坊", "请在 Assets/Resources/Configs 根目录选一个未使用的文件名。", "确定");
                return;
            }
            var map = CreateInstance<BattleMapConfig>();
            BattleMapWorkshopData.MakeTemplate(map, string.IsNullOrWhiteSpace(_newName) ? "新战场" : _newName.Trim(), _width, _height, _lakeTemplate);
            AssetDatabase.CreateAsset(map, path);
            if (!AssetDatabase.Contains(map)) { DestroyImmediate(map); return; }
            SaveNew(map);
        }

        private void SaveNew(BattleMapConfig map)
        {
            AssetDatabase.SaveAssetIfDirty(map);
            Selection.activeObject = map;
            SetMap(map);
        }

        private static bool NewPath(string path) => !string.IsNullOrEmpty(path) && !File.Exists(path) && !File.Exists(path + ".meta")
            && AssetDatabase.LoadMainAssetAtPath(path) == null;

        #region 平面画布

        private void DrawPlan(Rect canvas)
        {
            int apron = _tab == Tab.Landscape && _profile != null ? Mathf.Clamp(_profile.backdropMetres, 0, 24) : 0;
            float metre = Mathf.Min((canvas.width - 28f) / (_map.width + apron * 2), (canvas.height - 28f) / (_map.height + apron * 2));
            var size = new Vector2(metre * _map.width, metre * _map.height);
            var board = new Rect(canvas.center - size * 0.5f, size);
            var region = new Rect(board.x - apron * metre, board.y - apron * metre, board.width + 2 * apron * metre, board.height + 2 * apron * metre);
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(canvas, new Color32(32, 42, 43, 255));
                if (apron > 0) EditorGUI.DrawRect(region, new Color32(76, 105, 77, 255));
                if (_tab == Tab.Terrain)
                {
                    EnsureGrid();
                    GUI.DrawTexture(board, _paintGrid, ScaleMode.StretchToFill, false);
                }
                else
                {
                    if (_plan == null)
                    {
                        _plan = new BattleTerrainPalettePreview(_map, _profile);
                        BattleTerrainStamp[] stamps = null;
                        if (_config.terrainArt != null) _config.terrainArt.TryExpand(_map.TerrainWidth, _map.TerrainHeight, out stamps);
                        _planTexture = _plan.Texture(stamps, false);
                    }
                    GUI.DrawTexture(board, _planTexture, ScaleMode.StretchToFill, false);
                    DrawStamps(board, metre);
                }
                for (int i = 0; i < _map.spawnCenters.Count; i++)
                    Pin(_map.spawnCenters[i], (i + 1).ToString(), new Color32(238, 211, 125, 255));
                foreach (var node in _map.resourceNodes)
                    Pin(node.cell, "$", new Color32(250, 183, 68, 255));
            }
            else if (_tab == Tab.Terrain) HandleGround(board, metre);
            else if (e.type == EventType.MouseDown && region.Contains(e.mousePosition) && _profile != null && (e.button == 0 || e.button == 1))
            {
                var p = WorldAt(e.mousePosition, board, metre);
                Stamp(p, e.button == 1);
                e.Use();
            }

            void Pin(BattleCell cell, string label, Color color)
            {
                var pos = ScreenAt(new Vector2(cell.x + 0.5f, cell.y + 0.5f), board, metre);
                var r = new Rect(pos.x - 8f, pos.y - 8f, 16f, 16f);
                EditorGUI.DrawRect(r, color);
                var before = GUI.color; GUI.color = new Color(0.22f, 0.23f, 0.18f);
                GUI.Label(new Rect(r.x + 4f, r.y - 1f, 16f, 17f), label, EditorStyles.whiteMiniLabel);
                GUI.color = before;
            }
        }

        private static Vector2 WorldAt(Vector2 mouse, Rect board, float metre) => new Vector2((mouse.x - board.xMin) / metre, (board.yMax - mouse.y) / metre);
        private static Vector2 ScreenAt(Vector2 p, Rect board, float metre) => new Vector2(board.xMin + p.x * metre, board.yMax - p.y * metre);
        private void DrawStamps(Rect board, float metre)
        {
            if (_profile == null) return;
            Handles.BeginGUI();
            var prev = Handles.color;
            if (!_placeScenery && _profile.landforms != null)
                foreach (var form in _profile.landforms) Draw(form.center, form.radii, form.rotation, form.kind >= BattleLandformKind.Shoal
                    ? new Color32(128, 236, 255, 180) : new Color32(249, 228, 161, 167));
            if (_placeScenery && _profile.scenery != null)
                foreach (var prop in _profile.scenery) Draw(prop.center, prop.radii, prop.rotation, new Color32(205, 241, 160, 183));
            Handles.color = prev;
            Handles.EndGUI();

            void Draw(Vector2 p, Vector2 radii, float degrees, Color color)
            {
                Handles.color = color;
                var points = new Vector3[33];
                float angle = degrees * Mathf.Deg2Rad, c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                for (int i = 0; i < points.Length; i++)
                {
                    float a = (2f * Mathf.PI / 32) * i;
                    float x = Mathf.Cos(a) * radii.x, y = Mathf.Sin(a) * radii.y;
                    points[i] = ScreenAt(p + new Vector2(x * c - y * s, x * s + y * c), board, metre);
                }
                Handles.DrawAAPolyLine(1.5f, points);
            }
        }

        private void Stamp(Vector2 p, bool remove)
        {
            if (_profile == null || _config == null) return;
            if (!remove && !_placeScenery && _kind >= (int)BattleLandformKind.Shoal
                && !BattleTerrainSurface.IsWater(_map.GetBaseTerrain(Mathf.FloorToInt(p.x * _map.TerrainSubdivision), Mathf.FloorToInt(p.y * _map.TerrainSubdivision))))
            {
                _check = "请把浅滩或深槽印记放在水面上。"; _valid = false; Repaint(); return;
            }
            _check = null;
            var r = new Vector2(Mathf.Clamp(_radiusX, 0.1f, 24f), Mathf.Clamp(_radiusZ, 0.1f, 24f));
            Undo.RegisterCompleteObjectUndo(_profile, remove ? "移除景观印记" : "放置景观印记");
            if (_placeScenery)
            {
                _profile.scenery ??= new List<BattleSceneryPatch>();
                if (remove) RemoveNearest(_profile.scenery, p, item => item.center, item => item.radii);
                else _profile.scenery.Add(new BattleSceneryPatch { kind = (BattleSceneryKind)_kind, center = p,
                    radii = r, rotation = _yaw, count = _count, scale = _propScale });
            }
            else
            {
                _profile.landforms ??= new List<BattleLandform>();
                if (remove) RemoveNearest(_profile.landforms, p, item => item.center, item => item.radii);
                else if (_profile.landforms.Count < 96) _profile.landforms.Add(new BattleLandform { kind = (BattleLandformKind)_kind, center = p,
                    radii = r, rotation = _yaw, strength = _strength });
            }
            LandscapeChanged();
        }

        private static void RemoveNearest<T>(List<T> data, Vector2 p, Func<T, Vector2> centre, Func<T, Vector2> size)
        {
            float best = float.PositiveInfinity;
            int item = -1;
            for (int i = 0; i < data.Count; i++)
            {
                var r = size(data[i]);
                float d = (centre(data[i]) - p).sqrMagnitude;
                if (d > Mathf.Max(r.x, r.y) * Mathf.Max(r.x, r.y) || d >= best) continue;
                best = d; item = i;
            }
            if (item >= 0) data.RemoveAt(item);
        }

        private void EnsureGrid()
        {
            if (_paintGrid != null) return;
            _paintGrid = new Texture2D(_map.TerrainWidth, _map.TerrainHeight, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            _paintPixels = new Color32[_map.TerrainWidth * _map.TerrainHeight];
            for (int z = 0; z < _map.TerrainHeight; z++)
            for (int x = 0; x < _map.TerrainWidth; x++)
                _paintPixels[z * _map.TerrainWidth + x] = TileColor(_map.GetBaseTerrain(x, z));
            FlushPixels();
        }

        private void HandleGround(Rect board, float metre)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(19488, FocusType.Passive, board);
            var p = WorldAt(e.mousePosition, board, metre);
            var cell = new Vector2Int(Mathf.FloorToInt(p.x * _map.TerrainSubdivision), Mathf.FloorToInt(p.y * _map.TerrainSubdivision));
            if (e.type == EventType.MouseDown && e.button == 0 && board.Contains(e.mousePosition) && _map.TerrainInBounds(cell.x, cell.y))
            {
                GUIUtility.keyboardControl = 0;
                if (_tool == GroundTool.Paint)
                {
                    GUIUtility.hotControl = id;
                    _stroke = BattleMapWorkshopData.EditableRows(_config, _map);
                    _last = cell;
                    Brush(cell);
                }
                else ToggleMarker(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
                e.Use();
            }
            else if (_stroke != null && e.type == EventType.MouseDrag && e.button == 0)
            {
                if (board.Contains(e.mousePosition) && _map.TerrainInBounds(cell.x, cell.y)) Brush(cell);
                else _last = null;
                e.Use();
            }
            else if (_stroke != null && (e.type == EventType.MouseUp && e.button == 0 || e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape))
            {
                FinishStroke(e.type == EventType.MouseUp);
                e.Use();
            }
        }

        private void Brush(Vector2Int cell)
        {
            EnsureGrid();
            char c = BattleMapWorkshopData.Brushes[_brush];
            _changed |= BattleMapWorkshopData.Paint(_stroke, _last ?? cell, cell, _brushRadius, c, (x, z) =>
            {
                var tile = c == '=' ? _map.GetTile(x / _map.TerrainSubdivision, z / _map.TerrainSubdivision) : BattleMapConfig.CharToTile(c);
                _paintPixels[z * _map.TerrainWidth + x] = TileColor(tile);
            });
            _last = cell;
            FlushPixels();
            Repaint();
        }

        private void FlushPixels() { _paintGrid.SetPixels32(_paintPixels); _paintGrid.Apply(false, false); }

        private void FinishStroke(bool commit)
        {
            if (_stroke == null) return;
            GUIUtility.hotControl = 0;
            if (commit && _changed && _config != null && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Undo.RegisterCompleteObjectUndo(_config, "绘制战场玩法地形");
                var lines = new List<string>(_stroke.Length);
                foreach (var row in _stroke) lines.Add(new string(row));
                _config.terrainRows = lines;
                EditorUtility.SetDirty(_config);
            }
            _stroke = null; _last = null; _changed = false;
            Refresh();
        }

        private void ToggleMarker(int x, int z)
        {
            if (!_map.InBounds(x, z)) return;
            Undo.RegisterCompleteObjectUndo(_config, _tool == GroundTool.Spawn ? "编辑出生点" : "编辑资源点");
            if (_tool == GroundTool.Spawn)
            {
                var cell = new BattleCell(x, z);
                int existing = _config.spawnZones.FindIndex(p => p.center.Equals(cell));
                if (existing >= 0) _config.spawnZones.RemoveAt(existing);
                else if (_config.spawnZones.Count < 8) _config.spawnZones.Add(new SpawnZone { center = cell });
                for (int i = 0; i < _config.spawnZones.Count; i++) _config.spawnZones[i].zoneIndex = i + 1;
            }
            else
            {
                _config.terrainRows ??= new List<string>();
                if (_config.terrainRows.Count == 0) // Preserve even the non-grass material underneath a new resource point.
                {
                    var terrain = BattleMapWorkshopData.EditableRows(_config, _map);
                    foreach (var row in terrain) _config.terrainRows.Add(new string(row));
                }
                var rowChars = _config.rows[z].ToCharArray();
                bool remove = rowChars[x] == '$';
                if (!remove)
                {
                    int n = _map.TerrainSubdivision;
                    for (int j = z * n; j < (z + 1) * n; j++)
                    {
                        var fine = _config.terrainRows[j].ToCharArray();
                        for (int i = x * n; i < (x + 1) * n; i++) if (fine[i] == '=') fine[i] = rowChars[x];
                        _config.terrainRows[j] = new string(fine);
                    }
                }
                rowChars[x] = remove ? 'G' : '$';
                _config.rows[z] = new string(rowChars);
            }
            EditorUtility.SetDirty(_config);
            Refresh();
        }

        private static Color32 TileColor(TileType tile) => tile switch
        {
            TileType.Water => new Color32(80, 175, 191, 255), TileType.Swamp => new Color32(82, 144, 135, 255),
            TileType.StonePath => new Color32(182, 186, 170, 255), TileType.Cobblestone => new Color32(150, 161, 155, 255),
            TileType.Sand => new Color32(203, 190, 140, 255), TileType.Dirt => new Color32(174, 137, 91, 255),
            TileType.Plain => new Color32(146, 171, 106, 255), TileType.None => new Color32(29, 43, 47, 255),
            _ => new Color32(111, 166, 98, 255),
        };

        #endregion

        private void DrawPreview(Rect canvas)
        {
            if (Event.current.type != EventType.Repaint || _map == null) return;
            _preview ??= new BattleMapWorkshopPreview(_config, _map);
            _preview.Draw(canvas, _overhead, _zoom);
        }

        private void DrawPreviewTools()
        {
            EditorGUILayout.LabelField("用对局渲染器预览，无需开局。", EditorStyles.wordWrappedLabel);
            _overhead = GUILayout.Toolbar(_overhead ? 0 : 1, new[] { "高空俯瞰", "战斗角度" }) == 0;
            _zoom = EditorGUILayout.Slider("镜头远近", _zoom, 0.38f, 1.35f);
            using (new EditorGUI.DisabledScope(_preview == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("试冻一片")) _preview?.ChangeIce(true);
                if (GUILayout.Button("试融冰")) _preview?.ChangeIce(false);
            }
        }
    }
}
