using System;
using System.Collections.Generic;
using UnityEngine;
namespace GIC.Data
{


    /// <summary>
    /// 战斗命令类型（union 风格；命令粒度 = 一次原子视觉事件）
    /// </summary>
    public enum BattleCommandType
    {
        [InspectorName("移动")]
        Move = 0,

        [InspectorName("伤害")]
        Damage = 1,

        [InspectorName("死亡")]
        Death = 2,

        [InspectorName("治疗")]
        Heal = 3,

        [InspectorName("附加Buff")]
        ApplyBuff = 4,

        [InspectorName("移除Buff")]
        RemoveBuff = 5,

        [InspectorName("元素附着")]
        ElementAttach = 6,

        [InspectorName("元素反应")]
        Reaction = 7,

        [InspectorName("属性变化")]
        StatChange = 8,

        [InspectorName("召唤")]
        Summon = 9,

        [InspectorName("特效")]
        Effect = 10,

        [InspectorName("界面")]
        UI = 11,

        [InspectorName("硬停")]
        Pause = 12,

        [InspectorName("恢复")]
        Resume = 13,

        [InspectorName("技能施放")]
        SkillCast = 14,

        [InspectorName("物品消耗")]
        ItemConsume = 15,

        [InspectorName("复苏")]
        Revive = 16,

        [InspectorName("命座提升")]
        UpgradeConstellation = 17,

        [InspectorName("地形变化")]
        TerrainChange = 18, // 元素×地形交互——冰冻水面→薄冰/火融薄冰→水；增量命令钩子（BattleMapData 注释「地形变化走增量命令」）

        [InspectorName("装备物品")]
        EquipItem = 19, // EquipItem 行动装备成功/耐久消耗刷新——客户端装备图标行（血条右侧）增改

        [InspectorName("卸下物品")]
        UnequipItem = 20, // 耐久耗尽卸下（兔兔伯爵耗尽消失）——客户端装备图标行移除

        [InspectorName("获得物品卡")]
        ItemGain = 21, // 命座授予物品卡（安柏3命兔兔伯爵）——客户端手牌镜像新增+刷新（快照权威自愈）

        CardGain = 22, // 购买单位卡入手牌（角色/建筑——物品卡复用 ItemGain）——客户端手牌镜像新增+刷新（快照权威自愈）

        [InspectorName("资源点采集")]
        ResourceHarvest = 23, // 采集事实（docs/47）：站立/途经采集——value=获得摩拉、metadata=采集后剩余次数（0=已耗尽）、cell=资源点格、actorUnitId=采集者单位；玩家摩拉入账仍走 StatChange(StatKindMora) 单源（MoraGainEffect 产出——本命令不承载玩家池写）；客户端=BattleBoard 余量刷新/耗尽移除+采集飘字

        [InspectorName("采集读条开始")]
        HarvestChannelStart = 24,

        [InspectorName("采集读条取消")]
        HarvestChannelCancel = 25,

        [InspectorName("发现资源点")]
        ResourceNodeDiscovered = 26,

        [InspectorName("角色卡打出")]
        CardPlay = 27, // 角色新部署/升命成功：来源、实际消耗数量与共享 readyTick 同条原子下发。

        [InspectorName("建筑货仓变化")]
        BuildingStockChange = 28,

        [InspectorName("建筑升级")]
        BuildingUpgrade = 29,

        [InspectorName("旗帜宝箱掉落")]
        BannerChestSpawn = 30,

        [InspectorName("旗帜宝箱开启")]
        BannerChestOpen = 31,

        [InspectorName("行动卡状态")]
        ActionCardState = 32,
    }

    /// <summary>
    /// 单条战斗命令（union 风格平铺 payload，按 type 部分有效）
    /// </summary>
    /// <remarks>
    /// 字段有效性矩阵（复用字段总表——新增命令类型/新增复用语义时同步更新此表防误用；
    /// 复用语义示例=launchMs 双语义、direction 复用投放形态）：
    /// type            | value    | metadata         | direction        | cell      | path | hitX/Y | launchMs              | buff 载荷      | summonUnit
    /// ----------------|----------|------------------|------------------|-----------|------|--------|-----------------------|----------------|-----------
    /// Move            | —        | MoveBlocked 标记 | 移动方向（恒填；被挡=被挡方向——朝向镜像据此翻立牌） | 终点格    | 路径 | 精确落点 cm | —                     | —              | —
    /// Damage          | 伤害量   | 元素             | 投放形态 delivery | 发射格    | —    | 命中点 | 发射时刻（投射物前摇） | —              | —
    /// Heal            | 治疗量   | —                | —                | —         | —    | —      | 应用时刻（命中类治疗） | —              | —
    /// Death           | —        | —                | —                | —         | —    | —      | —                     | —              | —
    /// ApplyBuff       | —        | 来源技能ID（0=无——客户端 Buff 图标按来源技能解析） | — | — | — | — | — | 类型/级别/秒 | —
    /// RemoveBuff      | —        | —                | —                | —         | —    | —      | —                     | buffType       | —
    /// ElementAttach   | —        | 附着元素         | —                | —         | —    | —      | —                     | —              | —
    /// Reaction        | 反应级别 | 反应子类型       | —                | —         | —    | —      | —                     | —              | —
    /// StatChange      | 变化量   | 属性子类型       | —                | —         | —    | —      | 应用时刻（元能/命中） | —              | —
    /// Summon          | —        | —                | —                | —         | —    | —      | —                     | —              | 新单位全量态
    /// Effect          | 特效值   | 特效子类型       | 飞行方向         | 发射格    | —    | —      | 发射时刻              | —              | —
    /// SkillCast       | skillID  | —                | 瞄准方向         | 施放者位置| —    | —      | —                     | —              | —
    /// ItemConsume     | 消耗数量 | 物品名 ItemName  | —                | —         | —    | —      | —                     | —              | —（targetUnitId=玩家）
    /// Revive          | 复苏治疗量 | —              | —                | —         | —    | —      | —                     | —              | —（复苏+治疗单命令）
    /// UpgradeConstellation | 新命座层 | —            | —                | —         | —    | —      | —                     | —              | —（targetUnitId=升命单位）
    /// TerrainChange   | 新地形 TileType int | —     | —                | 目标格 cell | —    | —      | —                     | —              | —（元素×地形交互；客户端=本地 map SetTile+BattleBoard 刷新该格）
    /// EquipItem       | 物品名 ItemName | 槽位种类（0=武器/1=配件） | 槽位序号（配件 0..2） | — | — | — | — | — | —（buffLevel=装备后剩余耐久〔0=无耐久概念〕；targetUnitId=装备单位、actorUnitId=装备玩家）
    /// UnequipItem     | 物品名 ItemName | 槽位种类 | 槽位序号 | — | — | — | — | — | —（耐久耗尽卸下；targetUnitId=装备单位）
    /// ItemGain        | 获得数量 | 物品名 ItemName | — | — | — | — | — | — | —（命座授予；actorUnitId=targetUnitId=获得玩家，同 ItemConsume 口径）
    /// Pause/Resume/UI | —        | —                | —                | —         | —    | —      | —                     | —              | —
    /// </remarks>
    [Serializable]
    public class BattleCommand
    {
        [Header("标识")]
        public BattleCommandType type;
        public string actorUnitId;
        // On SkillCast this is populated only for a confirmed Outro recipient.
        public string targetUnitId;

        [Header("定位")]
        public int sliceIndex;
        public int indexInSlice;

        /// <summary>产生时刻（tick 数，docs/active/48 §8——段推送前由
        /// BattleResolver 整段回填=Segment.startTick；客户端按绝对时刻播对齐；0=旧回放兼容）</summary>
        public int tick;

        [Header("可见性（迷雾预留，切片期恒全可见）")]
        public int visibilityScope;

        [Header("载荷（按类型部分有效）")]
        public int value;
        public int metadata;
        public int direction;
        public BattleCell cell;
        public string textPayload;
        public int cardInstanceId;

        /// <summary>CardGain/ItemGain/CardPlay/ItemConsume 的手牌来源（HandCardSource 枚举值）。
        /// 旧命令缺省 Unspecified，客户端镜像按 Regular 归一。</summary>
        public int cardSource;

        /// <summary>共享货仓的建筑类型；普通购买入手命令也携带商店类型，用于确认入手演出。</summary>
        public int buildingUnitName;

        /// <summary>已结算建筑效果的可选演出来源；不参与结算，旧回放无此字段。</summary>
        public string buildingSourceId;

        /// <summary>BuildingUpgrade 的实例升级 optionId。</summary>
        public string buildingUpgradeId;

        /// <summary>CardPlay 成功后的玩家级角色共享绝对 readyTick；其它命令保持 0。</summary>
        public int characterCardReadyTick;
        // SkillCast（快照判定）/逐拍落地也可携带确认的揭雾格；visibilityScope 是受益队伍。
        public List<BattleCell> path = new List<BattleCell>();

        [Header("命中点（Damage 投射物有效；千分定点连续格心坐标×1000，docs/22 §11）")]
        public int hitX;
        public int hitY;

        [Header("发射时刻（Damage 投射物/Effect 消散=发射延迟；StatChange(元能)·Heal=应用时刻——命中时才给；毫秒，相对片播放起点；0=立即）")]
        public int launchMs;

        [Header("反应标记（Damage 命令=元素反应子类型，0=无反应——本次命中触发的反应，客户端伤害数字带反应名；Effect(投射物消散)/SkillCast(技能施放)=投射物/技能元素 ElementType——箭矢/箭雨元素色染色单源，Host 按 Damage.metadata 同口径下发）")]
        public int reactionKind;

        /// <summary>Reaction 专用：消耗后附着元素 + 1。0 代表旧命令未携带该状态。</summary>
        public int elementAfterReaction;

        [Header("暴击标记（Damage 命令；1=本次命中暴击——Host 幸运 roll 结论〔暴击率=幸运/100、效果=理智乘区〕，客户端数字放大；0=未暴击）")]
        public int crit;

        /// <summary>装备格挡标记（Damage 命令；1=本次伤害被配件完全抵挡——兔兔伯爵）。
        /// Host 侧 HP 不扣（ApplyDamage 跳过）、吸血不触发；客户端箭矢照飞、立牌照闪受击，但不弹
        /// 伤害数字不掉血，改弹「格挡」文案（尺寸随原伤害量）+装备耐久角标随 EquipItem 命令刷新。
        /// 0=未格挡。旧回放 JSON 缺省 0=兼容</summary>
        public int blocked;

        [Header("箭矢视觉高度（Damage 投射物/Effect 消散有效；千分=格面起算高度×1000；0=客户端回落 BattleMetrics.ArrowFlightHeight 默认——纯视觉参数对齐动画松弦位，判定圆柱与世界高度无关）")]
        public int arrowHeightY;

        [Header("瞄准向量与冷却（蓝图 §4.1/§4.3——SkillCast 命令有效）")]
        /// <summary>瞄准向量 X（千分定点=轴向单位向量×1000；HUD 任意角朝向消费；0=旧 direction 十字）</summary>
        public int aimX;

        /// <summary>瞄准向量 Z（千分定点，同上）</summary>
        public int aimZ;

        /// <summary>本次施放对应类型 CD 剩余 tick（客户端 CD 转圈即时起点——每秒快照校准兜底）</summary>
        public int cdTicks;

        /// <summary>释放速度千分（1+攻速/100——客户端动作片播放速率乘数；0=1 倍原速）</summary>
        public int castRate;

        /// <summary>施放起点连续坐标（cm，SkillCast 有效）——自由角线域表现与 Host 共用同一起点；0=旧命令回落 cell 中心</summary>
        public int originX;
        public int originZ;

        [Header("移动载荷（Move 命令有效）")]
        /// <summary>移速（cm/秒，施放时刻实际值含 Buff——客户端逐段补间时长=段距离/速度，修斜向
        /// 1s/格恒速误差；0=回落 BattleMetrics.DefaultMoveSpeedCm）。**hitX/hitY=本段移动的精确落点 cm**
        /// （与 Damage 的毫米语义不同）：有 path 时=连续落点（客户端补间末点，勿落格心——否则静止后与
        /// Host 差最多半格、被每秒快照自愈拉回=瞬移）；空 path+MoveBlocked=被挡停点 cm</summary>
        public int speedCm;

        [Header("Buff 载荷（ApplyBuff/RemoveBuff 有效）")]
        public int buffType;

        /// <summary>具名身份键（=BuffConfig 资产名，资产即身份——同资产叠层/异资产同族
        /// 共存；客户端按 key 匹配徽章。旧回放 JSON 缺省空=按 buffType 回落匹配，crit/arrowHeightY
        /// 同款向后兼容）</summary>
        public string buffKey;
        public int buffLevel;
        public int buffTurns;

        [Header("特效子类型（Effect 命令 metadata；随用随加）")]
        public const int EffectKindProjectileVanish = 1;
        public const int EffectKindTickProjectileLaunch = 2;
        public const int EffectKindTickProjectileEnd = 3;
        public const int EffectKindTickLineWarning = 4; // value=整线矩形总宽（毫米）；0=按目标体型，提示中心线。
        public const int EffectKindTickLineImpact = 5;
        public const int EffectKindTickCastCancel = 6;

        /// <summary>逐拍特效关联号：发射↔结束 / 预警↔各波落地。0=旧命令。</summary>
        public int tickEffectId;

        /// <summary>预警的最后落点拍；逐拍特效的 originX/Z 是厘米，hitX/Y 是终点毫米。</summary>
        public int lastImpactTick;

        /// <summary>施放命令的逐拍判定标记；非零时不播放预计算落箭轨。</summary>
        public int tickJudgment;

        [Header("装备槽位种类（EquipItem/UnequipItem 命令 metadata）")]
        public const int EquipKindWeapon = 0;     // 武器槽（恒 1，docs/05 §5.2）
        public const int EquipKindAccessory = 1;  // 配件槽（眷属 1/伙伴 2/魔神 3）

        [Header("反应子类型（Reaction 命令 metadata；docs/06 元素反应）")]
        public const int ReactionKindMelt = 1;      // 融化（火+冰）
        public const int ReactionKindFreeze = 2;     // 冻结（水+冰）
        public const int ReactionKindVaporize = 3;  // 蒸发（火+水；docs/06 §反应表）
        public const int ReactionKindSuperconduct = 4; // 超导（冰+雷——减防 Buff；含冻结层路径）

        [Header("属性子类型（StatChange 命令 metadata）")]
        public const int StatKindEnergy = 1; // 元能（value=变化量，正获取负消耗；客户端 UnitView 缓存即时增量）
        public const int StatKindMora = 2;   // 摩拉（value=变化量；actorUnitId=归属玩家。部署扣费直产；秒拍发放直产+客户端 HUD 消费）
        public const int StatKindStamina = 3; // 体力（value=变化量；actorUnitId=归属玩家。配额行动消耗走 StaminaEffect 效应产出+秒拍发放直产）
        public const int StatKindSanity = 4; // 理智（value=变化量；Buff tick 恢复走 SanityEffect 效应产出+客户端 UnitView 缓存；UnitState.sanity 快照携带）
        public const int StatKindHp = 5;     // 生命（value=变化量；地脉灵魂秒拍末衰减专用——非伤害路径〔无防御/暴击/反应〕，客户端血条衰减+灵魂蓝数字；活体治疗仍走 Heal 命令勿混用）

        [Header("治疗子类型（Heal 命令 metadata；吸血自疗带名前缀）")]
        public const int HealKindLifesteal = 1; // 吸血（客户端弹「吸血 +N」名前缀；普通治疗仍裸 +N）

        [Header("召唤载荷（Summon 命令有效；部署）")]
        /// <summary>新登场的单位全量状态（客户端建 view 用；与快照 UnitState 同构）</summary>
        public UnitState summonUnit;

        /// <summary>新发现资源点全量状态（ResourceNodeDiscovered 有效；客户端即时建表现件）</summary>
        public ResourceNodeState resourceNode;

        [Header("移动载荷（Move 命令 metadata）")]
        /// <summary>被挡标记：移动尝试进入 direction 方向的下一格失败（逻辑已停在被挡格前），
        /// 客户端播"撞墙弹回"表现——探出后弹回，逻辑位置不变</summary>
        public const int MoveBlocked = 1;

        /// <summary>弹性推挤标记（metadata）：空 path+hitX/hitY=被挤开后的**新绝对位**
        /// （不是停点）——客户端短补间滑过去；Host 侧移动中的单位恒不被推，故不会与在途移动补间抢位置</summary>
        public const int MovePushed = 2;

        public static BattleCommand Move(string unitId, int sliceIndex, int indexInSlice, List<BattleCell> path,
            int blocked = 0, int blockedDirection = 0, int speedCmPerSecond = 0)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Move,
                actorUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                path = path,
                cell = path.Count > 0 ? path[path.Count - 1] : BattleCell.zero,
                metadata = blocked,
                direction = blockedDirection,
                speedCm = speedCmPerSecond,
            };
        }

        /// <summary>Damage 命令工厂。metadata=元素；direction=投放形态（0=瞬发直击/1=直线投射物，复用字段）；
        /// cell=投射物发射格（Delivery≠0 时有效）；hitX/hitY=命中点千分定点连续格心坐标
        /// （Delivery=1 有效——Host 接触判定得出，客户端按此播放弹着点，勿自行推算）；
        /// reactionKind=本次命中触发的元素反应（0=无；反应命中时伤害数字带反应名——三反应全带）；
        /// launchMs=发射时刻毫秒（客户端投射物延迟起飞/瞬发段伤害数字节拍；合并键含此值=逐发不并）；
        /// crit=暴击标记（0/1——幸运 roll 结论，客户端暴击数字放大）</summary>
        public static BattleCommand Damage(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int amount, int metadata, int delivery = 0, BattleCell fromCell = default, int hitX = 0, int hitY = 0,
            int reactionKind = 0, int launchMs = 0, int crit = 0)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Damage,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = amount,
                metadata = metadata,
                direction = delivery,
                cell = fromCell,
                hitX = hitX,
                hitY = hitY,
                reactionKind = reactionKind,
                launchMs = launchMs,
                crit = crit,
            };
        }

        /// <summary>特效命令工厂（Effect）。metadata=特效子类型（EffectKindProjectileVanish=投射物消散：
        /// cell=发射格、direction=飞行方向 Direction2D、value=最大飞行格数——客户端播放飞至尽头消散；
        /// hitX/hitY=消散点千分定点、launchMs=发射时刻毫秒、reactionKind=投射物元素
        /// （箭矢染色单源，与 Damage.metadata 同口径）——三者由调用方回填）</summary>
        public static BattleCommand Effect(string actorUnitId, int sliceIndex, int indexInSlice,
            int effectKind, int direction, BattleCell fromCell, int intValue, int launchMs = 0)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Effect,
                actorUnitId = actorUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = effectKind,
                direction = direction,
                cell = fromCell,
                value = intValue,
                launchMs = launchMs,
            };
        }

        /// <summary>技能施放命令工厂（时轮）：片内每个通过门槛的技能行动各产一条、
        /// 段内最前发射——客户端的时轮演出起点事件（按 skillID 加载时轮资产播
        /// 动作/音效/特效轨；特效轨首个消费方=arrow_rain 箭雨天降）。value=skillID（SkillName 枚举值）、
        /// direction=瞄准方向、cell=施放者片初位置（朝向参考）；reactionKind=技能元素
        /// （箭雨染色单源=ResolveProjectileElement，移动施放不填=物理）。
        /// 前摇期投射物视觉由 Damage/Effect 命令的 launchMs 承载。
        /// **自由角瞄准**：aimX/aimZ=瞄准千分向量（旧 direction 保留兼容旧客户端；
        /// HUD 消费）、cdTicks=该技能类型 CD 剩余 tick（客户端 CD 转圈即时起点）、
        /// castRate=释放速度千分（客户端动作片播放速率乘数）。</summary>
        public static BattleCommand SkillCast(string unitId, int sliceIndex, int indexInSlice,
            int skillId, int direction, BattleCell fromCell, int element = 0,
            int aimVecX = 0, int aimVecZ = 0, int cdRemainTicks = 0, int castRatePerMille = 0,
            int originXCm = 0, int originZCm = 0)
        {
            return new BattleCommand
            {
                type = BattleCommandType.SkillCast,
                actorUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = skillId,
                direction = direction,
                cell = fromCell,
                reactionKind = element,
                aimX = aimVecX,
                aimZ = aimVecZ,
                cdTicks = cdRemainTicks,
                castRate = castRatePerMille,
                originX = originXCm,
                originZ = originZCm,
            };
        }

        /// <summary>死亡命令工厂。metadata=消散标志（0=转尸体〔伙伴/魔神——压扁灰化〕；
        /// 1=消散〔建筑+眷属，docs/45 §4——客户端立牌淡出退场，不留尸体〕）
        /// </summary>
        public static BattleCommand Death(string unitId, int sliceIndex, int indexInSlice, int dissolved = 0)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Death,
                actorUnitId = unitId,
                targetUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = dissolved,
            };
        }

        public static BattleCommand Heal(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice, int amount)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Heal,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = amount,
            };
        }

        /// <summary>复苏（芭芭拉闪耀奇迹）：单命令=解灰+复活血量（客户端 SetCorpseVisual(false)
        /// + 弹 +N 治疗数字+血量增量——复苏与治疗原子化无中间态）</summary>
        public static BattleCommand Revive(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int healAmount)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Revive,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = healAmount,
            };
        }

        /// <summary>记录升命单位、提升后的等级与实际选中的分支；0 命选择随登场快照同步。</summary>
        public static BattleCommand UpgradeConstellation(string actorUnitId, string targetUnitId, int sliceIndex,
            int indexInSlice, int newLevel, int choice)
        {
            return new BattleCommand
            {
                type = BattleCommandType.UpgradeConstellation,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = newLevel,
                metadata = choice,
            };
        }

        public static BattleCommand ActionCardState(string playerId, HandCardSource source, int skillId,
            UnitName owner, int actionKind, int targetX, int targetZ, string targetUnitId, bool targetSet,
            int sliceIndex = -1, int cardInstanceId = 0)
            => new BattleCommand
            {
                type = BattleCommandType.ActionCardState,
                actorUnitId = playerId,
                targetUnitId = playerId,
                sliceIndex = sliceIndex,
                metadata = (int)source,
                value = skillId,
                direction = (int)owner,
                cell = new BattleCell(targetX, targetZ),
                visibilityScope = targetSet ? 1 : 0,
                cardInstanceId = cardInstanceId,
                textPayload = targetUnitId,
                path = new List<BattleCell> { new BattleCell(actionKind, 0) },
            };

        public static BattleCommand ApplyBuff(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int buffType, int buffLevel, int buffTurns, int sourceSkillId = 0, string buffKey = null)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ApplyBuff,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                buffType = buffType,
                buffKey = buffKey,
                buffLevel = buffLevel,
                buffTurns = buffTurns,
                metadata = sourceSkillId, // 复用字段：来源技能 id（0=无；客户端 Buff 图标按来源技能解析）
            };
        }

        public static BattleCommand RemoveBuff(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int buffType, string buffKey = null)
        {
            return new BattleCommand
            {
                type = BattleCommandType.RemoveBuff,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                buffType = buffType,
                buffKey = buffKey,
            };
        }

        /// <summary>元素附着命令工厂。metadata=附着元素（覆盖语义=消耗被反应附着，docs/06）；
        /// 客户端即时刷新目标附着显示（不靠下一拍快照）</summary>
        public static BattleCommand ElementAttach(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int element)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ElementAttach,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = element,
            };
        }

        /// <summary>地形变化命令工厂（元素×地形交互）。cell=目标格、value=新地形 TileType int
        /// （水面→薄冰=冻结/薄冰→水面=融化；沼泽同冻）。客户端=本地 BattleMapData.SetTile+BattleBoard
        /// 刷新该格视觉（水面实例↔薄冰贴片）；地图只在开局全量下发一次、后续全走本命令。
        /// actorUnitId=触发单位（表现层归因/调试用）</summary>
        public static BattleCommand TerrainChange(string actorUnitId, BattleCell cell, int sliceIndex, int indexInSlice,
            int newTile)
        {
            return new BattleCommand
            {
                type = BattleCommandType.TerrainChange,
                actorUnitId = actorUnitId,
                targetUnitId = actorUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                cell = cell,
                value = newTile,
            };
        }

        /// <summary>装备物品命令工厂。targetUnitId=装备单位、actorUnitId=装备玩家；
        /// value=物品名（ItemName 枚举值）、metadata=槽位种类（EquipKindWeapon=0/EquipKindAccessory=1）、
        /// direction=槽位序号（武器恒 0；配件 0..2）、buffLevel=装备后剩余耐久（0=无耐久概念/归零停效态）。
        /// **耐久消耗刷新复用本命令**（同槽重发=客户端角标更新，幂等）；**耐久归零不发
        /// UnequipItem——留槽停效（图标留位角标隐藏），UnequipItem 仅掠夺清槽用**</summary>
        public static BattleCommand EquipItem(string playerId, string unitId, int sliceIndex, int indexInSlice,
            int itemName, int slotKind, int slotIndex, int durabilityLeft)
        {
            return new BattleCommand
            {
                type = BattleCommandType.EquipItem,
                actorUnitId = playerId,
                targetUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = itemName,
                metadata = slotKind,
                direction = slotIndex,
                buffLevel = durabilityLeft,
            };
        }

        /// <summary>卸下物品命令工厂（死亡掠夺清槽——阵亡单位装备被击杀方掠走，客户端
        /// 图标行移除该槽位）。targetUnitId=装备单位；value=物品名、metadata=槽位种类、direction=槽位序号</summary>
        public static BattleCommand UnequipItem(string unitId, int sliceIndex, int indexInSlice,
            int itemName, int slotKind, int slotIndex)
        {
            return new BattleCommand
            {
                type = BattleCommandType.UnequipItem,
                actorUnitId = unitId,
                targetUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                value = itemName,
                metadata = slotKind,
                direction = slotIndex,
            };
        }

        /// <summary>获得物品卡命令工厂（命座授予/死亡掠夺）。actorUnitId=targetUnitId=获得玩家
        ///（同 ItemConsume 口径）；metadata=物品名、value=数量、buffLevel=装备实例耐久（
        /// 掠夺物耐久不变保留——客户端按 (物品,耐久) 条目镜像；新鲜授予 0=按配置满值建条目）。
        /// 客户端=本地手牌镜像新增（有则加数量/无则加卡，GainCard 对偶）+手牌刷新（快照权威自愈）</summary>
        public static BattleCommand ItemGain(string playerId, int sliceIndex, int indexInSlice,
            int itemName, int amount, int durability = 0, HandCardSource source = HandCardSource.Regular)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ItemGain,
                actorUnitId = playerId,
                targetUnitId = playerId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = itemName,
                value = amount,
                buffLevel = durability,
                cardSource = (int)source,
            };
        }

        /// <summary>获得单位卡命令工厂（docs/45 §7——购买角色/建筑卡
        /// 入手牌）。actorUnitId=targetUnitId=获得玩家（同 ItemGain 口径）；metadata=UnitName 枚举值、
        /// value=数量。客户端=本地手牌镜像新增+手牌刷新（快照权威自愈）</summary>
        public static BattleCommand CardGain(string playerId, int sliceIndex, int indexInSlice,
            int unitName, int count, HandCardSource source = HandCardSource.Regular)
        {
            return new BattleCommand
            {
                type = BattleCommandType.CardGain,
                actorUnitId = playerId,
                targetUnitId = playerId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = unitName,
                value = count,
                cardSource = (int)source,
            };
        }

        /// <summary>角色卡打出事实。value=实际消耗数量（初始无限卡为 0，其余来源为 1），
        /// metadata=UnitName，cardSource=精确来源，characterCardReadyTick=本次结算后的共享 CD。</summary>
        public static BattleCommand CardPlay(string playerId, int unitName, int consumed,
            HandCardSource source, int readyTick)
        {
            return new BattleCommand
            {
                type = BattleCommandType.CardPlay,
                actorUnitId = playerId,
                targetUnitId = playerId,
                metadata = unitName,
                value = consumed,
                cardSource = (int)source,
                characterCardReadyTick = readyTick,
            };
        }

        /// <summary>资源点采集命令工厂（docs/47）。actorUnitId=采集者单位、
        /// value=本次获得摩拉、metadata=采集后剩余次数（0=已耗尽→客户端移除表现件）、
        /// cell=资源点格。玩家摩拉入账由 MoraGainEffect→StatChange(StatKindMora) 单源承载
        /// （本命令只镜像资源点侧事实+采集飘字，勿在客户端消费本命令做池写）</summary>
        public static BattleCommand ResourceHarvest(string collectorUnitId,
            int sliceIndex, int indexInSlice, BattleCell nodeCell, int moraGain, int remaining)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ResourceHarvest,
                actorUnitId = collectorUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                cell = nodeCell,
                value = moraGain,
                metadata = remaining,
            };
        }

        /// <summary>3B 发现资源点命令。actorUnitId=发现者，resourceNode=新节点全量态。</summary>
        public static BattleCommand ResourceNodeDiscovered(string discovererUnitId, ResourceNodeState node)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ResourceNodeDiscovered,
                actorUnitId = discovererUnitId,
                cell = node.cell,
                resourceNode = node.Clone(),
            };
        }

        /// <summary>普通采集读条增量命令。value=startTick、metadata=finishTick；取消命令只使用 actorUnitId/cell。</summary>
        public static BattleCommand HarvestChannel(BattleCommandType type, string collectorUnitId,
            BattleCell nodeCell, int startTick = 0, int finishTick = 0)
        {
            return new BattleCommand
            {
                type = type,
                actorUnitId = collectorUnitId,
                cell = nodeCell,
                value = startTick,
                metadata = finishTick,
            };
        }

        /// <summary>元素反应命令工厂。metadata=反应子类型（ReactionKindMelt/Freeze）；value=反应级别。
        /// 融化的伤害并入已由 Damage 命令承载，本命令只播"反应发生"事件；冻结时客户端即时同步立牌冰色
        /// （冰色当拍即时可见，不靠下一拍快照）</summary>
        public static BattleCommand Reaction(string actorUnitId, string targetUnitId, int sliceIndex, int indexInSlice,
            int reactionType, int level)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Reaction,
                actorUnitId = actorUnitId,
                targetUnitId = targetUnitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = reactionType,
                value = level,
            };
        }

        /// <summary>属性变化命令工厂。metadata=属性子类型（StatKindEnergy/StatKindMora/StatKindStamina）；
        /// value=变化量（正=获取/负=消耗）。元能：unitId=单位，客户端 UnitView 缓存即时增量；
        /// 摩拉/体力：unitId=归属玩家（物品牌持有者），客户端 HUD 资源显示即时增量+快照权威刷新</summary>
        public static BattleCommand StatChange(string unitId, int sliceIndex, int indexInSlice,
            int statKind, int delta)
        {
            return new BattleCommand
            {
                type = BattleCommandType.StatChange,
                actorUnitId = unitId,
                targetUnitId = unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = statKind,
                value = delta,
            };
        }

        /// <summary>物品消耗命令工厂（统一消耗模型，docs/30）：技能消耗手牌物品牌（如酒/苹果）
        /// ——targetUnitId=归属玩家、metadata=物品名（ItemName 枚举值）、value=消耗数量、
        /// buffLevel=装备实例耐久（客户端按 (物品,耐久) 条目扣镜像；非装备恒 0）。
        /// 客户端应用=本地 handCards 镜像条目扣减（减尽移除）+手牌角标即时刷新（不等下一拍快照）</summary>
        public static BattleCommand ItemConsume(string playerId, int sliceIndex, int indexInSlice,
            int itemName, int amount, int durability = 0, HandCardSource source = HandCardSource.Regular)
        {
            return new BattleCommand
            {
                type = BattleCommandType.ItemConsume,
                actorUnitId = playerId,
                targetUnitId = playerId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                metadata = itemName,
                value = amount,
                buffLevel = durability,
                cardSource = (int)source,
            };
        }

        /// <summary>召唤命令工厂（部署）：summonUnit=新登场单位全量状态（客户端建 view）；
        /// actorUnitId=部署玩家（摩拉归属方）。部署成功时与 StatChange(Mora) 成对出现</summary>
        public static BattleCommand Summon(string deployPlayerId, int sliceIndex, int indexInSlice,
            UnitState summonedUnit)
        {
            return new BattleCommand
            {
                type = BattleCommandType.Summon,
                actorUnitId = deployPlayerId,
                targetUnitId = summonedUnit.unitId,
                sliceIndex = sliceIndex,
                indexInSlice = indexInSlice,
                summonUnit = summonedUnit,
            };
        }
    }
}
