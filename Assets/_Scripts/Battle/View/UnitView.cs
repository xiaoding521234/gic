using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;
using GIC.Data;
using GIC.Tool;
using GIC.UI;
namespace GIC.Battle
{


    /// <summary>
    /// 单位立牌表现（双端同构表现层：Snapshot 建场、Segment 驱动动画，不持逻辑状态）。
    /// 风格参考饥荒：2D 立牌 + 底座投影；格子表现尺寸明显大于单位立牌。
    /// 立牌朝向 = 饥荒式"斜插卡片"：yaw 跟随相机（root，billboard），绕底边固定后倾（2026-09-18 拍板，
    /// 35°=90°−55°俯角，立牌面正对相机视线——完全垂直会被俯角透视压扁，与饥荒观感差异大的根因）。
    /// 头顶血条/元能条/命座徽章/Buff 图标=屏幕空间层 BattleOverheadBars 显示（2026-09-24 拍板原神式
    /// +2026-10-06 拍板「血条上名字改命座数字、能量条下方 Buff 图标」——名字与旧世界空间 Buff 徽章
    /// 行随本批退役），本组件只持数据（Hp/MaxHp/Energy/命座/眷属/Buffs/AttachedElement/
    /// OverheadBarAnchor）；Buff 变更经 BuffRevision 版本号驱动层侧重建。
    /// </summary>
    public partial class UnitView : MonoBehaviour
    {
        public string UnitId { get; private set; }
        public BattleCell Cell { get; set; }
        public bool IsCorpse { get; private set; }
        private bool _deathDissolve;
        private bool HoldDeathPose => IsCorpse || _deathDissolve;

        private Renderer _avatarRenderer;
        private BuildingModelView _buildingModel;
        private Transform _baseDisc;
        private Transform _baseDiscOutline; // 底座盘不透明黑描边环（2026-10-06 拍板；尸体压扁随盘同步）

        // 迷雾批（2026-10-17）：渲染器引用缓存 + **意图态**——迷雾隐藏是覆盖层（intent && !IsFogHidden）
        private MeshRenderer _videoRenderer;
        private MeshRenderer _baseDiscRenderer;
        private MeshRenderer _baseDiscOutlineRenderer;
        private bool _spriteVisible = true; // 没有可用视频帧或快照时显示静态立牌。
        private bool _videoVisible;         // 仅首帧确认后或存在有效快照时显示。

        /// <summary>迷雾隐藏态（迷雾批 2026-10-17）：所在格未探索的敌方单位=渲染件全禁
        /// （立牌 sprite/视频 quad/底座盘/描边环——MeshRenderer.enabled 先例=部署过渡，**勿动
        /// GameObject 激活态**防 VideoPlayer 停摆）；头顶条/选中标记等屏幕件由消费方按本态自隐。
        /// 我方/队友单位恒不隐藏。隐藏期间保留播放进度、释放画面与解码器，重新可见时按当前动作恢复。</summary>
        public bool IsFogHidden { get; private set; }

        /// <summary>迷雾隐藏开关（幂等；状态不变直通）</summary>
        public void SetFogHidden(bool hidden)
        {
            if (IsFogHidden == hidden) return;
            IsFogHidden = hidden;
            ApplyRenderables();
            UpdateVideoPlayback();
        }

        // ==================== 地脉灵魂形态 + 维度视角（决策九十一，2026-10-25） ====================

        /// <summary>灵魂视图标记（BattlePlayer.CreateView 按 UnitState.isSoul 调 SetSoulVisual 落地）：
        /// 幽灵立牌=冰蓝半透明 tint（RefreshTint 单源链最高优先级，ChromaKey _Color 同语义）+倾斜组正弦
        /// 幽浮+柔光晕；无底座盘/描边环（幽灵不落地）；待机动画视频与活体同享（2026-10-26 拍板——
        /// 曾「静态立牌省解码器」已废）。与 IsFogHidden 同为渲染件意图覆盖层</summary>
        public bool IsSoulView { get; private set; }

        /// <summary>单位所在维度视图（2026-10-26 fix-batch2 ②a 泛化：灵魂=LeyLine、其余=MainWorld；
        /// 未来霜月相位单位随 SetSoulVisual 同族入口落值。维度视角门/渲染层/头顶条门全按本属性判定
        /// （替代 IsSoulView 二元判——灵魂语义仍由 IsSoulView 承载）</summary>
        public BattleDimension DimensionView { get; private set; } = BattleDimension.MainWorld;

        /// <summary>维度视角隐藏态（决策九十一）：**灵魂=主世界视角隐藏、主世界单位=地脉视角隐藏**
        /// （BattlePlayer.SetDimensionView 切换写入——「地脉视角只显示灵魂+地形」拍板）。与
        /// IsFogHidden 同为覆盖层（ApplyRenderables 单出口 && 语义）；头顶条/弹字等屏幕件由
        /// 消费方按本态自隐（BattleOverheadBars L243 同款门）</summary>
        public bool IsDimensionHidden { get; private set; }

        /// <summary>灵魂柔光晕（倾斜组子级 SpriteRenderer——软圆程序纹理，与立牌同平面随幽浮同漂）</summary>
        private SpriteRenderer _soulGlowRenderer;
        private float _soulBobBaseY;      // 幽浮基准（倾斜组局部 y=hoverHeight，SetSoulVisual 捕获）
        private float _soulBobPhase;      // 幽浮相位（建件随机=多灵魂错开）
        private float _soulBobAmplitude = 0.05f;
        private float _soulBobSpeed = 22f; // 度/秒
        private float _soulTintAlpha = 0.55f;

        /// <summary>灵魂形态落地（BattlePlayer.CreateView 唯一调用）：tint/幽浮/光晕三件参数由
        /// BattlePlayer Inspector「地脉灵魂表现」段注入（中文可调）；幂等（重复调用直通）</summary>
        public void SetSoulVisual(float bobAmplitude, float bobSpeed, float tintAlpha, float glowAlpha)
        {
            if (IsSoulView) return;
            IsSoulView = true;
            DimensionView = BattleDimension.LeyLine; // 维度视图泛化（②a）：灵魂恒地脉
            _soulBobAmplitude = bobAmplitude;
            _soulBobSpeed = bobSpeed;
            _soulTintAlpha = tintAlpha;
            _soulBobPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            if (_tiltGroup != null) _soulBobBaseY = _tiltGroup.localPosition.y;
            // 柔光晕：软圆程序纹理（BattleViewFactory 静态缓存）挂倾斜组——立牌中心微后（+z 离相机）、
            // 立牌同排序层低一位（Avatar-1=灵魂光晕恒垫在立牌之下）；尺寸随立牌显示高
            if (_tiltGroup != null)
            {
                var glowGo = new GameObject("SoulGlow");
                glowGo.transform.SetParent(_tiltGroup, false);
                glowGo.transform.localPosition = new Vector3(0f, _avatarDisplayHeight * 0.5f, 0.02f);
                _soulGlowRenderer = glowGo.AddComponent<SpriteRenderer>();
                _soulGlowRenderer.sprite = BattleViewFactory.SoulGlowSprite();
                var glowColor = Palette.灵魂蓝;
                glowColor.a = glowAlpha;
                _soulGlowRenderer.color = glowColor;
                _soulGlowRenderer.sortingOrder = BattleMetrics.AvatarSortingOrder - 1;
                float s = _avatarDisplayHeight * 1.3f;
                glowGo.transform.localScale = new Vector3(s, s, 1f);
            }
            RefreshTint();
            ApplyRenderables();
        }

        /// <summary>维度视角可见性开关（幂等；visible=false=整单位渲染件隐藏——灵魂在主视角/
        /// 主世界单位在地脉视角）</summary>
        public void SetDimensionVisible(bool visible)
        {
            if (IsDimensionHidden == !visible) return;
            IsDimensionHidden = !visible;
            ApplyRenderables();
            UpdateVideoPlayback();
        }

        /// <summary>渲染件统一落地单出口（迷雾批+维度批）：sprite/视频按意图态、盘/环恒意图真——
        /// 全部「&& !IsFogHidden && !IsDimensionHidden」双覆盖（迷雾=敌方探索态、维度=视角切换）；
        /// 灵魂的盘/环恒禁（幽灵不落地）；光晕随灵魂意图。重新可见时先显示可用兜底，再等待视频首帧。</summary>
        private void ApplyRenderables()
        {
            if (_buildingModel != null) _buildingModel.SetVisible(!IsFogHidden && !IsDimensionHidden && !_buildingFractured);
            if (_avatarRenderer != null) _avatarRenderer.enabled = _spriteVisible && !IsFogHidden && !IsDimensionHidden && !_buildingFractured;
            if (_videoRenderer != null) _videoRenderer.enabled = _videoVisible && !IsFogHidden && !IsDimensionHidden && !_buildingFractured;
            if (_baseDiscRenderer != null) _baseDiscRenderer.enabled = !IsFogHidden && !IsDimensionHidden && !IsSoulView && !_buildingFractured;
            if (_baseDiscOutlineRenderer != null) _baseDiscOutlineRenderer.enabled = !IsFogHidden && !IsDimensionHidden && !IsSoulView && !_buildingFractured;
            if (_soulGlowRenderer != null) _soulGlowRenderer.enabled = !IsFogHidden && !IsDimensionHidden;
            SetFrostBurstVisibility();
        }
        private Color _baseColor = Color.white;

        /// <summary>受击圆柱直径（协议核心批 2026-09-29：per-unit 受击体——Create 传入，0=回落全局 0.42；
        /// 底座圆盘可视化同源=视觉即判定；OrbitBeamsWorld 选中弧光贴紧折算消费 BattleHud）</summary>
        private float _cylinderDiameter = BattleMetrics.UnitCylinderDiameter;
        public float CylinderDiameter => _cylinderDiameter;

        private int _hp;
        private int _maxHp;

        /// <summary>命座等级（快照权威同步，UnitState.constellation；BattleOverheadBars 命座徽章消费
        /// ——眷属/0命不显示、满命彩色渐变）</summary>
        public int ConstellationLevel { get; private set; }

        /// <summary>眷属（UnitTier.Familiar——命座徽章不显示的层级门控；快照 tier 0=未填回落星级换算）</summary>
        public bool IsFamiliar { get; private set; }

        /// <summary>底座和血条「玩家色」模式使用的归属玩家色。</summary>
        public Color OwnerColor => _baseColor;

        /// <summary>归属玩家 Id / 队伍（2026-10-15 血条三色批：血条颜色「三色模式」需按
        /// 自己/队友/敌三档分色——本端视角判定需单位身份；CreateView 建场时由 BattlePlayer 填写）</summary>
        public string OwnerPlayerId;
        public TeamType OwnerTeam;

        /// <summary>当前血量/上限（BattleOverheadBars 每帧拉取）</summary>
        public int Hp => _hp;
        public int MaxHp => _maxHp;

        /// <summary>头顶条锚点（世界坐标，含 55° 后仰偏移——血条/命座/Buff 行整簇以此为基准）</summary>
        public Vector3 OverheadBarAnchor =>
            _buildingModel != null ? transform.position + Vector3.up * OverheadRowY(HpBarY)
            : _tiltGroup != null ? _tiltGroup.TransformPoint(new Vector3(0f, OverheadRowY(HpBarY), 0f)) : transform.position;

        // Buff 状态（快照权威 + ApplyBuff/RemoveBuff 命令增量；**数据载体**——视觉归 BattleOverheadBars
        // 屏幕空间层〔能量条下方图标行，2026-10-06 拍板〕，本类不再建世界空间徽章〔旧名字/Buff 徽章行
        // 随命座徽章批退役〕；BuffRevision 每次变更递增=层侧重建触发器）
        private readonly List<BuffState> _buffs = new List<BuffState>();

        /// <summary>当前 Buff 列表（BattleOverheadBars 消费；引用勿改——增删走 Set/Apply/Remove 三口）</summary>
        public IReadOnlyList<BuffState> Buffs => _buffs;

        /// <summary>Buff 数据版本号（每次变更递增——BattleOverheadBars 比对后重建图标行，零签名拼串）</summary>
        public int BuffRevision { get; private set; }

        // 装备状态（装备批 2026-10-18：快照权威 + EquipItem/UnequipItem 命令增量——**数据载体**，
        // 视觉归 BattleOverheadBars〔血条右侧图标行，同 Buff 图标行模式〕；EquipRevision 递增=重建触发器）
        private readonly List<EquipBadgeState> _equips = new List<EquipBadgeState>();

        /// <summary>当前装备列表（BattleOverheadBars 消费：武器在前+配件按槽序；引用勿改）</summary>
        public IReadOnlyList<EquipBadgeState> Equips => _equips;

        /// <summary>装备数据版本号（每次变更递增——BattleOverheadBars 比对后重建装备图标行）</summary>
        public int EquipRevision { get; private set; }

        // 元素附着（快照权威 + ElementAttach 命令增量，2022-09-22 接线）；视觉归 BattleOverheadBars（血条左缘，
        // 2026-09-24 随血条同改屏幕空间），此处只存状态
        private ElementType _attachedElement = ElementType.Physical;

        /// <summary>当前附着元素（Physical=无附着；BattleOverheadBars 每帧拉取）</summary>
        public ElementType AttachedElement => _attachedElement;

        /// <summary>立牌倾斜组（AvatarTilt：原点=格面底边，绕底边后仰）——血条/名字/Buff 行全部挂入，
        /// 与立牌同一平面同一旋转轴（2026-09-18 用户拍板：头顶信息一律随立牌倾斜）</summary>
        private Transform _tiltGroup;

        /// <summary>立牌后倾角缓存</summary>
        private float _tiltDegrees = BattleViewFactory.StandeeTiltDegrees;

        /// <summary>立牌底世界高度（含悬浮离地——AvatarTilt 世界 y；无倾斜组回落根 y）：箭矢等贴牌
        /// 视觉件的起算基准——投射物箭高从立牌底起算=预览贴地坐标系校准值实战直接复用
        /// （2026-10-05 箭高校准悬浮锚定：UnitView 根只到格面，悬浮在 AvatarTilt 子物体上）</summary>
        public float AvatarBaseWorldY => _tiltGroup != null ? _tiltGroup.position.y : transform.position.y;

        /// <summary>投射物发射弓位锚点（2026-10-05 十轮定案「箭和立牌同一平面」）：把「箭高」（**面内语义**=
        /// tiltGroup 局部 y，时轮预览贴弓直读）沿面片取世界点=**箭矢飞行起点本体**；BattlePlayer 终点 z
        /// 同加面前伸量→两端同面同深=东西向屏幕水平直线且与立牌共面（六报「斜着飞」根因=当年终点落
        /// 格心、两端深度差所致；八轮「格心起飞+屏幕解算」案被「箭不在立牌平面上」报障推翻——教训=
        /// 两端必须同面同深勿混合）</summary>
        public Vector3 ProjectileOriginWorld(float facialHeight)
        {
            if (_tiltGroup != null)
                return _tiltGroup.TransformPoint(new Vector3(0f, facialHeight, 0f));
            return transform.position + new Vector3(0f, facialHeight, 0f);
        }

        /// <summary>立牌面内显示高度（Create 按 avatarScale 算出；头顶行 Y 以立牌顶为基准 + 原间隙，行尺寸不变）</summary>
        private float _avatarDisplayHeight = AvatarHeight;

        internal const float AvatarHeight = 0.55f;

        // ==================== 立牌朝向（B-S4a 方向镜像，2026-09-29 拍板③：素材统一朝右单份复用） ====================
        // 行动方向 ∈ {上,左上,左,左下} → 朝左（水平镜像），其余 → 朝右；行动后保持（待机延续朝向）；
        // 只翻立牌本体（sprite+视频 quad），名字/Buff 行/底座盘不翻；后续背后刺杀技能可读 FaceLeft
        private bool _faceLeft;
        private Transform _avatarSpriteFlip;      // Avatar sprite（静态立牌渲染器宿主）
        private Vector3 _avatarSpriteFlipBaseScale;
        private Transform _avatarVideoFlip;       // AvatarVideo quad
        private Vector3 _avatarVideoFlipBaseScale;
        private Vector3 _avatarVideoFlipBasePosition; // 视频 quad 基准位（B-S4c 校准：动作片位置偏移的回退锚点）
        // 当前在显视频面（quad 比例/位置的唯一真源，2026-11-09 修「移动片被左右压扁」）：
        // ApplyFacing 旧版翻朝向时直接写回 baseScale（=待机片 448×1074 比例），而移动循环态
        // SetMoveAnimation 幂等早退（同片）不再重设 → 624×954 的跑步片被按待机片比例压到 63.8% 宽。
        // 换片/朝向/回待机三条写 quad 的路径统一改走 ApplyVideoQuadSurface()。
        private VideoClip _surfaceClip;           // null=待机片（用 baseScale 原始比例）
        private float _surfaceScaleComp = 1f;
        private Vector2 _surfaceOffset;
        private bool _surfacePacked;

        // ==================== 程序化立牌动作（2026-11-09 低成本眷属表现，用户拍板） ====================
        // 「对于眷属单位，不需要为每个动作制作视频，只要一个待机静态立牌即可；移动时让立牌上下跳动，
        //  攻击时让立牌旋转一点向前突进又收回，攻击时需要一个新的立牌」——无待机视频的静态立牌单位
        // 启用：移动=正弦跳动、攻击=微倾+突进+换 攻击立牌图。素材统一朝右单份+运行时镜像，突进方向=当前朝向；
        // 位姿只经 ApplyPaperdollPose 一个出口写 Avatar 子物体（跳动与突进合成，互不覆盖）
        [Header("程序化立牌动作（低成本眷属表现，2026-11-09）")]
        [Tooltip("移动时立牌上下跳动的幅度（格；约 0.06=6cm，随单位身高观感微调）")]
        [SerializeField] private float 跳动幅度 = 0.06f;

        [Tooltip("移动时立牌上下跳动的角速度（弧度/秒；8≈1.3Hz 小跑节奏）")]
        [SerializeField] private float 跳动角速度 = 8f;

        [Tooltip("攻击时立牌向前突进的距离（格）")]
        [SerializeField] private float 攻击突进距离 = 0.3f;

        [Tooltip("攻击时立牌前倾角度（度；绕脚底旋转，正值=朝行动方向前倾）")]
        [SerializeField] private float 攻击倾斜角度 = 9f;

        private bool _paperdollAction;          // 程序化动作已启用（有静态立牌且无待机视频）
        private Sprite _paperdollIdleSprite;    // 待机立牌（攻击结束换回）
        private Sprite _paperdollAttackSprite;  // 攻击姿态立牌（null=只倾身突进不换图）
        private Vector3 _paperdollBaseLocalPos; // Avatar 子物体基准 localPosition（位姿叠加锚点）
        private bool _paperdollMoving;          // 移动态意图（SetMoveAnimation 驱动）
        private float _paperdollBobPhase;       // 跳动相位
        private float _paperdollBobWeight;      // 跳动混合权重 0~1（起步/停步平滑，防跳变）
        private float _paperdollLungeX;         // 攻击突进位移（未乘朝向；正=朝行动方向）
        private float _paperdollLungeTilt;      // 攻击前倾角（度，已含朝向符号=最终世界旋转）
        private float _paperdollAttackElapsed, _paperdollAttackDuration, _paperdollAttackDirection;

        /// <summary>灵魂立牌 tint（决策九十一）：灵魂蓝（BattlePalette 单源）×灵魂立牌不透明度
        /// （BattlePlayer Inspector 注入）——半透明冰蓝「认出是谁的灵魂」；消散淡出随
        /// _dissolveAlpha 末端乘（RefreshTint 单源链）</summary>
        private Color SoulTint()
        {
            var c = Palette.灵魂蓝;
            c.a = _soulTintAlpha;
            return c;
        }

        private void Update()
        {
            UpdatePaperdollAction();
            if (IsSoulView && _tiltGroup != null)
            {
                _soulBobPhase += Time.deltaTime * _soulBobSpeed * Mathf.Deg2Rad;
                var bobPos = _tiltGroup.localPosition;
                _tiltGroup.localPosition = new Vector3(bobPos.x,
                    _soulBobBaseY + Mathf.Sin(_soulBobPhase) * _soulBobAmplitude, bobPos.z);
            }
            AdvanceFrost();
            UpdateVideoPlayback();
        }


        // ==================== 程序化立牌动作（2026-11-09 低成本眷属表现） ====================

        /// <summary>启用程序化立牌动作（BattlePlayer 建场按 UnitData.立牌程序化动作 调用）：
        /// 移动=立牌上下跳动、攻击=微倾+向前突进再收回（配了 攻击立牌图 则攻击瞬间换姿势）。
        /// 只在无待机视频的静态立牌路径生效（视频单位走动作片、3D 模型单位忽略）；幂等</summary>
        public void EnablePaperdollAction(Sprite attackSprite)
        {
            if (_avatarSpriteFlip == null) return;
            if (_paperdollAction) { _paperdollAttackSprite = attackSprite; return; }
            _paperdollAction = true;
            _paperdollAttackSprite = attackSprite;
            _paperdollIdleSprite = _avatarSprite;
            _paperdollBaseLocalPos = _avatarSpriteFlip.localPosition;
        }

        /// <summary>攻击程序化动作（BattlePlayer SkillCast 分支驱动；该技能无可播动作片时调用）：
        /// 立牌蓄势微退 → 前倾突进 → 收回待机姿势。连击替换上一段动作，不叠加位移。</summary>
        public void PlayPaperdollAttack(float duration)
        {
            if (!_paperdollAction || _avatarSpriteFlip == null || !isActiveAndEnabled || VideoClockPaused) return;
            if (duration <= 0.05f || float.IsNaN(duration) || float.IsInfinity(duration)) duration = 0.42f;
            _paperdollAttackElapsed = 0f;
            _paperdollAttackDuration = duration;
            _paperdollAttackDirection = _faceLeft ? -1f : 1f;
            _paperdollLungeX = _paperdollLungeTilt = 0f;
            if (_paperdollAttackSprite != null && _avatarRenderer != null && _avatarSprite != _paperdollAttackSprite)
                SetAvatarSprite(_paperdollAttackSprite);
            ApplyPaperdollPose();
        }

        private void AdvancePaperdollAttack()
        {
            _paperdollAttackElapsed += Time.deltaTime;
            float t = _paperdollAttackElapsed / _paperdollAttackDuration;
            float sign = _paperdollAttackDirection;
            float lean = -攻击倾斜角度 * sign;
            if (t >= 1f) ResetPaperdollAttackPose();
            else if (t < 0.22f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.22f);
                _paperdollLungeX = -0.2f * 攻击突进距离 * sign * k;
                _paperdollLungeTilt = 0f;
            }
            else if (t < 0.45f)
            {
                float k = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.23f);
                _paperdollLungeX = Mathf.Lerp(-0.2f * 攻击突进距离, 攻击突进距离, k) * sign;
                _paperdollLungeTilt = Mathf.Lerp(0f, lean, k);
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.45f) / 0.5f));
                _paperdollLungeX = Mathf.Lerp(攻击突进距离 * sign, 0f, k);
                _paperdollLungeTilt = Mathf.Lerp(lean, 0f, k);
            }
        }

        private void CancelPaperdollAttack()
        {
            if (!_paperdollAction || _paperdollAttackDuration <= 0f) return;
            ResetPaperdollAttackPose();
            ApplyPaperdollPose();
        }

        private void ResetPaperdollAttackPose()
        {
            _paperdollAttackElapsed = 0f;
            _paperdollAttackDuration = 0f;
            _paperdollLungeX = 0f;
            _paperdollLungeTilt = 0f;
            if (_avatarRenderer != null && _paperdollIdleSprite != null && _avatarSprite != _paperdollIdleSprite)
                SetAvatarSprite(_paperdollIdleSprite);
        }

        /// <summary>跳动推进（Update 每帧；仅程序化动作单位）。权重 0.15 秒内平滑进/出——起步不瞬间弹起、
        /// 停步不瞬间落地；正弦取绝对值=「每次落地再弹起」的廉价小跳观感（对称正弦读作上下浮动）。
        /// 冻结保持当前位，死亡则直接归回待机。</summary>
        private void UpdatePaperdollAction()
        {
            if (!_paperdollAction || _avatarSpriteFlip == null || VideoClockPaused) return;
            float target = _paperdollMoving ? 1f : 0f;
            if (!Mathf.Approximately(_paperdollBobWeight, target))
                _paperdollBobWeight = Mathf.MoveTowards(_paperdollBobWeight, target, Time.deltaTime * 6f);
            if (_paperdollBobWeight > 0f)
                _paperdollBobPhase += Time.deltaTime * 跳动角速度;
            if (_paperdollAttackDuration > 0f) AdvancePaperdollAttack();
            ApplyPaperdollPose();
        }

        /// <summary>立牌位姿单出口（跳动 + 攻击突进 + 绕脚底前倾合成）：绕脚底旋转=旋转 sprite 后在
        /// 父空间补 (−h/2·sinθ, −h/2·(1−cosθ)) 位移（h=立牌画布高），立牌底部不离开原地——
        /// 若绕 sprite 中心转，立牌会像绕腰折断</summary>
        private void ApplyPaperdollPose()
        {
            if (_avatarSpriteFlip == null) return;
            float bob = Mathf.Abs(Mathf.Sin(_paperdollBobPhase)) * 跳动幅度 * _paperdollBobWeight;
            float h2 = _paperdollBaseLocalPos.y; // sprite 画布半高（旋转轴=脚底所在的原点）
            float rad = _paperdollLungeTilt * Mathf.Deg2Rad;
            // 绕脚底旋转的等价位移：C' = C + (0,−h2) − R·(0,−h2) = (−h2·sinθ, −h2·(1−cosθ))
            var pivotFix = new Vector2(-h2 * Mathf.Sin(rad), -h2 * (1f - Mathf.Cos(rad)));
            var pos = _paperdollBaseLocalPos
                + new Vector3(_paperdollLungeX + pivotFix.x, bob + pivotFix.y, 0f);
            var rot = Quaternion.Euler(0f, 0f, _paperdollLungeTilt);
            // 归位态零写入（上百个单位逐帧写 transform=矩阵重算白烧；值相同时直接跳过）
            if ((_avatarSpriteFlip.localPosition - pos).sqrMagnitude < 1e-10f &&
                Mathf.Abs(Quaternion.Dot(_avatarSpriteFlip.localRotation, rot)) > 0.9999999f)
                return;
            _avatarSpriteFlip.localPosition = pos;
            _avatarSpriteFlip.localRotation = rot;
        }


        /// <summary>视频 quad 比例/位置单出口（2026-11-09 修「芭芭拉移动片被左右压扁」）：
        /// 按「当前在显片」（_surfaceClip，null=待机片）重算宽高比、comp 补偿与位置偏移，朝向翻转只改符号。
        /// 旧版 ApplyFacing 直接写 baseScale（待机片比例）——移动循环态 SetMoveAnimation 幂等早退（同片）
        /// 不再重设，624×954 的跑步片被按 448×1074 的比例显示，横向压到 63.8%。
        /// 首帧确认后换片/朝向翻转/回待机统一走此方法，准备期间保持旧画面的比例。</summary>
        private void ApplyVideoQuadSurface()
        {
            if (_avatarVideoFlip == null) return;
            float sign = _faceLeft ? -1f : 1f;
            if (_surfaceClip != null && _surfaceClip.height > 0)
            {
                // 打包片 aspect 修正：clip 含上下两区（打包高=1.5×色彩区高）——色彩区才对 quad 宽负责
                float aspect = _surfaceClip.width / (float)_surfaceClip.height;
                if (_surfacePacked) aspect *= 1.5f;
                float comp = _surfaceScaleComp > 0f ? _surfaceScaleComp : 1f;
                _avatarVideoFlip.localScale = new Vector3(
                    sign * _avatarVideoFlipBaseScale.y * aspect * comp,
                    _avatarVideoFlipBaseScale.y * comp,
                    _avatarVideoFlipBaseScale.z);
                // 位置微调（B-S4c 校准）：播放期间偏移基准位，新待机帧确认后才恢复基准位。
                // x 分量随朝向 sign（2026-10-11 凯亚霜袭向左刺报障）：宽幅动作片画布内主体常不居中，
                // 位置偏移本质=把画布内偏置的主体拉回单位锚点——镜像（localScale.x 翻负）沿画布中心轴
                // 翻转，主体偏置随之换侧，补偿方向必须同步翻转。
                _avatarVideoFlip.localPosition = new Vector3(
                    _avatarVideoFlipBasePosition.x + sign * _surfaceOffset.x,
                    _avatarVideoFlipBasePosition.y + _surfaceOffset.y,
                    _avatarVideoFlipBasePosition.z);
            }
            else
            {
                _avatarVideoFlip.localScale = new Vector3(
                    sign * _avatarVideoFlipBaseScale.x,
                    _avatarVideoFlipBaseScale.y,
                    _avatarVideoFlipBaseScale.z);
                _avatarVideoFlip.localPosition = _avatarVideoFlipBasePosition;
            }
            ApplyVideoOutlineCanvas();
        }

        // ==================== 立牌朝向（拍板③：方向镜像） ====================

        /// <summary>当前立牌朝向（朝左=素材水平镜像态；后续背后刺杀等方向判定技能读此值，权威态届时随 B7 进快照）</summary>
        public bool FaceLeft => _faceLeft;

        /// <summary>设置立牌朝向（2026-09-29 拍板③）：faceLeft=true 立牌本体水平镜像（素材统一朝右，反方向不生成第二份）；
        /// 幂等；只翻 sprite 与视频 quad（负 localScale.x——视频 shader 已 Cull Off 防翻面剔除），
        /// 名字/Buff 行/底座盘不动；行动后保持=待机延续朝向</summary>
        public void SetFacing(bool faceLeft)
        {
            if (_faceLeft == faceLeft) return;
            _faceLeft = faceLeft;
            ApplyFacing();
        }

        private void ApplyFacing()
        {
            float sign = _faceLeft ? -1f : 1f;
            if (_avatarSpriteFlip != null)
                _avatarSpriteFlip.localScale = new Vector3(
                    sign * _avatarSpriteFlipBaseScale.x, _avatarSpriteFlipBaseScale.y, _avatarSpriteFlipBaseScale.z);
            // 视频 quad 走「当前在显片」单出口（2026-11-09）：旧版直接写 baseScale=待机片比例，
            // 移动循环态翻朝向后 SetMoveAnimation 幂等早退不再重设 → 跑步片被压扁到 63.8% 宽
            ApplyVideoQuadSurface();
        }

        // 头顶行布局常量（**面内高度**：沿倾斜组 local Y，随立牌后仰；立牌本体 0~_avatarDisplayHeight，
        // 全身放大时行 Y 随立牌顶同步抬高、行自身尺寸不变；HpBarY=头顶条锚点高度——血条/命座徽章/
        // Buff 图标行整簇（屏幕空间层）以此为投影基准；旧名字/Buff 徽章世界空间行随命座徽章批退役）
        private const float HpBarY = 0.66f;

        /// <summary>底座盘不透明度（2026-09-27 拍板半透明投影感：实体色板读作「坑/板」，脚站盘心显陷地
        /// ——主因归圆盘（用户目检）；受击圆柱判定语义不变仅观感透明化。调 0=隐藏盘）</summary>
        private const float 底座盘不透明度 = 0.7f;

        /// <summary>底座盘颜色写入单出口（alpha 恒=底座盘不透明度——冻结/常态回写防满 alpha 复辟实体观感）</summary>
        private static Color WithDiscAlpha(Color c) => new Color(c.r, c.g, c.b, 底座盘不透明度);

        /// <summary>头顶行面内 Y：立牌顶 + 与原 0.55 高版本相同的间隙（全身放大仅抬高位置）</summary>
        private float OverheadRowY(float baseY) => _avatarDisplayHeight + (baseY - AvatarHeight);

        // 配色统一走 BattlePalette 配置资产（2026-09-18 统一化批次；原 static 字面量收口，同语义不同值已对齐）
        private static BattlePalette Palette => BattlePalette.Instance;

        // 世界层运行时材质（工厂出品由本组件持有，OnDestroy 释放——Destroy 物体不销材质，docs/14 §63①）
        private Material _baseDiscMaterial;

        private void OnDestroy()
        {
            DisposeVideoPlayback();
            Destroyed?.Invoke(this);
            if (_baseDiscMaterial != null) Destroy(_baseDiscMaterial);
            if (_videoMaterial != null) Destroy(_videoMaterial); // ChromaKey 材质（调用方持有纪律，docs/14 §63①）
        }

        /// <summary>单位销毁通知（ResidentVideoBudget 注销挂载用，2026-10-16 常驻批）</summary>
        public event Action<UnitView> Destroyed;

        /// <summary>
        /// 创建立牌（纸片面和玩家色底座；头顶条/命座徽章/Buff 图标归屏幕空间层 BattleOverheadBars）
        /// </summary>
        /// <param name="tiltDegrees">立牌后仰角（饥荒式"斜插卡片"：相机固定俯角 55°，立牌向后仰倾角=俯角时
        /// 立牌面恰好正对视线（完全消俯视压扁），与地面夹角=90°−倾角；2026-09-18 两轮目检修正：方向=顶部
        /// 远离相机后仰，正对值=55°）</param>
        /// <param name="hp">初始血量</param>
        /// <param name="maxHp">最大血量</param>
        /// <param name="avatarScale">立牌整体放大倍数（1=头像版原尺寸）：全身立绘人物在图中占比小，放大对齐
        /// 头像版人物观感——底边原点贴地不漂移；头顶条锚点随立牌顶同步抬高、条自身尺寸不变；
        /// B5 判定圆柱与底座不受视觉放大影响</param>
        /// <param name="idleVideo">立牌循环动画视频（B-S3 视频路线：绿幕 mp4+运行时 ChromaKey 抠色；
        /// null=静态立牌兜底；ChromaKey shader 缺失时回落静态立牌。序列帧路线已退役〔2026-10-05 拍板全库移除〕；
        /// 移动循环片不再经此参数（决策四十四：per-skill 登记 SetMoveVideo）</param>
        /// <param name="hoverHeight">立牌离地高度（世界单位=格；UnitData.离地高度，2026-09-27 拍板新增）：
        /// 纸片人整体上浮——飞行/悬浮单位；底座圆盘留地面（受击圆柱可视化=视觉即判定不随浮空）；
        /// 头顶条锚点挂倾斜组随浮空同步抬高</param>
        /// <param name="standForward">立牌前移（格；UnitData.立牌前移，2026-10-14 拍板新增）：倾斜组沿
        /// billboard local -z（朝相机方向）平移——俯视视角立牌（协议核心塔）画面重心偏画布上部，
        /// 格心摆放时俯角观察视觉偏格深处，正值拉近相机补偿；底座圆盘/判定恒留格心不动</param>
        /// <param name="idleContentRatio">待机片主体占比（UnitData.立牌主体占比，2026-11-09 新增）：
        /// 人物主体像素高 ÷ 片高；视频 quad 高按它折算放大（底边仍贴地），把画布留白折掉——
        /// 各角色主体真实同高；0/1=不折算（旧行为）；头顶条锚点不受影响（恒=0.55×额外缩放）</param>
        /// <param name="attackSprite">攻击姿态立牌（UnitData.攻击立牌图，2026-11-09 低成本眷属表现）：
        /// 仅 paperdollAction 生效时用于攻击瞬间换姿势；null=攻击只倾身突进不换图</param>
        /// <param name="paperdollAction">程序化立牌动作（UnitData.立牌程序化动作）：无待机视频的静态立牌
        /// 单位启用「移动上下跳动 + 攻击倾身突进」——视频单位/3D 建筑模型路径自动忽略</param>
        public static UnitView Create(Transform parent, string unitId, Sprite avatar, Color ownerColor,
            Quaternion billboardRotation, float tiltDegrees = BattleViewFactory.StandeeTiltDegrees, int hp = 0, int maxHp = 0,
            float avatarScale = 1f, VideoClip idleVideo = null,
            float hoverHeight = 0f, float cylinderDiameter = 0f, float standForward = 0f,
            GameObject buildingModel = null, float buildingModelWidth = 1f, float idleContentRatio = 1f,
            Sprite attackSprite = null, bool paperdollAction = false)
        {
            var root = new GameObject($"UnitView_{unitId}");
            root.transform.SetParent(parent, false);
            root.transform.rotation = billboardRotation;

            var view = root.AddComponent<UnitView>();
            view.UnitId = unitId;
            view._tiltDegrees = tiltDegrees;
            view._baseColor = ownerColor;

            // 头像立牌：
            // 外层 AvatarTilt 原点=格面底边（旋转轴=底边），内层挂 sprite 居于半高处——
            // 后仰时立牌绕底边倒（底边保持贴地），非绕中心转（那会让底边翘起/插地）。
            // 血条/名字/Buff 行同挂此倾斜组（用户拍板：头顶信息随立牌同平面后仰）。
            // 离地高度（2026-09-27 拍板）：倾斜组整体上浮 hoverHeight——飞行/悬浮单位（安柏=0.5），
            // 底座圆盘是 root 子级不随浮空（受击圆柱可视化=视觉即判定，判定恒在地面格）
            // 立牌前移（2026-10-14 拍板）：倾斜组沿 billboard local -z（朝相机）平移 standForward——
            // 只动立牌体与头顶行，底座圆盘（受击圆柱可视化）恒留格心
            var avatarGo = new GameObject("AvatarTilt");
            avatarGo.transform.SetParent(root.transform, false);
            avatarGo.transform.localPosition = new Vector3(0f, hoverHeight, -standForward);
            avatarGo.transform.localRotation = Quaternion.Euler(tiltDegrees, 0f, 0f);
            view._tiltGroup = avatarGo.transform;

            // 建筑 3D 模型分支（2026-10-28 骑士团总部接入）：模型本体挂 root（不随 55° 倾斜组），
            // 仍保留隐藏的 sprite/视频状态链（RefreshTint/冻结/描边/拾取继续单源驱动）——模型只承接
            // 可见性、着色与消散；头顶行高度改按模型实际显示高（OverheadBarAnchor 建筑分支）
            if (buildingModel != null)
            {
                view._buildingModel = BuildingModelView.Create(root.transform, buildingModel, buildingModelWidth);
                view._avatarDisplayHeight = view._buildingModel.DisplayHeight;
                view._spriteVisible = false; // 兜底立牌意图关（模型路径在显）；ApplyRenderables 统一落地
            }

            var spriteGo = new GameObject("Avatar");
            spriteGo.transform.SetParent(avatarGo.transform, false);
            // 基准 sprite=立牌图/头像（缩放/贴地/头顶行都按它算；格底贴地 → 飞行单位悬停属正确语义）；
            // 缺图兜底（2026-10-06 拍板全位点接入）：立牌图/头像都缺失时=missing_image 占位
            // （bounds 换算按占位图实际尺寸拉伸到标准立牌显示高——强制拉伸语义）
            var baseSprite = MissingImageGuard.Ensure(avatar);

            if (baseSprite != null)
            {
                // 主体占比折算（2026-11-09 尺寸归一化，视频/静态两路同口径）：画布高按「人物主体像素高 ÷
                // 画布高」放大（底边仍贴地），把立牌图里的空白留白折掉——静态立牌单位才能和视频单位
                // 主体真正同高（西风骑士立牌留白 4.4% → 不折算就白白矮一截）。0/1=不折算（旧行为）。
                // 注意：_avatarDisplayHeight 恒=主体真实显示高（头顶条锚点=0.55×额外缩放，不随留白飘高），
                // 只有 sprite 自身的画布高才折算
                float spriteContentRatio = idleContentRatio > 0.05f ? Mathf.Min(idleContentRatio, 1.2f) : 1f;
                float displayHeight = AvatarHeight * avatarScale / spriteContentRatio;
                float worldHeight = baseSprite.bounds.size.y;
                float scale = worldHeight > 0f ? displayHeight / worldHeight : 1f;
                spriteGo.transform.localScale = Vector3.one * scale;
                // sprite 中心置于半高处（外层原点=底边 → 底边贴地、立牌居中于半高）
                spriteGo.transform.localPosition = new Vector3(0f, displayHeight * 0.5f, 0f);
                view._avatarDisplayHeight = AvatarHeight * avatarScale;
                // 朝向镜像锚点（拍板③）：记 base scale 供 SetFacing 翻 x（默认朝右=base 不动）
                view._avatarSpriteFlip = spriteGo.transform;
                view._avatarSpriteFlipBaseScale = spriteGo.transform.localScale;
            }
            view.BuildAvatarRenderer(spriteGo.transform, baseSprite, attackSprite);

            // 立牌循环动画视频（B-S3 视频路线）：绿幕 mp4 → VideoPlayer→RT → ChromaKey quad 运行时抠色。
            // 静态 sprite 保留作冷启动兜底；换片优先保留最后一帧，首帧落地后原子切换。
            // shader 缺失（构建剥离防线）时整块跳过=自然回落静态立牌
            // 建筑 3D 模型路径不走视频立牌（模型本体已替代表现件）
            var videoShader = buildingModel == null && ActionRtPool.ValidClip(idleVideo) ? BattleViewFactory.ChromaKeyShader : null;
            if (videoShader != null && videoShader.isSupported)
            {
                view._spriteVisible = true; // 当前解码器首帧落地前保持静态立牌。
                // 主体占比折算（2026-11-09 尺寸归一化）：quad 高按「人物主体像素高 ÷ 片高」放大、底边仍贴地——
                // 画布里的空白留白不再让角色白矮（安柏待机片留白 0.759 vs 凯亚/芭芭拉 0.973）；
                // 折算后各片主体屏上高 = AvatarHeight×avatarScale×（该片主体占片比 ÷ comp 归一），
                // 头顶条锚点仍用 0.55×额外缩放（=真实身高），色条不随留白飘高
                float contentRatio = idleContentRatio > 0.05f ? Mathf.Min(idleContentRatio, 1.2f) : 1f;
                float videoDisplayHeight = AvatarHeight * avatarScale / contentRatio;
                float videoAspect = idleVideo.height > 0 ? idleVideo.width / (float)idleVideo.height : 1f;
                view._videoMaterial = BattleViewFactory.CreateChromaKeyMaterial();
                view._videoMaterial.mainTexture = null;
                view._videoMaterial.SetVector(PaperdollWidthsId, PaperdollWidths);

                // 锚点保留未扩边的画布尺寸供朝向、脚底和拾取使用；子 quad 单独预留描边空间。
                view._avatarVideoFlip = new GameObject("AvatarVideoAnchor").transform;
                view._avatarVideoFlip.SetParent(view._tiltGroup, false);
                view._avatarVideoFlipBasePosition = new Vector3(0f, videoDisplayHeight * 0.5f, 0f);
                view._avatarVideoFlipBaseScale = new Vector3(videoDisplayHeight * videoAspect, videoDisplayHeight, 1f);
                view._videoRenderer = CreateStandeeQuad(view._avatarVideoFlip, "AvatarVideo", view._videoMaterial);
                var videoGo = view._videoRenderer.gameObject;
                view.ApplyVideoQuadSurface();
                // 只关渲染器，不停用承载播放器的物体。
                view._videoVisible = false;
                view.ApplyRenderables();

                var vp = videoGo.AddComponent<VideoPlayer>();
                view.InitializeVideoPlayback(vp, idleVideo);
            }
            else if (paperdollAction && buildingModel == null)
            {
                // 程序化立牌动作（2026-11-09）：静态立牌单位零素材成本的移动/攻击表现
                view.EnablePaperdollAction(attackSprite);
            }

            // 玩家色底座圆盘（B5 连续判定：受击圆柱的可视化——直径=该单位受击圆柱直径
            // （协议核心批 per-unit：默认 0.42/协议核心 0.8），视觉即判定，docs/18 决策二）。
            // 半透明投影感（2026-09-27 拍板：实体色板读作「坑/板」，
            // 脚站盘心显陷地——主因归圆盘，用户目检归因）；sortingOrder=-1 恒先画于一切 ≥0 透明件
            // （瞄准贴片 0/立牌 10/箭矢 12）之下、焊接水面（-2）之上——**2026-10-06 实证勘正**
            // （sortingOrder 支配 renderQueue：旧「盘 queue3000>水 2999 故盘在水面之上」认知错误，
            // 水面 order 0 时整片盖盘=「圆盘沉水」报障根因，水面已改 -2 收口，docs/14 §123）；
            // 深度上盘=视觉表面（水格含波峰带）+0.02 恒高出波峰——盘沉水观感恒=排序问题非几何
            view._cylinderDiameter = cylinderDiameter > 0f ? cylinderDiameter : BattleMetrics.UnitCylinderDiameter;
            view._baseDiscMaterial = BattleViewFactory.CreateTransparentUnlitMaterial(WithDiscAlpha(ownerColor));
            var baseGo = BattleViewFactory.CreateDisc(root.transform, "BaseDisc", view._baseDiscMaterial);
            baseGo.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            baseGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            baseGo.transform.localScale = new Vector3(view._cylinderDiameter, view._cylinderDiameter, 1f);
            baseGo.GetComponent<MeshRenderer>().sortingOrder = BattleMetrics.BaseDiscSortingOrder;
            view._baseDisc = baseGo.transform;
            view._baseDiscRenderer = baseGo.GetComponent<MeshRenderer>(); // 迷雾批：渲染器缓存（SetFogHidden）

            // 不透明黑描边环（2026-10-06 拍板「底部圆盘加不透明黑色描边」；同日追拍「太粗了，砍一半」
            // =外露 7%→3.5%）：垫在盘缘正下方 0.001——环内半（46.5%~50%）被半透明盘压暗成自然过渡、
            // 外半（50%~53.5%）露出纯黑实心描边（外露宽=盘径 3.5%，核心 0.8 大盘自动加粗）；
            // opaque 队列+深度写入=天然画于水面/透明件之上（环更近相机，透明件在其像素处 ZTest 淘汰），
            // 与盘(-1)/水面(-2) 的 sortingOrder 透明排序体系正交——描边在水格上同样实心不被冲刷
            var outlineGo = BattleViewFactory.CreateRing(root.transform, "BaseDiscOutline",
                BattleViewFactory.DiscOutlineMaterial);
            outlineGo.transform.localPosition = new Vector3(0f, 0.019f, 0f);
            outlineGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            outlineGo.transform.localScale = new Vector3(view._cylinderDiameter, view._cylinderDiameter, 1f);
            view._baseDiscOutline = outlineGo.transform;
            view._baseDiscOutlineRenderer = outlineGo.GetComponent<MeshRenderer>(); // 迷雾批：渲染器缓存

            view.ApplyRenderables(); // 建筑模型路径在此落地隐藏兜底立牌；常规路径幂等直通
            view.RefreshTint();
            view.SetHp(hp, maxHp);

            return view;
        }

        /// <summary>附着元素同步（快照权威 + ElementAttach 命令增量；覆盖语义后到者胜）。
        /// 视觉归 BattleOverheadBars（血条左缘图标，2026-09-24 随血条同改屏幕空间），此处只存状态</summary>
        public void SetAttachedElement(ElementType element)
        {
            _attachedElement = element;
        }

        // （单位名世界空间文本已随 2026-10-06 拍板「血条上不再需要显示名字，改为显示命座数字」退役
        // ——命座徽章归 BattleOverheadBars 屏幕空间层；本地化单位名仍见技能详情/快捷面板等 UGUI 消费方）

        /// <summary>权威世界位（最近一次 ApplyPosition）——连续空间下单位可停在任意 cm 点，
        /// 队形偏移必须以此锚点叠加，不得回落到格心（2026-11-05 闪烁修复）</summary>
        public Vector3 FormationAnchor { get; private set; }
        private BattleBoard _groundBoard;
        private bool _followsSurface;

        internal void BindGrounding(BattleBoard board, bool followsSurface)
        {
            _groundBoard = board;
            _followsSurface = followsSurface;
        }

        /// <summary>落地时只修正视图的 Y，权威移动、碰撞和范围仍用 XZ。</summary>
        public void ApplyPosition(Vector3 worldPosition) => ApplyPosition(worldPosition, false);

        internal void ApplyPosition(Vector3 worldPosition, bool onlyIfChanged)
        {
            if (_groundBoard != null)
                worldPosition.y = _groundBoard.GetUnitSurfaceHeightAtWorld(worldPosition.x, worldPosition.z, _followsSurface);
            if (onlyIfChanged && FormationAnchor == worldPosition) return;
            FormationAnchor = worldPosition;
            PlaceAt(worldPosition);
        }

        /// <summary>队形偏移叠加（仅渲染位移，不改权威锚点）——同格多立牌的错开展示；
        /// 锚点=单位真实站位，静止于格内任意点时不会被拉回格心</summary>
        public void ApplyFormationOffset(Vector3 offset)
        {
            PlaceAt(FormationAnchor + offset);
        }

        private void PlaceAt(Vector3 world)
        {
            transform.position = world;
            if (_groundBoard == null || !_groundBoard.UsesPaintedSurface || _baseDisc == null || _baseDiscOutline == null) return;
            float y = _groundBoard.GetFootprintHeight(world.x, world.z, _cylinderDiameter * 0.535f);
            float lift = Mathf.Max(0f, y - world.y);
            _baseDisc.localPosition = Vector3.up * (lift + 0.02f);
            _baseDiscOutline.localPosition = Vector3.up * (lift + 0.019f);
        }

        /// <summary>尸体灰显；停止动作，以待机姿势留场。</summary>
        public void SetCorpseVisual(bool corpse)
        {
            if (IsCorpse == corpse) return;
            IsCorpse = corpse;
            if (corpse) { ResetMotionForDeath(); FinishFrostTransition(); }
            else if (IsFrozen) FinishFrostTransition();
            RefreshTint();
            if (_baseDisc != null)
                _baseDisc.localScale = corpse
                    ? new Vector3(_cylinderDiameter, 0.28f, 1f) // 尸体底座压扁（压扁值沿用旧观感）
                    : new Vector3(_cylinderDiameter, _cylinderDiameter, 1f);
            if (_baseDiscOutline != null) // 描边环随盘同形（2026-10-06；非均匀缩放出椭圆=同款压扁观感）
                _baseDiscOutline.localScale = corpse
                    ? new Vector3(_cylinderDiameter, _cylinderDiameter * 0.28f, 1f)
                    : new Vector3(_cylinderDiameter, _cylinderDiameter, 1f);
            UpdateVideoPlayback();
        }

        internal void BeginDeathDissolve()
        {
            if (_deathDissolve) return;
            _deathDissolve = true;
            FinishFrostTransition();
            ResetMotionForDeath();
            UpdateVideoPlayback();
        }

        private void ResetMotionForDeath()
        {
            SetMoveAnimation(false);
            if (!_paperdollAction) return;
            _paperdollBobPhase = _paperdollBobWeight = 0f;
            ResetPaperdollAttackPose();
            ApplyPaperdollPose();
        }

        [Header("冻结霜化")]
        [SerializeField] private float 冻结蔓延时长 = 0.42f;
        [SerializeField] private float 解冻时长 = 0.52f;

        private static readonly int FrostAmountId = Shader.PropertyToID("_FrozenAmount");
        private static readonly int FrostFootYId = Shader.PropertyToID("_FreezeFootY");
        private static readonly int FrostTopYId = Shader.PropertyToID("_FreezeTopY");
        private static readonly int FrostEventId = Shader.PropertyToID("_FrostEvent");
        private static Shader _frostSpriteShader;
        private static Material _frostSpriteMaterial;

        private float _frostAmount, _frostFrom, _frostElapsed, _frostDuration;
        private Vector4 _frostEvent, _frostEventFrom;

        /// <summary>冻结真值立即停播动作；霜层、结晶和碎冰只影响表现。</summary>
        public bool IsFrozen { get; private set; }

        public void SetFrozenVisual(bool frozen, bool animate = true)
        {
            if (IsFrozen == frozen) return; // 快照反复下发相同状态不会重新炸冰。
            IsFrozen = frozen;
            RefreshTint();
            if (animate && isActiveAndEnabled && !HoldDeathPose && !IsSoulView && _buildingModel == null)
            {
                _frostFrom = _frostAmount;
                _frostEventFrom = _frostEvent;
                _frostElapsed = 0f;
                _frostDuration = Mathf.Max(0.08f, frozen ? 冻结蔓延时长 : 解冻时长);
                // 尚未显冰就遭到解冻时，不凭空喷出一圈碎片。
                ShowFrostBurst(!frozen && _frostFrom < 0.12f ? 1f : 0f, !frozen);
            }
            else FinishFrostTransition();
            UpdateVideoPlayback();
        }

        private void AdvanceFrost()
        {
            if (_frostDuration <= 0f)
            {
                if (_frostAmount > 0f && !IsFogHidden && !IsDimensionHidden) ApplyFrost();
                return;
            }
            _frostElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_frostElapsed / _frostDuration);
            if (t >= 1f) { FinishFrostTransition(); return; }
            float ease = IsFrozen ? 1f - (1f - t) * (1f - t) : Mathf.SmoothStep(0f, 1f, t);
            _frostAmount = Mathf.Lerp(_frostFrom, IsFrozen ? 1f : 0f, ease);
            float pulse = Mathf.SmoothStep(0f, 1f, t / 0.19f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.28f) / 0.72f));
            _frostEvent = _frostEventFrom * (1f - Mathf.SmoothStep(0f, 1f, t / 0.28f));
            _frostEvent.x = Mathf.Max(_frostEvent.x, pulse);
            if (!IsFrozen) _frostEvent.y = Mathf.Max(_frostEvent.y, pulse * Mathf.Clamp01(_frostFrom * 1.8f));
            if (IsFrozen || _frostFrom >= 0.12f) ShowFrostBurst(t, !IsFrozen);
            ApplyFrost();
        }

        private void FinishFrostTransition()
        {
            _frostDuration = 0f;
            ShowFrostBurst(1f, false);
            _frostAmount = IsFrozen && !HoldDeathPose && !IsSoulView ? 1f : 0f;
            _frostEvent = Vector4.zero;
            ApplyFrost();
        }

        /// <summary>两种立牌共用连续晶化参数；静态路径保留 MPB 的原贴图和描边。</summary>
        private void ApplyFrost()
        {
            float footY = _tiltGroup != null ? _tiltGroup.position.y : transform.position.y;
            float topY = _tiltGroup != null
                ? _tiltGroup.TransformPoint(new Vector3(0f, _avatarDisplayHeight, 0f)).y
                : footY + _avatarDisplayHeight;
            if (_videoMaterial != null)
            {
                _videoMaterial.SetFloat(FrostAmountId, _frostAmount);
                _videoMaterial.SetFloat(FrostFootYId, footY);
                _videoMaterial.SetFloat(FrostTopYId, topY);
                _videoMaterial.SetVector(FrostEventId, _frostEvent);
            }
            if (_avatarRenderer == null || FrostSpriteMaterial == null) return;
            if (_frostAmount <= 0f && _avatarMpb == null) return;
            _avatarMpb ??= new MaterialPropertyBlock();
            _avatarMpb.SetFloat(FrostAmountId, _frostAmount);
            _avatarMpb.SetFloat(FrostFootYId, footY);
            _avatarMpb.SetFloat(FrostTopYId, topY);
            _avatarMpb.SetVector(FrostEventId, _frostEvent);
            _avatarRenderer.SetPropertyBlock(_avatarMpb);
        }

        /// <summary>立牌倾斜组（AvatarTilt）——立牌面平面真源（billboard yaw+后倾+悬浮+立牌前移全在此层）。
        /// 消费方=预计命中竖线（2026-10-15 三轮拍板「光柱应当和立牌面平行，而不是垂直地面」）：
        /// 竖线姿态/底边锚点/面内向上都取本组（rotation/up/position），勿自行算倾斜</summary>
        public Transform TiltGroup => _tiltGroup;

        // ==================== 立牌面片世界拾取（2026-10-05 拍板「点击立牌也能选中」） ====================
        // BattleHud 点击拾取消费：立牌是 55° 后仰的悬空面片，平面取格会把立牌上的点击解析到
        // 身后格（视差 docs/14 §86 同族）——按当前激活面片（视频 quad / 静态 sprite）的世界四角
        // 做屏幕空间命中。视频 quad 宽幅动作片时 scale/偏移实时变，取当前 transform 即自动适配

        private static readonly Vector3[] QuadCornerOffsets =
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
        };

        /// <summary>当前激活立牌面片的世界四角（顺时针矩形序 [0]=左下 [1]=右下 [2]=右上 [3]=左上）。
        /// false=无可用面片（无渲染器）。视频路径取 quad transform（含宽幅动作片实时缩放/位置偏移）；
        /// 静态路径取原 sprite.bounds，不计描边留边</summary>
        public bool TryGetPaperdollWorldCorners(Vector3[] corners)
        {
            if (corners == null || corners.Length < 4 || IsBuildingCollapsing) return false;
            if (_buildingModel != null)
                return _buildingModel.IsVisible && _buildingModel.TryGetWorldCorners(corners); // 3D 建筑：包围盒朝相机面片（隐藏态拒绝命中；拾取链不改）
            if (_videoVisible && _videoRenderer != null && _videoRenderer.enabled && _avatarVideoFlip != null)
            {
                for (int i = 0; i < 4; i++)
                    corners[i] = _avatarVideoFlip.TransformPoint(QuadCornerOffsets[i]);
                ClampBuildingPickHeight(corners);
                return true;
            }
            if (_avatarSprite != null && _avatarRenderer != null && _avatarRenderer.enabled)
            {
                var bounds = _avatarSprite.bounds;
                var c = bounds.center;
                var e = bounds.extents;
                corners[0] = _avatarSpriteFlip.TransformPoint(new Vector3(c.x - e.x, c.y - e.y, 0f));
                corners[1] = _avatarSpriteFlip.TransformPoint(new Vector3(c.x + e.x, c.y - e.y, 0f));
                corners[2] = _avatarSpriteFlip.TransformPoint(new Vector3(c.x + e.x, c.y + e.y, 0f));
                corners[3] = _avatarSpriteFlip.TransformPoint(new Vector3(c.x - e.x, c.y + e.y, 0f));
                ClampBuildingPickHeight(corners);
                return true;
            }
            return false;
        }

        /// <summary>共享霜化 sprite 材质（懒建单例；shader 缺失返回 null=ApplyFrost 守卫跳过）</summary>
        private static Material FrostSpriteMaterial
        {
            get
            {
                if (_frostSpriteMaterial != null) return _frostSpriteMaterial;
                if (_frostSpriteShader == null) _frostSpriteShader = Shader.Find("GIC/Battle/FrozenSprite");
                if (_frostSpriteShader == null) return null;
                _frostSpriteMaterial = new Material(_frostSpriteShader);
                return _frostSpriteMaterial;
            }
        }

        /// <summary>立牌着色统一收口：尸体灰 > 冻结（霜化 shader 接管配色 tint 置白；shader 缺失回落冻结
        /// 冰色）> 受击闪红 > 常态白；消散透明度（_dissolveAlpha）叠加在末端——任何状态刷新后淡出持续有效</summary>
        private void RefreshTint()
        {
            if (_avatarRenderer == null) return;
            Color tint = IsSoulView ? SoulTint() // 灵魂最高优先级（灵魂永不入尸体/冻结态——维度隔离）
                : IsCorpse ? Palette.立牌尸体灰
                : IsFrozen && FrostSpriteMaterial == null ? Palette.冻结冰色 // shader 缺失兜底=纯冰色 tint
                : Color.white;
            tint.a *= 1f - _dissolveAlpha;
            if (_buildingModel != null)
            {
                // 3D 模型无 2D 霜化 shader——冻结直接落冰色 tint（shader 存在时 sprite tint 保持白，
                // 模型须独立取冻结冰色，勿共用上面分支）
                var modelTint = IsSoulView ? SoulTint()
                    : IsCorpse ? Palette.立牌尸体灰
                    : IsFrozen ? Palette.冻结冰色
                    : Color.white;
                _buildingModel.SetTint(modelTint);
            }
            ApplyAvatarTint(tint);
            // 底座盘同步淡出（运行时克隆材质本组件持有，直写安全；描边环随 Destroy 消失）
            if (_dissolveAlpha > 0f && _baseDiscMaterial != null)
            {
                var discColor = _baseDiscMaterial.color;
                discColor.a = WithDiscAlpha(discColor).a * (1f - _dissolveAlpha);
                _baseDiscMaterial.color = discColor;
            }
        }

        /// <summary>建筑窗户的夜间发光系数（仅 3D 建筑分支消费；纸片立牌不受影响）。</summary>
        public void SetNightEmission(float factor)
        {
            if (_buildingModel != null) _buildingModel.SetNightEmission(factor);
        }

        /// <summary>消散透明度（0=原样，1=全透明；决策八十六批B docs/45 §4——建筑+眷属死亡
        /// 不留尸体）：BattlePlayer.PlayDissolveCoroutine 逐帧驱动；素材批的消散特效落地后由特效
        /// 接管本表现。写后即时刷新（RefreshTint 单源叠加）</summary>
        public void SetDissolveAlpha(float alpha01)
        {
            _dissolveAlpha = Mathf.Clamp01(alpha01);
            if (_buildingModel != null)
                _buildingModel.SetDissolveAlpha(_dissolveAlpha); // 3D 材质切透明混合（一次性，消散全程有效）
            RefreshTint();
        }

        /// <summary>消淡透明度当前值（>0=处于消散退场中——防重复触发用）</summary>
        public bool IsDissolving => _dissolveAlpha > 0f;
        private float _dissolveAlpha;

        /// <summary>
        /// 受击闪红
        /// </summary>
        public void FlashHit()
        {
            if (_buildingModel != null && !IsCorpse)
                _buildingModel.SetTint(Palette.受击闪红);
            if (!IsCorpse)
            {
                var tint = Palette.受击闪红;
                tint.a *= 1f - _dissolveAlpha;
                ApplyAvatarTint(tint);
            }
        }

        public void RestoreColor()
        {
            RefreshTint();
        }

        // ==================== 头顶血量（快照权威 + 伤害/治疗命令增量驱动） ====================

        /// <summary>快照同步血量（权威值，选择阶段头/开局调用；视觉=BattleOverheadBars 每帧拉取 Hp/MaxHp）</summary>
        public void SetHp(int hp, int maxHp)
        {
            _hp = hp;
            _maxHp = maxHp;
            SetBuildingDamage(hp, maxHp);
        }

        /// <summary>命令流增量血量（Damage/Heal 播放期间即时反馈；下个快照自然校正）</summary>
        public void ApplyHpDelta(int delta) => ApplyHpDelta(delta, false);

        internal void ApplyHpDelta(int delta, bool buildingFeedback, Vector3 push = default, bool critical = false)
        {
            int before = _hp;
            _hp = Mathf.Clamp(_hp + delta, 0, Mathf.Max(1, _maxHp));
            SetBuildingDamage(_hp, _maxHp, buildingFeedback ? _hp - before : 0, push, critical);
        }

        // ==================== 元能（B6a：快照权威 + StatChange 命令增量；视觉=BattleOverheadBars 元能条，2026-09-24） ====================

        public int EnergyCurrent { get; private set; }
        public int EnergyMax { get; private set; }

        /// <summary>快照权威同步元能（选择阶段头/开局；HUD 爆发键门控读此缓存）</summary>
        public void SetEnergy(int current, int max)
        {
            EnergyCurrent = current;
            EnergyMax = max;
        }

        /// <summary>命令流增量元能（StatChange·StatKindEnergy；下个快照自然校正）</summary>
        public void ApplyEnergyDelta(int delta)
        {
            EnergyCurrent = Mathf.Clamp(EnergyCurrent + delta, 0, Mathf.Max(0, EnergyMax));
        }

        // ==================== 理智（2026-09-30 歌声之环批：快照权威 + StatChange(Sanity) 命令增量；
        // 视觉消费方随未来理智机制批，本批打通数据链——B7 联机随快照/命令自动同步） ====================

        public int SanityCurrent { get; private set; }

        /// <summary>快照权威同步理智（选择阶段头/开局）</summary>
        public void SetSanity(int current)
        {
            SanityCurrent = current;
        }

        /// <summary>命令流增量理智（StatChange·StatKindSanity；下个快照自然校正；钳 -300~300 同 UnitStats）</summary>
        public void ApplySanityDelta(int delta)
        {
            SanityCurrent = Mathf.Clamp(SanityCurrent + delta, -300, 300);
        }

        // ==================== 头顶 Buff 状态（B2；快照权威 + 命令流增量；**数据载体**） ====================
        // 视觉归 BattleOverheadBars 屏幕空间层（2026-10-06 拍板「能量条下方显示 buff 图标，复用头像框，
        // 图标=来源技能图标、框=来源玩家色」）；旧世界空间徽章行（立牌倾斜组 SpriteRenderer）随本批退役。

        /// <summary>快照权威同步（选择阶段头/开局；含来源单位/技能/具名 key——图标与描环解析数据源）</summary>
        public void SetBuffs(List<BuffState> buffs)
        {
            _buffs.Clear();
            if (buffs != null)
                foreach (var b in buffs)
                    _buffs.Add(new BuffState
                    {
                        type = b.type,
                        buffKey = b.buffKey,
                        level = b.level,
                        remainingTurns = b.remainingTurns,
                        sourceUnitId = b.sourceUnitId,
                        sourceSkillId = b.sourceSkillId,
                    });
            BuffRevision++;
        }

        /// <summary>按具名身份同步合并后的秒数、层数和来源。无资产键的旧路径按类型匹配。</summary>
        public void ApplyBuffBadge(int type, int turns, int level = 1, string sourceUnitId = null,
            int sourceSkillId = 0, string buffKey = null)
        {
            var existing = !string.IsNullOrEmpty(buffKey)
                ? _buffs.Find(b => b.buffKey == buffKey)
                : _buffs.Find(b => b.type == type && string.IsNullOrEmpty(b.buffKey));
            if (existing != null)
            {
                existing.remainingTurns = turns;
                if (level > 0) existing.level = level;
                existing.sourceUnitId = sourceUnitId;
                existing.sourceSkillId = sourceSkillId;
            }
            else
            {
                _buffs.Add(new BuffState
                {
                    type = type,
                    buffKey = buffKey,
                    level = Mathf.Max(1, level),
                    remainingTurns = turns,
                    sourceUnitId = sourceUnitId,
                    sourceSkillId = sourceSkillId,
                });
            }
            BuffRevision++;
        }

        /// <summary>命令流增量：移除（到期/驱散/持有者倒下）——按具名 key 匹配（决策五十七：
        /// 同族异名共存时只移除命令指定的那枚；key 空=旧回放按 type 全移除）</summary>
        public void RemoveBuffBadge(int type, string buffKey = null)
        {
            if (!string.IsNullOrEmpty(buffKey))
                _buffs.RemoveAll(b => b.buffKey == buffKey);
            else
                _buffs.RemoveAll(b => b.type == type && string.IsNullOrEmpty(b.buffKey));
            BuffRevision++;
        }

        // ==================== 命座（快照权威；BattleOverheadBars 命座徽章消费） ====================

        /// <summary>快照权威同步命座+层级（选择阶段头/开局；眷属无命座=徽章不显示的门控数据）</summary>
        public void SetConstellation(int level, bool familiar)
        {
            ConstellationLevel = level;
            IsFamiliar = familiar;
        }

        // ==================== 装备状态（装备批 2026-10-18：快照权威 + 命令流增量；数据载体——
        // 视觉归 BattleOverheadBars 血条右侧图标行，同 Buff 徽章三口模式） ====================

        /// <summary>快照权威同步（选择阶段头/开局）：从 UnitState 槽位表重建（武器+配件按槽序）</summary>
        public void SetEquipment(int weaponItem, int weaponDurability, List<int> accessoryItems,
            List<int> accessoryDurability)
        {
            _equips.Clear();
            if (weaponItem != 0)
                _equips.Add(new EquipBadgeState(BattleCommand.EquipKindWeapon, 0, weaponItem, weaponDurability));
            if (accessoryItems != null)
            {
                for (int i = 0; i < accessoryItems.Count; i++)
                {
                    if (accessoryItems[i] == 0) continue; // 空槽不入列
                    int durability = accessoryDurability != null && i < accessoryDurability.Count
                        ? accessoryDurability[i] : 0;
                    _equips.Add(new EquipBadgeState(BattleCommand.EquipKindAccessory, i, accessoryItems[i], durability));
                }
            }
            EquipRevision++;
        }

        /// <summary>命令流增量：装备/耐久刷新（同槽重发=更新耐久角标——格挡消耗路径；换物品=先 Unequip
        /// 后 Equip 两命令，本口只认 (kind,slot) 匹配项更新耐久或整体替换）</summary>
        public void ApplyEquipBadge(int item, int slotKind, int slotIndex, int durabilityLeft)
        {
            for (int i = 0; i < _equips.Count; i++)
            {
                if (_equips[i].slotKind != slotKind || _equips[i].slotIndex != slotIndex) continue;
                _equips[i] = new EquipBadgeState(slotKind, slotIndex, item, durabilityLeft);
                EquipRevision++;
                return;
            }
            // 新槽位：按 (kind, slot) 有序插入（武器在前、配件按槽序——与 SetEquipment 铺序一致）
            int insertAt = _equips.Count;
            for (int i = 0; i < _equips.Count; i++)
            {
                if (_equips[i].slotKind > slotKind
                    || (_equips[i].slotKind == slotKind && _equips[i].slotIndex > slotIndex))
                {
                    insertAt = i;
                    break;
                }
            }
            _equips.Insert(insertAt, new EquipBadgeState(slotKind, slotIndex, item, durabilityLeft));
            EquipRevision++;
        }

        /// <summary>命令流增量：卸下（耐久耗尽——按槽位匹配移除）</summary>
        public void RemoveEquipBadge(int slotKind, int slotIndex)
        {
            for (int i = _equips.Count - 1; i >= 0; i--)
            {
                if (_equips[i].slotKind == slotKind && _equips[i].slotIndex == slotIndex)
                {
                    _equips.RemoveAt(i);
                    EquipRevision++;
                }
            }
        }
    }

    /// <summary>
    /// 装备图标行条目状态（装备批 2026-10-18，UnitView 数据载体——BattleOverheadBars 血条右侧图标行消费）：
    /// item=ItemName 枚举值（图标解析 ItemConfig）、slotKind=BattleCommand.EquipKindWeapon/Accessory、
    /// slotIndex=配件槽序、durability=剩余耐久（0=无耐久概念不显角标）
    /// </summary>
    [Serializable]
    public class EquipBadgeState
    {
        public int slotKind;
        public int slotIndex;
        public int item;
        public int durability;

        public EquipBadgeState(int slotKind, int slotIndex, int item, int durability)
        {
            this.slotKind = slotKind;
            this.slotIndex = slotIndex;
            this.item = item;
            this.durability = durability;
        }
    }
}
