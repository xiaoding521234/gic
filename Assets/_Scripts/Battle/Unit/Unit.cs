using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Data;
using GIC.Framework;
namespace GIC.Battle
{


    public class Unit : MonoBehaviour
    {
        private Dictionary<System.Type, IUnitComponent> _components = new();
        public UnitConfig.UnitData RawData { get; private set; }

        public List<BaseSkill> Skills = new();
        public List<BaseBuff> Buffs = new();

        // 只由权威眷属脑更新；预测可读，不进帧同步状态。
        internal string FamiliarCoreTargetId;
        internal string CompanionMoveAnchorId;
        internal (string UnitId, BattleCell Cell, int Tick) CompanionVanguardSample;

        // 只用于 AI 生成输入；随单位回收，同编号的其它对局不会共享。
        private Dictionary<int, int> _lastSkillCastTicks;

        internal void RecordSkillCast(int slot, int tick)
            => (_lastSkillCastTicks ??= new Dictionary<int, int>())[slot] = tick;

        internal bool TryGetLastSkillCastTick(int slot, out int tick)
        {
            tick = 0;
            return _lastSkillCastTicks != null && _lastSkillCastTicks.TryGetValue(slot, out tick);
        }

        // ==================== 分支命座 ====================

        /// <summary>命座等级（0~3）；只在成功选择当前级分支后提升。</summary>
        public int ConstellationLevel;

        /// <summary>下标即命座等级；下标 0 的值为 0 表示没有登场命座。</summary>
        public readonly List<int> ConstellationChoices = new() { 0 };

        internal bool HasSelectedConstellations => ConstellationLevel > 0 || ConstellationChoices[0] != 0;

        /// <summary>命座被动属性修改器（ConstellationApplier 重算时全撤全挂的登记表——升命单调增，
        /// 重算=先 RemoveModifier 全撤再按层重挂；Energy 容量走 SetStatRange 不入此表）</summary>
        public readonly List<StatModifier> ConstellationModifiers = new();

        /// <summary>操控层级覆盖星（-1=无覆盖读 RawData.starLevel；试招沙盒置 5=魔神档玩家全手操——
        /// 仅改操控分档（TierOf 唯一消费方），数值回落公式仍读原星=数值原味；Unit 为运行时实例
        /// 零资产污染、随战斗销毁自然回收，无需还原。2026-10-05 时轮编辑器「开一把试招」）</summary>
        [NonSerialized] public int TierOverrideStars = -1;

        /// <summary>部署时最近一个已结算的逻辑秒；灵魂用它判定首个衰减秒拍。</summary>
        [NonSerialized] public int DeployedSecond;

        /// <summary>周期召唤从部署 tick 起计时，以最近一次成功召唤 tick 重置。</summary>
        internal int PeriodicSummonAnchorTick;

        // ==================== 建筑施工（卡牌建筑大改 M2） ====================

        /// <summary>是否仍在施工。施工中仍是可受击的正常在场单位，但不产效、不售货、不提供部署锚。</summary>
        [NonSerialized] public bool IsUnderConstruction;

        /// <summary>施工开始与完工的绝对 tick；完工后保留用于快照和确定性对账。</summary>
        [NonSerialized] public int ConstructionStartTick;
        [NonSerialized] public int ConstructionFinishTick;

        /// <summary>施工生命档位计算使用的配置基础生命。</summary>
        [NonSerialized] public int ConstructionBaseHp;

        /// <summary>已幂等应用的施工档位（0~10）；10 表示已经完工。</summary>
        [NonSerialized] public int ConstructionStep;

        /// <summary>完工赠卡与首批货是否已经结算；用于快照恢复后防止重复补货。</summary>
        [NonSerialized] public bool CommercialInitialized;

        // 现役产卡剩余的有效手牌组轮换数；0=尚未初始化，-1=无周期产线。
        // 共享产线的实例镜像；权威倒计时在 PlayerResourceState.buildingProductions。
        [NonSerialized] public int ProductionGroupsRemaining;

        /// <summary>当前建筑实例已购买的升级 optionId；按配置中的互斥组校验。</summary>
        public readonly List<string> BuildingUpgradeIds = new List<string>();

        // ==================== 地脉维度与灵魂（决策九十一，2026-10-25） ====================

        /// <summary>当前维度（多维度体系：主世界单位恒 MainWorld〔默认零赋值〕；灵魂=LeyLine；
        /// 未来霜月等新维度随相位技能写入 BattleDimension 新枚举值——勿散写 int 硬编码判断）。
        /// 维度间完全隔离（用户拍板「二者无法影响到对方」）：主世界效果够不到非主维度单位、
        /// 反之亦然；同维度内交互照常</summary>
        [NonSerialized] public BattleDimension Dimension = BattleDimension.MainWorld;

        /// <summary>灵魂标记（决策九十一）：死亡伙伴/魔神同位生成的地脉驻留体——无行动不可上交、
        /// 每秒拍末衰减 10%、与尸体同消散（见 LinkedCorpseUnitId）；只继承基础属性（无装备/无
        /// Buff/无命座加成、满血）+治疗效率 50。灵魂=地脉注册表成员（不进 _units——主世界
        /// 枚举域结构上不可见）；GetUnit 按 unitId 透明可查（效应应用/命令目标解析需要）</summary>
        [NonSerialized] public bool IsSoul;

        /// <summary>所链尸体 unitId（灵魂用）：灵魂 HP 扣完→尸体随散；尸体被复苏→灵魂归体消散。
        /// 系统级「同一实体的两半」联动（用户拍板），非维度间影响</summary>
        [NonSerialized] public string LinkedCorpseUnitId;

        /// <summary>
        /// 单位体积（docs/05 §5.3：角色/造物 = 1，建筑 = 2；格子体积容量 3。
        /// 体积判定在阻挡规则之上，无视阻挡能力也不可绕过）——
        /// 真源=UnitData.GetVolume() 单出口（2026-09-27 复审收口：原「Building?2:1」在此与部署校验双源）
        /// </summary>
        public int Volume => RawData != null ? RawData.GetVolume() : 1;


        private void Awake()
        {
            EnsureComponentsCollected();
        }

        /// <summary>组件收集（幂等）。Play 域由 Awake 完成；**编辑器域（非 Play）Instantiate prefab
        /// 不执行 Awake**——回放回归等编辑器域工具经 InitWithData 时兜底收集（Replay harness 批
        /// 2026-10-20 实证：跳过则 _components 空→UnitStats/UnitIdentity 全缺失→攻速 0/查找失败/技能空转）</summary>
        public void EnsureComponentsCollected()
        {
            if (_components.Count > 0) return; // Play 域 Awake 已收集=幂等跳过
            foreach (var comp in GetComponents<IUnitComponent>())
            {
                _components[comp.GetType()] = comp;
            }
        }

        public void InitWithData(UnitConfig.UnitData data)
        {
            EnsureComponentsCollected(); // 编辑器域兜底（Awake 非运行态不执行）
            RawData = data;
            foreach (var comp in _components.Values)
            {
                comp.Init(this);
            }

            InitSkills(data);
        }

        private void InitSkills(UnitConfig.UnitData data)
        {
            var skills = data.skills;
            if (skills == null) return;
            for (int i = 0; i < skills.Count; i++)
            {
                var sd = skills[i]?.data;
                if (sd == null)
                {
                    // 空引用槽占位（2026-09-25 三轮审查 S6）：HUD 上交的 skillIndex 用 UnitConfig.skills
                    // 配置序、Host 消费用 unit.Skills 实例序——跳过会让后续技能索引整体前移、两序错位
                    // （点 A 技能放 B 技能且无告警）。占位件与 SkillFactory 的 UnimplementedSkill 哲学同款
                    // （不可施放、零产出），配置序=实例序恒成立；数据错误仍 Warn 暴露，请修 UnitConfig
                    GICLog.Warn($"[Unit] {data.unitName} 技能引用列表第 {i} 位为空槽——占位保 skillIndex 对齐，请修 UnitConfig");
                    AddSkill(new UnimplementedSkill());
                    continue;
                }
                var skill = SkillFactory.CreateWithData(sd);
                if (skill != null)
                {
                    AddSkill(skill);
                }
            }
        }

        /// <summary>
        /// 获取指定类型的 Unit 组件
        /// </summary>
        public T GetUnitComponent<T>() where T : class, IUnitComponent
        {
            _components.TryGetValue(typeof(T), out var comp);
            return comp as T;
        }

        public bool HasUnitComponent<T>() where T : IUnitComponent
        {
            return _components.ContainsKey(typeof(T));
        }

        public void AddSkill(BaseSkill skill)
        {
            Skills.Add(skill);
            skill.owner = this;
        }

        public void RemoveSkill(BaseSkill skill)
        {
            Skills.Remove(skill);
        }

        public void AddBuff(BaseBuff buff)
        {
            Buffs.Add(buff);
            buff.owner = this;
        }

        public void RemoveBuff(BaseBuff buff)
        {
            Buffs.Remove(buff);
        }


    }
}


