using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using Vector2Int = UnityEngine.Vector2Int;
namespace GIC.Battle
{


    /// <summary>
    /// Host 侧战场状态访问门面（快照生成 / 效应应用 / unitId 注册 / 地形查询）。
    /// 逻辑 Unit = 现有 MonoBehaviour 组件容器（Host 场景实例化，docs/22 §4）。
    /// </summary>
    public partial class BattleSimState
    {
        public BattleMapData Map { get; }

        /// <summary>战斗种子：构造注入，模拟核心概率事件唯一随机源的
        /// 初始化种子——同 seed+同命令序列=同战局（回放/复现/联机确定性）；客户端零 roll 不消费</summary>
        public int Seed { get; }

        /// <summary>概率事件 RNG（F0-4，docs/active/50 §7.3）：自研 xorshift32，状态可序列化——
        /// 替换 System.Random（其内部状态不可导出，帧同步无法 hash 比对/回滚恢复）。
        /// 模拟核心唯一随机源；禁直调 UnityEngine.Random，一切概率判定走 RollChance 单出口。</summary>
        private readonly DeterministicRng _rng;

        /// <summary>RNG 当前状态（hash 覆盖 / 检查点用，F0-4）</summary>
        public uint RngState => _rng.State;

        /// <summary>恢复 RNG 状态（回滚/重连检查点用，F3）</summary>
        public void RestoreRng(uint state) => _rng.Restore(state);

        /// <summary>已注册玩家ID（**注册序保序**——部署核心位置代理按注册序映射 spawnCenters、玩家枚举序确定；
        /// 不用 HashSet：.NET 迭代序无保证，换实现会静默错位部署基准）</summary>
        private readonly List<string> _playerIds = new List<string>();

        /// <summary>玩家资源（B1 只携带初始值）</summary>
        private readonly Dictionary<string, PlayerResourceState> _resources = new Dictionary<string, PlayerResourceState>();

        private readonly Dictionary<string, Unit> _units = new Dictionary<string, Unit>();
        private int _nextUnitId = 1;

        /// <summary>旧录制继续使用施放时判定，其余对局由时轮选择判定方式。</summary>
        public bool TickSkillHitsEnabled { get; set; } = true;
        internal readonly List<TickSkillResolver.Cast> TickSkillCasts = new List<TickSkillResolver.Cast>();
        internal int NextTickSkillId;

        /// <summary>v6 开始使用直接移动与施法承诺；旧回放不改变移动、锁定和 hash 口径。</summary>
        public bool DirectControlsEnabled { get; set; } = true;
        internal readonly DirectMovementSystem DirectMovement = new DirectMovementSystem();
        private readonly Dictionary<string, int> _castReadyTicks = new Dictionary<string, int>();
        private readonly HashSet<string> _pendingActionCardOwners = new HashSet<string>(StringComparer.Ordinal);
        internal bool ConsumePendingActionCardState(string playerId) => _pendingActionCardOwners.Remove(playerId);
        internal bool HasPendingActionCardState(string playerId) => _pendingActionCardOwners.Contains(playerId);

        /// <summary>v7 起接受技能预输入。旧回放仍依据原来的输入和时序结算。</summary>
        public bool SkillBufferEnabled { get; set; } = true;
        internal readonly SkillInputBuffer SkillInputs = new SkillInputBuffer();

        /// <summary>v8 uses swept contacts; v2-v7 recordings retain their original movement rules.</summary>
        public bool SweptMovementEnabled { get; set; } = true;
        internal readonly BattleNavigation Navigation = new BattleNavigation();

        /// <summary>v9 起启用分段命中、事务扣费和明确的平局终局；旧回放沿用原规则。</summary>
        public bool CombatRevisionEnabled { get; set; } = true;

        /// <summary>v10 起启用新版附着、部署、装备和技能资产冷却；存量回放保留原演算口径。</summary>
        internal bool CombatSystemsEnabled { get; set; } = true;

        /// <summary>v16 起延奏为切人被动；操控角色是确定性状态，不随本地浏览选中改变。</summary>
        internal bool SwitchOutroEnabled { get; set; } = true;
        internal readonly CharacterSwitchSystem CharacterSwitch = new CharacterSwitchSystem();

        /// <summary>是否还有已确认但未消费的技能。</summary>
        public bool HasBufferedSkills => SkillInputs.HasPending;

        internal int CastLockRemaining(string unitId)
            => unitId != null && _castReadyTicks.TryGetValue(unitId, out int readyTick)
                ? Math.Max(0, readyTick - CurrentTick) : 0;

        internal bool IsCastLocked(string unitId) => CastLockRemaining(unitId) > 0;

        internal void BeginCastLock(Unit unit, string unitId, int durationTicks)
        {
            if (!DirectControlsEnabled || durationTicks <= 0) return;
            _castReadyTicks[unitId] = CurrentTick + durationTicks;
            var driver = DirectMovement.For(unit);
            if (driver != null)
            {
                driver.PreviousCm = GetPosCm(unit);
                driver.Moved = false;
            }
        }

        private void ClearUnitControl(Unit unit, string unitId)
        {
            DirectMovement.Release(unit);
            CancelUnitSkillInput(unit);
            if (unitId == null) return;
            WaterCrossings.Forget(unitId);
            TerrainRecovery.Forget(unitId);
            if (SwitchOutroEnabled) CharacterSwitch.Release(unit.GetUnitComponent<UnitIdentity>()?.OwnerPlayerID, unitId);
            _castReadyTicks.Remove(unitId);
            if (SweptMovementEnabled) _activeMovers.RemoveAll(m => m.UnitId == unitId);
        }

        private void CancelUnitSkillInput(Unit unit)
        {
            if (!SkillInputs.HasPending) return;
            var identity = unit.GetUnitComponent<UnitIdentity>();
            if (identity != null) SkillInputs.Cancel(identity.OwnerPlayerID, identity.UnitID);
        }

        // ==================== 地脉维度（决策九十一） ====================
        // 非主世界维度单位（当前=地脉灵魂；未来霜月等新维度单位同库，Unit.Dimension 区分归属维度）。
        // **独立注册表=维度隔离的结构实现**：主世界一切枚举域（AI 三脑/阻挡碰撞/威胁图/光环 tick/
        // 攻击目标/升命查找/核心查询）读 sim.Units——灵魂/相位单位天然不可见零过滤；效应应用与命令
        // 目标解析走 GetUnit 透明解析（unitId 双注册表联查）。地脉内交互（伤害/附着/治疗灵魂）由
        // 未来相位技能的维度感知域显式枚举本表。
        private readonly Dictionary<string, Unit> _crossDimensionUnits = new Dictionary<string, Unit>();

        /// <summary>尸体 unitId → 灵魂 unitId（灵魂↔尸体「同一实体的两半」系统级联动账本：
        /// 灵魂 HP 扣完→尸体随散；尸体被复苏→灵魂归体消散——BattleResolver 死亡分支/ReviveEffect 消费）</summary>
        private readonly Dictionary<string, string> _corpseSoulIds = new Dictionary<string, string>();

        /// <summary>非主世界维度单位（只读；当前=地脉灵魂。维度感知域/秒拍末维度规则/快照消费）</summary>
        public IReadOnlyDictionary<string, Unit> CrossDimensionUnits => _crossDimensionUnits;

        // ==================== 资源点（docs/47「非地形非单位不占体积」） ====================
        // 独立注册表=独立实体的结构实现（灵魂 _crossDimensionUnits 先例）：不进 _units（体积/
        // 阻挡/瞄准域天然零参与）、不进 TileType。主世界专属
        // （地脉维度独立地形不演化资源点）。开局态从 Map.resourceNodes 复制（Map=开局协议快照恒
        // 静态，本注册表=运行时可变真值）；余量变化走 ResourceHarvest 命令镜像+秒拍头快照自愈。
        private readonly Dictionary<BattleCell, ResourceNodeState> _resourceNodes = new Dictionary<BattleCell, ResourceNodeState>();

        /// <summary>主世界资源点运行时视图（AI 采集候选/只读遍历；查询走 GetResourceNodeAt）</summary>
        public IReadOnlyCollection<ResourceNodeState> ResourceNodes => _resourceNodes.Values;

        /// <summary>查询格上资源点（无=返回 null；每格至多一个——BattleCell 唯一键）</summary>
        public ResourceNodeState GetResourceNodeAt(BattleCell cell)
        {
            return _resourceNodes.TryGetValue(cell, out var node) ? node : null;
        }

        /// <summary>运行时新增资源点（3B 发现）：空格且有余量才注册，禁止覆盖既有节点。</summary>
        public bool TryAddResourceNode(ResourceNodeState node)
        {
            if (node == null || node.remainingCharges <= 0 || Map == null
                || !Map.HasTile(node.cell.x, node.cell.y) || _resourceNodes.ContainsKey(node.cell)) return false;
            _resourceNodes.Add(node.cell, node.Clone());
            return true;
        }

        /// <summary>
        /// 采集扣减（Host 权威单点）：余量-1、归零即从注册表移除（SC2 矿脉「耗尽从地图消失」⑤）。
        /// 返回采集后剩余次数（-1=该格无资源点=未采集）。**调用方立即产出采集事实效应**
        /// （ResourceHarvestEffect+MoraGainEffect 等——余量在此已改，效应只承载事实勿重复扣）
        /// </summary>
        public int TryHarvestResourceNode(BattleCell cell)
        {
            if (!_resourceNodes.TryGetValue(cell, out var node) || node.remainingCharges <= 0) return -1;
            node.remainingCharges--;
            int remaining = node.remainingCharges;
            if (remaining <= 0) _resourceNodes.Remove(cell);
            return remaining;
        }

        // ==================== 采集读条与快速采集冷却 ====================
        private readonly Dictionary<string, HarvestChannelState> _harvestChannels = new Dictionary<string, HarvestChannelState>();
        private readonly Dictionary<string, Dictionary<BattleCell, int>> _quickHarvestReadyTicks = new Dictionary<string, Dictionary<BattleCell, int>>();
        private readonly List<HarvestChannelState> _pendingHarvestCancels = new List<HarvestChannelState>();

        public HarvestChannelState GetHarvestChannel(string unitId)
        {
            return !string.IsNullOrEmpty(unitId) && _harvestChannels.TryGetValue(unitId, out var state) ? state : null;
        }

        /// <summary>开始或延续普通采集；同节点重复调用幂等，换节点会先登记旧读条取消。</summary>
        public HarvestChannelState EnsureHarvestChannel(string unitId, BattleCell nodeCell, int startTick,
            int durationTicks, out bool started)
        {
            if (_harvestChannels.TryGetValue(unitId, out var existing) && existing.nodeCell.Equals(nodeCell))
            {
                started = false;
                return existing;
            }
            if (existing != null) CancelHarvestChannel(unitId);
            var state = new HarvestChannelState
            {
                unitId = unitId,
                nodeCell = nodeCell,
                startTick = startTick,
                finishTick = startTick + Math.Max(1, durationTicks),
            };
            _harvestChannels[unitId] = state;
            started = true;
            return state;
        }

        /// <summary>主动行动/硬控/离范围统一取消入口；取消事实在下一采集 tick 发命令。</summary>
        public HarvestChannelState CancelHarvestChannel(string unitId)
        {
            if (string.IsNullOrEmpty(unitId) || !_harvestChannels.TryGetValue(unitId, out var state)) return null;
            _harvestChannels.Remove(unitId);
            var copy = state.Clone();
            _pendingHarvestCancels.Add(copy);
            return copy;
        }

        public List<HarvestChannelState> ConsumePendingHarvestCancels()
        {
            if (_pendingHarvestCancels.Count == 0) return null;
            var result = new List<HarvestChannelState>(_pendingHarvestCancels);
            _pendingHarvestCancels.Clear();
            return result;
        }

        /// <summary>成功完成读条只移除状态，不产生“取消”表现。</summary>
        public HarvestChannelState CompleteHarvestChannel(string unitId)
        {
            if (string.IsNullOrEmpty(unitId) || !_harvestChannels.TryGetValue(unitId, out var state)) return null;
            _harvestChannels.Remove(unitId);
            return state;
        }

        public List<HarvestChannelState> SortedHarvestChannels()
        {
            var result = new List<HarvestChannelState>(_harvestChannels.Values);
            result.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));
            return result;
        }

        public bool IsUnitMoving(string unitId)
        {
            if (WaterCrossings.UsesMovementBudget(unitId)) return true;
            if (DirectControlsEnabled && DirectMovement.For(GetUnit(unitId))?.Moved == true) return true;
            for (int i = 0; i < _activeMovers.Count; i++)
                if (_activeMovers[i].UnitId == unitId) return true;
            return false;
        }

        public int QuickHarvestReadyTick(string unitId, BattleCell nodeCell)
        {
            return _quickHarvestReadyTicks.TryGetValue(unitId, out var nodes)
                   && nodes.TryGetValue(nodeCell, out int readyTick) ? readyTick : 0;
        }

        public void SetQuickHarvestReadyTick(string unitId, BattleCell nodeCell, int readyTick)
        {
            if (!_quickHarvestReadyTicks.TryGetValue(unitId, out var nodes))
            {
                nodes = new Dictionary<BattleCell, int>();
                _quickHarvestReadyTicks[unitId] = nodes;
            }
            nodes[nodeCell] = readyTick;
        }

        public List<QuickHarvestCooldownState> SortedQuickHarvestCooldowns()
        {
            var result = new List<QuickHarvestCooldownState>();
            foreach (var kv in _quickHarvestReadyTicks)
                foreach (var node in kv.Value)
                    result.Add(new QuickHarvestCooldownState
                    {
                        unitId = kv.Key,
                        nodeCell = node.Key,
                        readyTick = node.Value,
                    });
            result.Sort((a, b) =>
            {
                int unit = string.CompareOrdinal(a.unitId, b.unitId);
                if (unit != 0) return unit;
                int x = a.nodeCell.x.CompareTo(b.nodeCell.x);
                return x != 0 ? x : a.nodeCell.y.CompareTo(b.nodeCell.y);
            });
            return result;
        }

        // ==================== 3B 循迹觅宝：每单位发现计时 ====================
        private readonly Dictionary<string, int> _resourceDiscoveryTicks = new Dictionary<string, int>();

        public int ResourceDiscoveryNextTick(string unitId)
        {
            return !string.IsNullOrEmpty(unitId) && _resourceDiscoveryTicks.TryGetValue(unitId, out int tick)
                ? tick : 0;
        }

        public void SetResourceDiscoveryNextTick(string unitId, int nextTick)
        {
            if (!string.IsNullOrEmpty(unitId)) _resourceDiscoveryTicks[unitId] = nextTick;
        }

        public List<ResourceDiscoveryState> SortedResourceDiscoveryTicks()
        {
            var result = new List<ResourceDiscoveryState>();
            foreach (var kv in _resourceDiscoveryTicks)
                result.Add(new ResourceDiscoveryState { unitId = kv.Key, nextTick = kv.Value });
            result.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));
            return result;
        }

        /// <summary>地脉维度单位便捷枚举（Unit.Dimension==LeyLine 过滤——含灵魂与未来入地脉的相位单位）</summary>
        public IEnumerable<Unit> LeyLineUnits
        {
            get
            {
                foreach (var kv in _crossDimensionUnits)
                    if (kv.Value != null && kv.Value.Dimension == BattleDimension.LeyLine)
                        yield return kv.Value;
            }
        }

        /// <summary>曾注册核心账本（决策八十六 消散，docs/45 §4）：playerId→
        /// 核心注册时 team。核心死亡走消散（_units 移除）后，「曾注册核心」记忆不依赖尸体常驻——
        /// IsPlayerDefeated/TeamHasLivingCore/HasAnyRegisteredCore 的 anyCore 种子读此账本
        /// （尸体在场同样成立：账本覆盖已含在场核心）</summary>
        private readonly Dictionary<string, TeamType> _playerCoreTeam = new Dictionary<string, TeamType>();
        private readonly HashSet<string> _pendingCoreLosses = new(StringComparer.Ordinal);
        private readonly HashSet<string> _eliminatedPlayers = new(StringComparer.Ordinal);

        internal bool IsPlayerEliminated(string playerId) => _eliminatedPlayers.Contains(playerId);

        internal bool CommitPlayerDefeats()
        {
            if (_pendingCoreLosses.Count == 0) return false;
            bool changed = false;
            foreach (string playerId in _playerIds)
            {
                if (!_pendingCoreLosses.Contains(playerId) || !IsPlayerDefeated(playerId)
                    || !_eliminatedPlayers.Add(playerId)) continue;
                SkillInputs.Cancel(playerId);
                changed = true;
            }
            _pendingCoreLosses.Clear();
            return changed;
        }

        internal AIStrategist Strategist { get; }
        internal OpponentProfiler OpponentProfiles { get; }
        internal readonly OpponentThreatModel.DecisionCache ThreatMaps = new();

        /// <summary>对局实例号；仅用于隔离可丢弃的静态计算缓存，不用于持久决策状态。</summary>
        public readonly int InstanceId = ++_instanceCounter;
        private static int _instanceCounter;

        /// <summary>最近一次整秒结算编号，由 ResolveSecondBeat 写入；开局为 0。</summary>
        public int BattleSecond { get; set; }

        /// <summary>即时制 tick 真源（决策九十五，docs/active/48 §2）——RTSFlowController 每 tick 写入；
        /// 1 秒=20 tick（BattleMetrics.TicksPerSecond）</summary>
        public int CurrentTick { get; set; }

        /// <summary>当前逻辑秒（tick/20）</summary>
        public int CurrentSecond => CurrentTick / BattleMetrics.TicksPerSecond;

        /// <summary>片边界 poll 的即时行动队列（连携/契约类；B1 调试用）</summary>
        private readonly List<ActionData> _instantActionQueue = new List<ActionData>();

        /// <summary>Buff 注册表（全局注册序：效果拍结算按注册序，docs/22 §2）</summary>
        private readonly List<BaseBuff> _activeBuffs = new List<BaseBuff>();
        private int _buffSequence;

        public IReadOnlyList<BaseBuff> ActiveBuffs => _activeBuffs;

        public IReadOnlyDictionary<string, Unit> Units => _units;
        public IReadOnlyList<ActionData> InstantActionQueue => _instantActionQueue;

        /// <summary>确定性单位遍历（F0-2，docs/active/50 §6.1）：按 unitId 升序返回快照。
        /// **结算路径禁止直接 foreach `Units`**——Dictionary 枚举序不保证跨端/跨运行时一致；
        /// 只读查询若最终会排序可不用本方法，但凡「遍历中产生副作用/决定先后」必须走这里。
        /// **缓存**：AI 决策热点（眷属脑/伙伴脑/威胁图）单拍要调上百次，
        /// 每次 new List+排序（百余单位）=单拍数十 ms 纯分配；注册/移除单位时置脏重建。
        /// 返回共享只读快照——调用方仅可遍历，禁止 Add/Remove/原地改写。</summary>
        public List<KeyValuePair<string, Unit>> SortedUnits()
        {
            if (_sortedUnitsCache == null)
            {
                _sortedUnitsCache = new List<KeyValuePair<string, Unit>>(_units);
                _sortedUnitsCache.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            }
            return _sortedUnitsCache;
        }

        private List<KeyValuePair<string, Unit>> _sortedUnitsCache;

        /// <summary>尸体格阻塞集（"x,y" 键，RTSPathfinder A* 消费）——按 tick 缓存：
        /// 每次寻路都重建（复制全单位 id+排序+逐单位拼字符串）在后期 AI 每拍上千次寻路时=纯分配风暴。
        /// 同 tick 内尸体不移动、死亡只发生在结算拍，缓存安全。</summary>
        private HashSet<string> _corpseCellCache;
        private int _corpseCellCacheTick = int.MinValue;

        // 尸体格掩码（按格索引 y*width+x）——A* 热路径专用：字符串集在 A* 里
        // 「每节点 8 邻居各一次 $"x,y" 插值」= 数千次分配，掩码是 bool[] 直查。同 tick 缓存同源。
        private bool[] _corpseMaskCache;
        private int _corpseMaskTick = int.MinValue;

        /// <summary>尸体格掩码（A* 消费；同 tick 缓存。与 CorpseCellsOfTick 同源语义，勿另立口径）</summary>
        public bool[] CorpseMaskOfTick()
        {
            int w = Map.width, h = Map.height;
            int size = w * h;
            if (_corpseMaskTick == CurrentTick && _corpseMaskCache != null && _corpseMaskCache.Length == size)
                return _corpseMaskCache;
            if (_corpseMaskCache == null || _corpseMaskCache.Length != size)
                _corpseMaskCache = new bool[size];
            else
                System.Array.Clear(_corpseMaskCache, 0, size);
            foreach (var kv in SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || !IsDead(unit)) continue;
                var pos = GetPosition(unit);
                if (pos.x < 0 || pos.x >= w || pos.y < 0 || pos.y >= h) continue;
                _corpseMaskCache[pos.y * w + pos.x] = true;
            }
            _corpseMaskTick = CurrentTick;
            return _corpseMaskCache;
        }

        public HashSet<string> CorpseCellsOfTick()
        {
            if (_corpseCellCacheTick == CurrentTick && _corpseCellCache != null)
                return _corpseCellCache;
            var set = _corpseCellCache ?? (_corpseCellCache = new HashSet<string>());
            set.Clear();
            foreach (var kv in SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || !IsDead(unit)) continue;
                var pos = GetPosition(unit);
                set.Add($"{pos.x},{pos.y}"); // 键格式=RTSPathfinder 既有口径（勿改）
            }
            _corpseCellCacheTick = CurrentTick;
            return set;
        }

        /// <summary>确定性玩家资源遍历（F0-2）：按 playerId 升序（发放/结算路径用）。</summary>
        public List<KeyValuePair<string, PlayerResourceState>> SortedResources()
        {
            var list = new List<KeyValuePair<string, PlayerResourceState>>(_resources);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        /// <summary>确定性资源点遍历（F0-2）：按格坐标 (x,y) 升序。</summary>
        public List<ResourceNodeState> SortedResourceNodes()
        {
            var list = new List<ResourceNodeState>(_resourceNodes.Values);
            list.Sort((a, b) =>
            {
                int cx = a.cell.x.CompareTo(b.cell.x);
                return cx != 0 ? cx : a.cell.y.CompareTo(b.cell.y);
            });
            return list;
        }

        public BattleSimState(BattleMapData map, int seed)
        {
            Map = map;
            Seed = seed;
            _rng = new DeterministicRng(seed);
            Strategist = new AIStrategist(this);
            OpponentProfiles = new OpponentProfiler(this);
            // 资源点开局态复制（docs/47：Map=开局协议快照恒静态；本注册表=运行时可变真值）
            var nodes = map != null ? map.resourceNodes : null;
            if (nodes != null)
                foreach (var node in nodes)
                    if (node != null && node.remainingCharges > 0)
                        _resourceNodes[node.cell] = node.Clone();
        }

        /// <summary>概率判定单出口：percent 0~100（20 即 20%）；
        /// ≤0 恒否、≥100 恒是（负幸运=永不暴击、满幸运=必暴）。当前消费方=幸运暴击 roll
        /// （EffectCompiler.CompileElementalDamage：暴击率=攻击者幸运）；未来概率事件（核心宝箱
        /// 随机刷 docs/03 等）一律经此，勿在模拟核心散播第二随机源</summary>
        public bool RollChance(float percent)
        {
            if (percent <= 0f) return false;
            if (percent >= 100f) return true;
            return _rng.NextDouble() * 100.0 < percent;
        }

        /// <summary>从已确定性排序的候选集中抽取下标；仅供模拟判定，RNG 状态随快照 hash 校验。</summary>
        public int NextRandomIndex(int count) => count <= 1 ? 0 : _rng.Next(count);

        /// <summary>逻辑单位隐藏根（装配时设置；部署等运行时生成单位挂此——纯逻辑容器勿落场景根，BattleSession._logicRoot 同源）</summary>
        public UnityEngine.Transform LogicRoot { get; set; }

        /// <summary>试招沙盒空座玩家（时轮编辑器「开一把试招」）：木桩空座无真人无配额脑——
        /// 即时制无选择提交链，空座零行动天然等效 Pass（现役消费=BattleSession 玩家计数扣减。
        /// null=常规对局零行为）</summary>
        public string SandboxAutoPassPlayerId;

        // ==================== 玩家注册 ====================

        private readonly Dictionary<string, AIDifficulty> _aiDifficulties = new();
        private readonly Dictionary<string, int> _moraIncomePercents = new();

        /// <summary>按开局名册注册。收入倍率必须由开局数据提供，而非查询大脑或本机资产。</summary>
        public void RegisterPlayer(string playerId, TeamType team, AIDifficulty difficulty, int moraIncomePercent)
        {
            RegisterPlayer(playerId);
            SetPlayerTeam(playerId, team);
            _aiDifficulties[playerId] = difficulty;
            _moraIncomePercents[playerId] = moraIncomePercent > 0
                ? moraIncomePercent : AIPlayerConfig.DefaultMoraIncomePercent;
        }

        public AIDifficulty GetAiDifficulty(string playerId)
            => playerId != null && _aiDifficulties.TryGetValue(playerId, out var difficulty)
                ? difficulty : AIDifficulty.Grandmaster;

        public int GetMoraIncomePercent(string playerId)
            => playerId != null && _moraIncomePercents.TryGetValue(playerId, out var percent)
                ? percent : AIPlayerConfig.DefaultMoraIncomePercent;

        /// <summary>秒拍基础收入和建筑收入公用的整数缩放口径；不用于掠夺、支出。</summary>
        public int ScaleMoraIncome(string playerId, int baseIncome)
            => (int)Math.Min(int.MaxValue, (long)baseIncome * GetMoraIncomePercent(playerId) / 100);

        public void RegisterPlayer(string playerId)
        {
            if (!_playerIds.Contains(playerId))
                _playerIds.Add(playerId); // 注册序即 spawnCenters 映射序（List 保序）
            if (!_resources.ContainsKey(playerId))
            {
                // 资源池 0 起步（「获得卡片=手牌构建唯一入口」）——开局初始 200/60
                // 不在此初始化，由装配期 GainCard 统一获得（编没编货币卡都送、落在牌上）；
                // BattleMetrics.InitialMora/InitialStamina 仍为口径常量（装配处引用）
                _resources[playerId] = new PlayerResourceState
                {
                    playerId = playerId,
                    mora = 0,
                    stamina = 0,
                    handCardCount = 0,
                    deckCardCount = 0,
                };
            }
            if (DeckRotationEnabled && !_deckBelts.ContainsKey(playerId))
                _deckBelts.Add(playerId, new BattleCardBelt());
        }

        public IReadOnlyList<string> PlayerIds => _playerIds;

        /// <summary>建筑经营系统读取的玩家权威资源；仅返回本局已注册对象。</summary>
        public PlayerResourceState GetResourceState(string playerId)
            => playerId != null && _resources.TryGetValue(playerId, out var res) ? res : null;

        // ==================== 局内手牌与资源（获得卡片=手牌构建唯一入口，完全统一） ====================

        private readonly Dictionary<string, List<HandCard>> _hands = new Dictionary<string, List<HandCard>>();

        /// <summary>注册玩家手牌（开局=空表起步，一切牌经 GainCard 获得）</summary>
        public void RegisterHand(string playerId, List<HandCard> handCards)
        {
            _hands[playerId] = handCards ?? new List<HandCard>();
            if (_resources.TryGetValue(playerId, out var res))
                res.handCardCount = _hands[playerId].Count;
        }

        public IReadOnlyList<HandCard> GetHand(string playerId)
        {
            if (DeckRotationEnabled) return DeckFor(playerId)?.Dealt;
            return _hands.TryGetValue(playerId, out var hand) ? hand : null;
        }

        /// <summary>该玩家全部角色手牌共享的绝对可打出 tick；0 表示立即可打出。</summary>
        public int GetCharacterCardReadyTick(string playerId)
            => _resources.TryGetValue(playerId, out var res) ? res.characterCardReadyTick : 0;

        /// <summary>设置角色共享 CD。只在角色卡完整结算成功后调用，失败路径不得提前写入。</summary>
        public void SetCharacterCardReadyTick(string playerId, int readyTick)
        {
            if (_resources.TryGetValue(playerId, out var res))
                res.characterCardReadyTick = Math.Max(0, readyTick);
        }

        /// <summary>当前 tick 是否仍受角色共享打出 CD 限制。</summary>
        public bool IsCharacterCardCoolingDown(string playerId)
            => CurrentTick < GetCharacterCardReadyTick(playerId);

        /// <summary>手牌条目列表（未注册手牌时建空表——GainCard 可先于 RegisterHand 安全调用）</summary>
        private List<HandCard> HandList(string playerId)
        {
            if (!_hands.TryGetValue(playerId, out var hand))
            {
                hand = new List<HandCard>();
                _hands[playerId] = hand;
            }
            return hand;
        }

        /// <summary>摩拉查询（无注册返回 0）</summary>
        public int GetMora(string playerId)
        {
            return _resources.TryGetValue(playerId, out var res) ? res.mora : 0;
        }

        /// <summary>体力查询（无注册返回 0）</summary>
        public int GetStamina(string playerId)
        {
            return _resources.TryGetValue(playerId, out var res) ? res.stamina : 0;
        }

        /// <summary>摩拉消耗（不足返回 false 且不改动；B6c 部署扣费。扣减走 ApplyMoraDelta——
        /// 池写自动同步摩拉牌条目存亡）</summary>
        public bool TrySpendMora(string playerId, int cost)
        {
            if (cost <= 0) return true;
            if (!_resources.TryGetValue(playerId, out var res) || res.mora < cost) return false;
            ApplyMoraDelta(playerId, -cost);
            return true;
        }

        /// <summary>玩家池是否可支付指定体力。</summary>
        public bool HasEnoughStamina(string playerId, int cost)
        {
            return cost <= 0 || GetStamina(playerId) >= cost;
        }

        /// <summary>摩拉增量（货币物品牌堆张数变化：秒拍发放/部署扣费/开局获得共用入口）。
        /// 池写后自动同步摩拉牌手牌条目存亡（SyncCurrencyEntry——获得与失去对称）</summary>
        public void ApplyMoraDelta(string playerId, int delta)
        {
            if (!_resources.TryGetValue(playerId, out var res)) return;
            res.mora = Math.Max(0, res.mora + delta);
            if (!DeckRotationEnabled) SyncCurrencyEntry(playerId, ItemName.Mora, res.mora);
        }

        /// <summary>体力增量（货币物品牌堆张数变化：秒拍发放/行动消耗/开局获得共用入口）。
        /// 池写后自动同步体力牌手牌条目存亡（SyncCurrencyEntry——获得与失去对称）</summary>
        public void ApplyStaminaDelta(string playerId, int delta)
        {
            if (!_resources.TryGetValue(playerId, out var res)) return;
            int before = res.stamina;
            res.stamina = Math.Max(0, res.stamina + delta);
            if (DeckRotationEnabled && delta < 0)
            {
                int spent = (int)Math.Min((long)before, -(long)delta);
                var belt = DeckFor(playerId);
                if (belt != null && belt.RecordStaminaSpend(spent, candidates =>
                {
                    if (candidates == null || candidates.Count == 0) return null;
                    return candidates[NextRandomIndex(candidates.Count)];
                }))
                    _pendingActionCardOwners.Add(playerId);
            }
            if (!DeckRotationEnabled) SyncCurrencyEntry(playerId, ItemName.Stamina, res.stamina);
        }

        // ==================== 获得卡片 / 失去卡片（手牌构建唯一入口，获得/失去对称） ====================

        /// <summary>
        /// 以「牌」为单位把卡片放进循环牌库（卡组装配/建筑生产/赠送共用）。与 GainCard 的差异：
        /// 货币卡（摩拉/体力）也作为真实卡实例入库，而不是折算进资源池——这样它们会参与两两发牌、
        /// 可被炼金台烧掉过牌；资源池仍只由 ApplyMoraDelta/ApplyStaminaDelta 维护。
        /// 非循环牌库对局（旧回放/夹具）回落 GainCard。
        /// </summary>
        public HandCard GainDeckCard(string playerId, CardId cardId, int count, int durability = -1,
            HandCardSource source = HandCardSource.Regular)
            => GainDeckCard(playerId, cardId, count, durability, source, out _);

        /// <summary>获得卡牌并报告是否创建新槽；物品并入旧堆时返回目标槽且 createdEntry=false。</summary>
        public HandCard GainDeckCard(string playerId, CardId cardId, int count, int durability,
            HandCardSource source, out bool createdEntry)
        {
            createdEntry = false;
            if (!DeckRotationEnabled)
            {
                GainCard(playerId, cardId, count, durability, source);
                return null;
            }
            if (string.IsNullOrEmpty(playerId) || cardId.value <= 0 || count <= 0) return null;
            if (source == HandCardSource.Unspecified) source = HandCardSource.Regular;
            int entryDurability = durability;
            if (durability < 0 && cardId.cardType == CardType.Item)
            {
                entryDurability = 0;
                var itemData = Wargame.Instance?.Context?.Get<ItemConfig>()?.GetItemData(cardId.AsItemName());
                if (itemData != null
                    && (itemData.subType == ItemSubType.Weapon || itemData.subType == ItemSubType.Accessory))
                    entryDurability = itemData.GetInt(nameof(SkillParamKey.Durability), 0);
            }
            var belt = DeckFor(playerId);
            if (belt == null) return null;
            return belt.Append(cardId, count, Math.Max(0, entryDurability), source, out createdEntry);
        }

        /// <summary>
        /// 获得卡片（公用方法，语义：「如果手牌已经有该卡，则加数量，如果没有，
        /// 则加上这个卡」）。手牌构建/开局初始量/货币获得的统一入口——普通卡（角色/物品）数量=条目
        /// 真源；货币物品牌（摩拉/体力）数量走资源池（池即牌堆张数）。装配期调用（快照前）无需产
        /// 命令；局内获得（掠夺等）届时由调用方负责命令产出。
        /// **装备实例耐久（决策八十一「舍弃堆叠数量，统一采用耐久方案」）**：装备类物品（Weapon/
        /// Accessory）条目按耐久分实例——durability≥0=携带实例耐久（掠夺物保留）；-1（默认）=新鲜卡
        /// 解析配置 Durability 满值；非装备物品恒 0。同物同耐久合并数量、异耐久分行目。
        /// </summary>
        public void GainCard(string playerId, CardId cardId, int count, int durability = -1,
            HandCardSource source = HandCardSource.Regular)
        {
            if (string.IsNullOrEmpty(playerId) || cardId.value <= 0 || count <= 0) return;
            if (source == HandCardSource.Unspecified) source = HandCardSource.Regular;

            // 装备实例耐久解析：-1=新鲜（配置满值——卡组投影/命座授予共用）；≥0=掠夺携带耐久
            int entryDurability = durability;
            if (durability < 0 && cardId.cardType == CardType.Item)
            {
                entryDurability = 0;
                var itemData = Wargame.Instance?.Context?.Get<ItemConfig>()?.GetItemData(cardId.AsItemName());
                if (itemData != null
                    && (itemData.subType == ItemSubType.Weapon || itemData.subType == ItemSubType.Accessory))
                    entryDurability = itemData.GetInt(nameof(SkillParamKey.Durability), 0);
            }

            if (DeckRotationEnabled && !IsCurrencyCard(cardId))
            {
                DeckFor(playerId)?.Append(cardId, count, Math.Max(0, entryDurability), source);
                return;
            }

            var entry = FindHandEntry(playerId, cardId, entryDurability, source);
            if (entry != null && !IsCurrencyCard(cardId))
            {
                entry.count += count; // 普通卡：有则加数量（装备=同物同耐久实例合并）
                return;
            }

            if (IsCurrencyCard(cardId))
            {
                // 货币：池写（池>0 时 SyncCurrencyEntry 自动加卡——有则不重复加，无则加上这个卡）
                if (cardId.AsItemName() == ItemName.Mora) ApplyMoraDelta(playerId, count);
                else ApplyStaminaDelta(playerId, count);
                return;
            }

            // 普通卡：没有则加上这个卡
            var hand = HandList(playerId);
            var newCard = new HandCard(cardId, count, source);
            newCard.durability = entryDurability;
            hand.Add(newCard);
            if (_resources.TryGetValue(playerId, out var res))
                res.handCardCount = hand.Count;
        }

        /// <summary>商店单击购买后把对应条目移到手牌中间；合并键保持来源与耐久不变。</summary>
        public void MoveHandCardToMiddle(string playerId, CardId cardId, HandCardSource source)
        {
            var entry = FindHandEntry(playerId, cardId, 0, source);
            if (entry == null) return;
            var hand = HandList(playerId);
            hand.Remove(entry);
            hand.Insert(hand.Count / 2, entry);
        }

        /// <summary>
        /// 失去卡片（获得的对偶，「失去数量时，同理」）：有则减数量、
        /// 减至零移除卡。普通卡=条目真源；货币牌=池减（空堆时条目移除，再发放经池自动复活——
        /// 与获得完全对称）。数量不足返回 false 且不改动。使用/装备消耗与掠夺由调用方接线。
        /// **装备实例匹配（决策八十一）**：durability 参数=手牌条目实例耐久（装备按 (物,耐久) 分条目；
        /// 非装备恒 0——默认值兼容既有调用方）。
        /// </summary>
        public bool LoseCard(string playerId, CardId cardId, int count, int durability = 0,
            HandCardSource source = HandCardSource.Unspecified, int instanceId = 0)
        {
            if (count <= 0) return true;

            if (IsCurrencyCard(cardId))
            {
                int pool = cardId.AsItemName() == ItemName.Mora ? GetMora(playerId) : GetStamina(playerId);
                if (pool < count) return false;
                if (cardId.AsItemName() == ItemName.Mora) ApplyMoraDelta(playerId, -count);
                else ApplyStaminaDelta(playerId, -count);
                return true;
            }

            if (DeckRotationEnabled)
                return DeckFor(playerId)?.RemoveMaterial(cardId, count, durability, source, instanceId) == true;

            var entry = FindHandEntry(playerId, cardId, durability, source);
            if (entry == null || entry.count < count) return false;
            entry.count -= count;
            if (entry.count <= 0)
            {
                var hand = HandList(playerId);
                hand.Remove(entry);
                if (_resources.TryGetValue(playerId, out var res))
                    res.handCardCount = hand.Count;
            }
            return true;
        }

        private static bool IsCurrencyCard(CardId cardId)
        {
            return cardId.cardType == CardType.Item
                && (cardId.AsItemName() == ItemName.Mora || cardId.AsItemName() == ItemName.Stamina);
        }

        /// <summary>货币牌手牌条目存亡同步（池写后调用）：堆里有牌（池>0）→手牌必有该卡；
        /// 空堆（池=0）→手牌移除该卡。发放/消耗/部署扣费/开局获得一切池写自动走此同步——
        /// 货币牌的"加上这个卡/移除这个卡"无特判，与普通卡获得/失去语义对称。</summary>
        private void SyncCurrencyEntry(string playerId, ItemName item, int pool)
        {
            if (item != ItemName.Mora && item != ItemName.Stamina) return;
            var hand = HandList(playerId);
            CardId id = new CardId(item);
            var entry = FindHandEntry(playerId, id);
            if (pool > 0)
            {
                if (entry == null)
                {
                    hand.Add(new HandCard(id, pool));
                    if (_resources.TryGetValue(playerId, out var res))
                        res.handCardCount = hand.Count;
                }
                else
                {
                    // 已有条目同步池值——快照序列化虽会重映射（IsCurrency 分支），
                    // 但 in-sim 消费方读条目 count 会拿到陈旧值（潜伏双源），此处与快照双保险
                    entry.count = pool;
                }
            }
            else if (entry != null)
            {
                hand.Remove(entry);
                if (_resources.TryGetValue(playerId, out var res))
                    res.handCardCount = hand.Count;
            }
        }

        private HandCard FindHandEntry(string playerId, CardId cardId, int durability = 0,
            HandCardSource source = HandCardSource.Unspecified)
        {
            if (!_hands.TryGetValue(playerId, out var hand)) return null;
            HandCard fallback = null;
            int fallbackRank = int.MaxValue;
            foreach (var entry in hand)
            {
                if ((CardType)entry.cardType != cardId.cardType || entry.value != cardId.value
                    || entry.durability != durability) continue;
                var entrySource = entry.Source == HandCardSource.Unspecified
                    ? HandCardSource.Regular : entry.Source;
                if (source != HandCardSource.Unspecified)
                {
                    if (entrySource == source) return entry;
                    continue;
                }
                int rank = entrySource == HandCardSource.Regular ? 0
                    : entrySource == HandCardSource.InitialInfinite ? 1 : 2;
                if (rank < fallbackRank)
                {
                    fallback = entry;
                    fallbackRank = rank;
                }
            }
            return source == HandCardSource.Unspecified ? fallback : null;
        }

        /// <summary>部署手牌选择单源。新行动精确匹配来源；旧行动按普通→初始无限→购买免费部署的
        /// 固定顺序回落，同来源内保持手牌序，确保 Host、客户端与回放选择一致。</summary>
        internal HandCard FindDeployCard(string playerId, CardId cardId, HandCardSource requestedSource)
        {
            if (cardId.cardType != CardType.Unit) return null;
            var hand = GetHand(playerId);
            if (hand == null) return null;
            HandCard fallback = null;
            int fallbackRank = int.MaxValue;
            foreach (var entry in hand)
            {
                if (entry == null || !entry.IsUnit || entry.value != cardId.value || entry.count <= 0) continue;
                var entrySource = entry.Source == HandCardSource.Unspecified
                    ? HandCardSource.Regular : entry.Source;
                if (requestedSource != HandCardSource.Unspecified)
                {
                    if (entrySource == requestedSource) return entry;
                    continue;
                }
                int rank = entrySource == HandCardSource.Regular ? 0
                    : entrySource == HandCardSource.InitialInfinite ? 1 : 2;
                if (rank < fallbackRank)
                {
                    fallback = entry;
                    fallbackRank = rank;
                }
            }
            return requestedSource == HandCardSource.Unspecified ? fallback : null;
        }

        internal bool HasCard(string playerId, CardId cardId, int durability = 0,
            HandCardSource source = HandCardSource.Unspecified)
            => playerId != null && FindHandEntry(playerId, cardId, durability, source)?.count > 0;

        /// <summary>玩家核心位置（部署落点判定基准）。核心 tag 化：真源=该玩家
        /// 存活的核心单位位置（多核心取 unitId 升序首个；核心免疫强制位移、永不移动）；
        /// 全部核心被击倒（战败已成立）或无核心（装配异常防御）回落出生区中心代理
        /// （spawnCenters 与 PlayerIds 注册序同序）</summary>
        public BattleCell GetCorePosition(string playerId)
        {
            var core = GetLivingCore(playerId);
            if (core != null) return GetPosition(core);
            int index = _playerIds.IndexOf(playerId);
            if (index >= 0 && Map.spawnCenters != null && index < Map.spawnCenters.Count)
                return Map.spawnCenters[index];
            return BattleCell.zero;
        }

        /// <summary>玩家队伍（部署新单位的阵营；装配时注册，P1=A/P2=B）</summary>
        private readonly Dictionary<string, TeamType> _playerTeams = new Dictionary<string, TeamType>();

        public void SetPlayerTeam(string playerId, TeamType team)
        {
            _playerTeams[playerId] = team;
        }

        public TeamType GetTeamOf(string playerId)
        {
            return _playerTeams.TryGetValue(playerId, out var team) ? team : TeamType.A;
        }

        #region 迷雾探索

        /// <summary>部署、移动、AI 和画面从同一个逐拍账本读各队的探索状态。</summary>
        public BattleFogMode FogMode { get; set; } = BattleFogMode.None;
        private BattleFogExploration _fogExploration;

        internal BattleFogExploration.TeamGrid FogFor(TeamType team)
            => FogMode == BattleFogMode.None || Map == null ? null
                : (_fogExploration ??= new BattleFogExploration(Map.width, Map.height)).For(team);

        internal TeamType TeamOfUnit(Unit unit) => unit?.GetUnitComponent<UnitIdentity>()?.Team ?? TeamType.A;

        internal bool CanSweepFog(Unit unit, Vector2Int from, Vector2Int to, int radius)
            => BattleTerrainRules.ClearFogSweep(Map, FogFor(TeamOfUnit(unit)), from, to, radius);

        // 仅开局已在场的占地区块免读条；周边仍按探索视野耗时探查。
        internal void SeedInitialFog()
        {
            if (FogMode == BattleFogMode.None || Map == null) return;
            foreach (var kv in SortedUnits())
            {
                var unit = kv.Value;
                if (unit == null || IsDead(unit)) continue;
                var cells = BattleTerrainRules.FogSweep(Map, GetPosCm(unit), GetPosCm(unit), RTSMovementSystem.RadiusCmOf(unit));
                var fog = FogFor(TeamOfUnit(unit));
                for (int z = cells.MinZ; z <= cells.MaxZ; z++)
                for (int x = cells.MinX; x <= cells.MaxX; x++)
                    if (cells.Overlaps(x, z)) fog.Reveal(x, z);
            }
        }

        internal void AdvanceFog()
        {
            if (FogMode == BattleFogMode.None || Map == null) return;
            _fogExploration?.BeginTick();
            foreach (var kv in SortedUnits())
            {
                var unit = kv.Value;
                var identity = unit?.GetUnitComponent<UnitIdentity>();
                if (identity == null || IsDead(unit)) continue;
                var cell = GetPosition(unit);
                int vision = unit.GetUnitComponent<UnitStats>()?.VisionRange
                    ?? unit.RawData?.GetEffectiveExploreVision() ?? CellMetrics.ChunkSizeCm;
                if (vision > 0)
                {
                    var tier = BattleHeuristics.TierOf(unit);
                    int efficiency = unit.RawData?.GetEffectiveFogEfficiency(tier) ?? 100;
                    FogFor(identity.Team).Offer(cell, vision / CellMetrics.ChunkSizeCm, efficiency);
                }
                // 显式破雾技能仍在结算点直接开格，不属于被动视野探查。
                foreach (var buff in unit.Buffs)
                    if (buff?.Type == BuffType.VisionExposed && buff.source?.GetUnitComponent<UnitIdentity>() is UnitIdentity source)
                        FogFor(source.Team).Reveal(cell.x, cell.y);
            }
            _fogExploration?.Advance();
        }

        public bool IsFogExplored(TeamType team, BattleCell cell)
            => Map == null || !Map.InBounds(cell.x, cell.y) || (FogFor(team)?.IsOpen(cell.x, cell.y) ?? true);

        /// <summary>显式技能破雾，返回本次新破除的区块数。</summary>
        public int RevealFogCells(TeamType team, List<BattleCell> cells)
        {
            if (cells == null || cells.Count == 0) return 0;
            var fog = FogFor(team);
            if (fog == null) return 0;
            int added = 0;
            foreach (var cell in cells)
                if (fog.Reveal(cell.x, cell.y)) added++;
            return added;
        }

        internal int FoldFogHash(int hash)
            => FogMode == BattleFogMode.None ? hash : _fogExploration?.FoldHash(hash * 31 + (int)FogMode)
                ?? hash * 31 + (int)FogMode;

        #endregion

        /// <summary>AI 迷雾可见性单出口（「AI 也受雾限，但自带透视协议核心的位置，否则无法
        /// 自主攻城」）：同队恒可见；**敌方核心（Core tag）恒可见**（攻城锚/终局判据/战力核心 HP 全靠它）；
        /// 其余敌方=所在格已被该队探索。消费方=AI 三脑/威胁图/战略层；
        /// 结算真值勿调（雾限决策不限结算）</summary>
        public bool IsUnitVisibleTo(TeamType viewerTeam, Unit enemy)
        {
            if (enemy == null || FogMode == BattleFogMode.None) return true;
            var identity = enemy.GetUnitComponent<UnitIdentity>();
            if (identity == null || identity.Team == viewerTeam) return true;
            if (BattleHeuristics.IsCore(enemy)) return true; // 核心透视
            if (IsExposed(enemy)) return true; // 视野暴露：解除隐身=**所有人可见**
            return IsFogExplored(viewerTeam, GetPosition(enemy));
        }

        /// <summary>AI 迷雾可见性（快照态重载——BattleHeuristics.PredictAimTargets 等 UnitState 域消费）：
        /// 同队/None/核心（经 unitId 反查活体）恒可见；其余=所在格已探索</summary>
        public bool IsEnemyStateVisibleTo(TeamType viewerTeam, UnitState enemyState)
        {
            if (enemyState == null || FogMode == BattleFogMode.None) return true;
            if ((TeamType)enemyState.team == viewerTeam) return true;
            var unit = GetUnit(enemyState.unitId);
            if (unit != null && BattleHeuristics.IsCore(unit)) return true; // 核心透视
            if (IsExposedState(enemyState)) return true; // 视野暴露：所有人可见
            return IsFogExplored(viewerTeam, enemyState.position);
        }

        /// <summary>该单位是否处于视野暴露（安柏变奏「全面侦查」）：解除隐身并无法隐身——
        /// **解除隐身应当是清除掉这个buff，因此是所有人可见**：隐匿态清除=对全部队伍
        /// 可见（不按施加者阵营过滤；将来实装真·隐身 Buff 时 OnApplied 顺手驱散之——数据钩子注记）；
        /// 尸体持有者同判（Buff 族 RemoveOnHolderDeath=false，暴露不因倒下消失）。
        /// 所在格揭雾仍=施加者阵营独享（AdvanceFog 暴露段，非本判定）</summary>
        public static bool IsExposed(Unit unit)
        {
            if (unit == null || unit.Buffs == null) return false;
            foreach (var b in unit.Buffs)
                if (b != null && b.Type == BuffType.VisionExposed) return true;
            return false;
        }

        /// <summary>快照态视野暴露判定（IsEnemyStateVisibleTo 用）：BuffState.type 携带即真
        ///（所有人可见——不查 source 阵营）</summary>
        private static bool IsExposedState(UnitState state)
        {
            if (state == null || state.buffs == null) return false;
            foreach (var b in state.buffs)
                if (b != null && b.type == (int)BuffType.VisionExposed) return true;
            return false;
        }

        // ==================== 单位注册 ====================

        /// <summary>
        /// 注册逻辑单位（分配 unitId 并写入身份/位置）
        /// </summary>
        public string RegisterUnit(Unit unit, string playerId, TeamType team, BattleCell position,
            SkillConfig.SkillData startingConstellation = null)
        {
            string unitId = $"U{_nextUnitId++}";
            unit.GetUnitComponent<UnitIdentity>()?.SetIdentity(unitId, playerId, team);
            if (unit.GetUnitComponent<UnitEquipment>() is UnitEquipment equipment)
                equipment.CombatSystemsEnabled = CombatSystemsEnabled;
            unit.GetUnitComponent<UnitGridPosition>()?.SetPosition(BoardType.MainWorld, position.ToVector2Int());
            _units[unitId] = unit;
            if (MovementCollision.IsFixed(unit)) Navigation.InvalidateBodies();
            _sortedUnitsCache = null; // 确定性遍历缓存置脏
            // 核心身份已 tag 化（「所有持 核心 标签的单位全部被击倒才判战败」）——
            // 胜负族动态查询 Core tag，无注册表：未来世界树等新核心单位=UnitConfig 配 [核心] tag
            // 零代码加入。
            // 曾注册核心账本（决策八十六 消散）：核心死亡走消散（_units 移除）后
            // 「曾注册核心」记忆不依赖尸体常驻——IsPlayerDefeated/TeamHasLivingCore 的 anyCore 种子
            // 读此账本（登记时记 team，供队伍判负口径）；同一玩家多核心=幂等覆写同 team
            if (BattleHeuristics.IsCore(unit))
                _playerCoreTeam[playerId] = team;
            unit.DeployedSecond = BattleSecond;
            if (unit.RawData?.建筑效果 == BuildingEffectKind.PeriodicSummon)
                unit.PeriodicSummonAnchorTick = CurrentTick;
            // 卡牌部署传入已验证的选择；脚本召唤没有交互，按确定性的默认偏好选卡。
            startingConstellation ??= ConstellationRules.PreferredOption(unit.RawData?.GetConstellationOptions(0))?.skill.data;
            if (startingConstellation != null)
            {
                unit.ConstellationChoices[0] = (int)startingConstellation.skillID;
                ConstellationApplier.ApplyPassives(unit);
                ConstellationApplier.ApplyStartingBuffs(this, unit, startingConstellation);
            }
            return unitId;
        }

        /// <summary>移除逻辑单位（决策八十六 消散专用，docs/45 §4）：_units 移除+GameObject
        /// 销毁（建筑/眷属死亡、尸体消散或玩家战败）；Buff 注销由调用方先行完成，
        /// 附着/组件状态随 GO 销毁同殁。格子占用/碰撞/升命同名查找/鞭尸 tick 全随之天然消失。
        /// 灵魂/非主维度单位移除走 RemoveSoul/RemoveLinkedSoul。</summary>
        public void RemoveUnit(Unit unit)
        {
            if (unit == null) return;
            var unitId = unit.GetUnitComponent<UnitIdentity>()?.UnitID;
            if (unitId != null && _units.TryGetValue(unitId, out var registered) && registered == unit)
            {
                ClearUnitControl(unit, unitId);
                _units.Remove(unitId);
                _movementTraces.Remove(unitId);
                _harvestChannels.Remove(unitId);
                _quickHarvestReadyTicks.Remove(unitId);
                _resourceDiscoveryTicks.Remove(unitId);
                if (SweptMovementEnabled) PushPending.Remove(unitId);
                if (MovementCollision.IsFixed(unit)) Navigation.InvalidateBodies();
                _sortedUnitsCache = null; // 确定性遍历缓存置脏
            }
            DestroyUnitObject(unit);
        }

        /// <summary>GO 销毁单点（RemoveUnit/RemoveSoul 共用）：LogicRoot 下的单位物体（含全部组件状态
        /// ——附着/冻结/装备计数器等）。双域销毁：ReplayRunner 编辑器域
        /// headless 重放同走本链——Object.Destroy 编辑模式非法（警告+不销毁=场景对象泄漏）；
        /// Play 域用 Destroy（DestroyImmediate 在播放态会打断协程/在途引用），
        /// 编辑域用 DestroyImmediate。</summary>
        private static void DestroyUnitObject(Unit unit)
        {
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(unit.gameObject);
            else UnityEngine.Object.DestroyImmediate(unit.gameObject);
        }

        // ==================== 地脉维度（决策九十一）：灵魂注册/移除/链接 ====================

        /// <summary>注册地脉灵魂（BattleResolver 死亡分支调用——留尸体单位倒下时同位生成）：
        /// unitId 与主世界共用同一自增计数器（回放确定性：同输入同命令流=同 unitId 序列）；
        /// 灵魂不进 _units（维度隔离结构实现）、不跑 OnDeploy 登场 Buff（灵魂无 Buff）。
        /// DeployedSecond=死亡当秒（秒拍末衰减首秒豁免判据——完整 10 秒驻留）</summary>
        public string RegisterSoul(Unit soul, string playerId, TeamType team, BattleCell position, string corpseUnitId)
        {
            string unitId = $"U{_nextUnitId++}";
            soul.GetUnitComponent<UnitIdentity>()?.SetIdentity(unitId, playerId, team);
            soul.GetUnitComponent<UnitGridPosition>()?.SetPosition(BoardType.MainWorld, position.ToVector2Int());
            soul.IsSoul = true;
            soul.LinkedCorpseUnitId = corpseUnitId;
            soul.Dimension = BattleDimension.LeyLine;
            _crossDimensionUnits[unitId] = soul;
            _corpseSoulIds[corpseUnitId] = unitId;
            soul.DeployedSecond = BattleSecond;
            return unitId;
        }

        /// <summary>移除灵魂（死亡循环「灵魂+尸体双双消散」分支用）：跨维度注册表+尸体链接账本
        /// 双清+GO 销毁；灵魂本体无 Buff 无装备（基础属性），无残留清理</summary>
        public void RemoveSoul(Unit soul)
        {
            if (soul == null) return;
            var unitId = soul.GetUnitComponent<UnitIdentity>()?.UnitID;
            if (unitId != null && _crossDimensionUnits.TryGetValue(unitId, out var registered) && registered == soul)
            {
                _crossDimensionUnits.Remove(unitId);
                if (soul.LinkedCorpseUnitId != null
                    && _corpseSoulIds.TryGetValue(soul.LinkedCorpseUnitId, out var linkedId) && linkedId == unitId)
                    _corpseSoulIds.Remove(soul.LinkedCorpseUnitId);
            }
            DestroyUnitObject(soul);
        }

        /// <summary>尸体所链灵魂（无链接/已消散返回 null——复活门判据+归体消散消费）</summary>
        public Unit GetLinkedSoul(string corpseUnitId)
        {
            return corpseUnitId != null && _corpseSoulIds.TryGetValue(corpseUnitId, out var soulId)
                && _crossDimensionUnits.TryGetValue(soulId, out var soul)
                    ? soul : null;
        }

        /// <summary>移除尸体所链灵魂（复苏归体——ReviveEffect 应用层调用）：返回被移除灵魂 unitId
        /// （命令层 Death(dissolve) 发射用；无链接=返回 null 零动作）</summary>
        public string RemoveLinkedSoul(string corpseUnitId)
        {
            if (corpseUnitId == null || !_corpseSoulIds.TryGetValue(corpseUnitId, out var soulId))
                return null;
            _corpseSoulIds.Remove(corpseUnitId);
            if (_crossDimensionUnits.TryGetValue(soulId, out var soul))
            {
                _crossDimensionUnits.Remove(soulId);
                DestroyUnitObject(soul);
            }
            return soulId;
        }

        /// <summary>unitId 解析（**维度透明**：主世界 _units 优先、跨维度注册表兜底——效应应用/
        /// 命令目标解析按 id 找灵魂与找主世界单位同口径；枚举域不透明=维度隔离的结构前提）</summary>
        public Unit GetUnit(string unitId)
        {
            if (unitId == null) return null;
            if (_units.TryGetValue(unitId, out var unit)) return unit;
            return _crossDimensionUnits.TryGetValue(unitId, out var soul) ? soul : null;
        }

        public bool TryGetUnitId(Unit unit, out string unitId)
        {
            unitId = unit?.GetUnitComponent<UnitIdentity>()?.UnitID;
            return unitId != null && GetUnit(unitId) == unit;
        }

        // ==================== 存活/状态判定 ====================

        public static bool IsDead(Unit unit)
        {
            return unit?.GetUnitComponent<UnitStatus>()?.IsDead ?? true;
        }

        public static bool CanAct(Unit unit)
        {
            var status = unit?.GetUnitComponent<UnitStatus>();
            return status != null && status.CanAct;
        }

        /// <summary>该队伍是否还有存活单位（旧全灭软停检测——核心判据落地后仅作装配异常防御回落，
        /// 正常对局胜负唯一判据=协议核心，RTSFlowController.CheckBattleOver 消费）</summary>
        public bool HasLivingUnits(TeamType team)
        {
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id != null && id.Team == team && !IsDead(kv.Value))
                    return true;
            }
            return false;
        }

        // ==================== 核心（tag 化：所有持 核心 标签
        // 的单位=胜负判据单位——同一玩家全部核心被击倒才判战败；动态查询无注册表，
        // 未来世界树等新核心单位=UnitConfig 配 [核心] tag 零代码加入） ====================

        /// <summary>该玩家的全部核心单位（含尸体；按 unitId 升序稳定枚举）</summary>
        public List<Unit> GetCoreUnits(string playerId)
        {
            var result = new List<Unit>();
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || id.OwnerPlayerID != playerId) continue;
                if (BattleHeuristics.IsCore(kv.Value)) result.Add(kv.Value);
            }
            return result;
        }

        /// <summary>玩家的存活核心（无存活核心返回 null；多核心取 unitId 升序首个——
        /// 与 GetCorePosition 同源语义：核心全灭后部署基准回落出生区中心代理）</summary>
        public Unit GetLivingCore(string playerId)
        {
            Unit first = null;
            string firstId = null;
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || id.OwnerPlayerID != playerId) continue;
                if (!BattleHeuristics.IsCore(kv.Value) || IsDead(kv.Value)) continue;
                if (first == null || string.Compare(kv.Key, firstId, StringComparison.Ordinal) < 0)
                {
                    first = kv.Value;
                    firstId = kv.Key;
                }
            }
            return first;
        }

        /// <summary>该玩家是否仍有存活核心（无任何核心单位=视作存活，避免装配异常秒判负）</summary>
        public bool HasLivingCore(string playerId)
        {
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || id.OwnerPlayerID != playerId) continue;
                if (BattleHeuristics.IsCore(kv.Value) && !IsDead(kv.Value)) return true;
            }
            return false;
        }

        /// <summary>该玩家是否战败成立（「所有持 核心 标签的单位全部被击倒才判
        /// 战败」）：曾注册核心单位 且 当前无存活核心；从未有核心=未败（装配异常防御口径）。
        /// 「曾注册」种子=核心账本（核心死亡后 _units 移除，尸体不常驻——
        /// 账本保证判负记忆不丢；多核心时账本+在场存活双查同口径）</summary>
        public bool IsPlayerDefeated(string playerId)
        {
            bool anyCore = _playerCoreTeam.ContainsKey(playerId);
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || id.OwnerPlayerID != playerId) continue;
                if (!BattleHeuristics.IsCore(kv.Value)) continue;
                anyCore = true;
                if (!IsDead(kv.Value)) return false; // 仍有存活核心=未败
            }
            return anyCore; // 有过核心且无存活=败；从未有核心=未败
        }

        /// <summary>全对局是否存在任何核心单位（装配异常判定：无核心对局回落全灭口径）；
        /// 账本种子（核心全灭移除后仍返回 true——「对局曾有核心」是装配期事实）</summary>
        public bool HasAnyRegisteredCore()
        {
            if (_playerCoreTeam.Count > 0) return true;
            foreach (var kv in SortedUnits())
                if (BattleHeuristics.IsCore(kv.Value)) return true;
            return false;
        }

        internal bool HadRegisteredCoreOutside(ISet<TeamType> teams)
        {
            foreach (var team in _playerCoreTeam.Values)
                if (!teams.Contains(team)) return true;
            return false;
        }

        /// <summary>任一玩家战败成立（单玩家口径查询——曾注册核心且当前无存活核心）。
        /// ⚠️ 勿用作回合截断/终止判据：多人口径下单玩家战败≠战斗终局（2v2 队友核心仍在），
        /// 且核心一倒它对余生恒真——曾导致「只结算首个攻速片、
        /// 速度档/即时队列/回合末段全停摆」的跛行态；BattleResolver 片末检查用 IsBattleDecided 队伍口径
        /// （docs/14 §171）。保留作按玩家战败状态查询。</summary>
        public bool AnyCoreDestroyed()
        {
            var seen = new HashSet<string>();
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || !seen.Add(id.OwnerPlayerID)) continue;
                if (IsPlayerDefeated(id.OwnerPlayerID)) return true;
            }
            return false;
        }

        /// <summary>战斗是否已分出胜负（秒拍后/行动结算后检查判据——与 RTSFlowController.CheckBattleOver
        /// 广播口径严格同构：有登记核心 且 恰好一队仍有存活核心）。1v1 与「任一玩家战败」口径
        /// 逐点等价（每队恰一人）；2v2 中单玩家核心倒下≠终局（队友核心仍在=未分胜负→剩余片照常
        /// 结算）；双方核心同秒互灭=零队存活=未「分出」→不截断（平局秒照常走完，结算口径
        /// ——避免互灭态再次落入每秒拍截断）。</summary>
        public bool IsBattleDecided()
        {
            if (!HasAnyRegisteredCore()) return false;
            var seenTeams = new HashSet<TeamType>();
            int aliveTeams = 0;
            foreach (var pid in PlayerIds)
            {
                var team = GetTeamOf(pid);
                if (!seenTeams.Add(team)) continue;
                if (TeamHasLivingCore(team))
                {
                    aliveTeams++;
                    if (aliveTeams > 1) return false; // 两队核心都存活：战斗继续
                }
            }
            return aliveTeams == 1; // 恰好一队存活=胜负已分；零队（互灭平局）=不截断
        }

        /// <summary>队伍是否仍有存活的核心（多人：队内任一玩家的核心存活=该队未败；
        /// 队内无任何核心单位=视作未败——防御口径；队败=该队全部玩家的核心全灭）。
        /// 「队内曾有核心」种子=核心账本（队内核心全部消散移除后 anyCore
        /// 仍由账本成立→正确判队败；在场存活判定维持迭代 _units）</summary>
        public bool TeamHasLivingCore(TeamType team)
        {
            bool anyCore = false;
            foreach (var kv in _playerCoreTeam)
                if (kv.Value == team) { anyCore = true; break; }
            foreach (var kv in SortedUnits())
            {
                var id = kv.Value.GetUnitComponent<UnitIdentity>();
                if (id == null || id.Team != team || !BattleHeuristics.IsCore(kv.Value)) continue;
                anyCore = true;
                if (!IsDead(kv.Value)) return true; // 队内任一玩家有存活核心=未败
            }
            return !anyCore;
        }

        // ==================== 位置查询 ====================

        public BattleCell GetPosition(Unit unit)
        {
            var pos = unit.GetUnitComponent<UnitGridPosition>();
            return pos != null ? new BattleCell(pos.Position) : BattleCell.zero;
        }

        public BattleCell GetPosition(string unitId)
        {
            var unit = GetUnit(unitId);
            return unit != null ? GetPosition(unit) : BattleCell.zero;
        }

        public void SetPosition(Unit unit, BattleCell cell)
        {
            unit.GetUnitComponent<UnitGridPosition>()?.SetPosition(BoardType.MainWorld, cell.ToVector2Int());
            if (MovementCollision.IsFixed(unit)) Navigation.InvalidateBodies();
        }

        // ==================== 连续坐标（决策九十五 P2，蓝图 §3.1：格→连续双轨） ====================

        /// <summary>连续位置（厘米，真源——UnitGridPosition.PositionCm 门面；格坐标 GetPosition 由其派生）</summary>
        public UnityEngine.Vector2Int GetPosCm(Unit unit)
            => unit?.GetUnitComponent<UnitGridPosition>()?.PositionCm ?? UnityEngine.Vector2Int.zero;

        /// <summary>连续位置写入（tick 移动推进每步调用——格缓存自动派生，全链 GetPosition 零改动兼容）</summary>
        public void SetPosCm(Unit unit, int xCm, int zCm)
        {
            if (Map.HasFineTerrain && Map.HasTerrainOverlays)
                TerrainRecovery.NoteMovement(Map, unit, GetPosCm(unit), new Vector2Int(xCm, zCm));
            unit?.GetUnitComponent<UnitGridPosition>()?.SetPositionCm(xCm, zCm);
            if (MovementCollision.IsFixed(unit)) Navigation.InvalidateBodies();
        }

        // Presentation reads the actual accepted segments, not the issued path or the chord between its endpoints.
        internal sealed class MovementTrace
        {
            internal int Tick = -1;
            internal readonly List<Vector2Int> Points = new(8);
            internal int WalkX;
            internal bool Walked;
            private readonly List<long> _distances = new(8);

            internal void Restart(int tick, Vector2Int from)
            {
                Tick = tick;
                Points.Clear();
                Points.Add(from);
                _distances.Clear();
                WalkX = 0;
                Walked = false;
            }

            // 多段按实际长度分配拍内时间；整数取整与表现层共用边界。
            internal int FractionAt(int pointIndex)
            {
                if (pointIndex == 0) return 0;
                if (pointIndex == Points.Count - 1) return TickSkillGeometry.Fraction;
                if (_distances.Count == 0) _distances.Add(0);
                for (int i = _distances.Count; i < Points.Count; i++)
                    _distances.Add(_distances[i - 1] + RTSMovementSystem.SqrtI(
                        TickSkillGeometry.Squared(Points[i] - Points[i - 1]) * 65536));
                return (int)(_distances[pointIndex] * TickSkillGeometry.Fraction / _distances[Points.Count - 1]);
            }

            internal Vector2Int PositionMmAt(int fraction)
            {
                if (fraction <= 0) return Points[0] * 10;
                int start = 0;
                for (int i = 1; i < Points.Count; i++)
                {
                    int end = FractionAt(i);
                    if (fraction <= end && end > start)
                        return TickSkillGeometry.At(Points[i - 1] * 10, Points[i] * 10, fraction - start, end - start);
                    start = end;
                }
                return Points[Points.Count - 1] * 10;
            }
        }

        internal readonly BattleWaterCrossings WaterCrossings = new();
        internal readonly BattleTerrainRecovery TerrainRecovery = new();
        private readonly Dictionary<string, MovementTrace> _movementTraces = new(StringComparer.Ordinal);
        internal MovementTrace MovementTraceOf(string id)
            => _movementTraces.TryGetValue(id, out var trace) && trace.Tick == CurrentTick ? trace : null;

        internal void CommitMovement(Unit unit, Vector2Int from, Vector2Int to, bool walking)
        {
            if (from == to) return;
            string id = unit.GetUnitComponent<UnitIdentity>().UnitID;
            if (!_movementTraces.TryGetValue(id, out var trace)) _movementTraces[id] = trace = new MovementTrace();
            if (trace.Tick != CurrentTick || trace.Points[trace.Points.Count - 1] != from)
                trace.Restart(CurrentTick, from);
            trace.Points.Add(to);
            trace.Walked |= walking;
            if (walking) trace.WalkX += to.x - from.x;
            SetPosCm(unit, to.x, to.y);
        }

        private int _displacementTick = -1;
        internal int DisplacementUsed(string id)
        {
            if (_displacementTick != CurrentTick)
            {
                SeparationDisplacedCm.Clear();
                _displacementTick = CurrentTick;
            }
            return SeparationDisplacedCm.TryGetValue(id, out int cm) ? cm : 0;
        }

        internal void CommitDisplacement(Unit unit, string id, Vector2Int from, Vector2Int to, int cost)
        {
            CommitMovement(unit, from, to, walking: false);
            SeparationDisplacedCm[id] = DisplacementUsed(id) + cost;
            PushPending[id] = to;
        }

        /// <summary>即时制 tick 移动注册表（RTSMovementSystem 推进/移除；RTSFlow 每 tick 调 AdvanceTick）</summary>
        private readonly List<RTSMoveState> _activeMovers = new List<RTSMoveState>();

        public IReadOnlyList<RTSMoveState> ActiveMovers => _activeMovers;

        /// <summary>tick 移动注册表写入（BattleResolver 启动移动时 Add；推进器内部 Remove）</summary>
        public List<RTSMoveState> ActiveMoversInternal => _activeMovers;

        // ==================== 弹性分离（友军按重量加权挤开） ====================

        /// <summary>5Hz 待发推挤校正，按 unitId 定序。发出时读取当前坐标。</summary>
        public readonly SortedDictionary<string, UnityEngine.Vector2Int> PushPending =
            new SortedDictionary<string, UnityEngine.Vector2Int>(StringComparer.Ordinal);

        /// <summary>单拍各单位已用的被动位移预算（cm）。</summary>
        public readonly Dictionary<string, int> SeparationDisplacedCm =
            new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>分离系统空中标志缓存（按 SortedUnits 下标；复用数组避免每 tick 分配——
        /// 空/地分层：飞行×地面不参与分离）</summary>
        public bool[] SeparationAirborneScratch;

        // ==================== 攻击冷却（决策九十五，蓝图 §4.3——默认战技 3 秒/爆发 6 秒，技能资产可覆盖） ====================
        // 纪元制（到期 tick 记账，非逐 tick 递减——零每帧遍历、回放由命令流派生天然确定）：
        // Normal 型（战技+AI 普攻条目同享）→攻击 CD；Burst 型→爆发 CD；其余类型（延奏/契约/势力/
        // 变奏/移动/命座）无 CD。单位死亡不清条目（量=单位数上限，无泄漏面；unitId 不复用）。

        /// <summary>战技 CD 就绪 tick（=可再次施放的最早 tick；缺省 0=就绪）</summary>
        private readonly Dictionary<string, int> _attackCdReadyTick = new Dictionary<string, int>();

        /// <summary>爆发 CD 就绪 tick（同上；元能门槛仍走 costs 资源链=双 gate）</summary>
        private readonly Dictionary<string, int> _burstCdReadyTick = new Dictionary<string, int>();

        /// <summary>该技能类型对单位是否处于 CD 中（Normal→攻击 CD；Burst→爆发 CD；其余类型恒 false）</summary>
        public bool IsSkillOnCooldown(string unitId, GIC.Data.SkillType skillType)
        {
            if (skillType == GIC.Data.SkillType.Burst)
                return SkillCdRemainTicks(unitId, skillType) > 0;
            if (skillType == GIC.Data.SkillType.Normal)
                return SkillCdRemainTicks(unitId, skillType) > 0;
            return false;
        }

        /// <summary>技能 CD 剩余 tick（0=就绪；非法/无 CD 类型恒 0）</summary>
        public int SkillCdRemainTicks(string unitId, GIC.Data.SkillType skillType)
        {
            var table = skillType == GIC.Data.SkillType.Burst ? _burstCdReadyTick : _attackCdReadyTick;
            if (skillType != GIC.Data.SkillType.Burst && skillType != GIC.Data.SkillType.Normal) return 0;
            if (!table.TryGetValue(unitId, out int readyTick)) return 0;
            int remain = readyTick - CurrentTick;
            return remain > 0 ? remain : 0;
        }

        /// <summary>消耗技能 CD（门槛全过后调用——与资源扣减同拍；按技能资产写就绪 tick 纪元）</summary>
        public void ConsumeSkillCooldown(string unitId, GIC.Data.SkillType skillType, SkillConfig.SkillData skill)
        {
            if (skillType != GIC.Data.SkillType.Burst && skillType != GIC.Data.SkillType.Normal) return;
            int cdTicks = BattleMetrics.SkillCooldownTicks(skillType, CombatSystemsEnabled ? skill : null);
            var table = skillType == GIC.Data.SkillType.Burst ? _burstCdReadyTick : _attackCdReadyTick;
            table[unitId] = CurrentTick + cdTicks;
        }

        /// <summary>
        /// 获取某格上的全部单位（含尸体——尸体保留碰撞/体积，docs/05 §5.4）
        /// </summary>
        public List<Unit> GetUnitsAt(BattleCell cell)
        {
            var result = new List<Unit>();
            foreach (var kv in SortedUnits())
            {
                if (GetPosition(kv.Value).Equals(cell))
                    result.Add(kv.Value);
            }
            return result;
        }

        /// <summary>
        /// 某格现有单位体积之和（可排除指定单位）
        /// </summary>
        public int GetVolumeAt(BattleCell cell, Unit exclude = null)
        {
            int total = 0;
            foreach (var unit in GetUnitsAt(cell))
            {
                if (unit != exclude)
                    total += unit.Volume;
            }
            return total;
        }

        // ==================== 效应应用 ====================

        /// <summary>
        /// 应用伤害（HP 扣减，RangedInt 自动钳 0）
        /// </summary>
        public void ApplyDamage(Unit target, int amount)
        {
            var stats = target.GetUnitComponent<UnitStats>();
            if (stats == null) return;
            var hp = stats.GetStatStruct(StatType.HP);
            hp.Subtract(amount);
            stats.SetStatStruct(StatType.HP, hp);
        }

        /// <summary>
        /// 应用治疗
        /// </summary>
        public void ApplyHeal(Unit target, int amount)
        {
            var stats = target.GetUnitComponent<UnitStats>();
            if (stats == null) return;
            var hp = stats.GetStatStruct(StatType.HP);
            hp.Add(amount);
            stats.SetStatStruct(StatType.HP, hp);
        }

        /// <summary>元能按当前容量钳位；倒下角色和有元能上限的建筑也可获能。</summary>
        public void ApplyEnergy(Unit target, int delta)
        {
            if (target == null) return;
            var stats = target.GetUnitComponent<UnitStats>();
            if (stats == null) return;
            var energy = stats.GetStatStruct(StatType.Energy);
            if (delta > 0 && BattleHeuristics.IsBuilding(target) && energy.Max <= 0) return;

            energy.Add(delta);
            stats.SetStatStruct(StatType.Energy, energy);
        }

        /// <summary>理智应用：RangedInt Add 自动钳 -300~300（到上限自然停涨）；
        /// 玩法消费方随理智机制接线；配置→运行时→结算→命令→快照 全链打通</summary>
        public void ApplySanity(Unit target, int delta)
        {
            if (target == null || delta == 0) return;
            var stats = target.GetUnitComponent<UnitStats>();
            if (stats == null) return;
            var sanity = stats.GetStatStruct(StatType.Sanity);
            sanity.Add(delta);
            stats.SetStatStruct(StatType.Sanity, sanity);
        }

        /// <summary>元能是否够施放（门槛=技能消耗值而非上限——延奏类不满即可放）。
        /// 消耗声明单源=SkillData.costs（ResourceGate 消费；本判定为元能条目底层原语）</summary>
        public static bool HasEnoughEnergy(Unit unit, int energyCost)
        {
            if (energyCost <= 0) return true;
            var stats = unit?.GetUnitComponent<UnitStats>();
            return stats != null && stats.Energy >= energyCost;
        }

        /// <summary>
        /// 死亡判定并转尸体态（HP≤0 → Dead；属性/碰撞/体积/势力全保留，docs/05 §5.4）
        /// </summary>
        public List<Unit> ResolveDeaths(IEnumerable<Unit> candidates)
        {
            var dead = new List<Unit>();
            foreach (var unit in candidates)
            {
                if (IsDead(unit)) continue;
                var stats = unit.GetUnitComponent<UnitStats>();
                if (stats != null && stats.HP <= 0)
                {
                    unit.GetUnitComponent<UnitStatus>()?.SetStatus(StatusType.Dead, true);
                    Navigation.InvalidateBodies();
                    var identity = unit.GetUnitComponent<UnitIdentity>();
                    ClearUnitControl(unit, identity?.UnitID);
                    if (!unit.IsSoul && BattleHeuristics.IsCore(unit) && identity != null)
                        _pendingCoreLosses.Add(identity.OwnerPlayerID);
                    dead.Add(unit);
                }
            }
            return dead;
        }

        // ==================== Buff（B2） ====================

        /// <summary>
        /// 施加 Buff：**同具名 buff（Config 资产相同）已存在 → 合并**（叠层+时长累加，docs/06 燃烧
        /// 延长同构）；**异资产同族共存**（决策五十七「资产即身份」——安柏加攻+班尼特加攻可同时
        /// 存在，「不同名即可叠加」）；新施加 → 记入全局注册表（效果拍结算按注册序，
        /// docs/22 §2）→ OnApplied 生命周期回调
        /// </summary>
        public void ApplyBuff(Unit target, BaseBuff buff, Unit source = null)
        {
            if (target == null || buff == null) return;
            buff.source = source;
            buff.Sim = this; // 战场门面注入（效果拍效果需战场查询的 Buff 消费——如歌声之环半径枚举）

            // 身份键=Config 资产引用（决策五十七）；Config 双缺防御回落按类型（理论不可达——工厂全注入）
            var existing = buff.Config != null
                ? target.Buffs.Find(b => b.Config == buff.Config)
                : target.Buffs.Find(b => b.Type == buff.Type);
            if (existing != null)
            {
                existing.Merge(buff);
                return;
            }

            buff.ApplicationIndex = _buffSequence++;
            target.AddBuff(buff); // Unit.AddBuff 置 owner
            _activeBuffs.Add(buff);
            buff.OnApplied(); // 如冻结写入 UnitStatus（B4）
            if (SkillInputs.HasPending && !SkillExecutor.CanUseSkills(target)) CancelUnitSkillInput(target);
        }

        /// <summary>移除 Buff（到期/驱散）：OnRemoved 生命周期回调 + 同步清注册表</summary>
        public void RemoveBuff(Unit target, BaseBuff buff)
        {
            buff.OnRemoved(); // 如冻结解除 UnitStatus（幂等：重复移除无害）
            target?.RemoveBuff(buff);
            _activeBuffs.Remove(buff);
        }

        /// <summary>元素附着（效应应用阶段执行；覆盖=消耗被反应附着，docs/06）——层数默认 1</summary>
        public void AttachElement(Unit target, ElementType element)
        {
            AttachElement(target, element, 1);
        }

        /// <summary>元素附着（带层数——docs/06 §6.2 多层附着，决策七十四铺路；反应消耗后的
        /// 「多余层仍附着」经此落状态）</summary>
        public void AttachElement(Unit target, ElementType element, int layers)
        {
            target?.GetUnitComponent<UnitElement>()?.Dye(element, layers);
        }

        /// <summary>附着侧反应消耗（决策七十四：按层消耗——剩余层仍附着，等层=清附着零残留）</summary>
        public void ConsumeDyeLayers(Unit target, int consumedLayers)
        {
            var unitElement = target?.GetUnitComponent<UnitElement>();
            if (unitElement == null) return;
            if (unitElement.DyedElement == ElementType.Physical) return; // 无附着（防御）
            int left = unitElement.DyedLayers - consumedLayers;
            if (left > 0) unitElement.Dye(unitElement.DyedElement, left);
            else unitElement.ClearDye();
        }

        /// <summary>查冻结 Buff 实例（无=null——冻结层消耗/秒读取共用；冻结判重保证单实例）</summary>
        public FreezeBuff GetFreezeBuff(string unitId)
        {
            var unit = GetUnit(unitId);
            if (unit == null) return null;
            foreach (var buff in unit.Buffs)
                if (buff is FreezeBuff freeze) return freeze;
            return null;
        }

        /// <summary>清除附着（反应消耗的真实状态落点——决策二十五：反应 1:1 双方全消耗、等层
        /// 零残留；反应命中不再发 AttachElementEffect，清除由 ReactionEffect 应用分支执行）</summary>
        public void ClearDye(Unit target)
        {
            target?.GetUnitComponent<UnitElement>()?.ClearDye();
        }

        /// <summary>按注册序结算后的到期收集（RemainingSeconds≤0；永久 Buff（RemainingSeconds&lt;0）不计时
        /// 不收集——歌声之环/寒冰之棱类消失走 RemoveOnHolderDeath 倒下移除或碎裂即时移除
        /// （BattleSimState.RemoveBuff——寒冰之棱 TryShatter 直接注销）</summary>
        public List<BaseBuff> CollectExpiredBuffs()
        {
            var expired = new List<BaseBuff>();
            foreach (var buff in _activeBuffs)
                if (!buff.IsPermanent && buff.RemainingSeconds <= 0) expired.Add(buff);
            return expired;
        }

        // ==================== 即时行动队列 ====================

        public void EnqueueInstantAction(ActionData action)
        {
            _instantActionQueue.Add(action);
        }

        public ActionData DequeueInstantAction()
        {
            if (_instantActionQueue.Count == 0) return null;
            var action = _instantActionQueue[0];
            _instantActionQueue.RemoveAt(0);
            return action;
        }

        // ==================== 快照 ====================

        /// <summary>UnitState 单一构造出口（快照与 Summon 命令共用——
        /// 避免局部手写状态导致登场回合附着图标/元能/防御等客户端显示偏差，到下一回合快照才自愈）</summary>
        public UnitState BuildUnitState(string unitId, Unit unit)
        {
            var state = new UnitState();
            ReadUnitState(unitId, unit, state);
            return state;
        }

        /// <summary>将当前单位写入该 unitId 专用的读缓存；不改变单位，也不新建快照列表。</summary>
        internal void ReadUnitState(string unitId, Unit unit, UnitState state)
        {
            var identity = unit.GetUnitComponent<UnitIdentity>();
            var stats = unit.GetUnitComponent<UnitStats>();
            var element = unit.GetUnitComponent<UnitElement>();
            var status = unit.GetUnitComponent<UnitStatus>();

            state.unitName ??= identity?.UnitName.ToString() ?? "";
            state.unitId = unitId;
            state.playerId = identity?.OwnerPlayerID ?? "";
            state.team = (int)(identity?.Team ?? TeamType.A);
            state.position = GetPosition(unit);
            var posCm = GetPosCm(unit);
            state.hp = stats?.HP ?? 0;
            state.maxHp = stats?.GetStatStruct(StatType.HP).Max ?? 0;
            state.attack = stats?.Attack ?? 0;
            state.defense = stats?.Defense ?? 0;
            state.attackSpeed = stats?.AttackSpeed ?? 0;
            state.moveSpeed = stats?.MoveSpeed ?? 0;
            state.dyedElement = (int)(element?.DyedElement ?? ElementType.Physical);
            state.dyedLayers = element?.DyedLayers ?? 0; // 多层附着（决策七十四铺路——客户端暂不消费，Host 编译视图初值用）
            state.isCorpse = status != null && status.IsDead ? 1 : 0;
            state.isFrozen = status != null && status.IsFrozen ? 1 : 0;
            state.isSoul = unit.IsSoul ? 1 : 0; // 灵魂标记（决策九十一）：客户端建幽灵立牌+地脉视角专属显示
            state.dimension = (int)unit.Dimension; // 所在维度（决策九十一）：0=主世界，1=地脉；非主维度单位不入主世界交互域（快照消费方过滤）
            state.volume = unit.Volume;
            state.energy = stats?.Energy ?? 0;
            state.maxEnergy = stats?.GetStatStruct(StatType.Energy).Max ?? 0;
            state.sanity = stats?.Sanity ?? 0;
            // 受击圆柱直径：走单出口解析（显式配置优先；未配的眷属 1~2★ 回落 0.35，其余 0.5）
            // ——客户端盘径/命中预判读的是本快照值，故解析必须发生在 Host
            state.cylinderDiameter = BattleMetrics.CylinderDiameterOf(unit);
            state.constellation = unit.ConstellationLevel; // 命座（B8 批：展示/升命门控真源）
            state.tier = (int)BattleHeuristics.TierOf(unit); // 操控层级单源（TierOverrideStars 覆盖随此进快照——客户端门控同源）
            state.exploreVision = stats?.VisionRange ?? 0; // 与探查同源的视野终值，画面破雾进度不从快照推算。
            state.hasPositionCm = SweptMovementEnabled;
            state.posX = posCm.x;
            state.posZ = posCm.y;
            state.attackCdRemainTicks = SkillCdRemainTicks(unitId, GIC.Data.SkillType.Normal); // 攻击 CD 剩余（HUD CD 转圈 P4 接线）
            state.burstCdRemainTicks = SkillCdRemainTicks(unitId, GIC.Data.SkillType.Burst);
            state.isUnderConstruction = unit.IsUnderConstruction;
            state.constructionStartTick = unit.ConstructionStartTick;
            state.constructionFinishTick = unit.ConstructionFinishTick;
            state.constructionBaseHp = unit.ConstructionBaseHp;
            state.constructionStep = unit.ConstructionStep;
            state.commercialInitialized = unit.CommercialInitialized;
            state.productionGroupsRemaining = unit.ProductionGroupsRemaining;
            state.constellationChoices.Clear();
            state.constellationChoices.AddRange(unit.ConstellationChoices);
            state.buildingUpgradeIds.Clear();
            state.buildingUpgradeIds.AddRange(unit.BuildingUpgradeIds);
            var harvest = GetHarvestChannel(unitId);
            state.harvestActive = harvest != null ? 1 : 0;
            state.harvestNode = harvest?.nodeCell ?? default;
            state.harvestStartTick = harvest?.startTick ?? 0;
            state.harvestFinishTick = harvest?.finishTick ?? 0;
            // 装备态：武器+配件槽位表（含耐久）——客户端血条右侧图标行+瞄准域
            //「有空槽」预判的数据源；无 UnitEquipment 组件（异常）=空表
            var equipment = unit.GetUnitComponent<UnitEquipment>();
            state.weaponItem = (int)(equipment?.Weapon ?? default);
            state.weaponDurability = equipment?.WeaponDurability ?? 0;
            state.accessoryItems.Clear();
            state.accessoryDurability.Clear();
            if (equipment != null)
            {
                for (int i = 0; i < equipment.AccessorySlotCount; i++)
                {
                    var accessory = equipment.Accessories[i];
                    state.accessoryItems.Add(accessory.HasValue ? (int)accessory.Value : 0);
                    state.accessoryDurability.Add(equipment.GetAccessoryDurability(i));
                }
            }
            for (int i = 0; i < unit.Buffs.Count; i++)
            {
                if (i == state.buffs.Count) state.buffs.Add(new BuffState());
                var buff = unit.Buffs[i];
                var badge = state.buffs[i];
                badge.type = (int)buff.Type;
                badge.buffKey = buff.Config != null ? buff.Config.name : "";
                badge.level = buff.Level;
                badge.remainingTurns = buff.RemainingSeconds;
                badge.sourceUnitId = buff.AppliedSource?.GetUnitComponent<UnitIdentity>()?.UnitID ?? "";
                badge.sourceSkillId = buff.SourceSkillId;
            }
            if (state.buffs.Count > unit.Buffs.Count)
                state.buffs.RemoveRange(unit.Buffs.Count, state.buffs.Count - unit.Buffs.Count);
        }

        public BattleSnapshot TakeSnapshot(int turnNumber, bool includeDeck = true)
        {
            var snapshot = new BattleSnapshot { turnNumber = turnNumber };

            foreach (var kv in SortedUnits())
                snapshot.units.Add(BuildUnitState(kv.Key, kv.Value));

            // 跨维度单位（决策九十一）：灵魂随快照携带（客户端建幽灵立牌+地脉视角显示；注册序
            // 确定性=回放同构）。**快照消费方注意**：snapshot.units 自此含非主维度单位——主世界
            // 交互域（伤害/治疗/附着/AI 候选）一律加 isSoul==0 过滤（维度隔离的主动侧，
            // EffectCompiler/ProjectileResolver/SkillHitResolver/CompanionBrain 等已过滤）
            foreach (var kv in _crossDimensionUnits)
                snapshot.units.Add(BuildUnitState(kv.Key, kv.Value));

            foreach (var kv in SortedResources())
            {
                var res = kv.Value;
                var snapshotRes = new PlayerResourceState
                {
                    playerId = res.playerId,
                    mora = res.mora,
                    stamina = res.stamina,
                    handCardCount = res.handCardCount,
                    deckCardCount = res.deckCardCount,
                    characterCardReadyTick = res.characterCardReadyTick,
                    buildingProductionStateVersion = 1,
                    actionCardStateVersion = 1,
                };
                if (res.buildingProductions != null)
                    foreach (var line in res.buildingProductions)
                        snapshotRes.buildingProductions.Add(line.Clone());
                snapshotRes.buildingProductions.Sort((a, b) =>
                    string.CompareOrdinal(a.buildingUnitName, b.buildingUnitName));
                snapshotRes.producedHandStateVersion = 1;
                if (res.producedHand != null)
                    foreach (var entry in res.producedHand)
                        if (entry != null) snapshotRes.producedHand.Add(entry.Clone());
                if (DeckRotationEnabled && DeckFor(kv.Key) is BattleCardBelt belt)
                {
                    var deckState = belt.Capture();
                    snapshotRes.staminaSpentTowardActionCard = deckState.staminaSpentTowardActionCard;
                    if (deckState.firstDeployedUnits != null) snapshotRes.firstDeployedUnits.AddRange(deckState.firstDeployedUnits);
                    if (deckState.actionPolicies != null)
                        foreach (var policy in deckState.actionPolicies) snapshotRes.actionPolicies.Add(policy.Clone());
                    if (includeDeck) snapshotRes.deck = deckState;
                    snapshotRes.deckCardCount = belt.Cards.Count;
                    snapshotRes.handCardCount = belt.Dealt.Count;
                }
                else
                    foreach (var stock in res.buildingStocks) snapshotRes.buildingStocks.Add(stock.Clone());
                var hand = GetHand(kv.Key);
                if (hand != null)
                {
                    // 货币条目 count=资源池镜像（真源=池）；普通条目 count=局内真源。
                    // 循环牌库里货币卡是真实单卡（count=1），不能再拿资源池覆盖——否则快照/表现层
                    // 会把牌面数量画成摩拉余额。
                    foreach (var entry in hand)
                    {
                        var copy = entry.Clone(); // 来源、装备耐久与数量必须一起进入快照和 Replay header。
                        if (!DeckRotationEnabled && copy.IsCurrency)
                            copy.count = copy.AsItemName() == ItemName.Mora ? res.mora : res.stamina;
                        snapshotRes.handCards.Add(copy);
                    }
                }
                snapshot.resources.Add(snapshotRes);
            }

            // 资源点权威态（docs/47）：秒拍头整表覆盖自愈（客户端表现层对齐+AI 采集候选消费域）；
            // 注册序=BattleMapConfig 解析序（构造时复制保序）——回放确定性同构
            foreach (var node in SortedResourceNodes())
                snapshot.resourceNodes.Add(node.Clone());
            foreach (var discovery in SortedResourceDiscoveryTicks())
                snapshot.resourceDiscoveryTicks.Add(discovery.Clone());
            foreach (var cooldown in SortedQuickHarvestCooldowns())
                snapshot.quickHarvestCooldowns.Add(cooldown.Clone());

            return snapshot;
        }

        // ==================== 片内附着编译视图 ====================
        // 问题：反应预览只读片前快照附着，而消耗/覆盖在效应统一应用才落状态——同片多次命中
        // （安柏一箭双丘丘）后续命中仍见旧附着，造成一层水双蒸发（docs/06 §6.3 1比1消耗被打破）。
        // 视图=编译期工作副本：初值回落快照，反应消耗/新附着随编译序即时推进；BattleResolver
        // 片/即时段编译期以 Begin/End 包裹（命中编译全部走这两处）。真实状态仍由
        // AttachElementEffect 统一应用写入——视图只服务反应预判，不落任何持久状态。
        // 视图含两维（决策七十四）：①附着层数（多层 1:1 消耗/剩余层仍附着——值扩 (元素,层数)）；
        // ②冻结秒视图（冻结 Buff 第二冰源——同片多命中逐发消耗冻结秒，ArrowRain 4 发 vs
        // 2 秒冻结=发1融2→1/发2融1→0，防止一发吃穿全部）。

        /// <summary>片内附着编译视图（unitId → (附着元素, 层数)；null=未开启，读取回落快照）</summary>
        private Dictionary<string, (ElementType element, int layers)> _compileDyeView;

        // 与附着视图一样，显式记录本段已消耗或刷新后的剩余秒数。
        private Dictionary<string, int> _compileFreezeView;
        private ResourceGate.Reservations _compilePayments;
        internal ResourceGate.Reservations CompilePayments => _compilePayments;
        internal ResourceGate.Reservations ReserveCompilePayments()
            => CombatRevisionEnabled && _compileDyeView != null ? _compilePayments ??= new ResourceGate.Reservations() : null;

        /// <summary>开启编译视图（片/即时段编译期入口调用，紧跟 TakeSnapshot 之后）</summary>
        public void BeginCompileDyeView()
        {
            _compileDyeView = new Dictionary<string, (ElementType, int)>();
            _compileFreezeView = new Dictionary<string, int>();
        }

        /// <summary>关闭编译视图（片内全部命中编译完成后调用）</summary>
        public void EndCompileDyeView()
        {
            _compileDyeView = null;
            _compileFreezeView = null;
            _compilePayments = null;
        }

        /// <summary>编译期附着读取：视图优先，未命中回退片前快照态；无快照（秒拍结束段 tick）
        /// 回退**活态**（染色写入仍走效应统一应用，活态在该编译时点=段初真值）</summary>
        public ElementType GetCompileDye(string unitId, UnitState snapshotState)
        {
            if (_compileDyeView != null && _compileDyeView.TryGetValue(unitId, out var dye))
                return dye.element;
            if (snapshotState != null) return (ElementType)snapshotState.dyedElement;
            var unit = GetUnit(unitId);
            return unit != null
                ? (unit.GetUnitComponent<UnitElement>()?.DyedElement ?? ElementType.Physical)
                : ElementType.Physical;
        }

        /// <summary>编译期附着层数读取（决策七十四：与 GetCompileDye 同回退链——视图→快照→活态；
        /// 快照旧端/旧回放缺省 0 且元素非 Physical 时归一为 1〔docs/06 §6.2「大部分附着为1层」〕）</summary>
        public int GetCompileDyeLayers(string unitId, UnitState snapshotState)
        {
            if (_compileDyeView != null && _compileDyeView.TryGetValue(unitId, out var dye))
                return dye.layers;
            if (snapshotState != null)
                return NormalizeLayers((ElementType)snapshotState.dyedElement, snapshotState.dyedLayers);
            var unit = GetUnit(unitId);
            if (unit == null) return 0;
            var unitElement = unit.GetUnitComponent<UnitElement>();
            return unitElement == null ? 0
                : NormalizeLayers(unitElement.DyedElement, unitElement.DyedLayers);
        }

        private static int NormalizeLayers(ElementType element, int layers)
            => element == ElementType.Physical ? 0 : (layers <= 0 ? 1 : layers);

        /// <summary>编译期附着推进：反应消耗=Physical（等层零残留，docs/06 §6.3）；
        /// AttachElement 覆盖=来袭元素（带剩余层——多层消耗后「多余的元素仍然附着」）</summary>
        public void SetCompileDye(string unitId, ElementType element)
        {
            SetCompileDye(unitId, element, element == ElementType.Physical ? 0 : 1);
        }

        /// <summary>编译期附着推进（带层数）</summary>
        public void SetCompileDye(string unitId, ElementType element, int layers)
        {
            if (_compileDyeView != null)
                _compileDyeView[unitId] = (element, element == ElementType.Physical ? 0 : UnityEngine.Mathf.Max(1, layers));
        }

        // ==================== 冻结秒编译视图（决策七十四「冻结层=第二冰源」） ====================

        /// <summary>编译期冻结余量：先读本段变化，再读活态。</summary>
        public int GetCompileFreezeSeconds(string unitId)
        {
            if (_compileFreezeView != null && _compileFreezeView.TryGetValue(unitId, out var remaining))
                return remaining;
            return Math.Max(0, GetFreezeBuff(unitId)?.RemainingSeconds ?? 0);
        }

        /// <summary>编译期冻结秒消耗推进（同片后续命中见已扣减的冻结秒）</summary>
        public void ConsumeCompileFreeze(string unitId, int seconds)
        {
            if (_compileFreezeView == null || seconds <= 0) return;
            _compileFreezeView[unitId] = Math.Max(0, GetCompileFreezeSeconds(unitId) - seconds);
        }

        internal void RefreshCompileFreeze(string unitId, int duration)
        {
            if (CombatSystemsEnabled && _compileFreezeView != null && duration > 0)
                _compileFreezeView[unitId] = Math.Max(GetCompileFreezeSeconds(unitId), duration);
        }
    }
}
