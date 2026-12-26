using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;
using UnityEngine.Video;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.UI;
namespace GIC.Battle
{


    /// <summary>
    /// 单机、房主和客机共用的战斗播放器。初始快照用于建场，后续状态只读本端模拟，命令只驱动演出。
    /// </summary>
    public partial class BattlePlayer : MonoBehaviour
    {
        [Header("棋盘引用")]
        [SerializeField] private BattleBoard _board;
        [Tooltip("立牌朝向相机（兜底走 CameraContext.Resolve()，战斗场景已解析到战斗相机；场景序列化引用仍是主路径）")]
        [SerializeField] private Camera _viewCamera;

        [Header("播放参数")]
        [Tooltip("播放速率倍率（1=按公式实时；压缩片间等待用）")]
        [SerializeField] private float _playbackSpeed = 1f;

        [Header("战斗语音")]
        [Tooltip("即时制下同屏可能几十个单位同时施法/受击：调度器按「通道节流 → 同窗合并 → 优先级抢占」三层压制，另有主体权重与距离衰减，避免全场一起喊话")]
        [SerializeField] private BattleVoiceSettings 战斗语音参数 = new BattleVoiceSettings();

        [Tooltip("受击语音按伤害量分轻/重：伤害绝对值 ≥ 该值时播重击语音，否则轻击")]
        [SerializeField] private int 重伤伤害阈值 = 25;

        private BattleVoiceDirector _voiceDirector;
        private readonly Dictionary<string, UnitName> _unitNames = new Dictionary<string, UnitName>();
        private Func<string> _localPlayerIdResolver;
        private Func<string, TeamType> _teamOfResolver;

        [Header("立牌视觉")]
        [Tooltip("立牌后仰角（饥荒式斜插卡片：倾角=俯角 55° 时立牌面正对视线完全消压扁；0=完全垂直；两轮修正：方向=顶部远离相机后仰）")]
        [SerializeField, Range(0f, 80f)] private float 立牌后倾角 = BattleViewFactory.StandeeTiltDegrees;



        internal const float DefaultFullBodyStandeeScale = 2f;
        [Tooltip("全身立牌（UnitData.立牌图）放大倍数：全身立绘人物在图中占比小，放大对齐头像版人物观感（先试 2.5； 2.5→2：站立全身图 tight bounds 撑满 1.375 格超格子、且比安柏视频立牌（主体仅占帧 69~87%）高 15~45%，降至 2 后显示高=1.1 格）；血条/名字/Buff 行尺寸不变、随立牌顶抬高；头像版（无立牌图回落 avatar）恒为原尺寸")]
        [SerializeField, Min(0.1f)] private float 全身立牌放大倍数 = DefaultFullBodyStandeeScale;

        [Header("地脉灵魂表现（决策九十一）")]
        [Tooltip("灵魂立牌不透明度（半透明冰蓝 tint 强度——「认出是谁的灵魂」）")]
        [SerializeField, Range(0.1f, 1f)] private float 灵魂立牌不透明度 = 0.55f;
        [Tooltip("灵魂漂浮幅度（米——倾斜组正弦幽浮）")]
        [SerializeField, Range(0f, 0.2f)] private float 灵魂漂浮幅度 = 0.05f;
        [Tooltip("灵魂漂浮角速度（度/秒——慢速幽浮）")]
        [SerializeField, Range(0f, 90f)] private float 灵魂漂浮速度 = 22f;
        [Tooltip("灵魂光晕不透明度（立牌后的柔光底）")]
        [SerializeField, Range(0f, 1f)] private float 灵魂光晕不透明度 = 0.30f;

        [Header("维度视角档案（per-dimension 滤镜档案）")]
        [Tooltip("维度滤镜档案（按 BattleDimension 枚举值索引：0=主世界〔占位不消费〕、1=地脉；加霜月等新维度=枚举值+本表加一行，相机 mask/滤镜/地形三件自动扩展）")]
        [SerializeField] private List<DimensionViewProfile> 维度滤镜档案 = new List<DimensionViewProfile>
        {
            null,                              // 0=MainWorld：无滤镜（切回=淡出）
            new DimensionViewProfile(),        // 1=LeyLine：默认值=原单字段初始值
        };

        [Header("投射物箭矢")]
        [Tooltip("箭矢屏幕长度（格）。正式素材长轴归一到该长度，朝向随飞行方向的屏幕投影。")]
        [SerializeField, Min(0.1f)] private float 箭矢长度 = 0.49f;

        [Header("箭雨天降（arrow_rain cue；时轮特效轨→整线迸发技能视觉）")]
        [Tooltip("旧瞬时结算回放：每格每段落箭数")]
        [SerializeField, Min(1)] private int 箭雨每格每段箭数 = 2;
        [Tooltip("落箭箭矢缩放（相对「箭矢长度」基准；1=与飞行箭同大）")]
        [SerializeField, Range(0.3f, 2f)] private float 箭雨箭矢缩放 = 1f;
        [Tooltip("落箭起点离落点高度（格；读作从天而降）")]
        [SerializeField, Min(0.5f)] private float 箭雨起始高度 = 2.2f;
        [Tooltip("落下倾斜角（度；0=竖直落下；正=沿安柏射向斜落（起点向安柏一侧侧移——东射自西向东落、北射自南向北落，读作安柏射出的箭坠入格内）、负=逆射向；「斜着落下」+「方向应当根据安柏的位置来」；侧移=tan(角)×起始高度（世界倾角），落点/落地时刻/节拍不变）")]
        [SerializeField, Range(-60f, 60f)] private float 箭雨落下倾斜角 = 30f;
        [Tooltip("旧瞬时结算回放：单箭坠落时长（秒）")]
        [SerializeField, Min(0.02f)] private float 箭雨坠落时长 = 0.14f;
        [Tooltip("旧瞬时结算回放：落点在格内的随机散布半径（格）")]
        [SerializeField, Range(0f, 0.45f)] private float 箭雨格内散布 = 0.3f;
        [Tooltip("旧瞬时结算回放：单箭的随机起飞延迟上限（秒）")]
        [SerializeField, Range(0f, 0.2f)] private float 箭雨逐箭散布延迟 = 0.06f;
        [Tooltip("落地后沿箭轴向落点内压入的深度（格；尖入土、尾翘起=插在表面观感，入土段被地形深度裁掉；0=不压入）")]
        [SerializeField, Min(0f)] private float 箭雨入土深度 = 0.15f;
        [Tooltip("落地压入时长（秒；0=瞬间到位）")]
        [SerializeField, Min(0f)] private float 箭雨入土时长 = 0.05f;
        [Tooltip("落地插稳后原地滞留时长（秒；「箭落地后应当插在表面 3 秒」默认 3）")]
        [SerializeField, Min(0f)] private float 箭雨落地滞留 = 3f;
        [Tooltip("滞留后的淡出时长（秒）")]
        [SerializeField, Range(0f, 1f)] private float 箭雨落地淡出 = 0.18f;

        [Header("箭矢落地（决策七十六元素×地形批：消散箭/箭雨落箭共用的沉水与插地摇晃参数）")]
        [Tooltip("插地箭尾部弹性摇晃时长（秒；正弦衰减，两三个来回即收敛；0=不摇）")]
        [SerializeField, Min(0f)] private float 箭落摇晃时长 = 0.8f;
        [Tooltip("摇晃初始摆角（度；绕埋入尖屏幕面内摆动）")]
        [SerializeField, Range(0f, 30f)] private float 箭落摇晃幅度 = 10f;
        [Tooltip("落水沉入深度（格；箭贴水面下潜后淡出=「沉入水下」）")]
        [SerializeField, Min(0f)] private float 箭落沉水深度 = 0.28f;
        [Tooltip("落水沉没时长（秒；下潜+淡出同程）")]
        [SerializeField, Range(0.05f, 2f)] private float 箭落沉水时长 = 0.5f;
        [Tooltip("消散箭插地角（度；箭身从水平飞行姿态绕尖摆到插地姿态——负=尖端朝下）")]
        [SerializeField, Range(-89f, 0f)] private float 箭落插地角 = -70f;
        [Tooltip("消散箭坠地时长（秒；尖自空中落至表面点+摆正到插地角）")]
        [SerializeField, Range(0.02f, 1f)] private float 箭落坠地时长 = 0.12f;

        // 配色统一走 BattlePalette 配置资产（原 _teamAColor/_teamBColor 场景序列化值
        // 与代码默认一致，迁移零损失——起单位显示色=归属玩家色〔HUD 注入解析器〕，
        // Palette 我方/敌方主色用于 HUD 未绑时的归属色兜底。）
        private static BattlePalette Palette => BattlePalette.Instance;

        /// <summary>最近收到的历史快照；不写回战场或 HUD 状态。</summary>
        public BattleSnapshot LatestSnapshot { get; private set; }
        public float PlaybackSpeed => _playbackSpeed;
        public BattleBoard Board => _board;

        /// <summary>战场相机（草簇探索态重建需相机朝向——与建盘同源；
        /// 序列化槽空时按 CameraContext 兜底，L272 同口径）</summary>
        public Camera ViewCamera => _viewCamera != null ? _viewCamera : CameraContext.Resolve();

        /// <summary>迷雾控制器（docs/active/44；模式 None 时 EnsureFog 不建件——
        /// BattleScreen.ConfigureFog 注入；消费方=HUD 瞄准/预判/预览过滤单出口）</summary>
        public BattleFog Fog => _fog;

        private BattleFog _fog;

        /// <summary>迷雾模式注入（BattleScreen 装配期调用，建盘前）：None=零开销直通（不建件）；
        /// 身份解析器惰性求值（session 在 ConfigureFog 之后才创建——lambda 捕获字段延后取值）</summary>
        public void ConfigureFog(BattleFogMode mode,
            System.Func<string> localPlayerIdResolver, System.Func<string, TeamType> teamOfResolver)
        {
            // 身份解析也供战斗语音和常驻阵营描边使用（迷雾关闭时也要保留）
            _localPlayerIdResolver = localPlayerIdResolver;
            _teamOfResolver = teamOfResolver;
            if (mode == BattleFogMode.None) { if (_fog != null) { Destroy(_fog); _fog = null; } return; }
            if (_fog == null)
            {
                var go = new GameObject("BattleFog");
                go.transform.SetParent(transform, false);
                _fog = go.AddComponent<BattleFog>();
            }
            _fog.Init(mode, _board, this, localPlayerIdResolver, teamOfResolver);
        }


        /// <summary>战斗结束事件（三轮审查 S10 轻量全灭软停；订阅方=HUD 胜负提示，
        /// 结算画面=B8）</summary>
        public event Action<BattleOverMessage> BattleOver;

        /// <summary>客户端派生相位变化（BattleSession 相位门面转发，HUD 订阅单源）</summary>
        public event Action<BattlePhase, int> ClientPhaseChanged;

        /// <summary>伤害命令事件（激斗值/战斗音乐消费；纯表现层，不进模拟/回放）：
        /// 参数=施伤单位、受击单位。段播放到 Damage 命令时触发。</summary>
        public event Action<string, string> DamageResolved;

        /// <summary>角色倒下命令事件（激斗值/战斗音乐消费；纯表现层，不进模拟/回放）：
        /// 参数=倒下单位。仅真实阵亡（非消散/淘汰移除）的 Death 命令触发（3 星及以上角色留尸口径）。</summary>
        public event Action<string> UnitFell;

        /// <summary>激斗值单位画像：主世界单位返回所属队伍与存活态（尸体仍可查队伍供交战判定）；
        /// 存活时 heat=协议核心 10 / 3~5★ 3 / 1~2★ 1。灵魂、非主世界或身份缺失返回 false。</summary>
        public bool TryGetUnitCombatHeatProfile(string unitId, out int heat, out TeamType team, out bool alive)
        {
            heat = 0;
            team = TeamType.A;
            alive = false;
            if (string.IsNullOrEmpty(unitId)) return false;
            if (!_views.TryGetValue(unitId, out var view) || view == null) return false;
            if (view.IsSoulView || view.DimensionView != BattleDimension.MainWorld) return false;
            team = view.OwnerTeam;
            alive = !view.IsCorpse;
            if (!alive) return true;
            if (!_unitNames.TryGetValue(unitId, out var unitName) || _unitConfig == null
                || !_unitConfig.TryGetUnitData(unitName, out var data)) return false;
            heat = IsProtocolCore(data) ? BattleCombatHeat.CoreCombatHeat : (data.starLevel >= 3 ? 3 : 1);
            return true;
        }

        /// <summary>倒下角色画像（激斗值：3 星及以上角色倒下 +10/5 秒判定）：
        /// 不要求存活（倒下瞬间视图可能已标尸体），灵魂/非主世界/身份缺失返回 false。</summary>
        public bool TryGetUnitFallHeatInfo(string unitId, out bool isHighStarCharacter, out TeamType team)
        {
            isHighStarCharacter = false;
            team = TeamType.A;
            if (string.IsNullOrEmpty(unitId)) return false;
            if (!_views.TryGetValue(unitId, out var view) || view == null) return false;
            if (view.IsSoulView || view.DimensionView != BattleDimension.MainWorld) return false;
            if (!_unitNames.TryGetValue(unitId, out var unitName) || _unitConfig == null
                || !_unitConfig.TryGetUnitData(unitName, out var data)) return false;
            team = view.OwnerTeam;
            isHighStarCharacter = data.unitType == UnitType.Character && data.starLevel >= 3;
            return true;
        }

        private static bool IsProtocolCore(UnitConfig.UnitData data)
            => data?.tags != null && Array.IndexOf(data.tags, UnitTag.Core) >= 0;

        /// <summary>客户端本地选择倒数归零（host 仍权威超时兜底；双端重复提交由 host 忽略）</summary>
        // 残留审计清理（docs/active/49 A4）：选择倒计时已随回合机退役，旧
        // ClientSelectTimerExpired 事件与本地倒数递减链一并删除（selectLimitSeconds 恒 0）。

        public BattlePhase ClientPhase => _clientPhase;
        public float ClientSelectRemainingSeconds => _clientSelectRemaining;

        /// <summary>布局编辑期冻结本地倒数（host 端=Flow.SelectTimerPaused 真暂停；客户端仅冻本地显示）</summary>
        public bool ClientPhasePaused { get; set; }

        private BattlePhase _clientPhase = BattlePhase.Idle;
        private int _clientSecond;

        /// <summary>本端已消费的逻辑 tick。</summary>
        public int CurrentTick => _tickSkillFlow?.CurrentTick ?? _clientSecond * BattleMetrics.TicksPerSecond;

        private float _clientSelectRemaining = -1f; // 即时制恒 -1（无选择倒计时；保留字段供 BattleSession 门面读取）

        /// <summary>消息流派生相位（客户端专用；**仅相位真变化**时广播+驱动两态立牌模型——
        /// 残留审计修复（docs/active/49 A3）：turnNumber 已是逻辑秒、每秒都变，把
        /// 「换回合」当相位切换，导致每秒全场立牌重排一次）</summary>
        private void DeriveClientPhase(BattlePhase phase, int turn, int selectLimitSeconds = -1)
        {
            _clientSecond = turn;

            if (phase == BattlePhase.Selecting)
                _clientSelectRemaining = selectLimitSeconds > 0 ? selectLimitSeconds : -1f;

            if (_clientPhase == phase) return;
            _clientPhase = phase;
            ClientPhaseChanged?.Invoke(phase, turn);
        }

        private Transform _viewRoot;
        private Transform _buildingEffectsRoot;
        private BattleDamageNumbers _damageNumbers;
        private BattleOverheadBars _overheadBars;
        private Quaternion _billboardRotation = Quaternion.identity;
        private readonly Dictionary<string, UnitView> _views = new Dictionary<string, UnitView>();

        /// <summary>厘米落点转换为特效坐标，水面含波峰余量。</summary>
        private Vector3 BoardCmToWorld(int xCm, int zCm)
            => _board.ContinuousCellToWorld(xCm / (float)CellMetrics.ChunkSizeCm, zCm / (float)CellMetrics.ChunkSizeCm);

        // 单位路径只换算平面坐标；落地高度由 UnitView 在实际绘制位置采样。
        private Vector3 UnitCmToWorld(float xCm, float zCm)
            => _board.FlatCellToWorld(xCm / CellMetrics.ChunkSizeCm, zCm / CellMetrics.ChunkSizeCm);

        /// <summary>HUD 注入血条填色解析器；单位建场时取一次，血条填充和立牌外纸边同源。
        /// 未注入时回落归属玩家色；底座独立使用归属玩家色。</summary>
        private Func<UnitView, Color> _hpBarColorOf;
        public void SetHpBarColorOf(Func<UnitView, Color> resolver) => _hpBarColorOf = resolver;

        /// <summary>单位立牌视图表（unitId → UnitView；HUD 点击拾取/选中描边消费）</summary>
        public IReadOnlyDictionary<string, UnitView> Views => _views;

        /// <summary>per-unit 专属弹射物登记（UnitData.专属弹射物/缩放/自转速度，「每位伙伴角色
        /// 单独定制弹射物，通用染色箭矢保留给眷属」）：CreateView 建场登记、ClearViews 清空；命中箭/
        /// 消散箭/箭雨落箭三路经 actorUnitId 查此表——命中=专属素材+白染（美术即最终色）、
        /// 未登记=通用 ArrowBolt+箭矢色板元素染色（眷属路径零回归）。
        /// spin（芭芭拉水弹批）=面内自转角速度（度/秒，0=不自转）</summary>
        private readonly Dictionary<string, (Sprite sprite, float scale, float spin)> _customProjectiles =
            new Dictionary<string, (Sprite, float, float)>();

        /// <summary>单位配置（DI 容器 [Bean] 缓存——ConfigManager 产出；审查 Y10 收口，Bind 时注入）</summary>
        [Autowired] private UnitConfig _unitConfig;
        // 残留审计 D1（docs/active/49）：TurnFlowController ——客户端相位恒走消息派生。
        [SerializeField] private Light _battleKey;
        private readonly BattleDaylight _daylight = new BattleDaylight();

        /// <summary>单位显示色解析器（「单位显示的颜色应当是玩家色，本游戏没有
        /// 队伍色，否则无法区分哪些单位是自己的，哪些是队友的」）：HUD Bind 注入 playerId→Color
        /// （BattlePlayerColors.Resolve=房间玩家色单源，roster 命中=房间选色、无 roster 回落两表口径
        /// ——同队队友与我天然异色〔房间开局门颜色冲突校验保证〕）；null=HUD 未绑兜底（旧队伍主色口径）。
        /// 消费=CreateView 立牌底座及血条「玩家色」模式（底座即判定的视觉语义不变）</summary>
        private Func<string, Color> _playerColorOf;

        /// <summary>注入单位显示色解析器（HUD Bind 调用——先于 BattleStart 建场）</summary>
        public void SetPlayerColorOf(Func<string, Color> resolver) => _playerColorOf = resolver;

        // #10：段播放 pacing 常量收口 BattleMetrics（Host/客户端契约单源——原为客户端内联字面量）
        private const float CommandStaggerSeconds = BattleMetrics.CommandStaggerSeconds;

        /// <summary>同段直击节拍配对状态（§107，单表化收口：原双表中
        /// _segmentLastDirectDamageDelay 恒为 beats 末项的镜像冗余，合一）。beats=该攻击者本段
        /// 各次 launchMs=0 直击的弹出延迟；consumed=吸血配对游标——**立即响应配对**（
        /// B 勘正「不要错峰」）：第 n 笔自疗随第 n 次直击同帧弹（MOBA 式——launchMs=0 的直击
        /// 按命令 stagger 旧节拍弹、Host 无从随命令携带，段内就近绑定；自疗 source==target 消费
        /// 本方直击拍）；游标耗尽回落末次节拍=同帧各弹（多笔伤害并成一条命令等场景）；
        /// 段首由 PlaySegmentCoroutine 清空防跨段污染；多目标同拍多伤时观感同步（0.12s 槽内）</summary>
        private sealed class DirectDamageBeats
        {
            public readonly List<float> beats = new List<float>();
            public int consumed;

            /// <summary>取下一拍：游标未尽=依次配对；耗尽=末次节拍（beats 空=fallback 调用方节拍）</summary>
            public float NextOrLast(float fallback)
                => consumed < beats.Count ? beats[consumed++]
                : (beats.Count > 0 ? beats[beats.Count - 1] : fallback);
        }

        /// <summary>段内吸血节拍配对表（actor → 直击节拍状态）</summary>
        private readonly Dictionary<string, DirectDamageBeats> _segmentDirectDamage = new Dictionary<string, DirectDamageBeats>();

        /// <summary>命令应用时刻（秒，含播放速率换算）——WYSIWYP 时间通道客户端单源
        /// （复审收口）：launchMs=0 返回 0=立即；Damage/Heal/Reaction/Energy/Mora/
        /// 投射物起飞各到点消费分支统一走此口，勿散抄公式（新增带时刻命令同走此口）</summary>
        private float LaunchDelayOf(BattleCommand command) => command.launchMs / 1000f / _playbackSpeed;

        public void UseBoard(BattleBoard board) => _board = board;

        public void Bind(RTSFlowController flow)
        {
            Wargame.Instance?.Context?.Inject(this); // [Autowired] UnitConfig（Y10）
            EnsureVoiceDirector(); // 配置就绪即建语音调度器（首个 Update 早于 Bind 时不建件，见其内注释）
            _tickSkillFlow = flow;
            if (_overheadBars != null) _overheadBars.Flow = flow;
            if (_viewRoot == null)
            {
                var rootGo = new GameObject("UnitViews");
                rootGo.transform.SetParent(transform, false);
                _viewRoot = rootGo.transform;
            }
        }

        private void OnDisable() => _daylight.Reset();

        private void OnDestroy()
        {
            _daylight.Reset();
            ClearTickSkillVisuals();
            ClearOutroCues();
            ClearUnitVideos();
            // 维度视角清理：相机可能跨对局存活（场景复用/沙盒重开等路径）——退出时
            // 把 mask 归位主世界视角（幂等重算同式）+还原底色，防脏值流入下一场（「只剩血条」根因的另一半）
            var cam = _viewCamera != null ? _viewCamera : CameraContext.Resolve();
            if (cam != null)
            {
                int mask = cam.cullingMask;
                foreach (BattleDimension dim in Enum.GetValues(typeof(BattleDimension)))
                {
                    int layer = LayerMask.NameToLayer(BattleViewFactory.DimensionLayerName(dim));
                    if (layer >= 0) mask &= ~(1 << layer);
                }
                int mainLayer = LayerMask.NameToLayer(BattleViewFactory.DimensionLayerName(BattleDimension.MainWorld));
                if (mainLayer >= 0) mask |= 1 << mainLayer;
                cam.cullingMask = mask;
            }
            if (_cameraBgSaved && cam != null)
            {
                cam.backgroundColor = _origCameraBg;
                _cameraBgSaved = false;
            }
        }

        // 残留审计 D5（docs/active/49）：SetPlaybackSpeed 无调用方（回放倍率语义随回合机退役），
        //；_playbackSpeed 字段保留=表现层倍率恒 1（伤害数字/弹道时长换算同源）。

        /// <summary>战斗语音调度器（懒建：依赖视图表与身份解析器，建场后才可用；幂等）</summary>
        private void EnsureVoiceDirector()
        {
            if (_voiceDirector != null) return;
            // 配置未注入前（Bind 之前的第一帧 Update）不得建件：构造时把 _unitConfig 固化进闭包，
            // 若此刻为 null，整局所有语音都会在 Request 首行被静默丢弃（首测「完全没声音」根因）
            if (_unitConfig == null) return;
            _voiceDirector = new BattleVoiceDirector(
                战斗语音参数, _unitConfig,
                id => _unitNames.TryGetValue(id, out var n) ? (UnitName?)n : null,
                id => _views.TryGetValue(id, out var v) && v != null ? (Vector3?)v.transform.position : null,
                RelationOfVoiceSubject,
                () => ViewCamera);
        }

        /// <summary>语音主体关系：0=本机玩家 1=同队队友 2=敌方——决定同窗抢话与通道占用的权重</summary>
        private int RelationOfVoiceSubject(string unitId)
        {
            if (!_views.TryGetValue(unitId, out var view) || view == null) return 0;
            string me = _localPlayerIdResolver != null ? _localPlayerIdResolver() : null;
            if (string.IsNullOrEmpty(me)) return 0;
            if (view.OwnerPlayerId == me) return 0;
            if (_teamOfResolver != null && _teamOfResolver(view.OwnerPlayerId) == _teamOfResolver(me)) return 1;
            return 2;
        }

        private void Update()
        {
            UpdateTickSkillVisuals();
            // 战斗语音调度（表现层，不进命令流）：合并窗口到期后按分数决定播谁的一句
            EnsureVoiceDirector();
            _voiceDirector?.Tick();

            // 立牌面向战场相机（固定斜俯视，逐帧保持即可；相机不动时开销可忽略）
            _billboardRotation = BattleViewFactory.StandeeFacing(ViewCamera);

            float? constructionTick = _tickSkillFlow?.PresentationTick + 1f;
            if (LatestSnapshot != null)
            {
                // 只在已同步的秒拍内补间；暂停、终局及网络等待不走墙钟。
                float minutes = BattleDaylight.MinutesAtSecond(LatestSnapshot.turnNumber);
                if (_tickSkillFlow != null && _tickSkillFlow.Phase != BattlePhase.Idle)
                {
                    int tick = _tickSkillFlow.CurrentTick;
                    float fraction = (tick % BattleMetrics.TicksPerSecond)
                        + Mathf.Clamp01(constructionTick.GetValueOrDefault() - tick);
                    minutes = _tickSkillFlow.BattleTimeMinutes
                        + fraction / BattleMetrics.TicksPerSecond * BattleMetrics.BattleClockMinutesPerSecond;
                }
                _daylight.Apply(minutes, _battleKey);
            }
            // 地脉滤镜灵雾漂移（决策九十一）：滤镜激活（alpha>0）才驱动——锚点慢正弦漂+透明度呼吸
            if (_leyLineFilterGroup != null && _leyLineFilterGroup.alpha > 0.01f)
                AnimateLeyLineWisps();
        }

        private int _shownSurfaceRevision;

        private void LateUpdate()
        {
            RefreshConfirmedPresentation();
            RefreshUnitGrounding();
            UpdateMovementVisuals();
            _fog?.RefreshUnitVisibility();
            UpdateOutroCues();
            UpdateArrowRain(); // 同拍地形与伤害命令已处理，再播放落箭反馈。
        }

        private void RefreshUnitGrounding()
        {
            if (_board == null || _shownSurfaceRevision == _board.SurfaceRevision) return;
            _shownSurfaceRevision = _board.SurfaceRevision;
            foreach (var view in _views.Values)
            {
                if (view == null) continue;
                // 静止立牌与建筑不等下一次收到坐标快照，只贴合新显示面，不挪 XZ。
                view.ApplyPosition(view.FormationAnchor);
            }
        }

        // ==================== 地脉维度视角（决策九十一）：切换 + 阴间滤镜 ====================

        /// <summary>当前维度视角（主世界默认；地脉=HUD 维度钮切换——纯客户端观察视角，
        /// 战斗逻辑/协议/Host 零感知；LAN 各端独立切换互不同步）</summary>
        public BattleDimension CurrentDimension => _currentDimension;
        private BattleDimension _currentDimension = BattleDimension.MainWorld;

        /// <summary>维度切换事件（BattleHud 消费：瞄准取消/技能键自动回主世界等交互联动）</summary>
        public event System.Action<BattleDimension> OnDimensionChanged;

        private Canvas _leyLineFilterCanvas;      // 阴间滤镜层（懒建；sorting 37——盖场景/立牌、让位头顶条 38/伤害数字 39/HUD 40）
        private CanvasGroup _leyLineFilterGroup;  // 滤镜整体透明度（切换过渡驱动）
        private readonly List<RectTransform> _leyLineWisps = new List<RectTransform>();
        private readonly List<Vector2> _leyLineWispBases = new List<Vector2>();
        private readonly List<float> _leyLineWispPhases = new List<float>();
        private Color _origCameraBg;              // 切地脉前相机底色（切回还原）
        private bool _cameraBgSaved;
        private Coroutine _filterFadeCo;

        /// <summary>切换维度视角（HUD 维度钮驱动）：主世界↔地脉循环（未来霜月等新维度=追加
        /// 枚举值后循环自然扩展）。切地脉=滤镜淡入+主世界单位渲染件隐藏+灵魂现身+雾面让位
        /// （灵界透视）+相机底色换阴间深蓝；切回反向。交互联动（瞄准取消）由 HUD 侧在调用前处理</summary>
        public void ToggleDimensionView()
        {
            SetDimensionView(_currentDimension == BattleDimension.MainWorld
                ? BattleDimension.LeyLine : BattleDimension.MainWorld);
        }

        /// <summary>维度滤镜档案：每维度一套滤镜/相机表现——主世界=无滤镜
        /// （档案槽占位不消费）；加新维度=枚举值+档案表加一行</summary>
        [Serializable]
        public class DimensionViewProfile
        {
            [Tooltip("滤镜顶色（该维度全屏渐变上端）")]
            public Color 滤镜顶色 = new Color(0.05f, 0.10f, 0.20f, 0.28f);
            [Tooltip("滤镜底色（全屏渐变下端——下坠感更浓）")]
            public Color 滤镜底色 = new Color(0.02f, 0.14f, 0.22f, 0.50f);
            [Tooltip("滤镜暗角强度（屏幕四缘压暗）")]
            [Range(0f, 1f)] public float 滤镜暗角强度 = 0.55f;
            [Tooltip("切入该维度的滤镜过渡时长（秒）")]
            [Range(0.05f, 1f)] public float 过渡秒 = 0.28f;
            [Tooltip("该维度相机底色（背景换色；切回主世界自动还原）")]
            public Color 相机底色 = new Color(0.015f, 0.03f, 0.06f);
            [Tooltip("灵雾漂片数量（0=无灵雾；prefab 现烘 3 节点——扩量需同步 prefab 加节点）")]
            [Min(0)] public int 灵雾数量 = 3;
        }

        /// <summary>维度档案查询（越界/空槽=null=无滤镜；主世界恒 null——语义由枚举位决定，
        /// 序列化空槽 round-trip 变默认实例也不影响消费）</summary>
        private DimensionViewProfile ProfileOf(BattleDimension dimension)
        {
            if (dimension == BattleDimension.MainWorld) return null;
            int i = (int)dimension;
            if (i >= 0 && i < 维度滤镜档案.Count && 维度滤镜档案[i] != null) return 维度滤镜档案[i];
            return null;
        }

        public void SetDimensionView(BattleDimension dimension)
        {
            if (dimension == _currentDimension) return;
            var previous = _currentDimension;
            _currentDimension = dimension;
            // 单位可见性=维度匹配（泛化：DimensionView 替代 IsSoulView 二元判）
            foreach (var kv in _views)
            {
                var view = kv.Value;
                if (view == null) continue;
                view.SetDimensionVisible(view.DimensionView == dimension);
            }
            _board?.SetFogOverlayVisible(dimension == BattleDimension.MainWorld); // 灵界透视：非主世界视角雾面让位
            _board?.SetDimensionTerrain(dimension); // 地脉地形=开局快照（不同步主世界演化）
            EnsureOverheadBars().SetDimensionVisible(dimension); // 头顶条=Overlay 画布不吃相机 culling——逐条目门控
            ApplyDimensionFilter(dimension, previous);
            GICLog.Info($"[BattlePlayer] 维度视角切换 → {dimension}");
            OnDimensionChanged?.Invoke(dimension);
        }

        /// <summary>滤镜+相机落地（/ 泛化：档案驱动+相机 mask 查表——切入某维度=**从当前 mask
        /// 幂等重算**：剥掉全部维度层再点亮当前维度层；：原「一次性捕获基值」在相机跨
        /// 对局存活时把上一场遗留的脏 mask 当原始值锁死（bit 永久丢失=「切回主世界只剩血条」根因），
        /// 重算式天然自愈历史脏值；fade 时长=离开维度的过渡秒，回主世界回落 0.28 默认）</summary>
        private void ApplyDimensionFilter(BattleDimension dimension, BattleDimension previous)
        {
            var profile = ProfileOf(dimension);
            bool filterOn = profile != null;
            if (filterOn) EnsureDimensionFilter(profile);
            var cam = ViewCamera;
            // 维度渲染层隔离（泄漏修复 A）：箭矢/瞄准贴片等世界特效由工厂统一挂
            // BattleMain 层、灵魂树挂 BattleLeyLine——此处单开关管全部 3D 渲染件（根治「切地脉见
            // 主世界箭矢」）；Overlay 画布（头顶条/伤害数字）不经相机——由 SetDimensionVisible/
            // 弹出点门控分别管。加新维度=枚举+层注册即自动纳入循环（查表）
            if (cam != null)
            {
                // 幂等重算：从**当前** mask 剥掉全部维度层再点亮当前维度层——无捕获
                // 基值、无还原依赖，相机携带任何历史脏值（跨对局未还原/异地切换残留）都一并自愈
                int mask = cam.cullingMask;
                foreach (BattleDimension dim in Enum.GetValues(typeof(BattleDimension)))
                {
                    int layer = LayerMask.NameToLayer(BattleViewFactory.DimensionLayerName(dim));
                    if (layer >= 0) mask &= ~(1 << layer);
                }
                int curLayer = LayerMask.NameToLayer(BattleViewFactory.DimensionLayerName(dimension));
                if (curLayer >= 0) mask |= 1 << curLayer;
                cam.cullingMask = mask;
            }
            if (filterOn)
            {
                if (cam != null)
                {
                    if (!_cameraBgSaved) { _origCameraBg = cam.backgroundColor; _cameraBgSaved = true; }
                    cam.backgroundColor = profile.相机底色;
                }
            }
            else if (_cameraBgSaved)
            {
                if (cam != null) cam.backgroundColor = _origCameraBg;
                _cameraBgSaved = false;
            }
            if (_leyLineFilterGroup == null) return;
            if (_filterFadeCo != null) StopCoroutine(_filterFadeCo);
            var fadeDuration = ProfileOf(previous)?.过渡秒 ?? 0.28f;
            _filterFadeCo = StartCoroutine(FadeLeyLineFilterCoroutine(filterOn ? 1f : 0f, fadeDuration));
        }

        private IEnumerator FadeLeyLineFilterCoroutine(float targetAlpha, float duration)
        {
            float from = _leyLineFilterGroup.alpha;
            if (Mathf.Approximately(from, targetAlpha)) { _leyLineFilterGroup.alpha = targetAlpha; yield break; }
            float t = 0f;
            while (t < 1f)
            {
                t += Time.unscaledDeltaTime / Mathf.Max(0.01f, duration);
                _leyLineFilterGroup.alpha = Mathf.Lerp(from, targetAlpha, t);
                yield return null;
            }
            _leyLineFilterGroup.alpha = targetAlpha;
        }

        /// <summary>维度滤镜层懒建（首次切入带档案的维度）：全屏双色渐变+暗角+灵雾漂片。
        /// 纯视觉层——无 GraphicRaycaster（勿补，BattleOverheadBars 同纪律）、blocksRaycasts 恒关；
        /// 挂 BattlePlayer 子级随场同亡。结构真源=LeyLineFilterCanvas.prefab（①b）；
        /// 色/暗角/灵雾数按维度档案绑定</summary>
        private void EnsureDimensionFilter(DimensionViewProfile profile)
        {
            if (_leyLineFilterCanvas != null) return;
            var prefab = Resources.Load<GameObject>("Prefabs/Battle/LeyLineFilterCanvas");
            if (prefab == null)
            {
                GICLog.Warn("[BattlePlayer] LeyLineFilterCanvas.prefab 缺失（Assets/Resources/Prefabs/Battle/）——维度滤镜不可用");
                return;
            }
            var go = Instantiate(prefab, transform, false); // 随 BattlePlayer 同亡（Overlay 画布渲染与层级无关）
            _leyLineFilterCanvas = go.GetComponent<Canvas>();
            _leyLineFilterCanvas.sortingOrder = BattleMetrics.DamageNumbersCanvasOrder - 2; // 37：盖场景、让位头顶条/数字/HUD（Metrics 单源覆写防 prefab 漂移）
            _leyLineFilterGroup = go.GetComponent<CanvasGroup>();
            var root = (RectTransform)go.transform;

            // 双色垂直渐变：同一 alpha 渐变 sprite（白 RGB、alpha 顶 0→底 1）——顶片 y 翻转承顶色（翻转已烘焙 prefab）
            var gradient = BattleViewFactory.LeyLineGradientSprite();
            BindFilterImage(root, "TintTop", gradient, profile.滤镜顶色);
            BindFilterImage(root, "TintBottom", gradient, profile.滤镜底色);
            // 暗角（径向：中心透明→四缘实）——深蓝黑压暗四缘
            BindFilterImage(root, "Vignette", BattleViewFactory.LeyLineVignetteSprite(),
                new Color(0f, 0.02f, 0.05f, profile.滤镜暗角强度));
            // 灵雾漂片（软圆 sprite=灵魂光晕同源纹理；慢漂+呼吸由 AnimateLeyLineWisps 驱动；
            // 尺寸/基准位随屏幕分辨率——运行时绑定；数量按档案〔prefab 现烘 3 节点，扩量同步 prefab〕）
            int wispCount = Mathf.Max(0, profile.灵雾数量);
            for (int i = 0; i < wispCount; i++)
            {
                var wispRect = root.Find($"LeyLineWisp{i}") as RectTransform;
                if (wispRect == null) continue;
                float size = Screen.height * (0.20f + i * 0.06f);
                wispRect.sizeDelta = new Vector2(size, size);
                var wispColor = Palette.灵魂蓝;
                wispColor.a = 0.06f + i * 0.03f;
                var img = wispRect.GetComponent<Image>();
                img.sprite = BattleViewFactory.SoulGlowSprite();
                img.color = wispColor;
                img.raycastTarget = false;
                // 基准位散开（屏宽 1/4 间隔），初始随机相位错开
                _leyLineWisps.Add(wispRect);
                _leyLineWispBases.Add(new Vector2(
                    (i - 1) * Screen.width * 0.22f, (i - 1) * Screen.height * 0.13f));
                _leyLineWispPhases.Add(UnityEngine.Random.Range(0f, Mathf.PI * 2f));
            }
        }

        /// <summary>prefab 贴图件绑定（节点/锚点/翻转=prefab 契约；本方法只绑 sprite/色/射线——程序生成
        /// sprite 无法序列化进 prefab，运行时绑定属合法接线）</summary>
        private static void BindFilterImage(RectTransform root, string name, Sprite sprite, Color color)
        {
            var rect = root.Find(name) as RectTransform;
            if (rect == null) return;
            var image = rect.GetComponent<Image>();
            if (image == null) return;
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
        }

        /// <summary>灵雾漂移（Update 驱动，滤镜激活时）：锚点慢正弦漂 + 透明度呼吸（unscaled——
        /// 暂停时滤镜仍活，纯观感同命座满命渐变先例）</summary>
        private void AnimateLeyLineWisps()
        {
            float t = Time.unscaledTime;
            for (int i = 0; i < _leyLineWisps.Count; i++)
            {
                var wisp = _leyLineWisps[i];
                if (wisp == null) continue;
                float phase = _leyLineWispPhases[i];
                float x = Mathf.Sin(t * (0.05f + i * 0.021f) + phase) * Screen.width * 0.06f;
                float y = Mathf.Sin(t * (0.03f + i * 0.017f) + phase * 1.7f) * Screen.height * 0.05f;
                wisp.anchoredPosition = _leyLineWispBases[i] + new Vector2(x, y);
                var img = wisp.GetComponent<Image>();
                if (img != null)
                {
                    var c = img.color;
                    c.a = (0.06f + i * 0.03f) * (0.7f + 0.3f * Mathf.Sin(t * (0.11f + i * 0.05f) + phase)); // 呼吸
                    img.color = c;
                }
            }
        }

        /// <summary>灵魂衰减数字（决策九十一）：灵魂蓝 N（伤害不带负号先例）——血条同步下降的
        /// 衰减读数；仅灵魂在地脉视角可见时弹（主世界视角灵魂隐藏不弹）</summary>
        private void SpawnSoulDecayNumber(UnitView view, int delta)
        {
            if (view == null || delta >= 0) return;
            int value = Mathf.Abs(delta);
            var randomOffset = new Vector3(
                UnityEngine.Random.Range(-0.42f, 0.42f), UnityEngine.Random.Range(0.3f, 0.65f),
                UnityEngine.Random.Range(-0.15f, 0.15f));
            EnsureDamageNumbers().Spawn(view.transform.position + randomOffset, value.ToString(),
                Palette.灵魂蓝, value, _playbackSpeed,
                groupKey: $"soul|{view.UnitId}");
        }

        /// <summary>采集数字（docs/47 资源点批）：资源点格上弹「+N」摩拉金飘字——锚=资源点世界位
        ///（摩拉从堆里出来，比锚在采集者身上直观）；采集者归属玩家与采集路径（站立/途经）不区分
        /// 弹字（同堆双路径弹同款）。抬升 0.55=堆顶之上（堆叠 55° 平面化后堆顶
        /// ≈表面+0.42，旧 0.35 会扎进顶件）</summary>
        private void SpawnMoraHarvestNumber(BattleCell cell, int moraGain)
        {
            if (_board == null || moraGain <= 0) return;
            var palette = Palette != null ? Palette : BattlePalette.Instance;
            if (palette == null) return;
            var pos = _board.CellToWorld(cell) + new Vector3(0f, 0.55f, 0f);
            EnsureDamageNumbers().Spawn(pos, $"+{moraGain}", palette.采集摩拉色, moraGain, _playbackSpeed,
                groupKey: $"mora|{cell.x},{cell.y}", plusSign: true);
        }

        // ==================== 消息处理（客户端侧） ====================

        public void OnBattleStart(BattleStartMessage message)
        {
            if (_board == null)
            {
                GICLog.Error("[BattlePlayer] 未绑定 BattleBoard，无法建盘");
                return;
            }

            var camera = ViewCamera;
            camera?.GetComponent<BattleCameraController>()?.FrameBoard(message.map.width, message.map.height);
            _billboardRotation = BattleViewFactory.StandeeFacing(camera);
            _board.UseStandeeOrientation(_billboardRotation, 立牌后倾角);
            ClearViews();
            _board.Build(message.map.Clone(), Simulation?.ResourceNodes ?? message.initialSnapshot.resourceNodes);
            if (_fog == null) _board.BuildGrassDecor(camera); // 有雾时直接按首个探索集建植被。
            if (Debug.isDebugBuild) _videoStartupMetrics = new VideoStartupMetrics();

            int initialTick = message.initialSnapshot.turnNumber * BattleMetrics.TicksPerSecond;
            _daylight.Apply(BattleDaylight.MinutesAtSecond(message.initialSnapshot.turnNumber), _battleKey);
            foreach (var state in message.initialSnapshot.units)
                CreateView(state, snapshotTick: initialTick);

            LatestSnapshot = message.initialSnapshot;
            _clientPhase = BattlePhase.Idle;
            _clientSecond = message.initialSnapshot.turnNumber;
            _fog?.OnBattleBuilt();
            _worldReady = true;
            RefreshConfirmedPresentation();
            GICLog.Info($"[BattlePlayer] 建盘完成：{_views.Count} 个单位立牌");
        }

        public void OnSnapshot(SnapshotMessage message)
        {
            var snapshot = message?.snapshot;
            if (snapshot == null || _clientPhase == BattlePhase.Finished
                || (LatestSnapshot != null && snapshot.turnNumber < LatestSnapshot.turnNumber)) return;
            LatestSnapshot = snapshot;
            DeriveClientPhase(BattlePhase.Selecting, snapshot.turnNumber, message.selectLimitSeconds);
        }

        public void OnSegment(SegmentMessage message)
        {
            var segment = message?.segment;
            if (segment == null || _clientPhase == BattlePhase.Finished) return;
            ObserveConfirmedSegment(segment);
            StartCoroutine(PlaySegmentCoroutine(segment));
        }

        /// <summary>战斗结束：发布胜负或平局，清理仍在途的技能表现。</summary>
        public void OnBattleOver(BattleOverMessage message)
        {
            GICLog.Info(message.IsDraw ? "[BattlePlayer] 战斗结束：平局"
                : $"[BattlePlayer] 战斗结束：胜方队伍 {(TeamType)message.winnerTeam}");
            ClearTickSkillVisuals();
            ClearOutroCues();
            DeriveClientPhase(BattlePhase.Finished, _clientSecond); // 终局相位派生（唯一非 Selecting 相位）
            BattleOver?.Invoke(message);
        }

        // ==================== 片播放 ====================

        // 投射物/移动速度常量统一走 BattleMetrics（B5 连续判定：Host 判定与客户端播放同源，
        // "所见即所得"=双方按同一速度常量推进时间轴）。 cm 化：Host 常量=800cm/s——客户端
        // 世界单位/秒=cm÷100=8，数值与旧 8f 完全一致（1 格=1 世界单位=100cm）
        private const float ProjectileSpeed =
            BattleMetrics.ProjectileSpeedCmPerSecond / (float)CellMetrics.CellSizeCm;

        /// <summary>在途有意义行动计数（「跳过空等：只要这期间已经没有任何正在进行的
        /// 行动，包括箭矢飞行等，必须已经没有任何意义了才可跳过空等」——攻速片片头空等跳过
        /// WaitSliceDelaySkippingDeadAir 的探测源）：计数=行动类演出段未结算数量——投射物飞行
        /// （命中/消散）、箭雨单箭下落（含散布延迟，fire-and-forget=**唯一跨片在途源**——片 ack
        /// 不等它）、移动行走；结算反馈类（伤害数字飘字/元能跳变/闪色恢复/落箭插土滞留淡出）不计数
        /// （已结算信息属装饰尾巴）。片 ack 门控保证 gate 型演出在下一片到达前必然演完，故计数实际
        /// 只拦 fire-and-forget 段——gate 型行动段同样计数属防线冗余（防未来 fire-and-forget 化回归
        /// 静默破约）；旧回放新增 fire-and-forget 行动类 cue 必须同步计数。</summary>
        private int _meaningfulActionInFlight;

        /// <summary>
        /// 直线投射物：箭矢从发射格飞至**命中点**（Host 接触判定千分定点下发，docs/22 §11——
        /// 移动中目标命中点=中途接触位置，所见即所得），到达后接伤害表现。
        /// B4 的"飞向目标当前位置"近似；无命中点数据时兜底旧行为。
        /// </summary>
        private IEnumerator PlayProjectileThenDamageCoroutine(UnitView target, BattleCommand command, float stagger)
        {
            _meaningfulActionInFlight++; // 在途有意义行动：投射物飞行（发射延迟+飞行+落地弹字）——空等跳过探测源
            try
            {
                if (stagger > 0f)
                    yield return new WaitForSeconds(stagger);

                // 时轮（B-S1）：发射时刻延迟（Host 时轮资产下发，勿推算——前摇=箭矢延迟起飞）
                if (command.launchMs > 0)
                    yield return new WaitForSeconds(LaunchDelayOf(command));

                // 箭矢全程贴立牌面飞（十轮定案「箭和立牌同一平面」）：起点=施放者立牌面内
                // 弓位点（ProjectileOriginWorld——箭高=**面内语义**〔tiltGroup 局部 y〕，预览贴弓直读）；
                // 终点 z 同加立牌面前伸量——两端同面同深：东西向全程等深=屏幕水平直线，且与一切同俯仰
                // 立牌共面（目标立牌面同深≈到点贴上目标身）。历史：八轮「格心 xz+屏幕解算 y」箭在立牌面
                // 前 ~0.5 格飞=「不在一个平面上」报障根因；六报前「面内起点+格心终点」两端深度差=屏幕
                // 斜线——教训=两端必须同面同深，勿混合
                float arrowFacial = command.arrowHeightY > 0 ? command.arrowHeightY / 1000f : BattleMetrics.ArrowFlightHeight;
                Vector3 from = _board.CellToWorld(command.cell);
                float planeDepth = 0f; // 立牌面前伸量（55° 后仰：面上点随高度前移 sin55°×面内高）
                if (_views.TryGetValue(command.actorUnitId, out var casterView) && casterView != null)
                {
                    Vector3 cellCenter = from;
                    from = casterView.ProjectileOriginWorld(arrowFacial);
                    planeDepth = from.z - cellCenter.z;
                }
                Vector3 to = command.hitX != 0 || command.hitY != 0
                    ? _board.ContinuousCellToWorld(command.hitX / 1000f, command.hitY / 1000f)
                    : target != null ? target.transform.position : _board.CellToWorld(command.cell); // 兜底：无定点数据时飞向目标；目标在飞行窗口内被拆件回落命中格（守卫族）
                to.y = from.y; // 与发射点同高=水平直线（飞行段世界系正常视差）
                to.z += planeDepth; // 全程保持发射面深度=贴面飞行（东西向与一切立牌共面）

                // 元素色动态染色（方案 A；起走箭矢色板单源）：命中箭取 Damage 命令自带伤害元素（metadata）——与结算同源；
                // 施法者配了专属弹射物时 CreateProjectileVisual 内改走专属素材+白染（per-unit 定制）
                var arrowGo = CreateProjectileVisual(from, to, ResolveArrowTint(command.metadata), command.actorUnitId);

                float distance = Vector3.Distance(from, to);
                float duration = distance > 0f ? distance / (ProjectileSpeed * _playbackSpeed) : 0f;
                yield return BattleViewTween.Over(duration, t => arrowGo.transform.position = Vector3.Lerp(from, to, t));

                ReleaseProjectileVisual(arrowGo);
                yield return PlayDamageCoroutine(target, -command.value, 0f, false, command.reactionKind,
                    command.metadata, isCrit: command.crit == 1, actorUnitId: command.actorUnitId,
                    blocked: command.blocked == 1, impactDirection: to - from);
            }
            finally
            {
                _meaningfulActionInFlight--;
            }
        }

        /// <summary>
        /// 投射物消散（Effect 命令·EffectKindProjectileVanish）：无接触命中（虚空截断或 24 格上限，
        /// docs/05 §5.3）——从发射格飞至消散点（千分定点）后消失；无定点时按方向飞 value 格兜底
        /// </summary>
        private IEnumerator PlayProjectileVanishCoroutine(BattleCommand command, float stagger)
        {
            _meaningfulActionInFlight++; // 在途有意义行动：投射物飞行（发射延迟+飞行至消散）——空等跳过探测源
            try
            {
                if (stagger > 0f)
                    yield return new WaitForSeconds(stagger);

                // 时轮（B-S1）：发射时刻延迟（与命中侧投射物同源对齐）
                if (command.launchMs > 0)
                    yield return new WaitForSeconds(LaunchDelayOf(command));

                // 箭矢视觉高度（与命中侧同源）：命令千分携带（**面内语义**=tiltGroup 局部 y）；
                // 起点=施放者立牌面内弓位点+全程保持面深（十轮定案「箭和立牌同一平面」，详见命中侧注释）
                float vanishArrowFacial = command.arrowHeightY > 0 ? command.arrowHeightY / 1000f : BattleMetrics.ArrowFlightHeight;
                Vector3 from = _board.CellToWorld(command.cell);
                float vanishPlaneDepth = 0f;
                if (_views.TryGetValue(command.actorUnitId, out var vanishView))
                {
                    Vector3 vanishCellCenter = from;
                    from = vanishView.ProjectileOriginWorld(vanishArrowFacial);
                    vanishPlaneDepth = from.z - vanishCellCenter.z;
                }
                Vector3 to;
                if (command.hitX != 0 || command.hitY != 0)
                {
                    to = _board.ContinuousCellToWorld(command.hitX / 1000f, command.hitY / 1000f);
                }
                else
                {
                    // cm 兼容：value=厘米（2400）——÷100 回格；正常路径恒有 hitX/hitY 定点，本兜底不可达
                    var delta = SkillHitResolver.DirectionToDelta((Direction2D)command.direction);
                    int valueCells = command.value / CellMetrics.CellSizeCm;
                    to = _board.CellToWorld(new BattleCell(command.cell.x + delta.x * valueCells,
                        command.cell.y + delta.y * valueCells));
                }
                to.y = from.y; // 与发射点同高=水平直线
                to.z += vanishPlaneDepth; // 消散端保持发射面深度（无目标立牌可贴，东西向全程同面）

                // 元素色=消散命令随带投射物元素（reactionKind，Host 与命中 Damage.metadata 同口径回填——
                // 丘丘人借霜袭时消散箭同为冰色，非施法者物理灰；起走箭矢色板单源；
                // 施法者配了专属弹射物时 CreateProjectileVisual 内改走专属素材+白染）
                var arrowGo = CreateProjectileVisual(from, to, ResolveArrowTint(command.reactionKind), command.actorUnitId);

                float distance = Vector3.Distance(from, to);
                float duration = distance > 0f ? distance / (ProjectileSpeed * _playbackSpeed) : 0f;
                yield return BattleViewTween.Over(duration, t => arrowGo.transform.position = Vector3.Lerp(from, to, t));

                // 落地表现（决策七十六「箭矢落在水面上应当表现为沉入水下，落在其它表面上插入地面
                // 尾部弹性摇晃」）：消散箭不凭空消失——fire-and-forget（落地=已结算装饰尾巴，
                // 不阻下一片空等跳过，雨箭同口径）
                StartCoroutine(PlayVanishArrowLandingCoroutine(arrowGo, command));
            }
            finally
            {
                _meaningfulActionInFlight--;
            }
        }

        /// <summary>消散箭落地表现（决策七十六）：落点格水面/沼泽=保持水平姿态坠至水面→沉入水下
        /// （下潜+淡出）；实面（地面/薄冰）=尖自空中落至表面+绕尖摆到插地角+沿轴压入+尾部弹性摇晃
        /// +滞留淡出（参数与箭雨落地同族）；虚空边缘无表面=无落地直接消失（旧行为）。
        /// 落点格=千分定点向下取整（连续格心系 c+0.5）；无定点方向兜底路径按 cell+方向×value 算终点格</summary>
        private IEnumerator PlayVanishArrowLandingCoroutine(GameObject arrowGo, BattleCommand command)
        {
            if (arrowGo == null) yield break;
            int x, z;
            if (command.hitX != 0 || command.hitY != 0)
            {
                x = BattleMapData.FloorDiv(command.hitX, 10);
                z = BattleMapData.FloorDiv(command.hitY, 10);
            }
            else
            {
                // cm 兼容：value=厘米 ÷100 回格（同 PlayProjectileVanishCoroutine 兜底口径）
                var delta = SkillHitResolver.DirectionToDelta((Direction2D)command.direction);
                int valueCells = command.value / CellMetrics.CellSizeCm;
                var cell = new BattleCell(command.cell.x + delta.x * valueCells,
                    command.cell.y + delta.y * valueCells);
                x = cell.CenterXCm;
                z = cell.CenterYCm;
            }
            var tile = _board?.Map?.GetTerrainAtCm(x, z) ?? TileType.None;
            if (tile == TileType.None)
            {
                ReleaseProjectileVisual(arrowGo); // 虚空边缘（无表面）：无落地——回池（现状消失同观感）
                yield break;
            }

            var surfaceY = _board.GetVisualSurfaceHeightAtCm(x, z);
            var renderer = arrowGo.GetComponent<SpriteRenderer>();
            float halfLen = renderer != null ? renderer.bounds.size.x * 0.5f : 0f;
            var baseRot = arrowGo.transform.rotation;

            if (tile == TileType.Water || tile == TileType.Swamp)
            {
                // 落水：坠至水面（保持水平姿态）→沉入水下+淡出（「沉入水下」，无插土无摇晃）
                var dropFrom = arrowGo.transform.position;
                var dropTo = new Vector3(dropFrom.x, surfaceY, dropFrom.z);
                yield return BattleViewTween.Over(箭落坠地时长 / _playbackSpeed, t =>
                {
                    if (arrowGo != null) arrowGo.transform.position = Vector3.Lerp(dropFrom, dropTo, t);
                });
                var sinkColor = renderer != null ? renderer.color : Color.white;
                var sinkFrom = dropTo;
                yield return BattleViewTween.Over(箭落沉水时长 / _playbackSpeed, t =>
                {
                    if (arrowGo != null)
                        arrowGo.transform.position = sinkFrom + new Vector3(0f, -箭落沉水深度 * t, 0f);
                    if (renderer != null) { var c = sinkColor; c.a = sinkColor.a * (1f - t); renderer.color = c; }
                });
                if (arrowGo != null) ReleaseProjectileVisual(arrowGo);
                yield break;
            }

            // 实面（地面/薄冰）：尖自空中落至表面+绕尖摆到插地角（绕移动尖旋转=坠地+摆正一段完成）
            var tipArrival = arrowGo.transform.position + arrowGo.transform.right * halfLen;
            var tipGround = new Vector3(tipArrival.x, surfaceY + 0.02f, tipArrival.z);
            var plantRot = baseRot * Quaternion.Euler(0f, 0f, 箭落插地角);
            yield return BattleViewTween.Over(箭落坠地时长 / _playbackSpeed, t =>
            {
                if (arrowGo == null) return;
                arrowGo.transform.rotation = Quaternion.Slerp(baseRot, plantRot, t);
                var tip = Vector3.Lerp(tipArrival, tipGround, t);
                arrowGo.transform.position = tip - arrowGo.transform.right * halfLen; // 绕尖旋转的位姿补偿
            });
            if (arrowGo == null) yield break;
            var plantPos = arrowGo.transform.position;
            var plantRotFinal = arrowGo.transform.rotation;

            // 沿轴压入（箭雨插土同语言：尖入表面、尾翘起）
            if (箭雨入土深度 > 0f)
            {
                var stuckTo = plantPos + plantRotFinal * Vector3.right * 箭雨入土深度;
                var stuckFrom = plantPos;
                yield return BattleViewTween.Over(箭雨入土时长 / _playbackSpeed, t =>
                {
                    if (arrowGo != null) arrowGo.transform.position = Vector3.Lerp(stuckFrom, stuckTo, t);
                });
            }

            // 尾部弹性摇晃（绕埋入尖屏幕面内正弦衰减）
            yield return PlayArrowTailWobbleCoroutine(arrowGo, plantRotFinal * Vector3.forward);

            // 滞留+淡出（箭雨落地参数同族：「插地箭摇晃衰减后滞留 3 秒淡出」）
            if (箭雨落地滞留 > 0f)
                yield return new WaitForSeconds(箭雨落地滞留 / _playbackSpeed);
            if (renderer != null && 箭雨落地淡出 > 0f)
            {
                var color = renderer.color;
                yield return BattleViewTween.Over(箭雨落地淡出 / _playbackSpeed, t =>
                {
                    if (renderer != null) { var c = color; c.a = color.a * (1f - t); renderer.color = c; }
                });
            }
            if (arrowGo != null) ReleaseProjectileVisual(arrowGo);
        }

        /// <summary>插地箭尾部弹性摇晃（决策七十六「插入地面时，尾部有弹性摇晃」）：绕埋入尖
        /// （position+right×半长）绕布告板法线正弦衰减摆动，两三个来回即收敛；纯代码动画零素材。
        /// axis=摆动轴（布告板法线=baseRot*forward，屏幕面内摆动与箭矢朝向构建同族）</summary>
        private IEnumerator PlayArrowTailWobbleCoroutine(GameObject arrowGo, Vector3 axis)
        {
            if (arrowGo == null || 箭落摇晃时长 <= 0f || 箭落摇晃幅度 <= 0f) yield break;
            var renderer = arrowGo.GetComponent<SpriteRenderer>();
            float halfLen = renderer != null ? renderer.bounds.size.x * 0.5f : 0f;
            var pivot = arrowGo.transform.position + arrowGo.transform.right * halfLen; // 埋入尖=摆动枢轴
            var baseRot = arrowGo.transform.rotation;
            var centerOffset = arrowGo.transform.position - pivot;
            float elapsed = 0f;
            while (elapsed < 箭落摇晃时长 && arrowGo != null)
            {
                elapsed += Time.deltaTime / _playbackSpeed;
                float theta = 箭落摇晃幅度 * Mathf.Sin(9f * elapsed) * Mathf.Exp(-5.5f * elapsed);
                arrowGo.transform.rotation = baseRot * Quaternion.Euler(0f, 0f, theta);
                arrowGo.transform.position = pivot + Quaternion.AngleAxis(theta, axis) * centerOffset;
                yield return null;
            }
            if (arrowGo == null) yield break;
            arrowGo.transform.rotation = baseRot; // 摇晃收尾：回正姿态
            arrowGo.transform.position = pivot + centerOffset;
        }

        /// <summary>正式箭矢 sprite（Resources/UI/Battle/ArrowBolt——AI 生成白色箭矢，运行时元素色染色；
        /// B-S3 箭矢正式素材 落地。加载失败回退程序化白色光条占位）</summary>
        private static Sprite _arrowSprite;
        private static bool _arrowSpriteLoaded;
        private static Sprite ArrowSprite
        {
            get
            {
                if (!_arrowSpriteLoaded)
                {
                    _arrowSpriteLoaded = true;
                    _arrowSprite = Resources.Load<Sprite>("UI/Battle/ArrowBolt");
                    if (_arrowSprite == null)
                        GICLog.Warn("[BattlePlayer] 箭矢素材 UI/Battle/ArrowBolt 加载失败，回退白色光条占位");
                }
                return _arrowSprite;
            }
        }

        /// <summary>投射物光条 sprite（程序化 1×1 白图缓存；箭矢素材缺失时的占位兜底）</summary>
        private static Sprite _projectileSprite;
        private static Sprite ProjectileSprite
        {
            get
            {
                if (_projectileSprite != null) return _projectileSprite;
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                _projectileSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
                return _projectileSprite;
            }
        }

        /// <summary>箭矢视觉（方案 A：屏幕平行布告板 + 屏幕平面内旋转对齐飞行方向——
        /// 固定视角十字四向只有 0/90/180/270 四角，上下射=屏幕竖直箭、四向全长；元素色动态染色。
        /// 创建即就位，飞行由调用方 tween；占位兜底配色=BattlePalette「箭矢占位色」活色勿写字面量。
        /// per-unit 专属弹射物：actorUnitId 已登记=专属素材+白染（美术即最终色，
        /// 缩放乘「箭矢长度」归一化）；未登记=通用 ArrowBolt+传入 tint 元素染色</summary>
        /// <summary>箭矢池：命中箭/消散箭/箭雨落箭共用（箭雨 8 格×4 波×2 箭=单次施放
        /// 64 个 GO+渲染器的实例化尖峰——池化后复用）。失活池件挂 _viewRoot 下随场同亡；
        /// Pop 出已销毁引用（场景重载后 Unity fake-null）自动回落新建</summary>
        private readonly Stack<GameObject> _arrowPool = new Stack<GameObject>();

        private GameObject CreateProjectileVisual(Vector3 from, Vector3 to, Color tint, string actorUnitId = null,
            TeamType? ownerTeam = null, Vector3 fogOffset = default, bool anchorAtTip = false, bool isRain = false)
        {
            var arrowGo = _arrowPool.Count > 0 ? _arrowPool.Pop() : null;
            if (arrowGo == null) arrowGo = new GameObject("Projectile");
            arrowGo.SetActive(true);
            BattleViewFactory.SetMainWorldLayer(arrowGo); // 维度渲染层（泄漏修复：箭矢随主世界层=相机 culling 单开关隐藏）
            arrowGo.transform.SetParent(_viewRoot, false);
            arrowGo.transform.position = from;

            // 朝向：先取屏幕平行布告板（面正对视线，与立牌后仰同族），再按飞行方向的屏幕投影
            // 绕视线轴自由旋转（投影走 WorldToScreenPoint，不假设画布/世界轴向映射）
            // 自转弹射物（水球等，芭芭拉批）：不做飞行方向对齐（圆形素材无朝向语义），
            // 世界基座=相机朝向布告板，面内角度由 ProjectileSpinner 逐帧叠加
            var cam = _viewCamera != null ? _viewCamera : CameraContext.Resolve();
            // out var 在 actorUnitId==null 的短路分支不会赋值——先给默认值再传 out（元组结构体未赋值即 CS0170）
            var custom = default((Sprite sprite, float scale, float spin));
            bool hasCustom = actorUnitId != null && _customProjectiles.TryGetValue(actorUnitId, out custom);
            bool spinning = !isRain && hasCustom && custom.spin != 0f;
            if (spinning)
            {
                arrowGo.transform.rotation = cam != null ? cam.transform.rotation : _billboardRotation;
            }
            else if (cam != null && (to - from).sqrMagnitude > 1e-8f)
            {
                var screenFrom = cam.WorldToScreenPoint(from);
                var screenTo = cam.WorldToScreenPoint(to);
                var angle = Mathf.Atan2(screenTo.y - screenFrom.y, screenTo.x - screenFrom.x) * Mathf.Rad2Deg;
                arrowGo.transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, angle);
            }
            else
            {
                arrowGo.transform.rotation = _billboardRotation; // 无相机/零程兜底：竖立布告板
            }

            var renderer = arrowGo.GetComponent<SpriteRenderer>();
            if (renderer == null) renderer = arrowGo.AddComponent<SpriteRenderer>();
            renderer.enabled = true; // 池件复位：迷雾门控可能以 disabled 归还
            renderer.sortingOrder = BattleMetrics.ProjectileSortingOrder;
            var sprite = ArrowSprite;
            float customScale = 1f;
            var color = tint;
            if (hasCustom)
            {
                sprite = custom.sprite;   // 专属弹射物：美术即最终色
                customScale = custom.scale;
                color = Color.white;     // 白染=不元素染色（专属素材自带角色元素配色）
            }
            if (sprite != null)
            {
                var scale = 箭矢长度 / sprite.bounds.size.x * customScale; // 箭矢长度=屏幕长轴全长，高度随素材纵横比
                arrowGo.transform.localScale = new Vector3(scale, scale, 1f);
                renderer.sprite = sprite;
                renderer.color = color;
            }
            else
            {
                arrowGo.transform.localScale = isRain ? new Vector3(0.30f, 0.05f, 1f) : new Vector3(0.05f, 0.30f, 1f);
                renderer.sprite = ProjectileSprite;
                renderer.color = Palette != null ? Palette.箭矢占位色 : tint;
            }
            if (anchorAtTip && renderer.sprite != null)
            {
                var tip = arrowGo.transform.TransformVector(Vector3.right * renderer.sprite.bounds.max.x);
                arrowGo.transform.position -= tip;
                fogOffset -= tip; // 迷雾仍按箭尖的地面投影判定。
            }
            // 二（用户报「敌方安柏射出的箭矢我能直接看到」）：全箭矢工厂单点注册
            // 迷雾门控——敌方施放的箭矢（飞行/消散/天降/落地滞留）逐帧按当前位置所在格探索态显隐，
            // 飞到已探索格才显示；我方特效不注册恒显（施法者视图查无=按我方处理防误吞）
            if (!isRain && _fog != null && _fog.Active) // 逐拍箭雨同时按箭尖投影和落点格自行门控。
            {
                if (ownerTeam.HasValue) _fog.RegisterProjectileVisual(arrowGo, ownerTeam.Value, fogOffset);
                else if (actorUnitId != null && _views.TryGetValue(actorUnitId, out var actorView) && actorView != null)
                    _fog.RegisterProjectileVisual(arrowGo, actorView.OwnerTeam);
            }

            // 面内自转（芭芭拉水弹批）：池件复用——本次单位配了自转则启用组件并按本次速度重配，
            // 否则禁用（回落到按飞行方向对齐的静态姿态；组件常驻不销毁=池件零反复增删）
            var spinner = arrowGo.GetComponent<ProjectileSpinner>();
            if (spinning)
            {
                if (spinner == null) spinner = arrowGo.AddComponent<ProjectileSpinner>();
                spinner.enabled = true;
                spinner.Configure(cam != null ? cam.transform.rotation : _billboardRotation, custom.spin);
            }
            else if (spinner != null)
            {
                spinner.enabled = false;
            }
            return arrowGo;
        }

        /// <summary>箭矢回池（命中/消散/箭雨三路箭协程的 Destroy 统一改此口——
        /// 注销迷雾门控+失活回池待复用；协程被腰斩（清场/退局）时不经此口，池件随场销毁无泄漏）</summary>
        private void ReleaseProjectileVisual(GameObject arrowGo)
        {
            if (arrowGo == null) return;
            _fog?.UnregisterProjectileVisual(arrowGo);
            arrowGo.SetActive(false);
            _arrowPool.Push(arrowGo);
        }

        // ==================== 时轮表现轨（SkillCast 消费，B-S3 ②首个接线=箭雨） ====================

        private static readonly Dictionary<int, SkillConfig> _skillConfigCache = new Dictionary<int, SkillConfig>();

        /// <summary>按 skillID 约定路径加载技能配置（Resources/Configs/Skills/{SkillName}——技能独立化约定；
        /// 缺失 Warn 一次；缓存防逐段重复加载。**public 单源**（头顶 Buff 图标批）：
        /// BattleOverheadBars 图标解析同链消费——来源技能 id → SkillConfig.icon</summary>
        public static SkillConfig.SkillData LoadSkillData(int skillId)
        {
            if (_skillConfigCache.TryGetValue(skillId, out var config)) return config?.data;
            config = Resources.Load<SkillConfig>($"Configs/Skills/{(SkillName)skillId}");
            if (config == null)
                GICLog.Warn($"[BattlePlayer] 技能配置缺失：Configs/Skills/{(SkillName)skillId}（表现轨无源可播）");
            _skillConfigCache[skillId] = config;
            return config?.data;
        }

        /// <summary>旧即时结算回放的特效入口；逐拍技能由预警和波次确认命令驱动。</summary>
        private IEnumerator PlayLegacySkillVfxCoroutine(BattleCommand command)
        {
            var timeline = LoadSkillData(command.value)?.timeline;
            if (timeline == null) yield break; // 无时轮技能（移动等）——无表现轨可播，静默
            foreach (var clip in SkillTimelineQuery.ClipsOf(timeline, SkillTrackType.Vfx))
            {
                switch (clip.cueName)
                {
                    case ArrowRainVfxPlan.Cue:
                        yield return PlayArrowRainCoroutine(timeline, command);
                        break;
                }
            }
        }

        /// <summary>箭雨天降（arrow_rain）：判定轨 LineBurst 为节拍/射程单源——段时刻=startTime+hitInterval×段
        ///（与 CompileLineBurstSegment 同源）、整线格集使用结算的虚空截断规则、段数=参数表 DamageCount
        ///（数值归参数表铁律）；每段每格 N 支技能元素色箭自高处**斜落**（复用箭矢素材，起点沿安柏射向
        /// 反方向侧移=落向随安柏射向「箭雨落下倾斜角」——「斜着落下」+「方向根据
        /// 安柏的位置」）。
        /// 落地时刻=段时刻（与 Damage 数字同拍）——起飞提前一个坠落时长</summary>
        private IEnumerator PlayArrowRainCoroutine(SkillTimelineAsset timeline, BattleCommand command)
        {
            var burstClips = SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineBurst);
            if (burstClips.Count == 0) yield break;
            var clip = burstClips[0];
            var skillData = LoadSkillData(command.value);
            int waves = skillData != null ? skillData.GetInt(SkillParamKey.DamageCount, 1) : 1;
            int castRate = command.castRate > 0 ? command.castRate : 1000;

            if (_board == null || _board.Map == null) yield break;
            // 命令中的瞄准向量已经量化，直接与结算共用连续线段。
            var legacyDelta = SkillHitResolver.DirectionToDelta((Direction2D)command.direction);
            bool hasContinuousOrigin = command.aimX != 0 || command.aimZ != 0;
            var aim = hasContinuousOrigin
                ? new Vector2Int(command.aimX, command.aimZ)
                : SkillHitResolver.NormalizePerMille(legacyDelta.x, legacyDelta.y);
            int fromXCm = hasContinuousOrigin ? command.originX : command.cell.CenterXCm;
            int fromZCm = hasContinuousOrigin ? command.originZ : command.cell.CenterYCm;
            var cells = EffectCompiler.BurstLineCells(_board.Map, fromXCm, fromZCm, aim, clip);
            var shotDir = new Vector3(aim.x, 0f, aim.y).normalized; // 落箭斜落方向与实际射向一致
            if (cells.Count == 0) yield break;

            var tint = ResolveArrowTint(command.reactionKind);
            float prevSpawn = 0f;
            for (int wave = 0; wave < waves; wave++)
            {
                float waveSeconds = (clip.startTime + clip.hitInterval * wave) * 1000f / castRate;
                float spawnAt = Mathf.Max(0f, waveSeconds - 箭雨坠落时长);
                if (spawnAt > prevSpawn)
                {
                    yield return new WaitForSeconds((spawnAt - prevSpawn) / _playbackSpeed);
                    prevSpawn = spawnAt;
                }
                foreach (var cell in cells)
                {
                    for (int i = 0; i < 箭雨每格每段箭数; i++)
                        StartCoroutine(PlayRainArrowCoroutine(cell, shotDir, tint, command.actorUnitId,
                            UnityEngine.Random.Range(0f, 箭雨逐箭散布延迟))); // 单箭 fire-and-forget（不 gate ack）
                }
            }
        }

        /// <summary>单支落箭：延迟起飞→斜落（落向沿安柏射向「箭雨落下倾斜角」）→落地沿箭轴压入插土
        ///（入土段被地形深度裁掉=尖插表面、尾翘起；水面格落点=波浪表面之上）→原地滞留（
        /// 「插在表面 3 秒」）→淡出销毁</summary>
        private IEnumerator PlayRainArrowCoroutine(BattleCell cell, Vector3 shotDir, Color tint, string actorUnitId,
            float delaySeconds)
        {
            // 在途有意义行动计数（fire-and-forget 单箭=唯一跨片在途源——片 ack 不等它，下一片片头
            // 空等跳过据此探测）：散布延迟+斜落段=箭矢飞行；落地即结算，
            // 插土/滞留/淡出=已结算装饰尾巴不计数
            _meaningfulActionInFlight++;
            GameObject arrowGo = null;
            Vector3 to = Vector3.zero;
            int hitX = cell.CenterXCm, hitZ = cell.CenterYCm;
            try
            {
                if (delaySeconds > 0f)
                    yield return new WaitForSeconds(delaySeconds / _playbackSpeed);

                hitX += Mathf.RoundToInt(UnityEngine.Random.Range(-箭雨格内散布, 箭雨格内散布) * CellMetrics.ChunkSizeCm);
                hitZ += Mathf.RoundToInt(UnityEngine.Random.Range(-箭雨格内散布, 箭雨格内散布) * CellMetrics.ChunkSizeCm);
                var basePos = BoardCmToWorld(hitX, hitZ);
                var from = basePos + new Vector3(0f, 箭雨起始高度, 0f);
                to = basePos + Vector3.up * 0.02f;
                // 斜落方向=沿安柏射向（「斜落的方向应当根据安柏的位置来」）：起点沿射向
                // 反方向侧移——落箭读作安柏射出的箭越过格心继续飞行坠入该格（东射=自西侧高处向东落、
                // 北射=自南侧高处向北落，起点天然在安柏一侧）；侧移量=tan(倾斜角)×起始高度（世界倾角）；
                // 落点/落地时刻/节拍全不变（纯视觉，判定无涉）
                if (shotDir.sqrMagnitude > 1e-6f && 箭雨落下倾斜角 != 0f)
                {
                    from -= shotDir * (Mathf.Tan(箭雨落下倾斜角 * Mathf.Deg2Rad) * 箭雨起始高度);
                }
                arrowGo = CreateProjectileVisual(from, to, tint, actorUnitId);
                arrowGo.transform.localScale *= 箭雨箭矢缩放;
                yield return BattleViewTween.Over(箭雨坠落时长 / _playbackSpeed,
                    t => { if (arrowGo != null) arrowGo.transform.position = Vector3.Lerp(from, to, t); });
            }
            finally
            {
                _meaningfulActionInFlight--;
            }

            if (arrowGo == null || _board == null) yield break;
            // 落地分支（决策七十六「箭矢落在水面上应当表现为沉入水下」）：水面/沼泽=沉入水下
            //（下潜+淡出，无插土无滞留）；实面（地面/薄冰）=现行插土+新增尾部弹性摇晃
            var landTile = _board.Map?.GetTerrainAtCm(hitX, hitZ) ?? TileType.None;
            if (landTile == TileType.None) { ReleaseProjectileVisual(arrowGo); yield break; }
            if (landTile == TileType.Water || landTile == TileType.Swamp)
            {
                var sinkRenderer = arrowGo != null ? arrowGo.GetComponent<SpriteRenderer>() : null;
                var sinkFrom = arrowGo != null ? arrowGo.transform.position : to;
                var sinkColor = sinkRenderer != null ? sinkRenderer.color : Color.white;
                yield return BattleViewTween.Over(箭落沉水时长 / _playbackSpeed, t =>
                {
                    if (arrowGo != null)
                        arrowGo.transform.position = sinkFrom + new Vector3(0f, -箭落沉水深度 * t, 0f);
                    if (sinkRenderer != null)
                    {
                        var c = sinkColor;
                        c.a = sinkColor.a * (1f - t);
                        sinkRenderer.color = c;
                    }
                });
                if (arrowGo != null) ReleaseProjectileVisual(arrowGo);
                yield break;
            }

            // 落地插土：沿箭轴向落点内压入「箭雨入土深度」——屏幕平面布告板，入土段被地形深度裁掉
            //（尖插表面、尾翘起；薄冰格=实面同地面插土不沉，决策七十六）
            if (arrowGo != null && 箭雨入土深度 > 0f)
            {
                var stuckTo = to + arrowGo.transform.right * 箭雨入土深度; // transform.right=屏面内飞行方向（尖朝前）
                yield return BattleViewTween.Over(箭雨入土时长 / _playbackSpeed,
                    t => { if (arrowGo != null) arrowGo.transform.position = Vector3.Lerp(to, stuckTo, t); });
            }

            // 尾部弹性摇晃（决策七十六「插入地面时，尾部有弹性摇晃」）：绕埋入尖屏幕面内正弦衰减
            if (arrowGo != null)
                yield return PlayArrowTailWobbleCoroutine(arrowGo, arrowGo.transform.forward);

            if (箭雨落地滞留 > 0f)
                yield return new WaitForSeconds(箭雨落地滞留 / _playbackSpeed);

            var renderer = arrowGo != null ? arrowGo.GetComponent<SpriteRenderer>() : null;
            if (renderer != null && 箭雨落地淡出 > 0f)
            {
                var color = renderer.color;
                yield return BattleViewTween.Over(箭雨落地淡出 / _playbackSpeed, t =>
                {
                    if (renderer != null)
                    {
                        var c = color;
                        c.a = color.a * (1f - t);
                        renderer.color = c;
                    }
                });
            }
            if (arrowGo != null) ReleaseProjectileVisual(arrowGo);
        }

        private IEnumerator PlaySegmentCoroutine(Segment segment)
        {
            // 片头节奏只约束演出，不阻塞单位、资源或地形状态。
            float delay;
            if (segment.insertedInstantAction != 0 || segment.tickImpact || segment.turnEnd != 0)
                delay = 0f;
            else if (segment.deploy != 0)
                delay = BattleMetrics.DeploySegmentBeatSeconds;
            else
                delay = Mathf.Max(0f, (segment.turnMaxAttackSpeed - segment.sliceAttackSpeed)
                    / BattleMetrics.AttackSpeedSliceLeadInDivisor);
            if (delay > 0f)
            {
                // 空等跳过（「凯亚行动完后芭芭拉空等 3 秒，应当跳过空等时间——只要
                // 这期间已经没有任何正在进行的行动（含箭矢飞行等）才可跳过」——docs/18 L44 既有
                ///「衍生事件提早完成即跳过剩余等待」语义的落地）：攻速片片头等待逐帧探测在途有意义
                // 行动，无在途即提前进片；部署/秒拍结束固定短拍不参与跳过
                if (segment.turnEnd == 0 && segment.deploy == 0)
                    yield return WaitSliceDelaySkippingDeadAir(delay / _playbackSpeed);
                else
                    yield return new WaitForSeconds(delay / _playbackSpeed);
            }

            var playbacks = new List<Coroutine>();
            Dictionary<string, Queue<ArrowRainVfxPlan.Cadence>> rainCues = null;
            float stagger = 0f;
            _segmentDirectDamage.Clear(); // 段首清空（防跨段污染——吸血自疗只绑本段节拍）
            foreach (var command in segment.commands)
            {
                int playbacksBefore = playbacks.Count;
                switch (command.type)
                {
                    case BattleCommandType.Damage:
                        DamageResolved?.Invoke(command.actorUnitId, command.targetUnitId);
                        if (_views.TryGetValue(command.targetUnitId, out var target))
                        {
                            // 战斗语音：受击按伤害量分轻/重（纯表现，阈值 Inspector 可调）
                            int hitDamage = Mathf.Abs(command.value);
                            _voiceDirector?.Request(command.targetUnitId,
                                hitDamage >= 重伤伤害阈值 ? BattleVoiceKind.HitHeavy : BattleVoiceKind.HitLight);
                            if (command.direction == 1)
                                // 直线投射物（B5）：与移动同 t=0 起跑（时间轴对齐——命中时刻=接触时刻），
                                // 不吃命令 stagger；命中点由命令定点下发
                                playbacks.Add(StartCoroutine(PlayProjectileThenDamageCoroutine(target, command, 0f)));
                            else
                            {
                                // 直击数字节拍（对齐 Heal 分支口径）：launchMs>0=时轮段时刻到点再弹
                                //（箭雨 4 段 0.15s 间隔与落箭同拍连续弹）；0=立即维持命令 stagger 旧节拍
                                //（霜袭等 startTime=0 技能与无时轮兜底路径不变）
                                float dmgDelay = command.launchMs > 0 ? LaunchDelayOf(command) : stagger;
                                if (command.launchMs == 0)
                                {
                                    // 吸血自疗同拍绑定源（§107）+ 立即响应配对队列（B 勘正）：
                                    // 逐次记录本方各次直击节拍，第 n 笔自疗随第 n 次直击同帧弹
                                    if (!_segmentDirectDamage.TryGetValue(command.actorUnitId, out var beats))
                                    {
                                        beats = new DirectDamageBeats();
                                        _segmentDirectDamage[command.actorUnitId] = beats;
                                    }
                                    beats.beats.Add(dmgDelay);
                                }
                                playbacks.Add(StartCoroutine(PlayDamageCoroutine(target, -command.value, dmgDelay, false,
                                    command.reactionKind, command.metadata, isCrit: command.crit == 1,
                                    actorUnitId: command.actorUnitId, blocked: command.blocked == 1)));
                            }
                        }
                        break;

                    case BattleCommandType.Heal:
                        if (_views.TryGetValue(command.targetUnitId, out var healed))
                        {
                            // 命中时刻（「命中时才给」）：OnHit 治疗（水之浅唱）到命中毫秒再弹 +N
                            //（与投射物落地同时刻）；0=立即（OnCast 治疗/秒拍结束段，保持命令 stagger 节拍）。
                            // 吸血自疗同拍（实战报障「伤害 40 先出、+30 慢一拍才出」）：
                            // source==target 且本段该攻击者有 launchMs=0 直击（stagger 旧节拍、Host 无从
                            // 携带该时刻）——绑定其直击节拍同帧弹，勿再吃治疗命令自己的 stagger 槽。
                            // 立即响应配对（B 勘正「不要错峰」）：第 n 笔自疗随第 n 次直击节拍；
                            // 游标耗尽回落末次节拍=同帧各弹（不造视觉时差）
                            float healDelay;
                            if (command.launchMs > 0)
                                healDelay = LaunchDelayOf(command);
                            else if (command.actorUnitId == command.targetUnitId
                                     && _segmentDirectDamage.TryGetValue(command.actorUnitId, out var beats))
                                healDelay = beats.NextOrLast(stagger);
                            else
                                healDelay = stagger;
                            playbacks.Add(StartCoroutine(PlayDamageCoroutine(healed, command.value, healDelay, true,
                                lifestealPrefix: command.metadata == BattleCommand.HealKindLifesteal,
                                actorUnitId: command.actorUnitId)));
                        }
                        break;

                    case BattleCommandType.Revive:
                        // 复苏的存活状态和血量一起跟随模拟；+N 数字复用治疗演出。
                        if (_views.TryGetValue(command.targetUnitId, out var revived))
                            playbacks.Add(StartCoroutine(PlayDamageCoroutine(revived, command.value, stagger, true,
                                actorUnitId: command.actorUnitId)));
                        break;

                    // 命座等级与分支选择必须在同一命令处即时镜像。
                    case BattleCommandType.UpgradeConstellation:
                        if (Simulation?.GetUnit(command.targetUnitId) is Unit upgradedUnit)
                        {
                            upgradedUnit.ConstellationLevel = command.value;
                            int index = command.value;
                            while (upgradedUnit.ConstellationChoices.Count <= index)
                                upgradedUnit.ConstellationChoices.Add(0);
                            if (index >= 0 && index < upgradedUnit.ConstellationChoices.Count)
                                upgradedUnit.ConstellationChoices[index] = command.metadata;
                            ConstellationApplier.ApplyPassives(upgradedUnit);
                        }
                        break;

                    case BattleCommandType.ActionCardState:
                        if (command.path != null && command.path.Count > 0)
                        {
                            int actionKind = command.path[0].x;
                            GICLog.Info($"[BattlePlayer] 行动卡状态：{(SkillName)command.value} kind={actionKind} owner={(UnitName)command.direction}");
                            var belt = Simulation?.DeckFor(command.actorUnitId);
                            if (belt != null)
                            {
                                var special = command.cardInstanceId > 0
                                    ? Simulation.DeckCard(command.actorUnitId, command.cardInstanceId)
                                    : null;
                                if (special == null && command.visibilityScope != 2)
                                    special = belt.AppendSpecial((HandCardSource)command.metadata,
                                        (UnitName)command.direction, (SkillName)command.value);
                                if (special != null)
                                {
                                    belt.ConfigureSpecialCard(special.instanceId, actionKind);
                                    special.actionTargetX = command.cell.x;
                                    special.actionTargetZ = command.cell.y;
                                    special.actionTargetSet = command.visibilityScope == 1;
                                    special.actionTargetUnitId = command.textPayload;
                                    special.actionPrefersBurst = command.crit;
                                    special.actionPrefersDefense = command.blocked;
                                    if (command.visibilityScope == 2) Simulation?.RemoveSpecialCard(command.actorUnitId, special.instanceId);
                                }
                            }
                        }
                        break;

                    case BattleCommandType.Death:
                        if (command.metadata == 0) UnitFell?.Invoke(command.actorUnitId);
                        if (_views.TryGetValue(command.actorUnitId, out var dying))
                        {
                            _voiceDirector?.Request(command.actorUnitId, BattleVoiceKind.Death);
                            if (command.metadata == 1 && Simulation?.GetUnit(command.actorUnitId) == null)
                            {
                                _retiringViews.Add(dying);
                                playbacks.Add(StartCoroutine(PlayDissolveCoroutine(dying, stagger)));
                            }
                        }
                        break;

                    case BattleCommandType.ResourceHarvest:
                        if (command.launchMs > 0)
                            playbacks.Add(StartCoroutine(PlayHarvestFeedbackCoroutine(command)));
                        else PlayHarvestFeedback(command);
                        break;

                    case BattleCommandType.StatChange:
                        if (command.metadata == BattleCommand.StatKindMora
                            || command.metadata == BattleCommand.StatKindStamina)
                        {
                            if (command.value > 0 && !string.IsNullOrEmpty(command.buildingSourceId))
                            {
                                if (command.launchMs > 0)
                                    playbacks.Add(StartCoroutine(PlayResourceFeedbackCoroutine(command)));
                                else PlayBuildingSource(command.buildingSourceId);
                            }
                            break;
                        }
                        if (_views.TryGetValue(command.targetUnitId, out var statChanged))
                        {
                            if (command.metadata == BattleCommand.StatKindEnergy)
                            {
                                // 可选 +N 飘字和建筑产效保持原命中时刻；能量条不重放增量。
                                if (command.launchMs > 0)
                                    playbacks.Add(StartCoroutine(PlayEnergyFeedbackCoroutine(statChanged, command)));
                                else
                                    PlayEnergyFeedback(statChanged, command);
                            }
                            else if (command.metadata == BattleCommand.StatKindHp)
                            {
                                // 地脉灵魂衰减（决策九十一）：灵魂蓝数字（非伤害路径——
                                // 无受击反馈/闪红/格挡）；灵魂在主世界视角隐藏时不弹（数字锚=灵魂位置）
                                if (command.value < 0 && !statChanged.IsDimensionHidden)
                                    SpawnSoulDecayNumber(statChanged, command.value);
                            }
                        }
                        break;

                    case BattleCommandType.BuildingUpgrade:
                        if (_views.TryGetValue(command.targetUnitId, out var building) && building != null)
                            building.PlayBuildingUpgradeCue();
                        break;

                    case BattleCommandType.SkillCast:
                        // 时轮演出起点事件（B-S1）：按 skillID 加载时轮资产播动作/音效/特效轨
                        // ——特效轨首个消费方=arrow_rain 箭雨天降、动作轨=技能资产 动作视频
                        // （B-S4c 战技/爆发立牌动作），音效轨待素材同入口扩展；
                        // fire-and-forget 不进 playbacks（不 gate 片 ack，节拍由 Damage launchMs 承载）；
                        // 前摇期投射物视觉由投射物命令的 launchMs 延迟起飞承载
                        GICLog.Info($"[BattlePlayer] 技能施放：{command.actorUnitId} → {(SkillName)command.value}" +
                                    $" 方向 {(Direction2D)command.direction}");
                        if (!string.IsNullOrEmpty(command.targetUnitId)) PlayOutroCue(command);
                        if (IsCurrentSkillPose(command) && _views.TryGetValue(command.actorUnitId, out var caster))
                        {
                            // 动作轨（B-S4c）：技能资产 动作视频≠null → 立牌从头播一次性动作片（拉弓-释放-收势，
                            // 时长≈时轮 totalTime）；播完按当前移动意图恢复，准备期间保留上一帧。
                            var skillData = LoadSkillData(command.value);
                            // 战斗语音：走战技还是爆发通道一律以技能资产 skillType 为准
                            //（项目技能与原神编号并不一一对应——例如诺艾尔「大扫除」在本项目是战技，
                            // 而它的语音取自原神爆发台词；语音资产已按技能语义人工配对，这里不做编号映射）
                            if (skillData != null)
                            {
                                if (skillData.skillType == SkillType.Burst)
                                    _voiceDirector?.Request(command.actorUnitId, BattleVoiceKind.Burst, (SkillName)command.value);
                                else if (skillData.skillType == SkillType.Normal)
                                    _voiceDirector?.Request(command.actorUnitId, BattleVoiceKind.Skill, (SkillName)command.value);
                            }
                            // 施法朝向：aim 向量优先（x 符号定左右）；**移动技能不参与**——移动的朝向由
                            // Move 命令按实际位移判定（报障：移动 SkillCast 的 direction 恒 Right
                            // 且命令序在 Move 之后，把刚翻好的朝向又改回右）
                            if (skillData == null || skillData.skillType != SkillType.Move)
                                caster.SetFacing(command.aimX != 0 ? command.aimX < 0 : IsLeftFacing(command.direction));
                            var actionClip = skillData?.当前动作片;
                            float releaseRate = command.castRate > 0 ? command.castRate / 1000f : 1f;
                            if (skillData?.skillType != SkillType.Move && actionClip != null)
                            {
                                // B-S4c 校准：播放速度=战斗回放速度×技能校准倍率（0/负=按 1，非法回落原速）
                                var 校准速度 = skillData.动作片播放速度 > 0f ? skillData.动作片播放速度 : 1f;
                                // 释放速度（蓝图 §4.3）：动作片播放速率同乘 castRate 千分
                                //（Host 编译=时轮时刻÷率——攻速快动画同倍加快；攻速 0 恒 1000=原速）
                                caster.PlayActionVideo(actionClip, _playbackSpeed * 校准速度 * releaseRate,
                                    skillData.动作片缩放补偿, skillData.动作片位置偏移,
                                    packedAlpha: skillData.当前动作片Alpha打包); // 打包片直读 alpha 区跳过运行时抠色
                            }
                            else if (skillData != null && skillData.skillType != SkillType.Move)
                            {
                                // 程序化立牌动作（低成本眷属表现）：该技能没有动作片时，静态立牌
                                // 单位自己演「倾身+向前突进+收回」（攻击瞬间换 攻击立牌图）；视频单位
                                // EnablePaperdollAction 未启用=此调用早退，零开销。时长取时轮 totalTime 对齐施放，
                                // 无时轮回落 0.42 秒
                                float castSeconds = skillData.timeline != null && skillData.timeline.totalTime > 0.05f
                                    ? skillData.timeline.totalTime
                                    : 0.42f;
                                caster.PlayPaperdollAttack(castSeconds / releaseRate);
                            }
                            if (skillData?.skillType != SkillType.Move && Simulation?.IsCastLocked(command.actorUnitId) == true)
                                caster.SetMoveAnimation(false);
                        }
                        if (command.tickJudgment != 0) RegisterRainCues(command, segment.startTick, ref rainCues);
                        else StartCoroutine(PlayLegacySkillVfxCoroutine(command));
                        break;

                    case BattleCommandType.Effect:
                        // 特效命令（B5 首个接线=投射物消散，与投射物/移动同 t=0 起跑）
                        if (command.metadata == BattleCommand.EffectKindProjectileVanish)
                            playbacks.Add(StartCoroutine(PlayProjectileVanishCoroutine(command, 0f)));
                        else
                            PlayTickSkillEffect(command, segment.startTick, rainCues);
                        break;

                    default:
                        // B4+ 接线：ElementAttach/Reaction/StatChange/Summon 等
                        break;
                }
                // 非播放命令不吃错峰槽（B1「回合末级联膨胀」病灶）：元能/理智/
                // 附着/RemoveBuff/发放等即时应用类命令不推进 stagger—— 121 条命令的回合末段里
                // 大量隐形命令把末段治疗/伤害弹字的起跳槽位推到 ~10 秒深处；只有真正产生演出
                // playback 的命令才占槽，弹字间 0.12s 节奏与逐层各弹语义均不变
                if (!segment.tickImpact && playbacks.Count > playbacksBefore)
                    stagger += CommandStaggerSeconds / _playbackSpeed;
            }

            foreach (var playback in playbacks)
                yield return playback;

        }

        /// <summary>攻速片片头等待——空等跳过（docs/18「回合流程重排+攻速延迟执行模型」
        /// 既有「行动及其衍生事件提早完成时，后续行动跳过剩余等待立即执行」语义的落地）：期间逐帧探测
        /// 在途有意义行动计数（_meaningfulActionInFlight——箭矢飞行/箭雨下落/移动行走未结算）——
        /// &gt;0 则继续等（等到其在途结算即止，**剩余空等不补满**——空等只承担攻速节奏提示）；
        /// ==0 立即进片。片 ack 门控保证 gate 型演出在下一片到达前演完，实际拦的只有 fire-and-forget
        /// 行动段（箭雨单箭）；已结算装饰尾巴（飘字/插箭滞留淡出/闪色恢复）不计数不阻跳过。</summary>
        private IEnumerator WaitSliceDelaySkippingDeadAir(float scaledDelay)
        {
            float elapsed = 0f;
            while (elapsed < scaledDelay && _meaningfulActionInFlight > 0)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }
        }

        /// <summary>行动方向→立牌朝向（③：方向 ∈ {上,左上,左,左下} 朝左水平镜像，其余朝右——
        /// 素材统一朝右单份复用；朝向行动后保持、待机延续；后续背后刺杀类技能可读 UnitView.FaceLeft）</summary>
        private static bool IsLeftFacing(int direction)
        {
            return direction == (int)Direction2D.Up || direction == (int)Direction2D.UpLeft
                || direction == (int)Direction2D.Left || direction == (int)Direction2D.DownLeft;
        }

        private static string ReactionNameOf(int reactionKind)
        {
            string key = null;
            if (reactionKind == BattleCommand.ReactionKindMelt) key = "Battle_ReactionMelt";
            else if (reactionKind == BattleCommand.ReactionKindVaporize) key = "Battle_ReactionVaporize";
            else if (reactionKind == BattleCommand.ReactionKindFreeze) key = "Battle_ReactionFreeze";
            else if (reactionKind == BattleCommand.ReactionKindSuperconduct) key = "Battle_ReactionSuperconduct";
            if (key == null) return null;
            return new LocalizedString("UIText", key).GetLocalizedString();
        }

        /// <summary>吸血名前缀：吸血自疗数字「吸血 +N」——与反应名前缀同源取词</summary>
        private static string LifeStealName()
            => new LocalizedString("UIText", "Battle_LifeSteal").GetLocalizedString();

        /// <summary>装备格挡名（装备批 ·兔兔伯爵）：伤害被完全抵挡时替代伤害数字的文案
        ///（短命数字对象直接求值当前语言，同 ReactionNameOf 模式）</summary>
        private static string BlockName()
            => new LocalizedString("UIText", "Battle_Block").GetLocalizedString();

        /// <summary>伤害数字配色（+二次「原神里反应都有自己的颜色」）：
        /// 普通伤害数字=BattlePalette 伤害数字元素色（原神数字=亮彩霓虹风，显著亮于元素主题色——
        /// 图标/箭矢仍用 ElementFactionConfig 主题色，两套语义勿混）；三反应各独立色
        /// （蒸发/融化/冻结——基准=官方反应图标双色调实测，按母元素冷暖拆分保互异，见 BattlePalette 字段注释）；
        /// 三反应数字均带名（三次「反应名都应该加上」——冻结例外废除）。配置缺失兜底链=数字色板→
        /// ElementFactionConfig 主题色→白</summary>
        private static Color ResolveDamageNumberColor(int reactionKind, int element)
        {
            var palette = Palette;
            if (palette != null)
            {
                switch (reactionKind)
                {
                    case BattleCommand.ReactionKindMelt: return palette.反应融化色;
                    case BattleCommand.ReactionKindVaporize: return palette.反应蒸发色;
                    case BattleCommand.ReactionKindFreeze: return palette.反应冻结色;
                    case BattleCommand.ReactionKindSuperconduct: return palette.反应超导色;
                }
                switch ((ElementType)element)
                {
                    case ElementType.Pyro: return palette.伤害数字火色;
                    case ElementType.Hydro: return palette.伤害数字水色;
                    case ElementType.Cryo: return palette.伤害数字冰色;
                    case ElementType.Electro: return palette.伤害数字雷色;
                    case ElementType.Anemo: return palette.伤害数字风色;
                    case ElementType.Geo: return palette.伤害数字岩色;
                    case ElementType.Dendro: return palette.伤害数字草色;
                    case ElementType.Light: return palette.伤害数字光色;
                    default: return palette.伤害数字物理色; // Physical/未知=白（原神物理数字白）
                }
            }
            var cfg = ElementFactionConfig.Instance; // 数字色板缺失兜底：回落元素主题色（观感偏深但可用）
            return cfg != null ? cfg.GetElementColor((ElementType)element) : Color.white;
        }

        /// <summary>箭矢染色单源（「箭矢的颜色应当为红色」）：命中箭/消散箭/箭雨落箭
        /// 三路同源走 BattlePalette「箭矢元素色」色板——主题色≠箭矢表现色（主题火红 #EF5350 染白箭偏粉
        /// 不被读作红；同「伤害数字元素色」色板先例分家）。配置缺失兜底链=箭矢色板→ElementFactionConfig
        /// 主题色→白</summary>
        private static Color ResolveArrowTint(int element)
        {
            var palette = Palette;
            if (palette != null)
            {
                switch ((ElementType)element)
                {
                    case ElementType.Pyro: return palette.箭矢火色;
                    case ElementType.Hydro: return palette.箭矢水色;
                    case ElementType.Cryo: return palette.箭矢冰色;
                    case ElementType.Electro: return palette.箭矢雷色;
                    case ElementType.Anemo: return palette.箭矢风色;
                    case ElementType.Geo: return palette.箭矢岩色;
                    case ElementType.Dendro: return palette.箭矢草色;
                    case ElementType.Light: return palette.箭矢光色;
                    default: return palette.箭矢物理色; // Physical/未知=灰白
                    }
            }
            var cfg = ElementFactionConfig.Instance; // 色板缺失兜底：回落元素主题色（旧行为）
            return cfg != null ? cfg.GetElementColor((ElementType)element) : Color.white;
        }

        private IEnumerator PlayDamageCoroutine(UnitView view, int displayValue, float delay, bool isHeal,
            int reactionKind = 0, int element = 0, bool lifestealPrefix = false, bool isCrit = false,
            string actorUnitId = null, bool blocked = false, Vector3 impactDirection = default)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            // 延迟窗口内目标视图被拆件守卫（观察局终局：核心消散时在途伤害数字协程×2
            // 访问已销毁 UnitView 抛 MissingReferenceException——死亡/消散命令与带命中延迟的数字协程
            // 同段并发）：视图没了数字无锚定点，静默收尾（Unity 假 null 判定覆盖已销毁对象）
            if (view == null || view.IsBuildingCollapsing) yield break;

            if (isHeal && displayValue > 0 && actorUnitId != null && _views.TryGetValue(actorUnitId, out var healingSource)
                && healingSource != null && healingSource.IsBuilding && healingSource.BuildingKind == UnitName.FavoniusCathedral)
            {
                healingSource.PlayBuildingOperation();
                if (!view.IsFogHidden && !view.IsDimensionHidden && _buildingEffectsRoot != null)
                {
                    Vector3 floor = view.transform.position + Vector3.up * .03f;
                    var site = new BuildingEffectSite(_buildingEffectsRoot, view.gameObject.layer, floor, .32f,
                        () => view != null && !view.IsFogHidden && !view.IsDimensionHidden);
                    BuildingSiteVfx.Spawn(site, BuildingCue.Repair, floor + Vector3.up * .26f, Vector3.zero, .4f,
                        view.Cell.x * 137 + view.Cell.y, ViewCamera, new Color(.97f, .83f, .52f));
                }
            }

            // 治疗不闪受击红（三轮审查 S5 批修正：原实现无条件 FlashHit，
            // 治疗 +N 跳血时立牌闪红观感错误）；受击闪色维持原数字存活节律再恢复——
            // 拆独立协程不 gate ack（S5：纯装饰尾巴曾挂在 playbacks 里把每片拉长 0.8s）
            if (!isHeal && view.IsBuilding)
            {
                Vector3 push = impactDirection;
                if (push.sqrMagnitude < 0.0001f && actorUnitId != null
                    && _views.TryGetValue(actorUnitId, out var actor) && actor != null)
                    push = view.transform.position - actor.transform.position;
                var sim = _tickSkillFlow?.Simulation;
                bool standing = sim == null ? view.Hp > 0 : sim.GetUnit(view.UnitId) != null;
                view.PlayBuildingHit(push, blocked ? 0 : Mathf.Abs(displayValue), !blocked && isCrit,
                    shedDebris: !blocked && standing);
            }
            else if (!isHeal)
            {
                view.FlashHit();
                StartCoroutine(RestoreColorAfterFlashRoutine(view));
            }

            // 伤害/治疗数字=原神式屏幕空间层（「按照原神的做法」：Overlay 画布永不遮挡、
            // 尺寸随伤害对数放大；反应名前缀为 GIC 特色保留、伤害不带负号、治疗带 +；随机偏移防同点重叠。
            // 回血类曲线例外=不爆裂直接最终大小+上浮更高）
            var reactionName = !isHeal ? ReactionNameOf(reactionKind) : null;
            int value = Mathf.Abs(displayValue);
            // 吸血名前缀（「吸血数字少了前缀」）：「吸血 +N」——与反应名前缀同风格，
            // 普通治疗仍裸 +N（color=治疗绿共用）
            // 暴击后缀「!」：伤害数字尾部追加，与反应名前缀共存（如"蒸发 40!"）；
            // 治疗不暴（暴击只 roll 伤害）恒无后缀
            string critSuffix = !isHeal && isCrit ? "!" : "";
            string text = isHeal
                ? lifestealPrefix ? $"{LifeStealName()} +{value}" : $"+{value}"
                : blocked ? BlockName()
                : reactionName != null ? $"{reactionName} {value}{critSuffix}" : $"{value}{critSuffix}";
            // 配色（「与原神一致」）：治疗=治疗绿；伤害=ResolveDamageNumberColor
            // （元素色/反应独特色，见该方法注释）；格挡=原神白（被挡下的攻击无数字归属）
            var numberColor = isHeal ? Palette.治疗绿
                : blocked ? (Palette != null ? Palette.伤害数字物理色 : Color.white)
                : ResolveDamageNumberColor(reactionKind, element);
            // 随机偏移防同点多数字重叠（后加大散布：XZ 加宽、高度带随机）
            var randomOffset = new Vector3(
                UnityEngine.Random.Range(-0.42f, 0.42f), UnityEngine.Random.Range(0.3f, 0.65f),
                UnityEngine.Random.Range(-0.15f, 0.15f));
            // 二（「我方特效不用隐藏，比如我方安柏的箭矢，命中后的伤害数字等」）
            // ——修订首版 D4 的目标侧抑制为**归属方**口径：我方命中的伤害数字恒显（即便目标在迷雾内）；
            // 仅敌方施放且目标隐藏（敌方自奶/自增益类反馈）才抑制
            if (view.IsFogHidden && _fog != null && _fog.IsEnemyActor(actorUnitId)) yield break;
            // 维度视角门（泄漏修复：主世界伤害数字只在主世界视角弹、灵魂数字只在地脉
            // 视角弹——Overlay 画布不吃相机 culling，逐弹出点门控； 泛化 DimensionView）
            if (view.DimensionView != _currentDimension) yield break;
            // 高频连击聚合：同目标同类别同反应同暴击态在聚合窗口内并成一个数字持续上涨；
            // 格挡固定文案不聚合（groupKey=null）。颜色由数字层附加（异色不合并）
            string groupKey = blocked ? null
                : isHeal ? $"heal|{view.UnitId}|{(lifestealPrefix ? 1 : 0)}"
                : $"dmg|{view.UnitId}|{reactionKind}|{element}|{(isCrit ? 1 : 0)}";
            string numberPrefix = isHeal
                ? (lifestealPrefix ? $"{LifeStealName()} " : string.Empty)
                : (reactionName != null ? $"{reactionName} " : string.Empty);
            string numberSuffix = isHeal ? string.Empty : critSuffix;
            EnsureDamageNumbers().Spawn(view.transform.position + randomOffset, text,
                numberColor, value, _playbackSpeed, isHeal, isCrit,
                groupKey: groupKey, prefix: numberPrefix, suffix: numberSuffix, plusSign: isHeal);
        }

        /// <summary>受击闪色恢复尾巴（S5：不进 playbacks=不 gate ack——Host 片节拍只等位移/伤害主体）</summary>
        private IEnumerator RestoreColorAfterFlashRoutine(UnitView view)
        {
            yield return new WaitForSeconds(0.8f / _playbackSpeed);
            if (view != null) view.RestoreColor();
        }

        /// <summary>战技获能的可选飘字和建筑反馈在命中时播放；元能值已由模拟结算。</summary>
        private IEnumerator PlayEnergyFeedbackCoroutine(UnitView view, BattleCommand command)
        {
            yield return new WaitForSeconds(LaunchDelayOf(command));
            PlayEnergyFeedback(view, command);
        }

        private void PlayEnergyFeedback(UnitView view, BattleCommand command)
        {
            if (view == null) return;
            SpawnEnergyNumber(view, command.value);
            if (command.value > 0) PlayBuildingSource(command.buildingSourceId);
        }

        /// <summary>元能获取弹数字（④「目前少了元能数字弹出」曾启用；**同日翻转
        /// 「不要整个删掉，只是暂时决定不弹」——实现与两处调用全保留，仅关本开关**）</summary>
        [SerializeField] [Tooltip("元能获取随条跳变弹「+N」白字（暂时关闭——实现保留，勾选即恢复）")]
        private bool 元能获取弹数字 = false;

        /// <summary>元能获取数字：「+N」白=元能条色单源（Palette.元能条色），复用伤害数字屏幕空间层
        /// （尺寸/停留/边缘夹取同链）；**消耗不弹**（delta&lt;0 静默——爆发扣 40 不飘负数，条本身会掉）；
        /// 随机偏移同伤害/治疗防同点重叠。两处调用（即时/到点协程）不动——恢复弹字只改开关</summary>
        private void SpawnEnergyNumber(UnitView view, int delta)
        {
            if (!元能获取弹数字) return; // 「暂时决定不弹」——实现与调用链全保留，恢复只改本开关
            if (delta <= 0 || view == null) return;
            if (view.IsFogHidden) return; // （D4）：迷雾内敌方不弹数字
            var randomOffset = new Vector3(
                UnityEngine.Random.Range(-0.42f, 0.42f), UnityEngine.Random.Range(0.3f, 0.65f),
                UnityEngine.Random.Range(-0.15f, 0.15f));
            if (view.DimensionView != _currentDimension) return; // 维度视角门（泄漏修复； 泛化）
            EnsureDamageNumbers().Spawn(view.transform.position + randomOffset, $"+{delta}",
                Palette.元能条色, delta, _playbackSpeed,
                groupKey: $"energy|{view.UnitId}", plusSign: true);
        }

        /// <summary>只在命中时播放建筑产效，经济已在模拟中入账。</summary>
        private IEnumerator PlayResourceFeedbackCoroutine(BattleCommand command)
        {
            yield return new WaitForSeconds(LaunchDelayOf(command));
            PlayBuildingSource(command.buildingSourceId);
        }

        private IEnumerator PlayHarvestFeedbackCoroutine(BattleCommand command)
        {
            yield return new WaitForSeconds(LaunchDelayOf(command));
            PlayHarvestFeedback(command);
        }

        private void PlayHarvestFeedback(BattleCommand command)
        {
            if (_board != null && command.value > 0 && (_fog == null || _fog.IsExplored(command.cell)))
                SpawnMoraHarvestNumber(command.cell, command.value);
        }

        private void PlayBuildingSource(string unitId, bool summon = false)
        {
            if (!string.IsNullOrEmpty(unitId) && !BattleSimState.IsDead(Simulation?.GetUnit(unitId))
                && _views.TryGetValue(unitId, out var view) && view != null)
                view.PlayBuildingOperation(summon);
        }

        /// <summary>原神式伤害数字层懒建（随 BattleScreen 场景卸载消亡）</summary>
        private BattleDamageNumbers EnsureDamageNumbers()
        {
            if (_damageNumbers == null)
            {
                var go = new GameObject("DamageNumbers");
                go.transform.SetParent(transform, false);
                _damageNumbers = go.AddComponent<BattleDamageNumbers>();
                _damageNumbers.Init(_viewCamera != null ? _viewCamera : CameraContext.Resolve());
            }
            return _damageNumbers;
        }

        /// <summary>原神式头顶条层懒建（血条+元能条，；随 BattleScreen 场景卸载消亡）</summary>
        private BattleOverheadBars EnsureOverheadBars()
        {
            if (_overheadBars == null)
            {
                var go = new GameObject("OverheadBars");
                go.transform.SetParent(transform, false);
                _overheadBars = go.AddComponent<BattleOverheadBars>();
                _overheadBars.Flow = _tickSkillFlow;
                _overheadBars.Init(_viewCamera != null ? _viewCamera : CameraContext.Resolve());
            }
            return _overheadBars;
        }

        /// <summary>头顶条层访问器（BattleHud.Bind 接线用——来源玩家色解析器+相机缩放源注入；
        /// 幂等：未建层时先建空层，OnBattleStart 再逐单位 Register）</summary>
        public BattleOverheadBars OverheadBars => EnsureOverheadBars();

        /// <summary>消散退场协程（决策八十六，docs/45 §4）：延迟到位后驱动 UnitView 全渲染面
        /// 淡出（素材批落地前=通用渐隐，特效随素材批替换），淡出完成清理视图——_views/头顶条/
        /// 专属弹射物登记（UnitView.OnDestroy 自清常驻播放器/RT 租约/材质，Destroyed 事件→
        /// ResidentVideoBudget 注销双保险）。此后该 unitId 的一切命令 TryGetValue miss=静默跳过
        /// （Host 已同步移除=预期；快照消失路径天然自洽）。对局中途清场（ClearViews）竞态由
        /// Unity-null 守卫吸收</summary>
        private IEnumerator PlayDissolveCoroutine(UnitView view, float delay)
        {
            const float fadeSeconds = 0.45f;
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            if (view == null || view.IsBuildingCollapsing || view.IsDissolving || Simulation?.GetUnit(view.UnitId) != null)
                yield break;
            if (view.BeginBuildingCollapse())
            {
                // The one-shot shard batch owns its own lifetime, not the dying unit or its video.
                RemoveDissolvedView(view);
                yield break;
            }
            view.BeginDeathDissolve();
            float elapsed = 0f;
            while (elapsed < fadeSeconds && view != null)
            {
                elapsed += Time.deltaTime;
                view.SetDissolveAlpha(elapsed / fadeSeconds);
                yield return null;
            }
            RemoveDissolvedView(view);
        }

        private void RemoveDissolvedView(UnitView view)
        {
            if (view == null) return;
            _retiringViews.Remove(view);
            _latestSkillPoses.Remove(view.UnitId);
            view.DisposeVideoPlayback();
            _overheadBars?.Unregister(view);
            if (_views.TryGetValue(view.UnitId, out var current) && current == view)
            {
                _customProjectiles.Remove(view.UnitId);
                _views.Remove(view.UnitId);
            }
            Destroy(view.gameObject);
        }

        // ==================== 立牌与队形 ====================

        private VideoStartupMetrics _videoStartupMetrics;

        private void ClearUnitVideos()
        {
            foreach (var view in _views.Values)
                if (view != null) view.DisposeVideoPlayback();
            var videoSummary = _videoStartupMetrics?.Summary();
            if (videoSummary != null) Debug.Log(videoSummary);
            _videoStartupMetrics = null;
            // 场景交叠时只拆本战斗的单位，不能把新场景已借出的输出或解码器一并清掉。
            ActionRtPool.ClearAvailable();
            IdleClipPrewarmPool.Clear();
        }

        private void ClearViews()
        {
            StopAllCoroutines();
            _meaningfulActionInFlight = 0;
            _filterFadeCo = null;
            ClearConfirmedPresentation();
            ClearTickSkillVisuals();
            ClearOutroCues();
            ClearUnitVideos(); // Destroy 延迟到帧末，视频输出在清理池前同步撤下。
            if (_viewRoot != null)
            {
                for (int i = _viewRoot.childCount - 1; i >= 0; i--)
                {
                    var child = _viewRoot.GetChild(i).gameObject;
                    child.SetActive(false);
                    Destroy(child);
                }
            }
            _arrowPool.Clear();
            _buildingEffectsRoot = null;
            _views.Clear();
            _unitNames.Clear(); // 战斗语音身份表随场同清（unitId 跨局不复用，残留只会污染下一次抢话权重）
            _voiceDirector?.Reset(); // 冷却/待播不跨局
            _customProjectiles.Clear(); // per-unit 专属弹射物随场同清（与 _views 同生命周期）
            _overheadBars?.ClearAll(); // 头顶条随单位同清（屏幕空间层）
            _fog?.Clear(); //：探索集/雾面/隐藏态随场同清
        }

        /// <summary>层级→眷属判定（命座徽章门控数据）：快照 tier 优先（0=未填回落星级换算，
        /// 与 BattleHud.TierOfUnit 同口径——沙盒 TierOverrideStars 覆盖随快照 tier 生效）。
        /// **眷属批：建筑一律不算眷属**——本判定同时驱动「立牌缩到 70% / 头顶条 0.7 无刻度」，
        /// 低星建筑（西风旗帜/猎鹿人餐馆）不该被当小兵缩小</summary>
        private bool ResolveIsFamiliar(UnitState state)
        {
            if (state == null) return false;
            bool tierFamiliar = state.tier != 0
                ? (UnitTier)state.tier == UnitTier.Familiar
                : _unitConfig != null && Enum.TryParse<UnitName>(state.unitName, out var n)
                  && _unitConfig.TryGetUnitData(n, out var d0)
                  && UnitTierHelper.FromStars(d0.starLevel) == UnitTier.Familiar;
            if (!tierFamiliar) return false;
            if (_unitConfig == null || !Enum.TryParse<UnitName>(state.unitName, out var name)
                || !_unitConfig.TryGetUnitData(name, out var d)) return true; // 无配置=按 tier 结果
            return d.unitType != UnitType.Building;
        }

        internal (Quaternion Facing, float Tilt) StandeeOrientation => (_billboardRotation, 立牌后倾角);

        internal float DeploySpriteHeight(UnitConfig.UnitData data)
        {
            bool familiar = data.unitType != UnitType.Building && UnitTierHelper.FromStars(data.starLevel) == UnitTier.Familiar;
            return UnitView.StandeeCanvasHeight(StandeeScale(data, familiar), data.立牌主体占比);
        }

        private float StandeeScale(UnitConfig.UnitData data, bool familiar)
            => (data?.立牌图 != null ? 全身立牌放大倍数 : 1f) * (data?.额外缩放 ?? 1f)
                * (familiar ? BattleMetrics.FamiliarVisualScale : 1f);

        private void CreateView(UnitState state, bool fromSnapshot = true, int? snapshotTick = null)
        {
            if (_views.ContainsKey(state.unitId)) return;

            // 客户端只依快照与共享配置建场（不触 Host 逻辑对象）；配置经 [Autowired] 注入（Y10）
            // 灵魂（决策九十一）：幽灵形态（冰蓝半透明+幽浮+柔光晕）+待机动画视频（
            // 「灵魂应当用其待机动画，而不是静态的待机立牌」——曾「跳视频省解码器」已废）、
            // 维度视角门（主世界默认隐藏——地脉视角现身）；动作片预热仍跳（灵魂无行动）
            bool isSoul = state.isSoul != 0;

            Sprite avatar = null;
            VideoClip idleVideo = null;
            SkillConfig.SkillData moveVideo = null;
            var prewarmClips = new List<VideoClip>(); // 动作片预热线（决策四十五）：本单位全部技能动作视频（含 Move）
            float idleContentRatio = 1f; // UnitData.立牌主体占比（待机片人物主体占片高；1=不折算画布留白）
            float hoverHeight = 0f; // UnitData.离地高度（飞行/悬浮单位纸片人整体上浮）
            float standForward = 0f; // UnitData.立牌前移（俯视立牌视觉重心补偿，0=不移动）
            GameObject buildingModel = null; // UnitData.建筑模型（配置后以 3D 替代纸片立牌）
            float buildingModelWidth = 1f;
            Sprite attackStand = null;      // UnitData.攻击立牌图（程序化动作：攻击瞬间换的姿态立牌）
            bool paperdollAction = false;   // UnitData.立牌程序化动作（低成本眷属表现）
            UnitConfig.UnitData unitData = null;
            if (_unitConfig != null && Enum.TryParse<UnitName>(state.unitName, out var unitName) &&
                _unitConfig.TryGetUnitData(unitName, out unitData))
            {
                _unitNames[state.unitId] = unitName; // 战斗语音：命令只带 unitId，这里登记角色身份
                // 全身立牌（立牌图）人物占比小，按 Inspector 倍数整体放大；缺立牌图的单位回落头像原尺寸
                avatar = unitData.立牌图 != null ? unitData.立牌图 : unitData.avatar;
                // （单位名世界空间文本已随 命座徽章批退役——名字显示改血条上方命座数字）
                // 立牌循环动画（B-S3 视频路线）：视频（绿幕+运行时 ChromaKey 抠色）；null=静态立牌兜底
                // （序列帧路线——全库移除，旧尝试遗留零单位在用）。
                // 移动循环片=per-skill（决策四十四「尽可能统一」：Move 型技能 SkillData.动作视频，
                // SkillCast 登记+Move 片起止消费——不走单位级字段）
                // **灵魂同享待机动画视频**：tint 走 ChromaKey _Color、幽浮/光晕/
                // 无底座盘链对视频路径全兼容（RefreshTint 单源）；灵魂=+1 解码器属接受成本
                idleVideo = unitData.立牌动画视频;
                // 只登记可能用到的动作片；灵魂无行动，跳过动作片预热。
                if (!isSoul && idleVideo != null && unitData.skills != null)
                    foreach (var s in unitData.skills)
                    {
                        var d = s != null ? s.data : null;
                        if (d?.当前动作片 == null) continue;
                        if (!prewarmClips.Contains(d.当前动作片)) prewarmClips.Add(d.当前动作片);
                        if (moveVideo == null && d.skillType == SkillType.Move) moveVideo = d;
                    }
                idleContentRatio = unitData.立牌主体占比;
                hoverHeight = unitData.离地高度;
                standForward = unitData.立牌前移;
                buildingModel = unitData.建筑模型;
                buildingModelWidth = unitData.建筑模型宽度;
                attackStand = unitData.攻击立牌图;
                paperdollAction = unitData.立牌程序化动作;
                if (unitData.专属弹射物 != null && !isSoul) // per-unit 专属弹射物登记（命中/消散/箭雨三路消费——灵魂无弹射路径不登记）
                    _customProjectiles[state.unitId] = (unitData.专属弹射物,
                        unitData.专属弹射物缩放 > 0f ? unitData.专属弹射物缩放 : 1f,
                        unitData.专属弹射物旋转速度);
            }

            var team = (TeamType)state.team;
            // 眷属档（眷属批）：立牌整体 70% + 头顶条整体 0.7 且无刻度（体现「比伙伴低廉」）。
            // 一次解析两处复用（建场缩放 / 命座徽章显隐同源），避免重复查配置
            bool familiarTier = ResolveIsFamiliar(state);
            // 有房间玩家色时底座用房间色；调试直开时按本端队伍兜底。
            string localPlayerId = _localPlayerIdResolver?.Invoke();
            var localTeam = string.IsNullOrEmpty(localPlayerId) ? TeamType.A : _teamOfResolver?.Invoke(localPlayerId) ?? TeamType.A;
            var unitColor = _playerColorOf?.Invoke(state.playerId)
                ?? (team == localTeam ? Palette.我方主色 : Palette.敌方主色);
            var view = UnitView.Create(_viewRoot, state.unitId, avatar, unitColor,
                _billboardRotation, 立牌后倾角, state.hp, state.maxHp,
                // 眷属立牌整体缩到 70%（「眷属单位要缩小为 70%」）——判定圆柱另有
                // FamiliarCylinderDiameter=0.35（BattleMetrics 单源，随快照下发），两者互相独立
                StandeeScale(unitData, familiarTier), idleVideo, hoverHeight,
                state.cylinderDiameter, standForward, buildingModel, buildingModelWidth,
                idleContentRatio, attackStand, paperdollAction); // per-unit 受击圆柱直径（协议核心批：快照真源与 Host 判定同源——眷属快照已解析为 0.35）；立牌前移（俯视立牌格心视觉补偿）；主体占比（尺寸归一化）；攻击立牌图+程序化动作（低成本眷属表现）
            bool followsSurface = !isSoul && hoverHeight <= 0f && unitData?.unitType != UnitType.Building
                && (unitData?.normalMoveType ?? ForceType.Walk) == ForceType.Walk;
            view.BindGrounding(_board, followsSurface);
            view.SetVideoStartupMetrics(_videoStartupMetrics);
            view.OwnerPlayerId = state.playerId; // 归属身份（血条三色批：三色模式按自己/队友/敌分档判定）
            view.OwnerTeam = team;
            // 维度渲染层（泄漏修复 A）：单位渲染件整树挂维度层——相机 cullingMask
            // 单开关管全部单位 3D；按 state.dimension 落层（灵魂=LeyLine、主世界=Main；霜月=新枚举自动纳入）
            SetViewDimensionLayer(view.transform, (BattleDimension)state.dimension);
            view.Cell = state.position;
            view.SetCorpseVisual(state.isCorpse != 0);
            view.SetFrozenVisual(state.isFrozen != 0, animate: false);
            view.SetAttachedElement((ElementType)state.dyedElement); // 附着元素（建场权威态）
            view.SetEnergy(state.energy, state.maxEnergy); // 元能（建场权威态；B6a）
            view.SetSanity(state.sanity); // 理智（建场权威态；歌声之环批）
            view.SetConstellation(state.constellation, ResolveIsFamiliar(state)); // 命座+眷属（命座徽章批）
            view.SetBuffs(state.buffs);
            view.SetEquipment(state.weaponItem, state.weaponDurability, state.accessoryItems,
                state.accessoryDurability); // 装备态（建场权威态；装备批）
            view.ApplyPosition(UnitCmToWorld(state.PosXCm(), state.PosZCm()));
            _views[state.unitId] = view;
            if (isSoul)
            {
                // 灵魂形态落地（决策九十一）：冰蓝半透明+幽浮+柔光晕（参数=Inspector「地脉灵魂表现」段）
                view.SetSoulVisual(灵魂漂浮幅度, 灵魂漂浮速度, 灵魂立牌不透明度, 灵魂光晕不透明度);
            }
            var hpBarColor = view.IsSoulView
                ? (Palette?.灵魂蓝 ?? view.OwnerColor) // 灵魂的血条是蓝色倒计时，不参与敌我配色。
                : (_hpBarColorOf?.Invoke(view) ?? view.OwnerColor);
            view.SetOutlineBaseColor(hpBarColor);
            if (unitData != null && unitData.unitType == UnitType.Building)
            {
                var dimension = view.DimensionView;
                var originCell = view.Cell;
                string id = view.UnitId;
                if (_buildingEffectsRoot == null)
                {
                    _buildingEffectsRoot = new GameObject("Building effects").transform;
                    _buildingEffectsRoot.SetParent(_viewRoot, false);
                }
                view.ConfigureBuilding(_buildingEffectsRoot, ViewCamera,
                    () => _currentDimension == dimension && (view != null
                        ? !view.IsFogHidden && !view.IsDimensionHidden
                        : _fog == null || _fog.IsUnitVisibleAt(team, id, originCell)),
                    unitData.unitName, unitData.tags != null && Array.IndexOf(unitData.tags, UnitTag.Core) >= 0,
                    unitData.buildingEmission);
            }
            // 维度视角门建场初始化：地脉视角期间入场的主世界单位（部署/召唤）
            // 3D 被 cullingMask 隐藏，但 Overlay 头顶条/伤害数字不经相机——漏设 IsDimensionHidden=
            // 消费方逐帧重估恒显=「凭空出现血条」根因（仅灵魂分支设，主世界分支漏）。
            // 幂等早退：主世界视角建场零开销。详案=docs/14 §174
            view.SetDimensionVisible(view.DimensionView == _currentDimension);
            if (!fromSnapshot) _fog?.OnUnitSummoned(state); // 首帧隐藏必须早于开工尘光。
            if (prewarmClips.Count > 0)
                view.PrewarmActionClips(prewarmClips); // 只准备解码器；首帧显现由当前播放请求负责。
            RegisterMoveVideo(view, moveVideo, releaseRate: 1f);
            EnsureOverheadBars().Register(view, hpBarColor);
            if (unitData != null && unitData.unitType == UnitType.Building)
            {
                view.SetNightEmission(_daylight.Lamps);
                view.SyncBuildingUpgrades(state.buildingUpgradeIds);
                view.SetConstructionState(state, snapshotTick ?? CurrentTick, fromSnapshot);
                if (snapshotTick == 0 && unitData.unitName == UnitName.ProtocolCore) view.WakeProtocolCore();
            }
        }

        /// <summary>单位渲染树挂维度层（泄漏修复 A； 泛化 dimension 落层）——与
        /// BattleViewFactory.DimensionLayerName 同源；层未配置（<0）静默退回旧行为
        /// （IsDimensionHidden 逐单位门仍在，双保险）</summary>
        private static void SetViewDimensionLayer(Transform root, BattleDimension dimension)
        {
            int layer = LayerMask.NameToLayer(BattleViewFactory.DimensionLayerName(dimension));
            if (layer < 0) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

    }
}
