using System;
using System.Collections.Generic;
namespace GIC.Data
{


    /// <summary>
    /// 单位状态快照条目（选择阶段头全量）
    /// </summary>
    [Serializable]
    public class UnitState
    {
        public string unitId;
        public string unitName;
        public string playerId;
        public int team;
        public BattleCell position;
        public int hp;
        public int maxHp;
        public int attack;
        public int defense;
        public int attackSpeed;

        /// <summary>移速（移动距离=10%×移速换算的基准值——HUD 瞄准与 Host 同源）</summary>
        public int moveSpeed;
        public int dyedElement;

        /// <summary>染色层数（docs/06 §6.2 多层附着；旧回放/旧端缺省 0——消费方按
        /// 「dyedElement≠Physical 且层数≤0 → 归一为 1」兼容）</summary>
        public int dyedLayers;
        public int isCorpse;
        public int isFrozen;

        /// <summary>灵魂标记：死亡伙伴/魔神的灵魂驻留地脉维度——同位生成、
        /// 每秒拍末 −10% 最大生命衰减、扣完灵魂与尸体双双消散、尸体复苏时灵魂归体消散；无行动不可上交；
        /// 只继承基础属性（无装备/无 Buff/无命座加成、满血）+治疗效率 50（受疗者效率乘区单出口自动减半
        /// 一切治疗）；可被地脉内单位按标准单位交互（未来胡桃/丽莎相位技能入地脉清理灵魂）。
        /// 客户端建幽灵立牌（半透明冰蓝立牌图）+地脉视角专属显示</summary>
        public int isSoul;

        /// <summary>所在维度（BattleDimension 枚举值：0=主世界，1=地脉；未来霜月等追加）。
        /// 主世界快照域一律按「dimension==主世界」判定；非主维度单位仅在其维度视角显示</summary>
        public int dimension;

        /// <summary>命座等级（docs/09：0~3——3★+同名重复出战升命；命座被动由 Host
        /// ConstellationApplier 结算，本字段=展示/升命门控/联机同源真源）</summary>
        public int constellation;

        /// <summary>按等级下标记录已选 SkillName；下标 0 的值为 0 表示没有登场命座。</summary>
        public List<int> constellationChoices = new List<int>();

        /// <summary>元能当前值/上限（上限=UnitConfig baseEnergy，爆发门槛=技能条目 EnergyCost）</summary>
        public int energy;
        public int maxEnergy;

        /// <summary>理智（歌声之环 tick 恢复结算携带；基值=UnitConfig baseSanity 回落 50、
        /// 钳制 -300~300（UnitStats RangedInt）；玩法消费方随未来理智机制接线）</summary>
        public int sanity;
        public int volume;

        /// <summary>受击圆柱直径（格=世界单位；0=未指定回落全局 0.42——BattleMetrics.CylinderDiameterOf 单出口解析）。
        /// 投射物接触判定/命中预判/底座盘视觉/选中弧光贴紧四消费方同源；
        /// Host BuildUnitState 从 UnitData.受击圆柱直径 填充，联机随快照自动携带</summary>
        public float cylinderDiameter;

        /// <summary>操控层级（UnitTier 枚举值；Host BuildUnitState 从 BattleHeuristics.TierOf 填充——
        /// 试招沙盒的层级覆盖 Unit.TierOverrideStars 经此进快照，客户端技能盘门控与 Host 同源
        /// （「开一把试招」：覆盖不进快照则客户端按原星判 3★=伙伴档，战技被门控置灰拦截）；
        /// 0=未填（旧快照/异常）——消费方回落 UnitConfig 星级换算）</summary>
        public int tier;

        /// <summary>探索视野终值（厘米，含命座）；逐拍破雾使用模拟的同源属性，而不是从快照推算。</summary>
        public int exploreVision;

        // ==================== 连续位置与冷却（蓝图 §8） ====================

        /// <summary>连续位置 X（厘米，真源=UnitGridPosition.PositionCm；1 格=100cm=1 世界单位）。
        /// position（格）自此为派生粗粒度值——**弹道命中判定/投射物求交/欧氏域消费一律读本字段**；
        /// v8 用 hasPositionCm 标记，0 是地图边界上的合法坐标。</summary>
        public int posX;

        /// <summary>连续位置 Z（厘米，同上）</summary>
        public int posZ;
        public bool hasPositionCm;

        /// <summary>战技（Normal 型）攻击 CD 剩余 tick（0=就绪；蓝图 §4.3「战技 CD=3 秒」——
        /// 即时制攻击节流；客户端 HUD CD 转圈随每秒快照校准+SkillCast 命令即时起点）</summary>
        public int attackCdRemainTicks;

        /// <summary>爆发 CD 剩余 tick（0=就绪；蓝图 §4.3「爆发 CD=6 秒」+元能门槛双 gate——
        /// 本字段仅 CD 维度，元能门槛仍走 costs 资源链）</summary>
        public int burstCdRemainTicks;

        /// <summary>普通采集读条（Host 权威 tick；0=未采集中）</summary>
        public int harvestActive;
        public BattleCell harvestNode;
        public int harvestStartTick;
        public int harvestFinishTick;

        /// <summary>建筑施工状态。部署即入场；完工后 isUnderConstruction=false，但绝对工期与最终档位保留，
        /// 供客户端表现、断线对账和回放 hash 使用。非卡牌部署的核心等旧单位各字段保持默认值。</summary>
        public bool isUnderConstruction;
        public int constructionStartTick;
        public int constructionFinishTick;

        /// <summary>施工前的配置基础生命；十档生命推进以此值为唯一基准，不受当前生命变化影响。</summary>
        public int constructionBaseHp;

        /// <summary>已应用的施工档位（0~10）。0=初始 50%，10=完工 100%；重复推进不得重复治疗。</summary>
        public int constructionStep;

        /// <summary>完工赠卡与首批货已结算标记。</summary>
        public bool commercialInitialized;
        /// <summary>旧实例产线字段；新格式仅作共享产线镜像，权威状态在玩家资源 buildingProductions。</summary>
        public int productionGroupsRemaining;

        /// <summary>该建筑实例已购买的升级 optionId。</summary>
        public List<string> buildingUpgradeIds = new List<string>();

        /// <summary>武器：ItemName 枚举值，0=空槽（武器槽恒 1，docs/05 §5.2）。
        /// Host BuildUnitState 从 UnitEquipment 填充；客户端=血条右侧装备图标行（首个图标）+瞄准域槽位预判</summary>
        public int weaponItem;

        /// <summary>武器耐久（0=无耐久概念）</summary>
        public int weaponDurability;

        /// <summary>配件槽位表（按槽序平铺，长度=该单位配件槽上限〔眷属 1/伙伴 2/魔神 3〕；0=空槽）——
        /// 客户端图标行按槽序渲染、瞄准域「有空槽」预判读零位存在性</summary>
        public List<int> accessoryItems = new List<int>();

        /// <summary>配件耐久表（与 accessoryItems 平行；0=空槽/无耐久概念）</summary>
        public List<int> accessoryDurability = new List<int>();

        public List<BuffState> buffs = new List<BuffState>();
    }

    /// <summary>
    /// 连续位置优先。没有位置标记的旧快照/手工构造态保留原有的逐轴回落规则。
    /// </summary>
    public static class UnitStatePosExtensions
    {
        /// <summary>连续位置 X（厘米）</summary>
        public static int PosXCm(this UnitState state)
            => state.hasPositionCm || state.posX != 0 ? state.posX : state.position.CenterXCm;

        /// <summary>连续位置 Z（厘米；同上）</summary>
        public static int PosZCm(this UnitState state)
            => state.hasPositionCm || state.posZ != 0 ? state.posZ : state.position.CenterYCm;
    }

    /// <summary>
    /// 玩家资源快照条目（摩拉/体力/手牌/牌库；只携带初始值不结算）
    /// </summary>
    [Serializable]
    public class PlayerResourceState
    {
        public string playerId;
        public int mora;
        public int stamina;
        public int handCardCount;
        public int deckCardCount;

        /// <summary>该玩家全部角色手牌共享的下次可打出 tick；建筑卡与物品卡不读取此字段。</summary>
        public int characterCardReadyTick;

        /// <summary>该玩家按建筑类型共享的货仓。</summary>
        public List<BuildingStockState> buildingStocks = new List<BuildingStockState>();

        /// <summary>共享产线快照版本；0=旧实例倒计时数据，1=按建筑类型共享。</summary>
        public int buildingProductionStateVersion;
        public List<BuildingProductionState> buildingProductions = new List<BuildingProductionState>();

        /// <summary>手牌区建筑产卡队列（Produced 待购）：有序列表，前 2 项展示在手牌区右侧商店区，
        /// 其余顺延到下次轮换；展示过的在下次有效轮换时消失。旧快照缺省为空列表。</summary>
        public List<ProducedHandCardState> producedHand = new List<ProducedHandCardState>();

        /// <summary>手牌区产卡状态版本；0=旧快照（无商店区）。</summary>
        public int producedHandStateVersion;
        public int staminaSpentTowardActionCard;
        public int actionCardStateVersion;
        public List<int> firstDeployedUnits = new List<int>();
        public List<ActionPolicyState> actionPolicies = new List<ActionPolicyState>();

        /// <summary>手牌条目（卡+持有数量；初始手牌=初始卡组按顺序获得+开局送
        /// 200 摩拉+60 体力，编没编货币卡都送。物品/角色条目 count=局内真源；
        /// 货币条目 count=资源池镜像（快照序列化时映射））</summary>
        public List<HandCard> handCards = new List<HandCard>();

        /// <summary>循环牌库完整状态；开局客户端和回放由它重建，不从当前两张手牌推测。</summary>
        public BattleDeckState deck;
    }

    [Serializable]
    public class BattleDeckState
    {
        public List<HandCard> cards = new List<HandCard>();
        public List<int> dealtIds = new List<int>();
        public int nextIndex;
        public int lastInstanceId;
        public int group;

        /// <summary>旧快照冷却拍；新格式仅用于缺省数据迁移。</summary>
        public int alchemyReadyTick;
        public int alchemyCharges;
        public int nextAlchemyChargeTick;
        public int alchemyChargeStateVersion;
        public int staminaSpentTowardActionCard;
        public int actionCardStateVersion;
        public List<int> firstDeployedUnits = new List<int>();
        public List<ActionPolicyState> actionPolicies = new List<ActionPolicyState>();
    }

    [Serializable]
    public class ActionPolicyState
    {
        public int unitName;
        public int burstPriority;
        public int defensePriority;
        public string followUnitId;
        public int routeX;
        public int routeZ;
        public bool routeEnabled;
        public ActionPolicyState Clone() => new ActionPolicyState
        { unitName = unitName, burstPriority = burstPriority, defensePriority = defensePriority, followUnitId = followUnitId,
            routeX = routeX, routeZ = routeZ, routeEnabled = routeEnabled };
    }

    /// <summary>手牌来源。Unspecified 仅用于旧行动输入，不应作为权威手牌条目的最终来源。
    /// Produced=建筑生产入库卡：产卡时不付费，打出（部署/用物品/装备）时按购买价扣摩拉；
    /// 炼金照常可用。PurchasedFreeDeploy 仍是「已付费/赠送」的免费部署卡。</summary>
    public enum HandCardSource
    {
        Unspecified = 0,
        Regular = 1,
        InitialInfinite = 2,
        PurchasedFreeDeploy = 3,
        Produced = 4,
        Action = 5,
        Constellation = 6,
    }

    /// <summary>
    /// 手牌条目（「获得卡片=手牌构建唯一入口」：卡=条目+持有数量一等属性——
    /// 获得=有则加数量/无则加卡；失去=减数量/减至零移除卡，对称）。
    /// 角色卡恒 1（卡不消耗，docs/01）；普通物品卡=备战数起（使用/装备后消耗）；
    /// 货币物品牌（摩拉/体力）持有数量=玩家资源池（PlayerResourceState.mora/stamina 即该牌堆张数，
    /// 资源池是牌堆的视图非独立系统）。
    /// **装备实例耐久（舍弃堆叠数量，统一采用耐久方案）**：装备类物品（Weapon/Accessory）
    /// 条目按耐久分实例——同物异耐久=不同条目（掠夺物耐久不变保留、新鲜卡=配置 Durability 满值），
    /// 条目身份=(cardType, value, durability)；非装备物品恒 0 不参与匹配。旧数据缺省 0=新鲜/非装备语义
    /// （快速迭代期存档每次重建，无迁移负担）。
    /// </summary>
    [Serializable]
    public class HandCard
    {
        public int cardType;
        public int value;
        public int count;

        /// <summary>循环牌库中的唯一实例；旧录制与局前卡组条目没有实例 ID。</summary>
        public int instanceId;

        /// <summary>装备实例耐久（Weapon/Accessory 条目=实例身份之一；非装备恒 0）</summary>
        public int durability;
        public int actionSkillId;
        public int actionOwnerUnit;
        public int actionKind;
        public int actionTargetX;
        public int actionTargetZ;
        public bool actionTargetSet;
        public string actionTargetUnitId;
        public int actionPrefersBurst;
        public int actionPrefersDefense;

        /// <summary>手牌来源。物品按 cardType/value/durability 与购买状态合并：
        /// Regular 与 PurchasedFreeDeploy 均属已拥有，Produced 待购单独成堆；单位永不堆叠。
        /// 旧快照缺省 Unspecified；重建权威手牌时必须归一为 Regular。</summary>
        public int source;
        public HandCard() { }

        public HandCard(CardId id, int count, HandCardSource source = HandCardSource.Regular)
        {
            cardType = (int)id.cardType;
            value = id.value;
            this.count = count;
            this.source = (int)source;
        }

        /// <summary>权威手牌来源；旧条目读取时可由重建入口归一，不在此隐式修改序列化字段。</summary>
        public HandCardSource Source => (HandCardSource)source;
        public bool IsInitialInfinite => Source == HandCardSource.InitialInfinite;
        public bool HasFreeDeploy => Source == HandCardSource.PurchasedFreeDeploy;

        /// <summary>建筑生产入库的待购买卡：单击购买后转为 PurchasedFreeDeploy，购买过程不换组。</summary>
        public bool IsProduced => Source == HandCardSource.Produced;

        /// <summary>复制完整条目身份，避免快照或 Replay header 丢失来源。</summary>
        public HandCard Clone() => new HandCard(AsCardId(), count, Source)
        {
            durability = durability,
            instanceId = instanceId,
            actionSkillId = actionSkillId,
            actionOwnerUnit = actionOwnerUnit,
            actionKind = actionKind,
            actionTargetX = actionTargetX,
            actionTargetZ = actionTargetZ,
            actionTargetSet = actionTargetSet,
            actionTargetUnitId = actionTargetUnitId,
            actionPrefersBurst = actionPrefersBurst,
            actionPrefersDefense = actionPrefersDefense,
        };

        public CardId AsCardId() => new CardId((CardType)cardType, value);
        public ItemName AsItemName() => (ItemName)value;
        public UnitName AsUnitName() => (UnitName)value;
        public bool IsUnit => (CardType)cardType == CardType.Unit;

        /// <summary>货币物品牌（摩拉/体力——数量走资源池的牌堆）</summary>
        public bool IsCurrency => (CardType)cardType == CardType.Item
            && (value == (int)ItemName.Mora || value == (int)ItemName.Stamina);
    }

    /// <summary>手牌区建筑产卡条目（Produced 待购）：同种卡合并数量，列表序即展示/顺延顺序。</summary>
    [Serializable]
    public class ProducedHandCardState
    {
        public int cardType;
        public int cardValue;
        public int count;
        public int durability;

        public ProducedHandCardState Clone() => new ProducedHandCardState
        {
            cardType = cardType,
            cardValue = cardValue,
            count = count,
            durability = durability,
        };
    }

    /// <summary>共享货仓中的单种商品。</summary>
    [Serializable]
    public class BuildingStockCardState
    {
        public int cardType;
        public int cardValue;
        public int count;

        public BuildingStockCardState Clone() => new BuildingStockCardState
        {
            cardType = cardType,
            cardValue = cardValue,
            count = count,
        };
    }

    /// <summary>玩家与建筑类型共同确定的一条共享货仓。</summary>
    [Serializable]
    public class BuildingStockState
    {
        public string buildingUnitName;
        public int nextRestockTick;
        public List<BuildingStockCardState> cards = new List<BuildingStockCardState>();

        public BuildingStockState Clone()
        {
            var copy = new BuildingStockState
            {
                buildingUnitName = buildingUnitName,
                nextRestockTick = nextRestockTick,
            };
            foreach (var card in cards) copy.cards.Add(card.Clone());
            return copy;
        }
    }

    /// <summary>
    /// 战场全量快照（每选择阶段头广播一次；断线重连 = 重发快照 + 跳过演算）
    /// </summary>
    /// <summary>玩家某种建筑的共享产线；销毁实例不会删除该玩家资源条目。</summary>
    [Serializable]
    public class BuildingProductionState
    {
        public string buildingUnitName;
        public int productionGroupsRemaining;
        public bool initialIntervalClaimed;

        public BuildingProductionState Clone() => new BuildingProductionState
        {
            buildingUnitName = buildingUnitName,
            productionGroupsRemaining = productionGroupsRemaining,
            initialIntervalClaimed = initialIntervalClaimed,
        };
    }

    [Serializable]
    public class BattleSnapshot
    {
        public int turnNumber;
        public List<UnitState> units = new List<UnitState>();
        public List<PlayerResourceState> resources = new List<PlayerResourceState>();

        /// <summary>秒拍头资源点权威态（docs/47）：客户端表现层对齐与 AI
        /// 采集候选消费域——剩余次数/在场集合以此为准（采集时刻变化走 ResourceHarvest 命令增量，
        /// 秒拍头快照整表覆盖自愈）</summary>
        public List<ResourceNodeState> resourceNodes = new List<ResourceNodeState>();

        /// <summary>安柏 3B 每单位下次发现资源 tick（快照恢复与确定性 hash 同源）</summary>
        public List<ResourceDiscoveryState> resourceDiscoveryTicks = new List<ResourceDiscoveryState>();

        /// <summary>安柏快速采集独立冷却（单位×资源点；断线/快照自愈与确定性 hash 同源）</summary>
        public List<QuickHarvestCooldownState> quickHarvestCooldowns = new List<QuickHarvestCooldownState>();

        /// <summary>主世界单位视图单源查询（隔离纪律的结构件）：
        /// 快照含跨维度单位，主世界消费域一律走本口而非手写过滤——判据=dimension（规范判据，
        /// UnitState 注释口径；isSoul 只区分灵魂——未来霜月相位单位 isSoul=0 但 dimension≠0 会被漏过）；
        /// 新维度（霜月）落地时此处一处收口；存量散点过滤逐步迁移（迁移面=HUD 雾统计/瞄准域/
        /// 绘制遍历，见 skill 审计义务）。当前与 isSoul==0 等价（跨维单位只有灵魂，两字段同写）</summary>
        public IEnumerable<UnitState> MainWorldUnits()
        {
            foreach (var u in units)
                if (u != null && u.dimension == (int)BattleDimension.MainWorld)
                    yield return u;
        }
    }
}
