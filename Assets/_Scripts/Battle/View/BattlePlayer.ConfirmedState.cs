using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private BattleSimState Simulation => _tickSkillFlow?.Simulation;
        private bool _worldReady;
        private bool _unitStateDirty = true;
        private int _readRevision;
        private readonly BattleSnapshot _liveUnits = new BattleSnapshot();
        private readonly Dictionary<string, UnitState> _liveUnitById = new Dictionary<string, UnitState>();
        private readonly List<string> _missingUnitIds = new List<string>();
        private readonly List<UnitView> _missingViews = new List<UnitView>();
        private readonly HashSet<UnitView> _retiringViews = new HashSet<UnitView>();
        private readonly Dictionary<BattleCell, Vector3> _terrainSources = new Dictionary<BattleCell, Vector3>();
        private readonly Dictionary<string, BattleCommand> _latestSkillPoses = new Dictionary<string, BattleCommand>();

        // 只借用快照的数据形状供选择/瞄准复用。条目按 unitId 复用，不能当成历史快照保存或修改。
        internal BattleSnapshot LiveUnitSnapshot
        {
            get
            {
                var sim = Simulation;
                if (sim == null) return null;
                int revision = _tickSkillFlow.ConfirmedRevision;
                if (!_unitStateDirty && _readRevision == revision) return _liveUnits;

                _readRevision = revision;
                _unitStateDirty = false;
                _liveUnits.turnNumber = _tickSkillFlow.CurrentSecond;
                _liveUnits.units.Clear();
                foreach (var pair in sim.SortedUnits()) ReadUnit(pair.Key, pair.Value);
                foreach (var pair in sim.CrossDimensionUnits) ReadUnit(pair.Key, pair.Value);
                if (_liveUnitById.Count != _liveUnits.units.Count)
                {
                    _missingUnitIds.Clear();
                    foreach (var id in _liveUnitById.Keys)
                        if (sim.GetUnit(id) == null) _missingUnitIds.Add(id);
                    foreach (var id in _missingUnitIds) _liveUnitById.Remove(id);
                    UnitRosterRevision++;
                }
                return _liveUnits;

                void ReadUnit(string id, Unit unit)
                {
                    if (unit == null) return;
                    if (!_liveUnitById.TryGetValue(id, out var state))
                    {
                        _liveUnitById.Add(id, state = new UnitState());
                        UnitRosterRevision++;
                    }
                    int corpse = state.isCorpse, constellation = state.constellation, tier = state.tier;
                    bool constructing = state.isUnderConstruction;
                    sim.ReadUnitState(id, unit, state);
                    if (corpse != state.isCorpse || constellation != state.constellation || tier != state.tier
                        || constructing != state.isUnderConstruction)
                        UnitRosterRevision++;
                    _liveUnits.units.Add(state);
                }
            }
        }

        internal int UnitRosterRevision { get; private set; }

        internal UnitState FindLiveUnit(string id)
            => id != null && LiveUnitSnapshot != null && _liveUnitById.TryGetValue(id, out var state) ? state : null;

        /// <summary>命令到达已晚于模拟结算。只登记演出线索，不从命令读取持久状态。</summary>
        internal void ObserveConfirmedSegment(Segment segment)
        {
            _unitStateDirty = true; // 一拍内可有多段；后续段不能沿用前一段的读缓存。
            var sim = Simulation;
            if (sim == null) return;
            foreach (var command in segment.commands)
            {
                switch (command.type)
                {
                    case BattleCommandType.Summon:
                        var id = command.summonUnit?.unitId;
                        var unit = sim.GetUnit(id);
                        if (!_worldReady || unit == null || _views.ContainsKey(id)) break;
                        CreateView(sim.BuildUnitState(id, unit), fromSnapshot: false);
                        PlayBuildingSource(command.buildingSourceId, summon: true);
                        _voiceDirector?.Request(id, BattleVoiceKind.Deploy);
                        break;
                    case BattleCommandType.Death when command.metadata == 1:
                        if (sim.GetUnit(command.actorUnitId) == null
                            && _views.TryGetValue(command.actorUnitId, out var retiring) && retiring != null)
                            _retiringViews.Add(retiring); // 退场仍与本段受击反馈错峰。
                        break;
                    case BattleCommandType.TerrainChange:
                        // 保留冻融扩散起点；最终地形由 Board 读取本端模拟，不读这里的 tile 载荷。
                        if (command.actorUnitId != null && _views.TryGetValue(command.actorUnitId, out var source) && source != null)
                            _terrainSources[command.cell] = source.FormationAnchor;
                        else
                            _terrainSources.Remove(command.cell);
                        break;
                    case BattleCommandType.SkillCast when !string.IsNullOrEmpty(command.actorUnitId)
                        && command.actorUnitId != command.targetUnitId:
                        if (!BattleSimState.CanAct(sim.GetUnit(command.actorUnitId))) break;
                        var skill = LoadSkillData(command.value);
                        if (skill?.skillType == SkillType.Move)
                        {
                            if (_views.TryGetValue(command.actorUnitId, out var mover) && mover != null)
                                RegisterMoveVideo(mover, skill, command.castRate > 0 ? command.castRate / 1000f : 1f);
                        }
                        else _latestSkillPoses[command.actorUnitId] = command;
                        break;
                }
            }
        }

        private bool IsCurrentSkillPose(BattleCommand command)
            => command.actorUnitId != null && _latestSkillPoses.TryGetValue(command.actorUnitId, out var current)
                && ReferenceEquals(current, command) && BattleSimState.CanAct(Simulation?.GetUnit(command.actorUnitId));

        internal void RefreshConfirmedPresentation()
        {
            var sim = Simulation;
            var units = LiveUnitSnapshot;
            if (units == null) return;
            if (_worldReady)
            {
                _board.SyncTerrain(sim.Map, _terrainSources);
                _board.SyncResourceNodes(sim.ResourceNodes, _fog);
                _terrainSources.Clear();
            }

            float tick = _tickSkillFlow.Phase == BattlePhase.Selecting
                ? _tickSkillFlow.PresentationTick + 1f : CurrentTick;
            foreach (var state in units.units)
            {
                if (!_views.TryGetValue(state.unitId, out var view) || view == null)
                {
                    if (_worldReady)
                    {
                        _views.Remove(state.unitId);
                        CreateView(state, fromSnapshot: false);
                    }
                    continue;
                }
                view.SetCorpseVisual(state.isCorpse != 0);
                view.SetHp(state.hp, state.maxHp, animateChange: true);
                view.SetEnergy(state.energy, state.maxEnergy);
                view.SetSanity(state.sanity);
                view.SetFrozenVisual(state.isFrozen != 0);
                view.SetAttachedElement((ElementType)state.dyedElement);
                view.SetBuffs(state.buffs);
                view.SetEquipment(state.weaponItem, state.weaponDurability, state.accessoryItems, state.accessoryDurability);
                view.SetConstellation(state.constellation, view.IsFamiliar);
                if (!view.IsBuilding) continue;
                view.SetConstructionState(state, CurrentTick, fromSnapshot: true);
                view.SyncBuildingUpgrades(state.buildingUpgradeIds);
                view.SetNightEmission(_daylight.Lamps);
                view.AdvanceBuildingVisual(tick, Time.deltaTime);
            }
            _missingViews.Clear();
            if (_views.Count != 0)
            {
                foreach (var pair in _views)
                {
                    if (_liveUnitById.ContainsKey(pair.Key) || pair.Value == null) continue;
                    pair.Value.SetHp(0, pair.Value.MaxHp, animateChange: false);
                    pair.Value.SetEnergy(0, pair.Value.EnergyMax);
                    pair.Value.SetMoveAnimation(false);
                    if (_worldReady && _retiringViews.Add(pair.Value)) _missingViews.Add(pair.Value);
                }
            }
            foreach (var view in _missingViews) StartCoroutine(PlayDissolveCoroutine(view, 0f));
        }

        private void ClearConfirmedPresentation()
        {
            _worldReady = false;
            _unitStateDirty = true;
            _liveUnitById.Clear();
            _liveUnits.units.Clear();
            _retiringViews.Clear();
            _latestSkillPoses.Clear();
            _terrainSources.Clear();
            UnitRosterRevision++;
        }
    }
}
