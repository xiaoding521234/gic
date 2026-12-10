using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GIC.Data;
namespace GIC.Battle
{


    /// <summary>
    /// 战场棋盘：在 XZ 平面做格↔世界坐标换算，Y 仅用于场景表现。
    /// </summary>
    public class BattleBoard : MonoBehaviour
    {
        [Header("格子预制体")]
        [SerializeField] private GameObject _grassTilePrefab;
        [SerializeField] private GameObject _waterTilePrefab;
        [SerializeField] private GameObject _stoneTilePrefab;
        [SerializeField] private GameObject _dirtTilePrefab;
        [SerializeField] private GameObject _cobbleTilePrefab;

        [Header("地块视觉")]
        [Tooltip("地块视觉配置（顶面变体材质/草簇装饰参数；null=全部用地块 prefab 自带材质、无草簇）")]
        [SerializeField] private TileVisualsConfig _tileVisuals;

        [Header("表面高度")]
        [Tooltip("陆地表现的基准高度，不参与地形或碰撞判定")]
        [SerializeField] private float _tileTopHeight = 0.5f;
        [Tooltip("水面表现高程，最多比陆地低 5cm，不参与地形或碰撞判定")]
        [SerializeField] private float _waterSurfaceHeight = 0.45f;

        [Header("水面")]
        [Tooltip("旧水面每格细分数。手绘水面固定与岸线使用同一网格密度。")]
        [InspectorName("水面细分")]
        [SerializeField] private int _waterSurfaceSubdiv = 4;

        [Header("薄冰（水面内的连续冻融效果）")]
        [SerializeField] private Color 薄冰色 = new Color(0.76f, 0.91f, 0.98f, 0.73f);
        [SerializeField] private Color 薄冰深色 = new Color(0.29f, 0.61f, 0.76f, 1f);

        [Header("岸线过渡（草地↔水面/薄冰；2026-11-10 画面增强批 A 组）")]
        [Tooltip("岸线带宽度（格；0=关闭岸线层）——沿每个「陆地格与水/沼/薄冰格共享边」在陆地格顶面内铺一条过渡带")]
        [SerializeField] private float 岸线宽度 = 0.16f;
        [Tooltip("岸线带贴地抬升（世界单位，防与地块顶面 z-fight）")]
        [SerializeField] private float 岸线抬升 = 0.005f;
        [Tooltip("湿润暗边颜色（自水缘向陆内淡出；alpha=起始不透明度——低于 ~0.6 时湿边几乎看不见，只剩一条白泡沫线）")]
        [SerializeField] private Color 岸线湿边色 = new Color(0.36f, 0.35f, 0.27f, 0.78f);
        [Tooltip("泡沫线颜色（紧贴水缘的亮边；alpha=水缘处不透明度）")]
        [SerializeField] private Color 岸线泡沫色 = new Color(0.94f, 0.98f, 1.00f, 0.62f);
        [Tooltip("泡沫线占岸线带宽度的比例（0.18=最靠水的 18% 是泡沫）")]
        [Range(0.02f, 0.60f)] [SerializeField] private float 岸线泡沫占比 = 0.18f;
        [Tooltip("岸线边缘不规则度（0=笔直；越大泡沫/湿边越起伏）")]
        [Range(0f, 1f)] [SerializeField] private float 岸线边缘抖动 = 0.35f;

        [Header("格线（操作期可读性；2026-11-10 画面增强批 A 组）")]
        [Tooltip("格线宽度（格；0=关闭整个格线层）")]
        [SerializeField] private float 格线宽度 = 0.012f;
        [Tooltip("格线颜色（alpha 由常态/操作态两个不透明度驱动，本字段 alpha 只作整体缩放）")]
        [SerializeField] private Color 格线颜色 = new Color(0.98f, 0.97f, 0.92f, 1f);
        [Tooltip("常态不透明度（非操作阶段；0=平时完全不可见）")]
        [Range(0f, 1f)] [SerializeField] private float 格线常态不透明度 = 0f;
        [Tooltip("操作态不透明度（瞄准/拖动/悬停/出牌时提亮）")]
        [Range(0f, 1f)] [SerializeField] private float 格线操作不透明度 = 0.34f;
        [Tooltip("格线贴地抬升（世界单位；须小于瞄准贴片抬升，避免压住交互件）")]
        [SerializeField] private float 格线抬升 = 0.004f;

        [Header("迷雾（对战雾面 / 任务混沌盖）")]
        [Tooltip("对战迷雾色（半透明暗雾——RA2 式：地形完整可见，雾面只作「没去过」标记）")]
        [SerializeField] private Color 对战迷雾色 = new Color(0.031f, 0.055f, 0.110f, 0.52f);
        [Tooltip("雾面抬升（世界单位——雾面悬在地形视觉表面之上防 z-fight；水格视觉表面已含波峰带）")]
        [SerializeField] private float 迷雾面抬升 = 0.012f;
        [Tooltip("任务迷雾混沌盖顶面高度（盖体自 y=0 全包围真地块；顶面略高于地块顶 0.5）")]
        [SerializeField] private float 混沌盖高 = 0.505f;
        [Tooltip("任务迷雾的纹理来源（未指定时用 Resources/UI/Battle/ChaosFog）")]
        [SerializeField] private Material 混沌盖材质;

        public BattleMapData Map { get; private set; }

        /// <summary>战场基准面；老地图拾取和场外坐标换算的回退面。</summary>
        public float TileTopHeight => _tileTopHeight;
        internal bool UsesPaintedSurface => _paintedTerrain != null;
        internal int SurfaceRevision { get; private set; }
        internal float OverlayPlane => _paintedTerrain == null ? _tileTopHeight : Mathf.Max(_tileTopHeight,
            WaterRenderHeight + GetWaterWaveMaxHeight());
        private float WaterRenderHeight => _paintedTerrain?.WaterLevel
            ?? BattleTerrainSurface.ClampWaterLevel(_tileTopHeight, _waterSurfaceHeight);

        private Transform _tilesRoot;

        /// <summary>本盘运行时生成的 mesh（水面焊接面等；Build 重建/OnDestroy 显式销毁——
        /// Destroy 物体不销 mesh，§63① mesh 条款，2026-09-28 批6）</summary>
        private readonly List<Mesh> _runtimeMeshes = new List<Mesh>();
        private readonly List<Mesh> _terrainMeshes = new List<Mesh>();
        private Transform _terrainRoot;
        private BattleTerrainSurface _paintedTerrain;
        private BattleMeadow _meadow;
        private BattleScenery _scenery;
        private Material _flatFallbackWater;
        private BattleTerrainArt _terrainArt;
        private BattleLandscapeProfile _landscapeProfile;
        private BattleTerrainStamp[] _artCells;
        private bool _baseTerrainDirty, _buildDecor;
        private Func<int, int, bool> _includeDecorCell;
        private Quaternion _standeeRotation = Quaternion.Euler(BattleViewFactory.StandeeTiltDegrees, 0f, 0f);

        private BattleLakeIce _lakeIce;
        private readonly List<Vector3> _surfacePositions = new List<Vector3>();
        private readonly List<Vector2> _surfaceUv = new List<Vector2>();
        private readonly List<Vector2> _surfaceGrid = new List<Vector2>();
        private readonly List<Vector4> _surfacePaint = new List<Vector4>();
        private readonly List<Vector4> _surfaceTint = new List<Vector4>();
        private readonly List<int> _surfaceTriangles = new List<int>();
        private readonly Dictionary<long, int> _surfaceCorners = new Dictionary<long, int>();

        /// <summary>迷雾面/混沌盖运行时件（探索态变化重建、OnDestroy 释放，迷雾批 2026-10-17）</summary>
        private GameObject _fogOverlayGo;
        private Mesh _fogOverlayMesh;
        private Material _skirmishFogMaterial;
        private Material _missionFogMaterial;
        private Material _chaosFogFallbackMaterial;
        private static Texture2D _chaosFogTexture; // 混沌贴图静态缓存（Resources/UI/Battle/ChaosFog）

        /// <summary>草簇装饰层引用（迷雾批：探索态过滤重建用——未探索格不生成草簇防草尖穿混沌盖）</summary>
        private BattleGrassDecor _grassDecor;

        // ==================== 岸线过渡 / 格线（2026-11-10 画面增强批 A 组） ====================

        /// <summary>岸线带运行时件（Build 全量重建；随 Tiles 子级销毁后字段复位）</summary>
        private GameObject _shoreGo;
        private Mesh _shoreMesh;
        private Material _shoreMaterial;
        private Texture2D _shoreTexture;

        /// <summary>格线运行时件（Build 全量重建；随 Tiles 子级销毁后字段复位）</summary>
        private GameObject _gridGo;
        private Mesh _gridMesh;
        private Material _gridMaterial;

        /// <summary>格线强调度 0..1（BattleHud 每帧按交互态写入：0=常态、1=操作态）</summary>
        private float _gridEmphasis01;

        private void OnDestroy()
        {
            ClearTerrainGeometry();
            foreach (var mesh in _runtimeMeshes)
                DestroyBoardObject(mesh);
            _runtimeMeshes.Clear();
            _lakeIce?.Dispose();
            DestroyBoardObject(_skirmishFogMaterial);
            DestroyBoardObject(_missionFogMaterial);
            DestroyBoardObject(_chaosFogFallbackMaterial);
            DestroyBoardObject(_moraPileMaterial);
            DestroyBoardObject(_bannerChestMaterial);
            DestroyBoardObject(_bannerChestBrass);
            DestroyBoardObject(_bannerChestIron);
            DestroyBoardObject(_shoreMaterial);
            DestroyBoardObject(_shoreTexture);
            DestroyBoardObject(_gridMaterial);
            DestroyBoardObject(_flatFallbackWater);
        }

        private static void DestroyBoardObject(UnityEngine.Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        /// <summary>
        /// 建盘（幂等：重复调用先清空重建）
        /// </summary>
        public void Build(BattleMapData map) => Build(map, map.resourceNodes);

        internal void Build(BattleMapData map, IEnumerable<ResourceNodeState> openingNodes)
        {
            Map = map;
            _openingTerrain = map.Clone(); // 地脉保留开局地形，不随主世界冻融或底材变化。
            _artCells = null;
            if (_terrainArt != null && !_terrainArt.TryExpand(map.TerrainWidth, map.TerrainHeight, out _artCells))
                GIC.Framework.GICLog.Warn("[BattleBoard] 地表画板与地形尺寸不符或数据无效，本局使用基础地表。");
            _activeTerrainDimension = BattleDimension.MainWorld;
            _baseTerrainDirty = _buildDecor = false;
            _includeDecorCell = null;
            _fogCells = null;
            _fogSurface = null;
            _resourceNodeFogHidden.Clear();
            _resourceNodeViews.Clear();
            _shownResourceNodes.Clear();
            _syncedTerrainRevision = -1;

            if (_tilesRoot == null)
            {
                var rootGo = new GameObject("Tiles");
                rootGo.transform.SetParent(transform, false);
                rootGo.layer = gameObject.layer;
                _tilesRoot = rootGo.transform;
            }
            // 旧盘运行时 mesh 显式销毁（Destroy 物体不销 mesh——§63① mesh 条款，2026-09-28 批6）
            ClearTerrainGeometry();
            foreach (var mesh in _runtimeMeshes)
                DestroyBoardObject(mesh);
            _runtimeMeshes.Clear();
            _waterWaveMaxHeight = null;
            _lakeIce?.Dispose();
            _lakeIce = new BattleLakeIce(map);
            _fogOverlayGo = null;    // #1 审查批：随 Tiles 子级销毁的字段复位（EnsureFogOverlayGO 空则重建）
            _fogOverlayMesh = null;
            _grassDecor = null;      // 同上（草簇层随 Tiles 子级销毁）
            _shoreGo = null;         // 同上（岸线层随 Tiles 子级销毁）
            _gridGo = null;          // 同上（格线层随 Tiles 子级销毁）
            for (int i = _tilesRoot.childCount - 1; i >= 0; i--)
            {
                var child = _tilesRoot.GetChild(i).gameObject;
                child.SetActive(false);
                DestroyBoardObject(child);
            }

            RebuildTerrainGeometry(map);
            SurfaceRevision++;
            SyncResourceNodes(openingNodes, fog: null, animate: false);
        }

        internal void UseTerrainArt(BattleTerrainArt art, BattleLandscapeProfile landscape = null)
        {
            _terrainArt = art;
            _landscapeProfile = landscape;
        }

        internal void UseTileVisuals(TileVisualsConfig config) => _tileVisuals = config;

        internal void UseStandeeOrientation(Quaternion yaw, float tilt)
            => _standeeRotation = yaw * Quaternion.Euler(tilt, 0f, 0f);

        private void ClearTerrainGeometry()
        {
            _meadow?.Dispose();
            _meadow = null;
            _scenery?.Dispose();
            _scenery = null;
            _paintedTerrain = null;
            foreach (var mesh in _terrainMeshes) DestroyBoardObject(mesh);
            _terrainMeshes.Clear();
            if (_terrainRoot == null) return;
            _terrainRoot.gameObject.SetActive(false);
            DestroyBoardObject(_terrainRoot.gameObject);
            _terrainRoot = null;
        }

        private bool HasPaintedMaterials => _tileVisuals != null && _tileVisuals.HasPaintedTerrain;

        private void RebuildTerrainGeometry(BattleMapData map)
        {
            ClearTerrainGeometry();
            var root = new GameObject("TerrainGeometry") { layer = _tilesRoot.gameObject.layer };
            _terrainRoot = root.transform;
            _terrainRoot.SetParent(_tilesRoot, false);

            bool painted = HasPaintedMaterials;
            var landscape = painted && _landscapeProfile != null ? new BattleLandscape(map, _landscapeProfile) : null;
            var groundMaterial = painted ? (_landscapeProfile?.ground != null ? _landscapeProfile.ground : _tileVisuals.连续地表) : null;
            _paintedTerrain = painted || map.HasFineTerrain
                ? new BattleTerrainSurface(map, _tileTopHeight, _waterSurfaceHeight, painted ? _artCells : null, _openingTerrain, landscape) : null;
            if (!painted && _tileVisuals != null && _tileVisuals.使用手绘地形)
                GIC.Framework.GICLog.Warn("[BattleBoard] 手绘地形材质未配齐，使用旧地形。");
            if (_paintedTerrain != null)
            {
                var ground = _paintedTerrain.BuildGroundMesh(groundMaterial, FallbackGroundMaterial, out var materials);
                if (ground != null)
                {
                    var go = new GameObject("PaintedTerrain") { layer = _terrainRoot.gameObject.layer };
                    go.transform.SetParent(_terrainRoot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = ground;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    ground.UploadMeshData(true);
                    _terrainMeshes.Add(ground);
                }
                if (landscape != null) _scenery = new BattleScenery(_terrainRoot, map, _paintedTerrain, _standeeRotation);
            }
            else
            {
                BuildLegacyTiles(map);
                BuildShoreTransitions(map);
            }
            BuildWaterSurface(map);
            BuildGridLines(map);
            if (_buildDecor) RebuildGrassDecor(_includeDecorCell, null);
        }

        private Material FallbackGroundMaterial(TileType type)
        {
            if (IsWaterLikeTile(type)) type = TileType.Dirt;
            var variants = _tileVisuals?.GetTopVariants(type);
            if (variants != null && variants.Length > 0 && variants[0] != null) return variants[0];
            var materials = GetTilePrefab(type)?.GetComponentInChildren<MeshRenderer>()?.sharedMaterials;
            return materials != null && materials.Length > 1 ? materials[1] : null;
        }

        private void BuildLegacyTiles(BattleMapData map)
        {
            for (int y = 0; y < map.height; y++)
            {
                for (int x = 0; x < map.width; x++)
                {
                    var tileType = map.GetTile(x, y);
                    if (!map.HasTile(x, y)) continue; // 虚空格不放地块

                    var prefab = GetTilePrefab(tileType);
                    if (prefab == null) continue;

                    var tile = Instantiate(prefab, _terrainRoot);
                    tile.name = $"Tile_{x}_{y}";
                    tile.transform.localPosition = TileBottomPosition(x, y);
                    ApplyTopVariant(tile, tileType, x, y);
                    // 朝向默认统一（2026-09-21 用户拍板：随机 90° 旋转观感乱，全盘同向）
                }
            }
        }

        // ==================== 资源点表现（docs/47 资源点批，2026-10-27；同日追拍「直接用摩拉素材+
        // 数量随采集变少」；2026-10-28 返修一=55° 平面内堆叠+迷雾隐藏；返修二=透明排序→cutout 深度管线） ====================
        // 摩拉堆=官方 mora.png（ItemConfig.Mora icon[0] 同源）立式小片堆：**件数=剩余可采次数**
        //（满堆 10 件金字塔〔底 4/二 3/三 2/顶 1〕，采集 1 次=顶件隐藏，余 1 件=底排居中）——
        // 「显示的摩拉数量也变少」拍板直译。
        // **材质=cutout（AlphaTest 2450+ZWrite On，2026-10-28 返修二「顶件像在水下」）**：返修一的
        // 件层序（sortingOrder=−3−index）把顶件压到水面（−2）之下——透明材质不写 Z-buffer、
        // 透明件之间只按 sortingOrder 排（**与世界坐标高度无关**，Unity 官方 Renderer.sortingOrder
        // 口径），水面后画半透明叠上=顶件隔水观感。**业界正解（HD-2D 路线，调研=Octopath billboard
        // 深度管线+newarteest「hard-edged cutouts 深度排序正确」）**：硬边小件走 cutout 写深度，
        // 先画并占据深度，后画的透明面（水面/雾面/立牌/瞄准贴片）depth test 自动只在无更近深度处
        // 混合——「高于水面就盖住水面」由 Z-buffer 机制保证，不再依赖手排 order。
        // 挂 BattleMain 层=地脉视角 culling mask 自动隐藏（BattleViewFactory.SetMainWorldLayer 单口）。

        private readonly Dictionary<BattleCell, GameObject> _resourceNodeViews = new Dictionary<BattleCell, GameObject>();
        private readonly Dictionary<BattleCell, bool> _resourceNodeFogHidden = new Dictionary<BattleCell, bool>();
        private readonly Dictionary<BattleCell, (ResourceNodeState node, int charges)> _shownResourceNodes =
            new Dictionary<BattleCell, (ResourceNodeState, int)>();
        private readonly HashSet<BattleCell> _currentResourceCells = new HashSet<BattleCell>();
        private readonly List<BattleCell> _oldResourceCells = new List<BattleCell>();
        private Material _moraPileMaterial;
        private Material _bannerChestMaterial;
        private Material _bannerChestBrass, _bannerChestIron;

        /// <summary>摩拉件 55° 面旋转（布局面内坐标→世界偏移的变换单源；yaw 抖动只转件自身
        /// 不改堆叠面——「堆叠在他们自己的55度平面内」2026-10-28 返拍的本体）</summary>
        private static readonly Quaternion MoraChunkPlaneRotation = Quaternion.Euler(55f, 0f, 0f);

        /// <summary>摩拉件固定堆叠布局（金字塔从底到顶；件数=remainingCharges 从底部取前 N 件——
        /// 采集从顶减=堆自然变小；余 1 件=底排居中）。**坐标=件局部系**（2026-10-28 返修一
        /// 「应当堆叠是在他们自己的55度平面内」+返修二 z 分量语义）：x=面内横向〔世界 X〕、
        /// y=面内高度〔沿面内向上 u=(0,cos55°,sin55°)=上+远离相机；行进 0.10/排=上排件自下排
        /// 件顶探出；底排 y=0.20=半件面内高→件底边恰触地块表面〕、**z=法向微偏移**
        /// 〔返修二：0.0025×(9−index) 底排最朝相机逐件递减——件横距 0.17<件宽 0.40、行距 0.10
        /// <件高 0.40 均屏幕重叠，纯共面则 cutout ZWrite 下重叠区深度全等=z-fighting；法向逐件
        /// 错开=每件独立平行平面（深度差 0.0025 起≫深度精度），底排（近）恒盖上排（远）下缘
        /// =金字塔正确遮挡；总量 ≤0.023 视觉不可辨，法向偏移同时微沉底件=插入表面更扎实〕——
        /// 世界偏移=MoraChunkPlaneRotation×(x,y,z)。确定性写死零随机。
        /// 旧版=世界系垂直抬升+z 朝相机倒伏（上排悬空探向镜头）——平移视角时上层件与堆体脱开
        /// =「上面的摩拉在浮空」报障根因，勿回退。2026-10-27 二次追拍「摩拉要调大」：
        /// 件 0.24→0.40 格+布局放大 ~1.5×（屏上约 27px/枚；首版 0.24〔约 16px/枚〕被用户目检
        /// 「完全未看见」淘汰）</summary>
        private static readonly Vector4[] MoraChunkLayout =
        {
            // 底排 4 件（y=0.20=半件面内高，件底边触地；z 法向偏移最大=最朝相机）
            new Vector4(-0.265f, 0.20f, 0.0225f,  12f),
            new Vector4(-0.088f, 0.20f, 0.0200f,  -7f),
            new Vector4( 0.084f, 0.20f, 0.0175f,  16f),
            new Vector4( 0.258f, 0.20f, 0.0150f, -11f),
            // 二排 3 件（面内 +0.10）
            new Vector4(-0.171f, 0.30f, 0.0125f, -14f),
            new Vector4( 0.012f, 0.30f, 0.0100f,   9f),
            new Vector4( 0.192f, 0.30f, 0.0075f,  -5f),
            // 三排 2 件
            new Vector4(-0.072f, 0.40f, 0.0050f,   7f),
            new Vector4( 0.117f, 0.40f, 0.0025f, -13f),
            // 顶 1 件（法向偏移 0=基准面）
            new Vector4( 0.018f, 0.50f, 0.0000f,   4f),
        };

        /// <summary>对齐当前资源点；同一格耗尽后新生的节点不是旧节点。</summary>
        internal void SyncResourceNodes(IEnumerable<ResourceNodeState> nodes, BattleFog fog, bool animate = true)
        {
            if (Map == null) return;
            _currentResourceCells.Clear();
            foreach (var node in nodes ?? Array.Empty<ResourceNodeState>())
            {
                if (node == null || node.remainingCharges <= 0) continue;
                var cell = node.cell;
                _currentResourceCells.Add(cell);
                _resourceNodeViews.TryGetValue(cell, out var view);
                if (view != null && _shownResourceNodes.TryGetValue(cell, out var shown) && ReferenceEquals(shown.node, node))
                {
                    if (shown.charges != node.remainingCharges && node.Kind != ResourceNodeKind.BannerChest)
                        ApplyChunkCount(view, node.remainingCharges);
                }
                else
                {
                    if (view != null) RemoveResourceView(view);
                    bool hidden = fog != null && !fog.IsExplored(cell);
                    _resourceNodeFogHidden[cell] = hidden;
                    view = CreateResourceNodeView(node);
                    _resourceNodeViews[cell] = view;
                    if (animate && !hidden && view.TryGetComponent<BannerChestView>(out var chest)) chest.Reveal();
                }
                _shownResourceNodes[cell] = (node, node.remainingCharges);
            }

            _oldResourceCells.Clear();
            foreach (var cell in _resourceNodeViews.Keys)
                if (!_currentResourceCells.Contains(cell)) _oldResourceCells.Add(cell);
            foreach (var cell in _oldResourceCells)
            {
                var view = _resourceNodeViews[cell];
                _resourceNodeViews.Remove(cell);
                _shownResourceNodes.Remove(cell);
                _resourceNodeFogHidden.Remove(cell);
                if (view == null) continue;
                if (animate && (fog == null || fog.IsExplored(cell))
                    && view.TryGetComponent<BannerChestView>(out var chest) && chest.Open()) continue;
                RemoveResourceView(view);
            }
        }

        private static void RemoveResourceView(GameObject view)
        {
            view.SetActive(false);
            DestroyBoardObject(view);
        }

        /// <summary>摩拉件堆建件：件数=remainingCharges（追拍语义本体），根下 N 子件按
        /// MoraChunkLayout 前 N 位摆（透明贴图材质=mora.png 白 tint）</summary>
        private GameObject CreateResourceNodeView(ResourceNodeState node)
        {
            if (Map == null) return null;
            if (_moraPileMaterial == null)
            {
                var tex = UnityEngine.Resources.Load<Texture2D>("UI/Items/mora"); // 官方摩拉图标（ItemConfig.Mora icon[0] 同源）
                // cutout 材质（2026-10-28 返修二）：写深度+AlphaTest 队列——与水面等透明面由
                // depth test 机制性正确遮挡（「高于水面=盖住水面」），透明排序病灶根治
                _moraPileMaterial = BattleViewFactory.CreateCutoutUnlitTexturedMaterial(tex, Color.white);
            }

            var rootGo = new GameObject($"ResourceNode_{node.cell.x}_{node.cell.y}");
            rootGo.transform.SetParent(_tilesRoot, false);
            rootGo.transform.localPosition = CellToWorld(node.cell);
            BattleViewFactory.SetMainWorldLayer(rootGo); // 地脉视角自动隐藏（子件层随根同步见 SpawnMoraChunk）
            if (node.Kind == ResourceNodeKind.BannerChest) SpawnBannerChest(rootGo.transform);
            else
            {
                int count = Mathf.Clamp(node.remainingCharges, 0, MoraChunkLayout.Length);
                for (int i = 0; i < count; i++)
                    SpawnMoraChunk(rootGo.transform, i);
            }
            if (_resourceNodeFogHidden.TryGetValue(node.cell, out var fogHidden) && fogHidden)
                rootGo.SetActive(false); // 迷雾隐藏态跨重建保持（防秒拍头快照重建未探索堆闪现一帧）
            return rootGo;
        }

        /// <summary>按件数刷子件显隐（采集增量——从顶减：显示前 remaining 件=布局表从底取，余 1 件
        /// 落在底排居中附近）</summary>
        private void ApplyChunkCount(GameObject view, int remaining)
        {
            int target = Mathf.Clamp(remaining, 0, MoraChunkLayout.Length);
            for (int i = view.transform.childCount; i < target; i++) SpawnMoraChunk(view.transform, i);
            for (int i = 0; i < view.transform.childCount; i++)
            {
                var chunk = view.transform.GetChild(i);
                if (chunk.name.StartsWith("MoraChunk"))
                    chunk.gameObject.SetActive(i < target);
            }
        }

        /// <summary>资源点迷雾显隐（BattleFog 每帧消费，2026-10-28 返修拍板「摩拉堆在迷雾中应当
        /// 隐藏」）：未探索格堆件整体隐藏（表现层镜像——探索过永久可见同单位口径；采集角色对
        /// 资源点的透视=AI 感知层豁免〔CompanionBrain 采集候选不查探索账本，核心透视 IsUnitVisibleTo
        /// 同构〕，客户端渲染无透视）。幂等：隐藏态未变零开销；写入缓存供重建路径（Create 时落地）
        /// 消费——防秒拍头快照重建闪现</summary>
        public void ApplyResourceNodeFogVisibility(System.Func<BattleCell, bool> isVisible)
        {
            foreach (var kv in _resourceNodeViews)
            {
                if (kv.Value == null) continue;
                bool hidden = !isVisible(kv.Key);
                if (_resourceNodeFogHidden.TryGetValue(kv.Key, out var prev) && prev == hidden) continue;
                _resourceNodeFogHidden[kv.Key] = hidden;
                kv.Value.SetActive(!hidden);
            }
        }

        /// <summary>旗帜宝箱的木箱和铰链仅用于演出。</summary>
        private void SpawnBannerChest(Transform parent)
        {
            if (_bannerChestMaterial == null)
                _bannerChestMaterial = BattleViewFactory.CreateUnlitMaterial(new Color(.42f,.225f,.132f,1f));
            if (_bannerChestBrass == null)
                _bannerChestBrass = BattleViewFactory.CreateUnlitMaterial(new Color(.77f,.53f,.275f,1f));
            if (_bannerChestIron == null)
                _bannerChestIron = BattleViewFactory.CreateUnlitMaterial(new Color(.19f,.22f,.26f,1f));
            parent.gameObject.AddComponent<BannerChestView>().Build(_bannerChestMaterial, _bannerChestBrass, _bannerChestIron);
        }

        /// <summary>单枚摩拉小片：Quad 0.40 立式后仰 55°（草簇同款「顶部远离相机后仰」姿态）+yaw 抖动
        ///（布局表确定性）；**布局偏移经 55° 平面旋转变换落地**（2026-10-28 返修一「堆叠在他们自己
        /// 的55度平面内」——件局部系坐标含法向微偏移，见 MoraChunkLayout 注释）；材质=cutout 写深度
        ///（返修二）——件间遮挡由 depth test 决定（法向偏移逐件分离防 z-fighting、底排近=盖上排），
        /// 与水面/雾面/立牌的遮挡同样由深度管线承载；sortingOrder 统一登记层位（cutout 队列内
        /// order 只影响绘制顺序不影响结果，留作未来查层定位）。
        /// **角度符号=+55 勿改负**（2026-10-27 返修：-55° 把 Quad 法线转到朝下 (0,−0.819,−0.574)
        /// =相机俯视只见背面，URP Unlit 默认 Cull Back 剔除=整堆隐形〔用户报障「怎么没看到有摩拉」
        /// 根因〕；+55° 法线 (0,+0.819,−0.574) 朝上偏相机侧=正面可见。Quad 正面法线朝 −Z（草簇无
        /// 此坑=自建 mesh 手排法线+Cull Off；ChromaKeyVideo/FrozenSprite 同族「翻面剔除」先例）。
        /// Collider 销毁双域安全（编辑模式 Destroy 报错不销毁——RemoveUnit 同款纪律）</summary>
        private void SpawnMoraChunk(Transform parent, int layoutIndex)
        {
            var chunk = GameObject.CreatePrimitive(PrimitiveType.Quad);
            chunk.name = "MoraChunk";
            var collider = chunk.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(collider); // 资源点非物理件（勿挡射线/碰撞）
            else DestroyImmediate(collider);
            chunk.transform.SetParent(parent, false);
            var layout = MoraChunkLayout[layoutIndex];
            chunk.transform.localPosition = MoraChunkPlaneRotation * new Vector3(layout.x, layout.y, layout.z);
            chunk.transform.localRotation = Quaternion.Euler(55f, layout.w, 0f);
            chunk.transform.localScale = Vector3.one * 0.40f; // 2026-10-27 二次追拍「摩拉要调大」：0.24→0.40（约 27px/枚）
            var renderer = chunk.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _moraPileMaterial;
            renderer.sortingOrder = BattleMetrics.MoraPileSortingOrder; // 层位登记（遮挡由深度管线决定，勿再加 −index）
            chunk.layer = parent.gameObject.layer; // 维度层随根
        }

        private int _syncedTerrainRevision = -1;

        /// <summary>只在模拟地形版本变动时同步；同帧反复冻融只绘制最终确认的一次变化。</summary>
        internal void SyncTerrain(BattleMapData confirmed, IReadOnlyDictionary<BattleCell, Vector3> sources)
        {
            if (Map == null || confirmed == null || _syncedTerrainRevision == confirmed.TerrainRevision) return;
            _syncedTerrainRevision = confirmed.TerrainRevision;
            double now = Time.timeAsDouble;
            if (Map.HasFineTerrain)
                for (int z = 0; z < Map.height; z++)
                for (int x = 0; x < Map.width; x++)
                    Map.SetTile(x, z, confirmed.GetTile(x, z));
            for (int z = 0; z < Map.TerrainHeight; z++)
            for (int x = 0; x < Map.TerrainWidth; x++)
            {
                var before = Map.GetTerrain(x, z);
                var after = confirmed.GetTerrain(x, z);
                var baseTile = confirmed.GetBaseTerrain(x, z);
                bool replaced = Map.HasFineTerrain && Map.GetBaseTerrain(x, z) != baseTile;
                if (before == after && !replaced) continue;
                if (replaced) Map.ApplyTerrainChange(x, z, baseTile);
                Map.ApplyTerrainChange(x, z, after);
                var cell = new BattleCell(x, z);
                Vector3? source = sources != null && sources.TryGetValue(cell, out var from) ? from : (Vector3?)null;
                RefreshTerrainCell(cell, before, now, source, replaced);
            }
            RebuildDirtyTerrain();
        }

        // 地图工坊演示使用独立棋盘，不写入对局模拟。
        internal void ApplyTerrainChangeAt(BattleCell cell, TileType newTile, double now, Vector3? sourceWorld = null)
        {
            if (Map == null) return;
            int baseRevision = Map.BaseTerrainRevision;
            int revision = Map.TerrainRevision;
            var before = Map.GetTerrain(cell.x, cell.y);
            Map.ApplyTerrainChange(cell.x, cell.y, newTile);
            if (Map.TerrainRevision != revision)
                RefreshTerrainCell(cell, before, now, sourceWorld, baseRevision != Map.BaseTerrainRevision);
        }

        private void RefreshTerrainCell(BattleCell cell, TileType before, double now, Vector3? sourceWorld, bool replaced)
        {
            if (_activeTerrainDimension != BattleDimension.MainWorld) return;
            var after = Map.GetTerrain(cell.x, cell.y);
            replaced |= !Map.HasFineTerrain && (IsWaterLikeTile(before) != IsWaterLikeTile(after)
                || (before != TileType.ThinIce && after != TileType.ThinIce));
            _baseTerrainDirty |= replaced;
            Vector2? source = null;
            if (sourceWorld.HasValue)
            {
                var p = transform.InverseTransformPoint(sourceWorld.Value);
                source = new Vector2(p.x + Map.width * 0.5f, p.z + Map.height * 0.5f);
            }
            _lakeIce?.SetCell(cell.x, cell.y, after == TileType.ThinIce, now, source, !replaced);
        }

        private void Update()
        {
            if (Map == null) return;
            AdvanceWaterIce(Time.timeAsDouble);
            RebuildDirtyTerrain();
        }

        private void RebuildDirtyTerrain()
        {
            if (!_baseTerrainDirty) return;
            _baseTerrainDirty = false;
            RebuildTerrainGeometry(DisplayedTerrain);
            if (_activeTerrainDimension == BattleDimension.MainWorld)
            {
                foreach (var entry in _resourceNodeViews)
                    if (entry.Value != null) entry.Value.transform.localPosition = CellToWorld(entry.Key);
                if (_fogCells != null)
                {
                    if (_missionFog) RebuildMissionFog(_fogCells);
                    else RebuildSkirmishFog(_fogCells);
                }
            }
            SurfaceRevision++;
        }

        internal void AdvanceWaterIce(double now)
        {
            _lakeIce?.Advance(now);
            _lakeIce?.Upload();
        }

        // ==================== 迷雾（2026-10-17 迷雾批，docs/active/44） ====================

        /// <summary>清迷雾面/混沌盖（探索满格=无雾；ClearAll/重建前调用）</summary>
        public void ClearFogOverlay()
        {
            _fogCells = null;
            _fogSurface = null;
            _fogSpans.Clear();
            _fogColors.Clear();
            _fogLids.Clear();
            if (_fogOverlayGo != null) { DestroyBoardObject(_fogOverlayGo); _fogOverlayGo = null; }
            if (_fogOverlayMesh != null) { _runtimeMeshes.Remove(_fogOverlayMesh); DestroyBoardObject(_fogOverlayMesh); _fogOverlayMesh = null; }
            _fogOverlayIntent = false; // 决策九十一：GO 已毁，意图复位（重建后按雾格集重评）
        }

        // ==================== 维度视角雾面让位（决策九十一，2026-10-25） ====================

        /// <summary>雾面重建的「应有」意图（探索集决定：true=有未探索格应显示）</summary>
        private bool _fogOverlayIntent;

        /// <summary>地脉视角隐藏旗（灵界透视——切地脉视角雾面整体让位；重建 SetActive 经本旗门控，
        /// 视角切回自动恢复当下正确态）</summary>
        private bool _dimensionFogHidden;
        private List<BattleCell> _fogCells;
        private bool _missionFog;
        private Color32[] _fogSurface;
        private static readonly Color32 UnscannedFog = new Color32(0, 255, 0, 255);
        private readonly List<(int cell, int start, int end)> _fogSpans = new();
        private readonly List<Color32> _fogColors = new();
        private readonly HashSet<BattleCell> _fogLids = new();
        internal bool CanDrawFogMarkers => !_dimensionFogHidden;

        internal void UpdateFogSurface(Color32[] state, float time)
        {
            _fogSurface = state;
            if (!_fogOverlayIntent || _fogOverlayMesh == null) return;
            var material = _missionFog ? _missionFogMaterial : _skirmishFogMaterial;
            if (material != null && material.HasProperty("_FogTime")) material.SetFloat("_FogTime", time);
            bool dirty = false;
            foreach (var span in _fogSpans)
            {
                var color = state[span.cell];
                var previous = _fogColors[span.start];
                if (previous.r == color.r && previous.g == color.g && previous.a == color.a) continue;
                for (int i = span.start; i < span.end; i++) _fogColors[i] = color;
                dirty = true;
            }
            if (dirty) _fogOverlayMesh.SetColors(_fogColors);
        }

        private void RecordFogSpan(BattleCell cell, int start, int end)
        {
            if (start < end) _fogSpans.Add((cell.y * Map.width + cell.x, start, end));
        }

        private void ApplyFogMesh(List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            _fogOverlayMesh.Clear();
            _fogOverlayMesh.indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _fogOverlayMesh.SetVertices(verts);
            _fogOverlayMesh.SetUVs(0, uvs);
            _fogColors.Clear();
            if (_fogColors.Capacity < verts.Count) _fogColors.Capacity = verts.Count;
            // 地表重建也沿用当前雾量，不让仍在探查的格子闪回全雾。
            foreach (var span in _fogSpans)
            {
                var color = _fogSurface?[span.cell] ?? UnscannedFog;
                for (int i = span.start; i < span.end; i++) _fogColors.Add(color);
            }
            _fogOverlayMesh.SetColors(_fogColors);
            _fogOverlayMesh.SetTriangles(tris, 0);
            _fogOverlayMesh.RecalculateBounds();
        }

        /// <summary>雾面可见性落地单出口：意图 && !地脉视角隐藏——重建方与维度切换方共用</summary>
        private void SetFogOverlayActive(bool intent)
        {
            _fogOverlayIntent = intent;
            if (_fogOverlayGo != null)
                _fogOverlayGo.SetActive(intent && !_dimensionFogHidden); // 唯一原生活性写点（本方法体内的直写勿再替换）
        }

        /// <summary>雾面显隐（决策九十一：BattlePlayer.SetDimensionView 消费——地脉视角=灵界透视
        /// 雾面让位、主世界视角=恢复当下探索态）。幂等直通</summary>
        public void SetFogOverlayVisible(bool visible)
        {
            if (_dimensionFogHidden == !visible) return;
            _dimensionFogHidden = !visible;
            SetFogOverlayActive(_fogOverlayIntent); // 经单出口重放当前意图（含地脉旗）
        }

        // ==================== 地脉维度地形（2026-10-25 拍板追记：地脉地形独立演化）====================

        private BattleMapData _openingTerrain;

        /// <summary>当前视角取用的地形维度（主世界=Map 当前真值；雾面让位旗同族视角态）</summary>
        private BattleDimension _activeTerrainDimension = BattleDimension.MainWorld;

        private BattleMapData DisplayedTerrain => _activeTerrainDimension == BattleDimension.MainWorld ? Map : _openingTerrain;

        private TileType TerrainSourceTile(int x, int y) => DisplayedTerrain?.GetTerrain(x, y) ?? TileType.None;

        /// <summary>地脉显示开局地形；切换维度不补播另一维度的冻融特效。</summary>
        public void SetDimensionTerrain(BattleDimension dimension)
        {
            if (_activeTerrainDimension == dimension) return;
            _activeTerrainDimension = dimension;
            if (Map == null) return;
            _baseTerrainDirty |= Map.BaseTerrainRevision != 0 || (!Map.HasFineTerrain && Map.TerrainRevision != 0);
            _lakeIce.SnapTo(DisplayedTerrain);
            _lakeIce.Upload();
        }

        /// <summary>雾面/混沌盖共享运行时件确保（#1 审查批 mesh 复用）：首次建 GO+mesh，此后两模式
        /// 重建均 Clear+回填本件——原每次重建 Destroy/new 全套（GO+mesh+组件）为移动期逐事件重建的
        /// GC/卡顿源；材质与层由各模式重建方自行刷新（两模式共用一件、切换换材质）。清盘后字段复位
        /// 由 Build 负责（fake-null 兜底）</summary>
        private void EnsureFogOverlayGO(string meshName)
        {
            if (_fogOverlayGo != null && _fogOverlayMesh != null) return;
            _fogOverlayMesh = new Mesh { name = meshName };
            _fogOverlayMesh.MarkDynamic();
            _runtimeMeshes.Add(_fogOverlayMesh);
            _fogOverlayGo = new GameObject("FogOverlay");
            _fogOverlayGo.transform.SetParent(_tilesRoot, false);
            _fogOverlayGo.layer = _tilesRoot.gameObject.layer;
            _fogOverlayGo.AddComponent<MeshFilter>().sharedMesh = _fogOverlayMesh;
            var mr = _fogOverlayGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>对战迷雾面重建（cells=未探索格）：合并单 Mesh 半透明暗雾，每格按**视觉表面高度**
        /// +抬升（水/沼/薄冰格已含波峰带）——地形完整可见、雾面只作「没去过」标记（docs/03 §3.6
        /// RA2 式）。虚空格不盖（对战迷雾下虚空豁口正常可见——拍板 D6）。层=-2：水面/冰面（-3）之上、
        /// 底座盘（-1，仅出现在已探索格）之下。
        /// #1 审查批 mesh 复用：EnsureFogOverlayGO 建件一次，重建 Clear+回填（原 Destroy/new 全套）</summary>
        public void RebuildSkirmishFog(List<BattleCell> cells)
        {
            _fogCells = cells;
            _missionFog = false;
            _fogSpans.Clear();
            EnsureFogOverlayGO("BattleFogOverlay");
            if (_skirmishFogMaterial == null)
            {
                var shader = Shader.Find(BattleFogScanView.ShaderName);
                _skirmishFogMaterial = shader != null && shader.isSupported ? new Material(shader)
                    : BattleViewFactory.CreateTransparentUnlitMaterial(对战迷雾色);
            }
            _skirmishFogMaterial.color = 对战迷雾色;
            var mr = _fogOverlayGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _skirmishFogMaterial;
            mr.sortingOrder = BattleMetrics.FogOverlaySortingOrder;

            if (Map == null || cells == null || cells.Count == 0)
            {
                SetFogOverlayActive(false); // 探索满格=无雾面
                return;
            }

            var verts = new List<Vector3>(cells.Count * 4);
            var uvs = new List<Vector2>(cells.Count * 4);
            var tris = new List<int>(cells.Count * 6);
            float halfW = Map.width / 2f, halfH = Map.height / 2f;
            foreach (var cell in cells)
            {
                if (!Map.HasFineTerrain && !Map.HasTile(cell.x, cell.y)) continue; // 虚空格不盖
                int first = verts.Count;
                if (_paintedTerrain != null)
                {
                    AddPaintedFogCell(verts, uvs, tris, cell, 迷雾面抬升, false);
                    RecordFogSpan(cell, first, verts.Count);
                    continue;
                }
                float h = GetVisualSurfaceHeight(cell) + 迷雾面抬升;
                // 与水面同锚（角点=格界；a=(x0,z0) b=(x1,z0) c=(x1,z1) d=(x0,z1)，绕向法线朝上）
                float x0 = cell.x - halfW, x1 = cell.x + 1f - halfW;
                float z0 = cell.y - halfH, z1 = cell.y + 1f - halfH;
                int a = verts.Count; verts.Add(new Vector3(x0, h, z0));
                int b = verts.Count; verts.Add(new Vector3(x1, h, z0));
                int c = verts.Count; verts.Add(new Vector3(x1, h, z1));
                int d = verts.Count; verts.Add(new Vector3(x0, h, z1));
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.AddRange(new[] { d, c, b, d, b, a });
                RecordFogSpan(cell, first, verts.Count);
            }
            if (tris.Count == 0)
            {
                SetFogOverlayActive(false);
                return;
            }

            SetFogOverlayActive(true);
            ApplyFogMesh(verts, uvs, tris);
        }

        /// <summary>任务迷雾覆盖未知区（含虚空），只在外缘补侧面，避免半透明内墙叠色。</summary>
        public void RebuildMissionFog(List<BattleCell> cells)
        {
            _fogCells = cells;
            _missionFog = true;
            _fogSpans.Clear();
            _fogLids.Clear();
            EnsureFogOverlayGO("BattleFogLids");
            if (Map == null || cells == null || cells.Count == 0)
            {
                SetFogOverlayActive(false);
                return;
            }

            _fogLids.UnionWith(cells);
            var verts = new List<Vector3>(cells.Count * 20);
            var uvs = new List<Vector2>(cells.Count * 20);
            var tris = new List<int>(cells.Count * 30);
            float halfW = Map.width / 2f, halfH = Map.height / 2f;
            foreach (var cell in cells)
            {
                if (!Map.InBounds(cell.x, cell.y)) continue;
                int first = verts.Count;
                if (_paintedTerrain != null)
                {
                    AddPaintedFogCell(verts, uvs, tris, cell, Mathf.Max(混沌盖高, OverlayPlane + 0.005f), true);
                    RecordFogSpan(cell, first, verts.Count);
                    continue;
                }
                float x0 = cell.x - halfW, x1 = x0 + 1f;
                float z0 = cell.y - halfH, z1 = z0 + 1f;
                float y0 = 0f, y1 = 混沌盖高;
                // 顶面（法线 +Y 朝上）
                AddFogQuad(verts, uvs, tris,
                    new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1));
                // 四侧面（法线朝外；a=左下 b=右下 c=右上 d=左上，绕向 a→c→b / a→d→c）
                if (!HasFogLidNeighbor(cell, 0, -1)) AddFogQuad(verts, uvs, tris,
                    new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0)); // -Z
                if (!HasFogLidNeighbor(cell, 0, 1)) AddFogQuad(verts, uvs, tris,
                    new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1)); // +Z
                if (!HasFogLidNeighbor(cell, -1, 0)) AddFogQuad(verts, uvs, tris,
                    new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1)); // -X
                if (!HasFogLidNeighbor(cell, 1, 0)) AddFogQuad(verts, uvs, tris,
                    new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0)); // +X
                RecordFogSpan(cell, first, verts.Count);
            }
            if (verts.Count == 0)
            {
                SetFogOverlayActive(false);
                return;
            }

            if (_missionFogMaterial == null)
            {
                var shader = Shader.Find(BattleFogScanView.ShaderName);
                var source = EnsureChaosFogMaterial();
                if (shader != null && shader.isSupported)
                {
                    _missionFogMaterial = new Material(shader);
                    _missionFogMaterial.SetFloat("_Mode", 1f);
                    if (source.mainTexture != null) _missionFogMaterial.mainTexture = source.mainTexture;
                    _missionFogMaterial.color = new Color(0.13f, 0.20f, 0.29f, 1f);
                }
                else _missionFogMaterial = new Material(source);
            }
            var renderer = _fogOverlayGo.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _missionFogMaterial;
            renderer.sortingOrder = BattleMetrics.FogOverlaySortingOrder;
            SetFogOverlayActive(true);
            ApplyFogMesh(verts, uvs, tris);
        }

        private bool HasFogLidNeighbor(BattleCell cell, int dx, int dz)
            => _fogLids.Contains(new BattleCell(cell.x + dx, cell.y + dz));

        private void AddPaintedFogCell(List<Vector3> verts, List<Vector2> uvs, List<int> tris, BattleCell cell,
            float heightOrLift, bool lid)
        {
            int n = _paintedTerrain.Steps * Map.TerrainSubdivision;
            int x0 = cell.x * n, z0 = cell.y * n, start = verts.Count;
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float u = (float)i / n, v = (float)j / n;
                int x = x0 + i, z = z0 + j;
                float height = lid ? heightOrLift : PaintedOverlayAtLattice(x, z) + heightOrLift;
                var p = _paintedTerrain.LatticePosition(x, z, height);
                verts.Add(p);
                uvs.Add(new Vector2(u, v));
            }
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                if (!lid && TerrainSourceTile((x0 + i) / _paintedTerrain.Steps, (z0 + j) / _paintedTerrain.Steps) == TileType.None)
                    continue;
                int a = start + j * (n + 1) + i;
                tris.Add(a); tris.Add(a + n + 2); tris.Add(a + 1);
                tris.Add(a); tris.Add(a + n + 1); tris.Add(a + n + 2);
            }
            if (!lid) return;
            bool south = !HasFogLidNeighbor(cell, 0, -1), east = !HasFogLidNeighbor(cell, 1, 0);
            bool north = !HasFogLidNeighbor(cell, 0, 1), west = !HasFogLidNeighbor(cell, -1, 0);
            for (int s = 0; s < n; s++)
            {
                if (south) AddWall(start + s, start + s + 1);
                if (east) AddWall(start + s * (n + 1) + n, start + (s + 1) * (n + 1) + n);
                if (north) AddWall(start + n * (n + 1) + s + 1, start + n * (n + 1) + s);
                if (west) AddWall(start + (s + 1) * (n + 1), start + s * (n + 1));
            }

            void AddWall(int a, int b)
            {
                var pa = verts[a]; var pb = verts[b];
                AddFogQuad(verts, uvs, tris, new Vector3(pa.x, 0f, pa.z), new Vector3(pb.x, 0f, pb.z), pb, pa);
            }
        }

        private float PaintedOverlayAtLattice(int x, int z)
        {
            float shore = _paintedTerrain.ShoreDistance(x, z);
            float water = WaterRenderHeight + GetWaterWaveMaxHeight() * BattleTerrainSurface.WaveFade(shore);
            return Mathf.Max(_paintedTerrain.GroundHeight(x, z), water);
        }

        /// <summary>混沌盖单面追加（a=左下 b=右下 c=右上 d=左上；绕向 a→c→b / a→d→c=法线朝观察者
        /// 正对面的外侧——Unity 法线=Cross(B−A,C−A)，与水面/圆盘先例同约定；UV 0..1 全幅）</summary>
        private static void AddFogQuad(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i0 = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
            tris.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
        }

        /// <summary>混沌盖材质（不透明 Unlit+贴图）：Inspector 指定资产优先；否则 Resources/UI/Battle/
        /// ChaosFog 贴图运行时自建（静态缓存贴图、材质随板释放）；贴图也缺=深暗纯色兜底（Warning）</summary>
        private Material EnsureChaosFogMaterial()
        {
            if (混沌盖材质 != null) return 混沌盖材质;
            if (_chaosFogFallbackMaterial == null)
            {
                if (_chaosFogTexture == null) _chaosFogTexture = Resources.Load<Texture2D>("UI/Battle/ChaosFog");
                if (_chaosFogTexture == null)
                    GIC.Framework.GICLog.Warn("[BattleBoard] 混沌贴图缺失（Resources/UI/Battle/ChaosFog）——混沌盖用深暗纯色兜底");
                _chaosFogFallbackMaterial = BattleViewFactory.CreateUnlitTexturedMaterial(_chaosFogTexture,
                    new Color(0.85f, 0.85f, 0.95f, 1f)); // tint 偏暗防贴图过亮；纯色兜底=暗紫黑
            }
            return _chaosFogFallbackMaterial;
        }

        /// <summary>焊接的水面；UV0 是世界米制坐标，UV3 保留未弯曲的细格坐标供薄冰读取。</summary>
        private void FillSurfaceMesh(Mesh mesh, List<BattleCell> cells, float height)
        {
            int subdiv = _paintedTerrain?.Steps ?? Mathf.Clamp(_waterSurfaceSubdiv, 1, 12);
            var verts = _surfacePositions; verts.Clear();
            var uvs = _surfaceUv; uvs.Clear();
            var grid = _surfaceGrid; grid.Clear();
            var paint = _surfacePaint; paint.Clear();
            var tint = _surfaceTint; tint.Clear();
            var tris = _surfaceTriangles; tris.Clear();
            var cornerIndex = _surfaceCorners; cornerIndex.Clear();

            foreach (var cell in cells)
            {
                int baseSubX = cell.x * subdiv;
                int baseSubY = cell.y * subdiv;
                for (int j = 0; j < subdiv; j++)
                {
                    for (int i = 0; i < subdiv; i++)
                    {
                        int x = baseSubX + i, z = baseSubY + j;
                        int a = GetCorner(x, z), b = GetCorner(x + 1, z);
                        int c = GetCorner(x + 1, z + 1), d = GetCorner(x, z + 1);
                        if (_paintedTerrain != null)
                        {
                            // 水、薄冰、湖床和雾面使用同样的对角线。
                            tris.Add(a); tris.Add(c); tris.Add(b);
                            tris.Add(a); tris.Add(d); tris.Add(c);
                        }
                        else
                        {
                            tris.Add(d); tris.Add(c); tris.Add(b);
                            tris.Add(d); tris.Add(b); tris.Add(a);
                        }
                    }
                }
            }

            mesh.Clear();
            mesh.indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            if (_paintedTerrain != null)
            {
                mesh.SetUVs(1, paint);
                mesh.SetUVs(2, tint);
            }
            mesh.SetUVs(3, grid);
            mesh.SetTriangles(tris, 0);
            var bounds = mesh.bounds;
            bounds.Expand(new Vector3(0f, 2f * GetWaterWaveMaxHeight(), 0f));
            mesh.bounds = bounds;

            int GetCorner(int x, int z)
            {
                long key = ((long)x << 32) | (uint)z;
                if (cornerIndex.TryGetValue(key, out int index)) return index;
                var pos = _paintedTerrain != null ? _paintedTerrain.LatticePosition(x, z, height)
                    : new Vector3((float)x / subdiv - Map.width * 0.5f, height, (float)z / subdiv - Map.height * 0.5f);
                if (_paintedTerrain != null)
                {
                    paint.Add(_paintedTerrain.LakePaint(x, z));
                    tint.Add(_paintedTerrain.WaterTint(x, z));
                }
                index = verts.Count;
                cornerIndex.Add(key, index);
                verts.Add(pos);
                uvs.Add(new Vector2(pos.x, pos.z));
                grid.Add(new Vector2((float)x / subdiv, (float)z / subdiv));
                return index;
            }
        }

        /// <summary>
        /// 构建整片焊接水面（所有水/沼格合并为单 Mesh，相邻格共享角点焊接，按细分格加密顶点）。
        /// 每格自带半透明顶面的旧方案在格界必有缝：相邻面片 Alpha 双重混合 + 贴图上下缘不无缝
        /// （docs/14 §89）；合并后流动图案按世界坐标连续，格界零缝。顶点细分=波浪位移采样平滑
        /// （每格 4 顶点时波面呈格状折痕）；水格方块墙已退役（波谷下探时墙顶穿出水面=动态缝）。
        /// 水面材质由水地块 prefab 材质槽 1 携带（其顶面 submesh 已退役为空，槽位保留专作水面材质载体）。
        /// </summary>
        private void BuildWaterSurface(BattleMapData map)
        {
            var cells = new List<BattleCell>();
            for (int y = 0; y < map.TerrainHeight; y++)
            {
                for (int x = 0; x < map.TerrainWidth; x++)
                {
                    var tileType = map.GetBaseTerrain(x, y);
                    if (IsWaterLikeTile(tileType))
                        cells.Add(new BattleCell(x, y));
                }
            }
            var material = GetWaterSurfaceMaterial();
            if (cells.Count == 0 || material == null) return;
            var surfaceMesh = new Mesh { name = "BattleWaterSurface" };
            FillSurfaceMesh(surfaceMesh, cells, WaterRenderHeight);
            surfaceMesh.UploadMeshData(true);
            _terrainMeshes.Add(surfaceMesh);

            var surfaceGo = new GameObject("WaterSurface");
            surfaceGo.transform.SetParent(_terrainRoot, false);
            surfaceGo.layer = _terrainRoot.gameObject.layer;
            var meshFilter = surfaceGo.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = surfaceMesh;
            var meshRenderer = surfaceGo.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            // 透明排序实证（2026-10-06 像素回读定裁）：sortingOrder 支配 renderQueue——水面若留
            // order 0 会整片画在底座圆盘（-1）之上=「圆盘沉到水面下」报障根因（旧认知「盘 queue3000
            // > 水 2999 故盘在水面之上」被推翻）。2026-10-17 迷雾批自 -2 下移至 -3（BattleMetrics 常量）：
            // 迷雾面（-2）恒罩水面/冰面（未探索水格被雾压暗）、又在底座盘（-1，仅出现在已探索格）之下。勿"修"回 0
            meshRenderer.sortingOrder = BattleMetrics.WaterSurfaceSortingOrder;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            var paintedLake = HasPaintedMaterials ? material : _tileVisuals?.手绘湖水;
            var pattern = paintedLake != null && paintedLake.HasProperty("_BaseMap") ? paintedLake.GetTexture("_BaseMap") : null;
            _lakeIce.Bind(meshRenderer, pattern, 薄冰色, 薄冰深色, _paintedTerrain?.Landscape?.Clarity);
        }

        /// <summary>优先战场湖水材质；旧地形回退水地块 prefab 材质槽 1。</summary>
        private Material GetWaterSurfaceMaterial()
        {
            if (HasPaintedMaterials) return _landscapeProfile?.lake != null ? _landscapeProfile.lake : _tileVisuals.手绘湖水;
            if (_waterTilePrefab == null) return null;
            var waterRenderer = _waterTilePrefab.GetComponent<MeshRenderer>();
            if (waterRenderer == null) return null;
            var materials = waterRenderer.sharedMaterials;
            var material = materials.Length > 1 ? materials[1] : null;
            if (_paintedTerrain == null || material == null || !material.HasProperty("_WaveAmplitude")) return material;
            // 原版预览水材质没有贴岸衰减。细格回退时只在战场复制并关闭几何位移。
            if (_flatFallbackWater == null)
            {
                _flatFallbackWater = new Material(material);
                _flatFallbackWater.SetFloat("_WaveAmplitude", 0f);
            }
            return _flatFallbackWater;
        }

        // ==================== 岸线过渡带（2026-11-10 画面增强批 A 组） ====================
        // 目标：消除「草地块直接接到水面块」的硬拼缝——沿共享边在**陆地格顶面内**铺一条过渡带：
        // 贴水侧=泡沫亮边，向陆内渐变为湿润暗边（贴图 v 轴 0=水缘、1=陆内）。纯视觉件，
        // 不改地图真值、不影响移动/瞄准/拾取；水面仍在原高度的焊接面上（岸线带只覆盖陆地一侧）。

        /// <summary>水/沼/薄冰判定（岸线带只贴陆地侧；薄冰=冻住的水，同样算水缘）</summary>
        private static bool IsWaterLikeTile(TileType t)
            => t == TileType.Water || t == TileType.Swamp || t == TileType.ThinIce;

        /// <summary>邻格是水/沼/薄冰（图外与虚空=否：地图边缘不铺岸线）</summary>
        private static bool IsWaterLikeOrOutside(BattleMapData map, int x, int y)
        {
            if (map == null || !map.InBounds(x, y)) return false;
            if (!map.HasTile(x, y)) return false;
            return IsWaterLikeTile(map.GetTile(x, y));
        }

        /// <summary>
        /// 岸线过渡带重建（Build 调用；幂等）：陆地格四邻有水→该侧铺带。四角处沿边内缩一个带宽
        /// （垂直方向也是水时）——避免两条带在角格重叠双混合（凸角发亮点）；凹角保留重叠（软过渡）。
        /// 贴图=运行时生成的 128×64 渐变 + 按列噪声（边缘不规则，非直线色带）。
        /// </summary>
        private void BuildShoreTransitions(BattleMapData map)
        {
            _shoreGo = null;
            if (map == null || 岸线宽度 <= 0.001f) return;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float halfW = map.width / 2f, halfH = map.height / 2f;
            float w = Mathf.Clamp(岸线宽度, 0.01f, 0.45f);
            float y = _tileTopHeight + 岸线抬升;

            for (int cy = 0; cy < map.height; cy++)
            {
                for (int cx = 0; cx < map.width; cx++)
                {
                    if (!map.HasTile(cx, cy)) continue;
                    if (IsWaterLikeTile(map.GetTile(cx, cy))) continue; // 只在陆地格上铺
                    float x0 = cx - halfW, x1 = x0 + 1f;
                    float z0 = cy - halfH, z1 = z0 + 1f;

                    bool westWater = IsWaterLikeOrOutside(map, cx - 1, cy);
                    bool eastWater = IsWaterLikeOrOutside(map, cx + 1, cy);
                    bool southWater = IsWaterLikeOrOutside(map, cx, cy - 1);
                    bool northWater = IsWaterLikeOrOutside(map, cx, cy + 1);

                    // 南（-Z 邻）：边 z0，内法线 +Z
                    if (southWater)
                    {
                        float xa = x0 + (westWater ? w : 0f);
                        float xb = x1 - (eastWater ? w : 0f);
                        if (xb - xa > 0.02f)
                            AddGroundStrip(verts, uvs, tris, new Vector3(xa, y, z0), new Vector3(xb, y, z0), Vector3.forward, w);
                    }
                    // 北（+Z 邻）：边 z1，内法线 -Z
                    if (northWater)
                    {
                        float xa = x1 - (eastWater ? w : 0f);
                        float xb = x0 + (westWater ? w : 0f);
                        if (xa - xb > 0.02f)
                            AddGroundStrip(verts, uvs, tris, new Vector3(xa, y, z1), new Vector3(xb, y, z1), Vector3.back, w);
                    }
                    // 西（-X 邻）：边 x0，内法线 +X
                    if (westWater)
                    {
                        float za = z1 - (northWater ? w : 0f);
                        float zb = z0 + (southWater ? w : 0f);
                        if (za - zb > 0.02f)
                            AddGroundStrip(verts, uvs, tris, new Vector3(x0, y, za), new Vector3(x0, y, zb), Vector3.right, w);
                    }
                    // 东（+X 邻）：边 x1，内法线 -X
                    if (eastWater)
                    {
                        float za = z0 + (southWater ? w : 0f);
                        float zb = z1 - (northWater ? w : 0f);
                        if (zb - za > 0.02f)
                            AddGroundStrip(verts, uvs, tris, new Vector3(x1, y, za), new Vector3(x1, y, zb), Vector3.left, w);
                    }
                }
            }

            if (verts.Count == 0) return;

            var mesh = new Mesh { name = "BattleShoreTransitions" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            _terrainMeshes.Add(mesh);
            _shoreMesh = mesh;

            if (_shoreTexture != null)
            {
                // 双域安全（BattleSimState.RemoveUnit 同款纪律）：编辑域 Destroy 报错且静默不销毁
                if (Application.isPlaying) Destroy(_shoreTexture);
                else DestroyImmediate(_shoreTexture);
            }
            _shoreTexture = BuildShoreTexture();
            if (_shoreMaterial == null)
                _shoreMaterial = BattleViewFactory.CreateTransparentUnlitTexturedMaterial(_shoreTexture, Color.white);
            else
                _shoreMaterial.mainTexture = _shoreTexture;

            _shoreGo = new GameObject("ShoreTransitions");
            _shoreGo.transform.SetParent(_terrainRoot, false);
            _shoreGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _shoreGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _shoreMaterial;
            renderer.sortingOrder = BattleMetrics.ShoreTransitionSortingOrder;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>
        /// 贴地条带单出口（岸线与格线共用）：a→b 沿边、inward=指向格内的水平法线、width=带宽。
        /// 顶点序 (a,b,c=b+inward·w,d=a+inward·w) 与水面网格同绕向（法线 +Y）；UV 的 v 轴 0=边线侧、
        /// 1=格内侧——岸线贴图据此把泡沫放在水缘
        /// </summary>
        private static void AddGroundStrip(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector3 a, Vector3 b, Vector3 inward, float width)
        {
            var c = b + inward * width;
            var d = a + inward * width;
            int i0 = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
            tris.Add(i0 + 3); tris.Add(i0 + 2); tris.Add(i0 + 1); // d,c,b
            tris.Add(i0 + 3); tris.Add(i0 + 1); tris.Add(i0);     // d,b,a
        }

        /// <summary>岸线渐变贴图（v=0 水缘泡沫亮边 → v=1 陆内全透明湿润暗边；按列噪声扰动边界）</summary>
        private Texture2D BuildShoreTexture()
        {
            const int W = 128, H = 64;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false)
            {
                name = "BattleShoreTransition",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float foamEnd = Mathf.Clamp(岸线泡沫占比, 0.02f, 0.6f);
            var pixels = new Color[W * H];
            for (int j = 0; j < H; j++)
            {
                float v = j / (H - 1f); // 0=水缘
                for (int i = 0; i < W; i++)
                {
                    float n = ShoreHash01(i * 0.31f);
                    // 边界扰动：泡沫/湿边的分界按列上下浮动（边缘不规则）
                    float vv = Mathf.Clamp01(v * (1f + 岸线边缘抖动 * 0.6f * (n - 0.5f) * 2f));
                    Color c;
                    if (vv <= foamEnd)
                    {
                        float k = Mathf.Clamp01(vv / foamEnd);
                        c = Color.Lerp(岸线泡沫色, 岸线湿边色, k * k * 0.85f);
                        c.a = Mathf.Lerp(岸线泡沫色.a, 岸线湿边色.a, k);
                    }
                    else
                    {
                        // 湿边段：**前段保持、末端才淡出**（fade=1−k^1.6）——旧式 (1−k)² 在带宽 60% 处
                        // alpha 已 <0.1，实机只剩一条白泡沫线（2026-11-10 截图+探针实测返修）
                        float k = Mathf.Clamp01((vv - foamEnd) / Mathf.Max(0.001f, 1f - foamEnd));
                        c = 岸线湿边色;
                        float fade = 1f - Mathf.Pow(k, 1.6f);
                        c.a = 岸线湿边色.a * fade * (0.86f + 0.28f * n);
                    }
                    pixels[j * W + i] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>确定性列噪声 [0,1)（岸线贴图专用；纯表现，不参与逻辑）</summary>
        private static float ShoreHash01(float x)
        {
            float s = Mathf.Sin(x * 127.1f + 311.7f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        // ==================== 格线层（2026-11-10 画面增强批 A 组） ====================
        // 现状：地块是 1×1 无缝方块，项目里原本没有任何格线绘制。本层按「常态极弱、操作期提亮」
        // 提供格线可读性：BattleHud 每帧按 瞄准/拖动/悬停/出牌 状态驱动 SetGridEmphasis01。
        // 只画陆地格（水格自带水面与岸线的边界语言），共享边去重（每格画南/西边+最外圈补北/东）。

        /// <summary>
        /// 格线层重建（Build 调用；幂等）：陆地格边界细线合并单 Mesh，贴地抬升略高于地块顶面、
        /// 低于一切交互贴片（层位见 BattleMetrics.GridLineSortingOrder）。宽度<=0=层不建。
        /// </summary>
        private void BuildGridLines(BattleMapData map)
        {
            _gridGo = null;
            if (map == null || 格线宽度 <= 0.0001f) return;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float halfW = map.width / 2f, halfH = map.height / 2f;
            float w = Mathf.Clamp(格线宽度, 0.002f, 0.1f);
            float y = _tileTopHeight + 格线抬升;
            int split = map.TerrainSubdivision;
            float step = 1f / split;

            for (int cy = 0; cy < map.height; cy++)
            for (int cx = 0; cx < map.width; cx++)
            {
                float x0 = cx - halfW, x1 = x0 + 1f;
                float z0 = cy - halfH, z1 = z0 + 1f;
                int tx = cx * split, tz = cy * split;
                // 格线仍每米一条，但遇到细格中的水或空洞就截断。
                for (int i = 0; i < split; i++)
                {
                    float a = i * step, b = a + step, inset = i == 0 ? w : 0f;
                    if (Dry(tx + i, tz))
                        AddGroundStrip(verts, uvs, tris,
                            new Vector3(x0 + a, y, z0), new Vector3(x0 + b, y, z0), Vector3.forward, w);
                    if (Dry(tx, tz + i))
                        AddGroundStrip(verts, uvs, tris,
                            new Vector3(x0, y, z0 + a + inset), new Vector3(x0, y, z0 + b), Vector3.right, w);
                    if (cy == map.height - 1 && Dry(tx + i, tz + split - 1))
                        AddGroundStrip(verts, uvs, tris,
                            new Vector3(x0 + b, y, z1), new Vector3(x0 + a + inset, y, z1), Vector3.back, w);
                    if (cx == map.width - 1 && Dry(tx + split - 1, tz + i))
                        AddGroundStrip(verts, uvs, tris,
                            new Vector3(x1, y, z0 + a + inset), new Vector3(x1, y, z0 + b), Vector3.left, w);
                }
            }

            if (verts.Count == 0) return;
            if (_paintedTerrain != null)
                for (int i = 0; i < verts.Count; i++)
                {
                    var p = verts[i];
                    p.y = RenderSurfaceAt(p.x + halfW, p.z + halfH, true) + 格线抬升;
                    verts[i] = p;
                }

            var mesh = new Mesh { name = "BattleGridLines" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            _terrainMeshes.Add(mesh);
            _gridMesh = mesh;

            if (_gridMaterial == null)
                _gridMaterial = BattleViewFactory.CreateTransparentUnlitMaterial(格线颜色);
            _gridGo = new GameObject("GridLines");
            _gridGo.transform.SetParent(_terrainRoot, false);
            _gridGo.layer = _terrainRoot.gameObject.layer;
            _gridGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _gridGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _gridMaterial;
            renderer.sortingOrder = BattleMetrics.GridLineSortingOrder;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ApplyGridColor();

            bool Dry(int x, int z)
            {
                var type = map.GetBaseTerrain(x, z);
                return type != TileType.None && !IsWaterLikeTile(type);
            }
        }

        /// <summary>
        /// 格线强调度写入（BattleHud 每帧调）：0=常态不透明度、1=操作态不透明度，中间值为过渡。
        /// 幂等（相同值零写入）；格线层未建/已关闭=直通。
        /// </summary>
        public void SetGridEmphasis01(float t)
        {
            t = Mathf.Clamp01(t);
            if (Mathf.Abs(t - _gridEmphasis01) < 0.001f) return;
            _gridEmphasis01 = t;
            ApplyGridColor();
        }

        /// <summary>格线颜色落地单出口（alpha=颜色 alpha × 常态/操作插值）</summary>
        private void ApplyGridColor()
        {
            if (_gridMaterial == null) return;
            var c = 格线颜色;
            c.a *= Mathf.Lerp(格线常态不透明度, 格线操作不透明度, _gridEmphasis01);
            _gridMaterial.color = c;
            if (_gridGo != null && _gridGo.activeSelf != (c.a > 0.0001f))
                _gridGo.SetActive(c.a > 0.0001f);
        }

        private float? _waterWaveMaxHeight;

        /// <summary>水面波浪顶点最大抬升（BattleWaterFlow 波场 sin+0.5·sin 峰值 1.5 × 材质 _WaveAmplitude）。
        /// 改 shader 波场公式时峰值系数须同步；材质无该属性时按现配 0.02 兜底 0.03</summary>
        public float GetWaterWaveMaxHeight()
        {
            if (!_waterWaveMaxHeight.HasValue)
                _waterWaveMaxHeight = WaterWavePeak(GetWaterSurfaceMaterial());
            return _waterWaveMaxHeight.Value;
        }

        private static float WaterWavePeak(Material material) => material != null && material.HasProperty("_WaveAmplitude")
            ? 1.5f * Mathf.Abs(material.GetFloat("_WaveAmplitude")) : 0.03f;

        /// <summary>区块贴片高度，覆盖区块的面片不会被岸缘或波峰切断。</summary>
        public float GetDecalHeight(BattleCell cell, float lift)
        {
            return GetFootprintHeight(cell.x + 0.5f - Map.width * 0.5f, cell.y + 0.5f - Map.height * 0.5f, 0.65f) + lift;
        }

        /// <summary>显示面高度，供贴片、弹道等表现使用；水面预留波峰余量。</summary>
        public float GetVisualSurfaceHeight(BattleCell cell)
            => GetVisualSurfaceHeightAtCm(cell.CenterXCm, cell.CenterYCm);

        internal float GetVisualSurfaceHeightAtCm(int x, int z)
            => RenderSurfaceAt(x / (float)CellMetrics.ChunkSizeCm, z / (float)CellMetrics.ChunkSizeCm, true);

        // 步行立牌沿静水面略微下移；不随浪起伏，也从不取湖床高程。
        internal float GetUnitSurfaceHeightAtWorld(float x, float z, bool followsSurface)
            => followsSurface ? RenderSurfaceAt(x + Map.width * 0.5f, z + Map.height * 0.5f, false) : _tileTopHeight;

        internal float GetFootprintHeight(float x, float z, float radius)
        {
            float gx = x + Map.width * 0.5f, gz = z + Map.height * 0.5f;
            float height = RenderSurfaceAt(gx, gz, true);
            if (_paintedTerrain == null || radius <= 0f) return height;
            if (radius > 1f) return OverlayPlane;
            const float diagonal = 0.7071068f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float r = sign * radius;
                height = Mathf.Max(height, RenderSurfaceAt(gx + r, gz, true));
                height = Mathf.Max(height, RenderSurfaceAt(gx, gz + r, true));
                height = Mathf.Max(height, RenderSurfaceAt(gx + diagonal * r, gz + diagonal * radius, true));
                height = Mathf.Max(height, RenderSurfaceAt(gx + diagonal * r, gz - diagonal * radius, true));
            }
            return height;
        }

        private float RenderSurfaceAt(float gx, float gz, bool waveClearance)
        {
            if (_paintedTerrain != null && _paintedTerrain.TrySampleWorld(gx, gz, out float ground, out float shore, out bool lake))
            {
                if (!lake) return ground;
                float clearance = waveClearance ? GetWaterWaveMaxHeight() * BattleTerrainSurface.WaveFade(shore) : 0f;
                return WaterRenderHeight + clearance;
            }
            var tile = DisplayedTerrain?.GetTerrainAtCm(Mathf.FloorToInt(gx * CellMetrics.ChunkSizeCm + 0.001f),
                Mathf.FloorToInt(gz * CellMetrics.ChunkSizeCm + 0.001f)) ?? TileType.None;
            if (!IsWaterLikeTile(tile)) return _tileTopHeight;
            return WaterRenderHeight + (waveClearance ? GetWaterWaveMaxHeight() + 0.01f : 0f);
        }

        private GameObject GetTilePrefab(TileType tileType)
        {
            switch (tileType)
            {
                case TileType.Grassland:
                case TileType.Plain:
                case TileType.Sand:
                case TileType.Snow:
                case TileType.Ice:
                    return _grassTilePrefab;
                case TileType.Water:
                case TileType.Swamp:
                case TileType.ThinIce: // 薄冰=水面体+顶面冰面板（决策七十六；初始地图不使用，防御性支持重建）
                    return _waterTilePrefab;
                case TileType.StonePath:
                    return _stoneTilePrefab;
                case TileType.Dirt:
                    return _dirtTilePrefab;
                case TileType.Cobblestone:
                    return _cobbleTilePrefab;
                default:
                    return _grassTilePrefab;
            }
        }

        /// <summary>
        /// 顶面材质变体（2026-09-27 地形批次）：同型地块每格确定性随机选一变体，防整片重复。
        /// 确定性哈希（非 UnityEngine.Random）=重建稳定，编辑器建盘断言与运行时同结果。
        /// </summary>
        private void ApplyTopVariant(GameObject tile, TileType tileType, int x, int y)
        {
            var variants = _tileVisuals != null ? _tileVisuals.GetTopVariants(tileType) : null;
            if (variants == null || variants.Length == 0) return;
            var renderer = tile.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            var mats = renderer.sharedMaterials;
            if (mats.Length < 2) return; // 顶面=材质槽 1
            mats[1] = variants[CellVariantIndex(x, y, variants.Length)];
            renderer.sharedMaterials = mats;
        }

        /// <summary>格坐标确定性哈希 → [0, count) 变体序号（internal：房间地图预览复用同哈希——
        /// 预览逐格变体与战场建盘完全一致，所见即所得；确定性=重建稳定）</summary>
        internal static int CellVariantIndex(int x, int y, int count)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ 0x9E3779B9u;
                return (int)(h % (uint)count);
            }
        }

        /// <summary>
        /// 构建无雾场景的植被；有雾时由首个探索集直接生成可见植被。
        /// </summary>
        public void BuildGrassDecor(Camera cam)
        {
            if (_grassDecor != null) { DestroyBoardObject(_grassDecor.gameObject); _grassDecor = null; }
            RebuildGrassDecor(null, cam);
        }

        /// <summary>探索态过滤：未探索格不生成植被；已探索格的草叶不会因揭雾重新随机。</summary>
        public void RebuildGrassDecor(System.Func<int, int, bool> includeCell, Camera cam)
        {
            if (_paintedTerrain != null)
            {
                _buildDecor = true;
                _includeDecorCell = includeCell;
                _scenery?.SetVisibleCells(includeCell);
                var meadowMaterial = _landscapeProfile?.meadow != null ? _landscapeProfile.meadow : _tileVisuals?.手绘草叶;
                if (_tileVisuals == null || meadowMaterial == null) return;
                if (_meadow == null) _meadow = new BattleMeadow(_terrainRoot, DisplayedTerrain, _paintedTerrain, _tileVisuals, meadowMaterial);
                _meadow.SetVisibleCells(includeCell);
                return;
            }
            if (_grassDecor != null)
            {
                _grassDecor.Rebuild(Map, this, _tileVisuals, cam, includeCell);
                return;
            }
            _grassDecor = BattleGrassDecor.Build(_tilesRoot, Map, this, _tileVisuals, cam, includeCell);
        }

        /// <summary>
        /// 区块中心的世界坐标，Y 取显示面。
        /// </summary>
        public Vector3 CellToWorld(BattleCell cell)
        {
            float x = cell.x + 0.5f - Map.width / 2f;
            float z = cell.y + 0.5f - Map.height / 2f;
            float y = GetVisualSurfaceHeight(cell);
            return new Vector3(x, y, z);
        }

        /// <summary>
        /// 连续格心坐标 → 世界坐标（CellToWorld 的连续版；B5 连续判定——投射物命中点/消散点由 Host
        /// 千分定点下发，格 c 的心=c+0.5，与 CellToWorld 同系数）。视觉表面高度取归属格（floor），
        /// 水格含波峰带（§89 第五轮）
        /// </summary>
        public Vector3 ContinuousCellToWorld(float gx, float gy)
        {
            var point = FlatCellToWorld(gx, gy);
            point.y = RenderSurfaceAt(gx, gy, true);
            return point;
        }

        internal Vector3 FlatCellToWorld(float gx, float gz) => new Vector3(gx - Map.width * 0.5f, _tileTopHeight, gz - Map.height * 0.5f);

        /// <summary>
        /// 该格的静态显示面高度（水面不含波峰）。
        /// </summary>
        public float GetSurfaceHeight(BattleCell cell)
            => GetSurfaceHeightAtCm(cell.CenterXCm, cell.CenterYCm);

        internal float GetSurfaceHeightAtCm(int x, int z)
            => RenderSurfaceAt(x / (float)CellMetrics.ChunkSizeCm, z / (float)CellMetrics.ChunkSizeCm, false);

        internal bool TryPickPaintedTerrain(Ray ray, out Vector3 point)
        {
            point = default;
            if (_paintedTerrain == null) return false;
            var local = new Ray(transform.InverseTransformPoint(ray.origin), transform.InverseTransformVector(ray.direction));
            if (!_paintedTerrain.TryPick(local, out var hit)) return false;
            point = transform.TransformPoint(hit);
            return true;
        }

        /// <summary>
        /// 世界坐标反算格坐标（CellToWorld 的逆运算；HUD 点击拾取用，B6）
        /// </summary>
        public BattleCell WorldToCell(Vector3 worldPos)
        {
            float halfW = Map != null ? Map.width / 2f : 0f;
            float halfH = Map != null ? Map.height / 2f : 0f;
            int x = Mathf.FloorToInt(worldPos.x + halfW);
            int y = Mathf.FloorToInt(worldPos.z + halfH);
            return new BattleCell(x, y);
        }

        /// <summary>
        /// 地块预制体摆放位置（预制体轴心在底面中心）
        /// </summary>
        private Vector3 TileBottomPosition(int x, int y)
        {
            return new Vector3(x + 0.5f - Map.width / 2f, 0f, y + 0.5f - Map.height / 2f);
        }
    }
}
