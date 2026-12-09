using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Video;
using UnityEngine.Serialization;
using GIC.Framework;
using GIC.Tool;
namespace GIC.Data
{


    [CreateAssetMenu(fileName = "UnitConfig", menuName = "Game/UnitConfig")]
    public class UnitConfig : ScriptableObject
    {
        /// <summary>
        /// 哨兵值：表示该属性未手动设置，应使用派生值
        /// </summary>
        public const int Unspecified = -64;
        public const int MaxConstellation = 3;

        [System.Serializable]
        public class ConstellationOption
        {
            public SkillConfig skill;
            public int aiScore;
        }

        [System.Serializable]
        public class ConstellationTier
        {
            public ConstellationOption[] options = new ConstellationOption[2];
        }

        [System.Serializable]
        public class UnitData
        {
            public UnitName unitName = UnitName.Amber;
            public UnitType unitType = UnitType.Character;
            public FactionType[] factions;

            public Sprite avatar;
            public List<Sprite> cards;
            public Sprite nameCard;

            /// <summary>战斗立牌图（纸片人全身立绘，gic-paperdoll 产物）；null 时立牌回落 avatar 头像</summary>
            public Sprite 立牌图;

            /// <summary>建筑立牌夜间发光贴图，与立牌图完整矩形逐像素对齐。黑色不发光。</summary>
            public Texture2D buildingEmission;

            /// <summary>攻击立牌图（2026-11-09 低成本眷属表现；仅 立牌程序化动作 生效）：攻击瞬间换用的
            /// 姿态立牌（挥击/突刺定格姿势），突进收回后换回 立牌图。素材与 立牌图 同画幅、同人物占比、
            /// 脚底线对齐（UnitView 换图不改缩放）。null=攻击只做倾身突进不换图</summary>
            public Sprite 攻击立牌图;

            /// <summary>立牌程序化动作（2026-11-09 用户拍板「对于眷属单位，不需要为每个动作制作视频，
            /// 只要一个待机静态立牌即可……参考许多成本低的小游戏那样」）：无待机视频的静态立牌单位启用
            /// 低成本表现——移动=立牌上下跳动（正弦）、攻击=立牌微倾+向前突进再收回（攻击瞬间换
            /// 攻击立牌图）。false=旧行为（静态立牌不动）。仅对静态立牌路径生效（有视频的单位走视频、
            /// 3D 建筑模型路径忽略）</summary>
            public bool 立牌程序化动作;

            /// <summary>立牌循环动画视频（B-S3 视频路线：绿幕 mp4 + VideoPlayer→RT + 运行时 ChromaKey 抠色；
            /// 显存恒定、与帧数无关；null=静态立牌兜底。序列帧路线（立牌动画帧/立牌动画帧率）已随
            /// 2026-10-05 拍板「序列帧是以前尝试时遗留下的，全部移除，统一用视频或静态立牌兜底」全库退役。
            /// 移动循环片同日迁移至 per-skill（决策四十四「尽可能统一」）：配 Move 型技能 SkillData.动作视频
            /// ——单位级 移动动画视频 字段已删除，本字段只承载待机片</summary>
            public VideoClip 立牌动画视频;

            /// <summary>建筑 3D 模型预制体（2026-10-28 骑士团总部接入）：配置后战斗内以真实 3D 模型替代纸片立牌；
            /// null=沿用立牌图/头像/视频路径。底座、血条、命中拾取、冻结着色、消散与维度隐藏仍由 UnitView 统一处理</summary>
            public GameObject 建筑模型;

            /// <summary>建筑模型显示宽度（格；按模型原始包围盒 X 尺寸等比缩放，1=一格宽）</summary>
            public float 建筑模型宽度 = 1f;

            /// <summary>专属弹射物（2026-10-05 拍板「每位伙伴角色单独定制弹射物，通用染色箭矢保留给眷属」）：
            /// 本单位一切投射物表现（命中箭/消散箭/箭雨落箭三路）改用此 Sprite、不做元素染色（美术即最终色）；
            /// null=回落通用 ArrowBolt+箭矢色板元素染色（眷属/未定制单位路径，零回归）。
            /// 素材约定：长轴横向（箭头朝右）、导入规格对齐 ArrowBolt（PPU 100/中心 pivot/maxSize 512）</summary>
            public Sprite 专属弹射物;

            /// <summary>专属弹射物缩放（乘在 BattlePlayer「箭矢长度」归一化之上；1=与通用箭矢同大——
            /// 圆形弹射物（水球等）按观感另调）</summary>
            public float 专属弹射物缩放 = 1f;

            /// <summary>专属弹射物自转速度（度/秒；2026-11-09 用户拍板「芭芭拉的水弹能一直绕中心旋转」）：
            /// 0=不自转（默认，与既有直线弹射物一致）；正值逆时针、负值顺时针，飞行全程绕 sprite 中心
            /// 在屏幕平面内持续旋转、不随飞行方向对齐（水球类无朝向语义）。仅对已配 专属弹射物 的单位生效，
            /// 通用染色箭矢/专属直线弹射物维持按飞行方向对齐的旧行为</summary>
            public float 专属弹射物旋转速度 = 0f;

            /// <summary>立牌离地高度（格，1 格=1 世界单位；2026-09-27 拍板新增）：纸片人整体上浮——
            /// 飞行/悬浮单位调高（安柏=0.5）；**默认 0.05=AI 生成立牌底部渐隐行的陷地观感补偿基线**
            /// （2026-09-27 全员拍板统一 0.05，真实贴地需显式设 0）。底座圆盘不随浮空（受击圆柱
            /// 可视化=视觉即判定，判定恒在地面格）；血条/名字/Buff 行挂倾斜组随浮空同步抬高</summary>
            public float 离地高度 = 0.05f;

            /// <summary>立牌额外缩放（2026-09-27 拍板新增，乘在 BattlePlayer「全身立牌放大倍数」之上；
            /// 1=不缩放。**2026-11-09 起承担「设定身高比例」**——基准=凯亚 185cm 记 1.0，
            /// 其余角色 = 设定身高 ÷ 185（芭芭拉 160→0.865、安柏 158→0.854）。配合下面的
            /// 立牌主体占比，立牌主体（不是画布）的屏上高度恒 = 0.55 × 本值）</summary>
            public float 额外缩放 = 1f;

            /// <summary>立牌主体占比（2026-11-09 新增；0 或 1=按画布高直接铺满，旧行为）：待机立牌动画
            /// 里**人物主体像素高 ÷ 片高**。视频路径的 quad 高 = AvatarHeight×额外缩放 ÷ 本值，
            /// 底边仍贴地——把「画布里的空白留白」折算掉，使各角色主体真的同高（安柏待机片留白多
            /// 0.759、凯亚/芭芭拉 0.973，不折算她就白白矮 21%）。头顶条锚点恒用 0.55×额外缩放=真实身高，
            /// 所以本值只影响画面、不影响血条高度。**2026-11-09 起静态立牌图同口径生效**（静态路径画布高
            /// 也按本值折算，唯 3D 建筑模型路径忽略——模型高由 prefab 包围盒定）。</summary>
            public float 立牌主体占比 = 1f;

            /// <summary>立牌前移（格，2026-10-14 拍板新增）：立牌体在格内向屏幕前方（朝相机）平移、
            /// 底座圆盘与受击判定恒留格心不动（视觉即判定纪律不破）。俯视视角立牌（协议核心）的
            /// 画面重心偏向画布上部，若仍以格心摆放、玩家俯角观察时塔体视觉偏上（偏格深处）——
            /// 正值把立牌体拉近相机补偿回格心观感。0=不移动（普通角色立牌默认）</summary>
            public float 立牌前移 = 0f;

            public bool hideInBackpack = false;

            [Header("稀有度")]
            [Range(1, 5)]
            public int starLevel = 3;
            /// <summary>出战摩拉。Unspecified=按星级默认表回落（默认表按单位类型分档，见 GetDeployCost）——
            /// 建筑自 2026-10-23 起默认表自含，无需逐座显式配置</summary>
            public int deployCost = Unspecified;

            /// <summary>角色卡打出后，该玩家全部角色手牌共享的冷却秒数。Unspecified=按眷属/伙伴/魔神星级回落；
            /// 安柏等角色的显式覆写由资产配置负责，代码不在此按具体 UnitName 特判。</summary>
            public int 打出CD秒 = Unspecified;

            /// <summary>建筑从入场到完工的秒数。Unspecified=按 1~5 星回落 3/8/12/20/30 秒。</summary>
            public int 建造时间秒 = Unspecified;

            [Header("武器")]
            public WeaponType weaponType = WeaponType.Claymore;

            [Header("基础属性")]
            public int baseHP = Unspecified;
            public int baseAttack = Unspecified;
            public int baseDefense = Unspecified;
            public int baseAttackSpeed = Unspecified;
            public int baseMoveSpeed = Unspecified;
            public int baseLuck = Unspecified;
            public int baseTenacity = Unspecified;
            public int baseMastery = Unspecified;
            public int baseSanity = Unspecified;

            [Header("战斗属性")]
            public int baseLifeSteal = Unspecified;
            public int baseHealEfficiency = Unspecified;
            public int baseHarvestEfficiency = Unspecified;
            public int baseEnergy = Unspecified;

            [Header("常态移动")]
            public ForceType normalMoveType = ForceType.Walk;

            [Header("碰撞规则")]
            public bool blockAllies = true;
            public bool blockEnemies = true;
            public bool blockedByEnemies = true;
            /// <summary>与友方互不阻挡（2026-09-26 拍板「只要这个单位 互不阻挡 字段为 true，无论是他穿
            /// 其它友军，还是友军穿他，都不阻挡」——双向豁免单字段：本单位不阻挡友方进入其格 +
            /// 本单位移动/部署也不被友方阻挡。配置驱动单源：RTSMovementSystem/DeployUnitExecutor/
            /// 两客户端预览四处同读，改配置即全链路响应）</summary>
            public bool 与友方互不阻挡 = false;

            /// <summary>受击圆柱直径（格=世界单位；2026-09-29 协议核心批新增）：连续命中判定的
            /// per-unit 受击体直径（docs/05 §5.3「受击体=立牌真实大小的圆柱」），底座圆盘同源可视化
            /// （视觉即判定）、选中弧光贴紧值按它折算。0=未指定回落全局 BattleMetrics.UnitCylinderDiameter
            /// （0.42——消费侧经 BattleMetrics.CylinderDiameterOf 单出口解析，Data 层勿反向引用 Battle 常量）；
            /// 协议核心=0.8（近乎占满格，大目标易命中=攻城手感）</summary>
            public float 受击圆柱直径 = 0f;

            [Header("重量（弹性碰撞的质量，2026-11-08）")]
            /// <summary>重量（质量，≥1；2026-11-08 拍板「参考皇室战争：巨人比小骷髅更难推动」）：
            /// 友军弹性分离按**反质量**分摊位移——重者几乎不动，轻者全额让位
            /// （UnitSeparationSystem）。移动中的单位当 tick 视为不可推（只推静止方）。
            /// 0=未指定，按类型/星级推定（GetEffectiveWeight）。建筑虽为硬墙不参与分离，
            /// 仍按 20 给值，保「强制位移」类玩法语义一致。</summary>
            public int 重量 = 0;

            [Header("元素")]
            public ElementType selfElement = ElementType.Physical;

            [Header("视野（2026-10-03 拍板拆分：攻击视野=AI 追击感知半径 / 探索视野=破雾半径；2026-10-17 迷雾批改名迷雾视野→探索视野）")]
            /// <summary>攻击视野（2026-10-03 拍板「眷属总是向协议核心进攻，除非攻击视野内有其它敌人」）：
            /// 眷属 AI 追击**非核心**敌人的感知半径——**厘米**（决策九十五 P5 视野域 cm 化：1 格=100cm；
            /// 蓝图 §10 直译 5 格→500/安柏 8 格→800）；视野外的敌不关心（皇室战争式）；
            /// 协议核心无视野门槛恒为目标，非核心敌还须严格近于核心（同距核心优先）。
            /// Unspecified=回落 500。攻击档自身射程即感知边界（射程≤视野对现役单位恒成立）。
            /// 未来 Buff 要改它时再入 StatType（预留勿提前造）。</summary>
            public int 攻击视野 = Unspecified;

            /// <summary>探索视野（原「迷雾视野」，2026-10-17 迷雾批改名）：可自动破除迷雾的范围
            /// ——**厘米**（决策九十五 P5 视野域 cm 化：回落 1 格→100、安柏/协议核心 2 格→200 已迁资产）
            /// ——迷雾系统（docs/active/44）按 UnitStats.VisionRange 终值计算探查半径。
            /// StatType.VisionRange 基值管线（安柏 1命「视野提升」休眠数据位挂此管线，C1Vision 参数已迁 cm）。
            /// 序列化兼容：FormerlySerializedAs 保旧资产「迷雾视野」字段值零迁移。</summary>
            [UnityEngine.Serialization.FormerlySerializedAs("迷雾视野")]
            public int 探索视野 = Unspecified;

            [Tooltip("100% 在 3 秒内破雾；未指定时眷属 50%、其余 100%。同队覆盖只取最高效率。")]
            public int 破雾效率 = Unspecified;

            [Header("标签")]
            public UnitTag[] tags;

            [Header("技能（2026-09-23 独立化：SkillConfig 资产引用列表；顺序=skillIndex 语义勿重排；通用技能共享资产）")]
            public List<SkillConfig> skills = new List<SkillConfig>();

            [Header("分支命座（按 0~3 命排列；每级 1~3 张，0 命可留空）")]
            public List<ConstellationTier> constellationTiers = new List<ConstellationTier>();

            /// <summary>已配置命座等级的 3 星及以上角色。</summary>
            public bool HasConstellation => IsCharacter && starLevel >= 3 && constellationTiers?.Count == MaxConstellation + 1;

            /// <summary>按配置顺序返回当前级的合法卡片；未配置或配置错误时拒绝升命。</summary>
            internal IReadOnlyList<ConstellationOption> GetConstellationOptions(int level)
            {
                if (level < 0 || level > MaxConstellation) return null;
                if (!HasConstellation)
                    return level == 0 && (constellationTiers == null || constellationTiers.Count == 0)
                        ? System.Array.Empty<ConstellationOption>() : null;
                var options = constellationTiers[level]?.options;
                if (level == 0 && (options == null || options.Length == 0)) return System.Array.Empty<ConstellationOption>();
                if (options == null || options.Length < 1 || options.Length > 3) return null;
                for (int i = 0; i < options.Length; i++)
                {
                    var config = options[i]?.skill;
                    var skill = config != null ? config.data : null;
                    if (skill == null || skill.skillType != SkillType.Talent || skill.skillID == SkillName.None)
                        return null;
                    for (int j = 0; j < i; j++)
                        if (options[j].skill.data.skillID == skill.skillID) return null;
                }
                return options;
            }

            public ConstellationOption GetConstellationOption(int level, int skillId)
            {
                var options = GetConstellationOptions(level);
                if (options == null) return null;
                for (int i = 0; i < options.Count; i++)
                    if ((int)options[i].skill.data.skillID == skillId) return options[i];
                return null;
            }

            [Header("语音")]
            public UnitVoiceData voices;

            [Header("伙伴行为档案（操控分层 D 批次，docs/32 §6.1——评分骨架权重；null=中性档案）")]
            /// <summary>个体行为档案：一套评分骨架+每单位一份档案——行为差异全在档案，加新伙伴=配档案零代码
            ///（costs/时轮同哲学）。仅伙伴（3-4★）消费；眷属不配（启发式维持=层级特色+算量安全阀）、
            /// 魔神无脑（玩家全手操）不消费。</summary>
            public CompanionProfile 行为档案;

            [Header("建筑效果（2026-10-21 决策八十六，docs/45 §6——建筑无技能无命座，效果=字段直白承载，效果拍（每 2 秒）由 BuildingEffectsSystem 统一结算）")]
            /// <summary>建筑效果类型：None=无效果；EnergyAura=半径内我方非建筑单位各+元能（含倒下角色，
            /// 拍板 #8）；MoraIncome=己方玩家+摩拉；PeriodicSummon=部署即召 1 个+每过 summonIntervalSeconds 再召 1 个
            ///（落点=最近可部署格顺延）；HealWounded=治疗生命值低于效果阈值%的我方存活单位（含建筑，拍板 #9），
            /// 治疗量=效果数值%×本建筑攻击（末点截断）；**EnergySummon=元能引擎召唤（2026-10-24 决策八十六
            /// 追记四，骑士团总部）**：初始自带 初始元能，每 2 秒自获 效果数值 元能，**能量不低于
            /// 效果阈值 即刻召唤 1 名 召唤单位并消耗 效果阈值**——能量落地同拍判定，外部充能（歌声之环
            /// tick 等）同样过阈即召不必等效果拍；加元能对有元能上限的建筑生效=拍板 #8 修订版</summary>
            public BuildingEffectKind 建筑效果 = BuildingEffectKind.None;

            /// <summary>效果半径（切比雪夫，格）——EnergyAura 消费（西风旗帜=3）；0=未配置</summary>
            public int 效果半径 = 0;

            /// <summary>效果数值——EnergyAura=元能数（旗帜 1）/ MoraIncome=摩拉数（餐馆 5）/
            /// HealWounded=攻击力百分比（教堂 10）/ EnergySummon=每效果拍自获元能数（骑士团总部 20）</summary>
            public int 效果数值 = 0;

            /// <summary>常规周期效果的触发间隔秒。EnergyAura/MoraIncome/HealWounded/EnergySummon 各自按此值结算；
            /// 默认 2 仅是该建筑的独立配置，不再由全局效果拍决定。</summary>
            public int effectIntervalSeconds = 2;

            /// <summary>周期召唤间隔秒——PeriodicSummon 消费；0=禁用周期召唤，部署即召不受影响。</summary>
            [FormerlySerializedAs("效果周期")]
            public int summonIntervalSeconds = 0;

            /// <summary>效果阈值（%）——HealWounded 消费（教堂=50）：生命值低于该百分比的我方存活单位才被治疗；
            /// EnergySummon 消费（骑士团总部=100）：**能量达到该值即召唤并消耗同值**（触发线=消耗额单字段）</summary>
            public int 效果阈值 = 50;

            /// <summary>召唤单位——PeriodicSummon 消费（骑士团=西风骑士）；EnergySummon 消费（骑士团总部=西风骑士）</summary>
            public UnitName 召唤单位 = UnitName.Amber;

            /// <summary>初始元能（2026-10-24 决策八十六追记四·EnergySummon 消费，骑士团总部=80）：
            /// 单位登场（部署/召唤注册）时的元能起始值——UnitStats 初始化直读；默认 0=空蓝登场（全员既有语义零变化）</summary>
            public int 初始元能 = 0;

            /// <summary>可购买卡片（显式列表，docs/45 §1.2——数据驱动显式而非动态过滤，防未来占位建筑
            /// 误入商店；**新建筑落地批须补录旗帜/核心对应列表行=审查维度 J 对账项**）。玩家点击我方存活建筑
            /// 弹购买面板、拖卡入手牌区=购买（角色/建筑卡=部署价一半、物品卡=星级摩拉价值表）；
            /// 旗帜/协议核心列表不含自己（部署不消耗手牌，拍板 #12/#17）</summary>
            public List<CardId> 可购买卡片 = new List<CardId>();

            /// <summary>共享货仓、周期补货、完工赠卡与实例升级配置。</summary>
            public BuildingCommercialConfig commercialConfig = new BuildingCommercialConfig();

            private bool IsSpecified(int value) => value != Unspecified;

            public int GetDeployCost()
            {
                if (IsSpecified(deployCost)) return deployCost;
                // 2026-10-23 拍板：默认表按单位类型分档——建筑走独立星级表（1★=20 为旗帜原显式值入表；
                // 协议核心 5★=300 与角色表同值零变化），角色/造物维持原表；建筑自此无需逐座配 deployCost
                if (unitType == UnitType.Building)
                    return starLevel switch { 1 => 20, 2 => 30, 3 => 60, 4 => 120, 5 => 300, _ => 60 };
                return starLevel switch { 1 => 10, 2 => 20, 3 => 50, 4 => 100, 5 => 300, _ => 50 };
            }

            public int GetHPByStarLevel()
            {
                // 2026-09-26 拍板：1★=100、2★=150（低星更脆）；3~5★ 维持原值
                return starLevel switch { 1 => 100, 2 => 150, 3 => 200, 4 => 300, 5 => 600, _ => 200 };
            }

            public int GetAttackByWeaponType()
            {
                return weaponType switch
                {
                    WeaponType.Claymore => 60, WeaponType.Sword => 40,
                    WeaponType.Polearm => 40, WeaponType.Gauntlet => 40,
                    WeaponType.Catalyst => 60, WeaponType.Bow => 50,
                    WeaponType.Gun => 50, _ => 40
                };
            }

            public int GetAttackSpeedByWeaponType()
            {
                // 决策九十五 P3（蓝图 §4.3「攻速全员 0；武器不影响攻速」）：武器分档攻速退役——
                // 释放速度=1+攻速/100（恒 1 原速）；未来攻速成长走 baseAttackSpeed 覆写/装备词条接线
                return 0;
            }

            public int GetEffectiveAttack() => IsSpecified(baseAttack) ? baseAttack : GetAttackByWeaponType();
            public int GetEffectiveAttackSpeed() => IsSpecified(baseAttackSpeed) ? baseAttackSpeed : GetAttackSpeedByWeaponType();
            public int GetEffectiveDefense() => IsSpecified(baseDefense) ? baseDefense : 0;
            // 移速回落 50（2026-11-07 拍板「默认移速改为 50」——原 P3 全员 100 基线作废；安柏显式 60）
            public int GetEffectiveMoveSpeed() => IsSpecified(baseMoveSpeed) ? baseMoveSpeed : 50;
            public int GetEffectiveLuck() => IsSpecified(baseLuck) ? baseLuck : 0;
            public int GetEffectiveTenacity() => IsSpecified(baseTenacity) ? baseTenacity : 0;
            public int GetEffectiveMastery() => IsSpecified(baseMastery) ? baseMastery : 0;
            public int GetEffectiveSanity() => IsSpecified(baseSanity) ? baseSanity : 50;
            public int GetEffectiveHP() => IsSpecified(baseHP) ? baseHP : GetHPByStarLevel();
            public int GetEffectiveAttackVision() => IsSpecified(攻击视野) ? 攻击视野 : 500;
            public int GetEffectiveExploreVision() => IsSpecified(探索视野) ? 探索视野 : 100;

            /// <summary>未显式填写时按实际单位层级回落；低星建筑不视为眷属。</summary>
            public int GetEffectiveFogEfficiency(UnitTier? tier = null)
            {
                if (破雾效率 > 0) return 破雾效率;
                return IsCharacter && (tier ?? UnitTierHelper.FromStars(starLevel)) == UnitTier.Familiar ? 50 : 100;
            }
            public int GetEffectiveLifeSteal() => IsSpecified(baseLifeSteal) ? baseLifeSteal : 0;
            public int GetEffectiveHealEfficiency() => IsSpecified(baseHealEfficiency) ? baseHealEfficiency : 100;
            public int GetEffectiveHarvestEfficiency() => baseHarvestEfficiency > 0 ? baseHarvestEfficiency : 100;
            public int GetEffectiveEnergy() => IsSpecified(baseEnergy) ? baseEnergy : 100;

            /// <summary>有效重量（2026-11-08 弹性碰撞）：0=未指定按类型/星级推定——建筑 20、
            /// 魔神(5★) 8、4★ 6、3★ 3、1~2★ 1；下限 1（分离按反质量分摊，分母不可为零）。
            /// 单独调某个单位手感=Inspector 填 重量，勿改本推定链。</summary>
            public int GetEffectiveWeight()
            {
                if (重量 > 0) return 重量;
                if (unitType == UnitType.Building) return 20;
                if (starLevel >= 5) return 8;
                if (starLevel >= 4) return 6;
                if (starLevel >= 3) return 3;
                return 1;
            }
            public int GetEffectiveDeployCost() => IsSpecified(deployCost) ? deployCost : GetDeployCost();

            /// <summary>角色共享打出 CD：显式配置优先；未配置时按 1~2★眷属 2 秒、3~4★伙伴 15 秒、
            /// 5★魔神 30 秒回落。非角色返回 0，建筑与造物不会误触角色 CD。</summary>
            public int GetEffectiveDeployCooldownSeconds()
            {
                if (!IsCharacter) return 0;
                if (IsSpecified(打出CD秒)) return System.Math.Max(0, 打出CD秒);
                if (starLevel >= 5) return 30;
                return starLevel >= 3 ? 15 : 2;
            }

            /// <summary>建筑施工秒数：显式配置优先；未配置时按 1~5★回落 3/8/12/20/30 秒。
            /// 非建筑返回 0；异常高星按 5★档回落，避免意外得到零工期。</summary>
            public int GetEffectiveConstructionSeconds()
            {
                if (unitType != UnitType.Building) return 0;
                if (IsSpecified(建造时间秒)) return System.Math.Max(0, 建造时间秒);
                switch (starLevel)
                {
                    case 1: return 3;
                    case 2: return 8;
                    case 3: return 12;
                    case 4: return 20;
                    default: return 30;
                }
            }

            /// <summary>单位体积单出口（2026-09-27 复审收口：原「Building?2:1」在 Unit.Volume 与部署校验各写一份=双源，
            /// 违反 docs/20 §1.6 判定规则字段单源）。docs/05 §5.3：角色/造物=1、建筑=2，格子体积容量 3——
            /// 体积判定在阻挡规则之上，无视阻挡配置不可绕过。消费方=Unit.Volume（移动/占据）与
            /// DeployUnitExecutor.IsDeployCellValid（部署预判，实例化前）两链路同读</summary>
            public int GetVolume() => unitType == UnitType.Building ? 2 : 1;

            /// <summary>
            /// 获取指定技能的语音组
            /// </summary>
            public AudioClipRandom GetSkillVoices(SkillName skill)
            {
                return voices?.GetSkillVoices(skill);
            }

            /// <summary>
            /// 是否为角色单位
            /// </summary>
            public bool IsCharacter => unitType == UnitType.Character;

            /// <summary>
            /// 是否为造物单位
            /// </summary>
            public bool IsCreation => unitType == UnitType.Creation;

            /// <summary>
            /// 是否为造物（原 Interactive 已合并到 Creation）
            /// </summary>
            public bool IsInteractive => unitType == UnitType.Creation;

            public Sprite GetCard(int skin)
            {
                // 添加边界检查
                if (cards == null || cards.Count == 0)
                    return null;

                // 确保索引在有效范围内
                if (skin < 0 || skin >= cards.Count)
                {
                    GICLog.Warn($"GetCard: 皮肤索引 {skin} 超出范围 (0-{cards.Count - 1})，返回默认卡片");
                    return cards[0]; // 返回第一张卡片作为默认
                }

                return cards[skin];
            }

            #region localization Entry 获取方法

            /// <summary>
            /// 获取单位名称的 Entry（用于 TextCombiner）
            /// </summary>
            public TextEntry GetNameEntry()
            {
                return unitName.GetEntry();
            }

            /// <summary>
            /// 获取单位称号的 Entry（用于 TextCombiner）
            /// </summary>
            public TextEntry GetTitleEntry()
            {
                var localizedString = new LocalizedString(TableName.UnitTitle.ToString(), unitName.ToString());
                return new TextEntry(localizedString, "");
            }

            /// <summary>
            /// 获取单位介绍的 Entry（用于 TextCombiner）
            /// </summary>
            public TextEntry GetDescriptionEntry()
            {
                var localizedString = new LocalizedString(TableName.UnitDescription.ToString(), unitName.ToString());
                return new TextEntry(localizedString, "");
            }

            /// <summary>
            /// 获取单位获取描述的 Entry（用于 TextCombiner）
            /// </summary>
            public TextEntry GetObtainDescriptionEntry()
            {
                var localizedString = new LocalizedString(TableName.UnitObtainDescription.ToString(), unitName.ToString());
                return new TextEntry(localizedString, "");
            }

            #endregion
        }

        [System.Serializable]
        public class SkillVoiceEntry
        {
            public SkillName skillName;
            public AudioClipRandom voices;
        }

        /// <summary>支援/输出倾向（行为档案「候选类别」）——支援型骨架多一个候选类别
        /// （估「奶谁/去哪护」而非只「打谁」），非新脑（docs/32 §6.1）</summary>
        public enum CompanionRole
        {
            [InspectorName("输出型")] DamageDealer = 1,
            [InspectorName("支援型")] Support = 2,
        }

        /// <summary>行为档案「目标偏好」：输出型=攻击目标锚；支援型=移动/保护锚（docs/32 §6.1）</summary>
        public enum CompanionTargetPreference
        {
            [InspectorName("最近敌人")] NearestEnemy = 1,
            [InspectorName("最缺血我方")] MostWoundedAlly = 2,
        }

        /// <summary>伙伴个体行为档案（docs/32 §6.1：评分骨架共享维度框架——每维度乘档案权重，
        /// 差异全在这）。v1 五维=偏好交战距离/技能优先权重/激进度/目标偏好/候选类别；
        /// 权重 1=中性（=评分制 v2 原口径）。</summary>
        [System.Serializable]
        public class CompanionProfile
        {
            [Header("交战距离")]
            [InspectorName("偏好交战距离（格；0=自动=攻击射程单源〔CR-Move 拍板，皇室战争式「进射程即停」〕；>0=手动覆写微调手感）")]
            public int 偏好交战距离 = 0;

            [Header("技能优先权重（同分冲突倾向；1=中性）")]
            [InspectorName("战技优先权重")]
            public float 战技优先权重 = 1f;

            [InspectorName("爆发优先权重")]
            public float 爆发优先权重 = 1f;

            [InspectorName("移动优先权重")]
            public float 移动优先权重 = 1f;

            [Header("激进度（追击/斩杀倾向乘数；1=中性，<1 保守、>1 激进）")]
            [InspectorName("激进度")]
            public float 激进度 = 1f;

            [Header("集火权重（E-2 协调层：0=游走型不跟随集火；1~10=对已被我方声明攻击的未死目标每档加 3 分——集中优势兵力 vs 分散火力的取舍）")]
            [InspectorName("集火权重")]
            public int 集火权重 = 0;

            [Header("支援行为（F 批次支援型架构重构，docs/archive/34 §5.4）")]
            [InspectorName("支援贴近距离（0=自动=技能集最大治疗原子半径——伤员锚驻位语义；>0=手动覆写微调手感）")]
            public int 支援贴近距离 = 0;

            [InspectorName("自保权重（0=不自保；1=标准——落点距最近敌 < 危险半径扣 15 分/档，奶妈不站敌人刀口）")]
            public float 自保权重 = 0f;

            [InspectorName("光环贴敌权重（G-1：0=不贴敌；1=标准——持有半径型 tick 光环时落点光环内每敌 +6 分〔光环挂水/挂冰引擎——配合队友反应预期分联动冻结/蒸发〕；血线/威胁预警保险形态下自动归零〔G-2 形态切换〕）")]
            public float 光环贴敌权重 = 0f;

            [InspectorName("先锋伴随权重（H 批，docs/archive/36：0=不跟随；1=标准——无伤员+前线形态时锚=本方近战先锋〔单手剑/双手剑/长枪/臂铠的最近存活单位〕，站先锋邻位=奶程+光环双覆盖、先锋冲她跟/先锋停她停，优先于光环贴敌的「自己冲敌脸」；伤员/保险形态优先级更高）")]
            public float 先锋伴随权重 = 0f;

            [Header("目标与角色")]
            [InspectorName("目标偏好")]
            public CompanionTargetPreference 目标偏好 = CompanionTargetPreference.NearestEnemy;

            [InspectorName("候选类别")]
            public CompanionRole 候选类别 = CompanionRole.DamageDealer;
        }

        [System.Serializable]
        public class UnitVoiceData
        {
            [Header("出战")]
            public AudioClipRandom onGoWar;

            [Header("选择(高血量)")]
            public AudioClipRandom onChooseHighHP;

            [Header("选择(低血量)")]
            public AudioClipRandom onChooseLowHP;

            [Header("受轻击")]
            public AudioClipRandom onHitLight;

            [Header("受重击")]
            public AudioClipRandom onHitHeavy;

            [Header("倒下")]
            public AudioClipRandom onDie;

            [Header("技能语音")]
            public SkillVoiceEntry[] skillVoices;

            public AudioClipRandom GetSkillVoices(SkillName skill)
            {
                if (skillVoices == null) return null;
                foreach (var entry in skillVoices)
                {
                    if (entry.skillName == skill)
                        return entry.voices;
                }
                return null;
            }
        }

        public List<UnitData> unitDataList = new();
        private Dictionary<UnitName, UnitData> dataCache;

        public void BuildCache()
        {
            dataCache = new Dictionary<UnitName, UnitData>();
            foreach (var data in unitDataList)
            {
                if (data != null && !dataCache.ContainsKey(data.unitName))
                {
                    dataCache.Add(data.unitName, data);
                }
            }
        }

        public UnitData GetUnitData(UnitName unitName)
        {
            if (dataCache == null) BuildCache();
            dataCache.TryGetValue(unitName, out var data);
            return data;
        }

        public bool TryGetUnitData(UnitName unitName, out UnitData data)
        {
            if (dataCache == null) BuildCache();
            return dataCache.TryGetValue(unitName, out data);
        }

        public List<UnitData> GetAllUnits()
        {
            if (dataCache == null) BuildCache();
            return new List<UnitData>(dataCache.Values);
        }

        public List<UnitData> GetUnitsByType(UnitType unitType)
        {
            if (dataCache == null) BuildCache();

            var result = new List<UnitData>();
            foreach (var data in dataCache.Values)
            {
                if (data.unitType == unitType)
                    result.Add(data);
            }
            return result;
        }

        public List<UnitData> GetUnitsByFaction(FactionType faction)
        {
            if (dataCache == null) BuildCache();

            var result = new List<UnitData>();
            foreach (var data in dataCache.Values)
            {
                if (data.factions != null)
                {
                    foreach (var f in data.factions)
                    {
                        if (f == faction)
                        {
                            result.Add(data);
                            break;
                        }
                    }
                }
            }
            return result;
        }

        public List<UnitData> GetUnitsByStarLevel(int starLevel)
        {
            if (dataCache == null) BuildCache();

            var result = new List<UnitData>();
            foreach (var data in dataCache.Values)
            {
                if (data.starLevel == starLevel)
                    result.Add(data);
            }
            return result;
        }

        public List<UnitData> GetUnitsByWeaponType(WeaponType weaponType)
        {
            if (dataCache == null) BuildCache();

            var result = new List<UnitData>();
            foreach (var data in dataCache.Values)
            {
                if (data.weaponType == weaponType)
                    result.Add(data);
            }
            return result;
        }

        public bool HasUnit(UnitName unitName)
        {
            if (dataCache == null) BuildCache();
            return dataCache.ContainsKey(unitName);
        }

        /// <summary>
        /// 获取角色在 unitDataList 中的索引（配置文件顺序），不存在返回 -1
        /// </summary>
        public int GetUnitIndex(UnitName unitName)
        {
            for (int i = 0; i < unitDataList.Count; i++)
            {
                if (unitDataList[i] != null && unitDataList[i].unitName == unitName)
                    return i;
            }
            return -1;
        }

        public int GetUnitCount()
        {
            if (dataCache == null) BuildCache();
            return dataCache.Count;
        }
    }
}




