using System;
using UnityEngine;
namespace GIC.Data
{


    /// <summary>
    /// 行动类型（选择阶段上交）
    /// </summary>
    public enum ActionType
    {
        [InspectorName("移动")]
        Move = 0,

        [InspectorName("战技")]
        Skill = 1,

        [InspectorName("爆发")]
        Burst = 2,

        [InspectorName("出战角色")]
        DeployUnit = 3,

        [InspectorName("出战建筑")]
        DeployBuilding = 4,

        [InspectorName("提升命座")]
        UpgradeConstellation = 5,

        [InspectorName("购买卡牌")]
        BuyCard = 6,

        [InspectorName("使用物品")]
        UseItem = 7,

        [InspectorName("装备物品")]
        EquipItem = 8,

        [InspectorName("势力特殊技能")]
        FactionSkill = 9,

        [InspectorName("开启核心宝箱")]
        OpenChest = 10,

        [InspectorName("空过")]
        Pass = 11,

        [InspectorName("取消技能预输入")]
        CancelSkillBuffer = 12,

        [InspectorName("切换操控角色")]
        SwitchCharacter = 13,

        [InspectorName("建筑升级")]
        BuildingUpgrade = 14,

        [InspectorName("炼金")]
        AlchemizeCard = 15,

        [InspectorName("移动牌库卡片")]
        ReorderDeck = 16,

        [InspectorName("购买建筑产卡")]
        PurchaseProducedCard = 17,
        DestroyActionCard = 18,
        PlayActionCard = 19,
    }

    /// <summary>
    /// 行动数据（即时制：提交即校验即结算；字段按类型部分有效）
    /// </summary>
    [Serializable]
    public class ActionData
    {
        [Header("归属")]
        public string playerId;
        public string unitId;
        public ActionType actionType;

        [Header("提交时刻（逻辑秒）")]
        public int turnNumber;

        /// <summary>本局的卡实例 ID；打出和炼金还必须匹配发牌组号，不能用陈旧输入打出下一组。</summary>
        public int cardInstanceId;
        public int cardGroup;
        public int actionSkillId;
        public int actionKind;
        public int actionOwnerUnit;
        public int actionTargetX;
        public int actionTargetZ;
        public bool actionTargetSet;
        public int actionPrefersBurst;
        public int actionPrefersDefense;

        /// <summary>重排的目标实例；移动到它原来的位置，不改动本组已发的牌。</summary>
        public int reorderTargetCardId;

        /// <summary>本端输入回执标识，不参与结算。</summary>
        public int cardRequestId;

        [Header("移动参数")]
        public Direction2D direction = Direction2D.Right;
        public int moveMagnitude;

        [Header("技能参数")]
        public int skillIndex;
        public string targetUnitId;
        public BattleCell targetCell;

        /// <summary>Explicit repeat selection: attempt an Outro on the currently controlled character.</summary>
        public bool repeatSelection;

        /// <summary>玩家已确认的技能输入可预存；旧回放和 AI 不带此标记。</summary>
        public bool bufferSkill;

        [Header("部署参数（DeployUnit 有效）")]
        /// <summary>出战角色（UnitName 枚举值）</summary>
        public int deployUnitName;

        /// <summary>分支命座 SkillName；首次部署选 0 命，重复出战用 targetUnitId 指定升命对象。单卡可省略。</summary>
        public int constellationChoice;

        /// <summary>本次选择所属等级；首次部署为 0，升命须与结算时的下一命一致。</summary>
        public int constellationLevel;

        /// <summary>本次打出的手牌来源（HandCardSource 枚举值）。Unspecified=旧输入，由 Host 按
        /// Regular → InitialInfinite → PurchasedFreeDeploy 的确定顺序选择；新输入可精确指定，防止同 ID 串卡。</summary>
        public int deployCardSource;

        /// <summary>部署落点</summary>
        public BattleCell deployCell;

        [Header("使用物品参数（UseItem 有效）")]
        /// <summary>使用的物品（ItemName 枚举值；消耗手牌 1 张；目标饮用单位复用 targetUnitId——
        /// 玩家级行动 unitId 留空〔同 DeployUnit 口径〕）</summary>
        public int useItemId;

        /// <summary>本次使用/装备的手牌来源（HandCardSource 枚举值）。Unspecified=旧输入，
        /// 由 Host 按 Regular → InitialInfinite → PurchasedFreeDeploy 的确定顺序选择。</summary>
        public int itemCardSource;

        [Header("购买参数（BuyCard 有效，docs/45 §7）")]
        /// <summary>购买的卡牌类型（CardType 枚举值：Unit=1/Item=0——单位卡/物品卡统一承载）</summary>
        public int buyCardType;

        /// <summary>购买的卡牌内容（UnitName 或 ItemName 枚举值）</summary>
        public int buyCardValue;

        /// <summary>购买来源建筑 UnitName；0=由 Host 按共享货仓唯一匹配。</summary>
        public int buyBuildingUnitName;

        /// <summary>购买成功后立即按本行动携带的落点打出；失败时回滚整次购买。</summary>
        public bool deployAfterPurchase;

        /// <summary>BuildingUpgrade 的 optionId，目标建筑复用 targetUnitId。</summary>
        public string buildingUpgradeId;

        [Header("装备物品参数（EquipItem 有效）")]
        /// <summary>装备的物品（ItemName 枚举值——subType 须为 Weapon/Accessory；装备即消耗手牌 1 张
        /// docs/01 §卡牌性质；目标装备单位复用 targetUnitId——玩家级行动 unitId 留空〔同 UseItem 口径，
        /// 精确指定目标=打出食物同款交互〕）</summary>
        public int equipItemId;

        /// <summary>装备的手牌条目实例耐久（「舍弃堆叠数量，统一采用耐久方案」：装备条目按
        /// 耐久分实例——客户端从拖拽的条目填充，Host 按此实例匹配消耗与安装/补充。新鲜卡=配置满值、
        /// 掠夺物=保留耐久。默认 0 序列化兼容。**已知边界**：旧回放/旧客户端
        /// 行动缺省 0——Host 按 (物品,0) 匹配可能错配到耐久 0 条目；回放须用同版本重录，
        /// 跨版本联机无此场景，暂不加防线</summary>
        public int equipDurability;

        /// <summary>决策来源标记：伙伴由玩家/配额脑直接操控时为 true，伙伴自主行动为 false。
        /// 仅用于输入来源记录、回放与 hash；不影响体力价格、支付门槛或势力技能津贴。
        /// 默认 false，保留字段以兼容既有行动流。</summary>
        public bool isPlayerDirectControl;

        /// <summary>行动产生时刻（tick 数，docs/active/48 §8——RTSFlowController
        /// 提交时写入；段命令流对齐用；0=旧回放/旧客户端兼容缺省）</summary>
        public int submitTick;

        /// <summary>方向持续移动：aimX/Z 是千分方向，双零回中停步。旧版回放仍使用远点寻路。</summary>
        public bool moveContinuous;

        /// <summary>离开手操时交还控制权。仅对 moveContinuous 有效；无 unitId 的交权只由房主产生。</summary>
        public bool releaseMoveControl;

        /// <summary>显式连续移动落点；(0,0) 不回落旧方向和格步数。</summary>
        public bool moveAtPoint;

        /// <summary>移动目标点 X（厘米）。</summary>
        public int targetX;

        /// <summary>移动目标点 Z（厘米，同上）</summary>
        public int targetZ;

        /// <summary>显式连续落点；即使坐标是 (0,0) 也不回落 deployCell。</summary>
        public bool deployAtPoint;

        /// <summary>仅用于本端把确认批的结算结果对应回一次部署交互，不参与规则判定。</summary>
        public int deployRequestId;

        /// <summary>部署自由落点 X（厘米）。旧格指令未声明连续点且两轴均为零。</summary>
        public int deployX;

        /// <summary>部署自由落点 Z（厘米，同上）</summary>
        public int deployZ;

        // ==================== 技能瞄准（蓝图 §4.1/§8——自由角瞄准） ====================
        // direction（Direction2D 十字）只作输入兜底：AI 与旧 HUD
        // 链上交的十字方向由 AimVectorOf 单源桥为轴对齐向量（十字=向量子集，判定数学天然兼容）；
        // 瞄准层直接填任意角千分向量（拖拽轮盘落点/点击落点→施法者→落点方向）。

        /// <summary>瞄准向量 X（千分定点：轴向单位向量×1000，如 (1000,0)=东、(707,707)=东北 45°；
        /// =0 时由 AimVectorOf 按 direction/targetCell/targetUnitId 桥推导）</summary>
        public int aimX;

        /// <summary>瞄准向量 Z（千分定点，同上；X/Z 双 0=未声明走桥）</summary>
        public int aimZ;

        internal ActionData Copy() => (ActionData)MemberwiseClone();

        public override string ToString()
        {
            return $"[ActionData {playerId}/{unitId} {actionType} turn={turnNumber}" +
                   (actionType == ActionType.Move ? $" dir={direction} mag={moveMagnitude}" : "") +
                   (actionType == ActionType.Skill ? $" skill={skillIndex} target={targetUnitId}" : "") +
                   (actionType == ActionType.DeployUnit ? $" unit={(UnitName)deployUnitName} at={deployCell}" : "") + "]";
        }
    }
}
