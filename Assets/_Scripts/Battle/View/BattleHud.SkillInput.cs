using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Data;
using GIC.Framework;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private const double KeyboardSkillHoldSeconds = 0.2;
        private SkillButtonDef _keyboardSkillDef;
        private KeyAction _keyboardSkillAction;
        private string _keyboardSkillUnitId;
        private double _keyboardSkillAimAt;
        private bool? _keyboardSkillReleasedAfterHold;

        private bool KeyboardSkillInputAvailable => !CombatInputBlocked && !BrowseUiOpen
            && _inputManager?.IsRebinding != true && _camera != null && _board?.Map != null;

        private void BeginKeyboardSkillPress(KeyAction action)
        {
            if (Application.isMobilePlatform || !KeyboardSkillInputAvailable || _keyboardSkillDef != null
                || _dragAiming || _handDrag != null || (_state != HudState.UnitSelected && _aimDef?.IsMove != true)
                || !BattleSimState.CanAct(SelectedControllableUnit())) return;
            var type = action == KeyAction.BattleSkill ? SkillType.Normal : SkillType.Burst;
            var def = _skillButtons.Find(button => button.type == type);
            if (GetSelectedSkillData(def)?.skillType != type) return; // 不把图标的展示兜底当成该槽技能。

            ExitAiming(); // 可接管点地移动预览，但不打断 WASD 或已经捕获的摇杆移动。
            CancelSkillButtonPresses();
            _keyboardSkillDef = def;
            _keyboardSkillAction = action;
            _keyboardSkillUnitId = _selectedUnitId;
            _keyboardSkillAimAt = Time.unscaledTimeAsDouble + KeyboardSkillHoldSeconds;
        }

        private void OnInputActionEnded(KeyAction action, bool released)
        {
            if (_keyboardSkillDef == null || _keyboardSkillAction != action) return;
            if (!released) CancelKeyboardSkillPress();
            // 当帧先让 UI、角色切换与战斗状态更新，再确认这次松手。
            else _keyboardSkillReleasedAfterHold = Time.unscaledTimeAsDouble >= _keyboardSkillAimAt;
        }

        internal bool CancelKeyboardSkillPress()
        {
            if (_keyboardSkillDef == null) return false;
            ExitAiming();
            return true;
        }

        private void ClearKeyboardSkillPress()
        {
            _keyboardSkillDef = null;
            _keyboardSkillUnitId = null;
            _keyboardSkillReleasedAfterHold = null;
        }

        private void UpdateKeyboardSkillInput()
        {
            var def = _keyboardSkillDef;
            if (def == null) return;
            var unit = SelectedControllableUnit();
            var skill = GetSelectedSkillData(def);
            if (!KeyboardSkillInputAvailable || _keyboardSkillUnitId != _selectedUnitId
                || !BattleSimState.CanAct(unit) || skill?.skillType != def.type)
            {
                ExitAiming();
                return;
            }

            if (_keyboardSkillReleasedAfterHold == false)
            {
                ClearKeyboardSkillPress();
                TryQuickCastSkill(def);
                return;
            }
            if (!_keyboardSkillReleasedAfterHold.HasValue && Time.unscaledTimeAsDouble < _keyboardSkillAimAt) return;

            var snapshot = _session.Player.LiveUnitSnapshot;
            var caster = snapshot?.units.FirstOrDefault(u => u.unitId == _selectedUnitId);
            if (caster == null) { ExitAiming(); return; }
            if (_state != HudState.Aiming) EnterAiming(def, keyboard: true);

            // 按住与松手走同一套拾取，向量在预览/提交时都从施法者当前的位置计算。
            bool valid = TryPickKeyboardSkillAim(skill, caster, snapshot, Input.mousePosition,
                out var cell, out var point, out var targetId);
            if (_keyboardSkillReleasedAfterHold == true)
            {
                if (valid && TrySubmitSkillAim(def, _session.Sim.BuildUnitState(_selectedUnitId, unit),
                    cell, point, targetId, useDrag: false)) return;
                ExitAiming();
                if (!valid && skill.IsUnitTargeted()) SetTip("Battle_TipNoSkillTarget");
                return;
            }

            if (IsFreeAngleAim())
            {
                _hoverAimCm = valid ? point : (Vector2Int?)null;
                UpdateAimPreviewFx();
                return;
            }
            if (_pendingTargetUnitId != targetId)
            {
                _pendingTargetUnitId = targetId;
                RefreshOutlines();
            }
            // 单位锁定与自施放只高亮当前目标格，不在移动后残留旧的候选格。
            BattleCell? hoverCell = valid ? cell : null;
            if (Nullable.Equals(_hoverAimCell, hoverCell)) return;
            _hoverAimCell = hoverCell;
            _aimCells.Clear();
            _aimRecommendedCells.Clear();
            if (valid)
            {
                _aimCells.Add(cell);
                _aimRecommendedCells.Add(cell);
            }
            ShowAimHighlights();
            if (valid) RefreshCellVisual(cell);
        }

        private bool TryPickKeyboardSkillAim(SkillConfig.SkillData skill, UnitState caster, BattleSnapshot snapshot,
            Vector2 screen, out BattleCell cell, out Vector2Int point, out string targetId)
        {
            var origin = AimOriginCm(caster);
            cell = BattleCell.FromCm(origin.x, origin.y);
            point = origin;
            targetId = null;
            if (skill.IsSelfCast()) return true;
            if (!skill.IsUnitTargeted())
            {
                if (!TryPickBoardCm(screen, out point, out bool onBoard) || point == origin) return false;
                // 板外光标仍可给出方向；轨迹由已有射程与地图边界规则裁切。
                if (onBoard) cell = BattleCell.FromCm(point.x, point.y);
                return true;
            }

            var sim = _session.Sim;
            var precise = PickPaperdollUnit(screen, snapshot);
            UnitState target = null;
            if (precise != null)
            {
                var live = sim.GetUnit(precise.unitId);
                if (live != null) target = sim.BuildUnitState(precise.unitId, live);
                if (!IsSkillAimTarget(skill, caster, target)) return false;
            }
            else if (TryPickBoardCm(screen, out var ground, out bool tileOnBoard) && tileOnBoard)
            {
                var tile = BattleCell.FromCm(ground.x, ground.y);
                foreach (var pair in sim.SortedUnits())
                {
                    if (!sim.GetPosition(pair.Value).Equals(tile)) continue;
                    var candidate = sim.BuildUnitState(pair.Key, pair.Value);
                    if (!IsSkillAimTarget(skill, caster, candidate)) continue;
                    target = candidate;
                    break;
                }
            }

            if (target == null) return false;
            cell = target.position;
            point = new Vector2Int(target.PosXCm(), target.PosZCm());
            targetId = target.unitId;
            return true;
        }

        private void SubmitCharacterSwitch(string unitId, bool repeatSelection = false)
        {
            var sim = _session?.Sim;
            if (CombatInputBlocked || !CharacterSwitchSystem.CanSwitchTo(sim, _myPlayerId, unitId)) return;
            _session.SubmitAction(new ActionData
            {
                playerId = _myPlayerId, actionType = ActionType.SwitchCharacter,
                targetUnitId = unitId, repeatSelection = repeatSelection,
            });
        }

        private void CancelSkillButtonPresses()
        {
            foreach (var def in _skillButtons) def.gesture?.CancelPress();
        }

        private void OnSkillButtonLongPressed(SkillButtonDef def)
        {
            if (def == null || CombatInputBlocked || _keyboardSkillDef != null || _dragAiming
                || (BrowseUiOpen && !PopupOpen) || _deployAimUnit != 0 || _itemUseAimItem != 0
                || _equipAimItem != 0 || string.IsNullOrEmpty(_selectedUnitId)) return;
            if (_state == HudState.Aiming) ExitAiming();
            ShowSkillPopup(def);
        }

        private bool IsSkillAimTarget(SkillConfig.SkillData data, UnitState caster, UnitState target)
            => data.AllowsUnitTarget((TeamType)caster.team, target) && FogVisible(target)
                && AimMap.GetTerrainAtCm(target.PosXCm(), target.PosZCm()) != TileType.None;

        private void TryQuickCastSkill(SkillButtonDef def)
        {
            var data = GetSelectedSkillData(def);
            var sim = _session.Sim;
            var unit = sim?.GetUnit(_selectedUnitId);
            if (data == null || unit == null || _board?.Map == null) return;

            ReturnToMainWorldForAim();
            var caster = sim.BuildUnitState(_selectedUnitId, unit);
            var point = new Vector2Int(caster.PosXCm(), caster.PosZCm());
            var cell = caster.position;
            UnitState target = null;
            if (data.IsUnitTargeted())
            {
                target = SkillQuickTarget.Choose(caster, QuickAimUnits(sim).Where(u => IsSkillAimTarget(data, caster, u)),
                    woundedFirst: data.skillType != SkillType.Contract);
                if (target == null)
                {
                    SetTip("Battle_TipNoSkillTarget");
                    return;
                }
            }
            else if (IsLineSkill(def))
            {
                int range = EffectCompiler.DirectionRangeCmOf(data.timeline);
                target = SkillQuickTarget.Choose(caster, QuickAimUnits(sim).Where(u => u.team != caster.team
                    && u.isCorpse == 0 && FogVisible(u)), woundedFirst: false, rangeCm: range);
                if (target == null) point += new Vector2Int(FacingLeft(caster.unitId) ? -range : range, 0);
            }
            else if (!data.IsSelfCast()) return;

            if (target != null)
            {
                point = new Vector2Int(target.PosXCm(), target.PosZCm());
                cell = target.position;
            }
            TrySubmitSkillAim(def, caster, cell, point, data.IsUnitTargeted() ? target?.unitId : null, useDrag: false);
        }

        private static IEnumerable<UnitState> QuickAimUnits(BattleSimState sim)
        {
            foreach (var pair in sim.SortedUnits())
                if (pair.Value != null && !pair.Value.IsSoul && pair.Value.Dimension == BattleDimension.MainWorld)
                    yield return sim.BuildUnitState(pair.Key, pair.Value);
        }

        private bool FacingLeft(string unitId)
            => _session.Player.Views.TryGetValue(unitId, out var view) && view != null && view.FaceLeft;

        private bool CanSubmitSelection(UnitState caster)
        {
            var toast = GetSelectionBlockToastKey(caster);
            if (toast == null) return true;
            ShowBattleToast(toast);
            return false;
        }

        /// <summary>点按、拖动与键盘瞄准共用正式提交，保留资源、冷却、操控权和预输入门槛。</summary>
        private bool TrySubmitSkillAim(SkillButtonDef def, UnitState caster, BattleCell cell,
            Vector2Int point, string targetUnitId, bool useDrag)
        {
            if (!CanSubmitSelection(caster)) return false;
            int slot = GetSelectedSkillIndex(def.type);
            if (slot < 0) return false;
            var aim = AimInputVector(AimOriginCm(caster), point, useDrag);
            var direction = aim == Vector2Int.zero ? (FacingLeft(caster.unitId) ? Direction2D.Left : Direction2D.Right)
                : SnapToCardinal(aim.x, aim.y);
            var action = new ActionData
            {
                playerId = _myPlayerId, unitId = caster.unitId, actionType = ActionType.Skill,
                skillIndex = slot, targetCell = cell, targetUnitId = targetUnitId ?? "",
                aimX = aim.x, aimZ = aim.y, direction = direction,
            };
            if (!SubmitSkillConfirmation(action)) return false;
            EndSkillVideoWarmup(true);
            if (_state == HudState.Aiming) ExitAiming();
            else ClosePopup();
            SetTip("Battle_TipSubmitted");
            return true;
        }
    }

    /// <summary>自动锁定只接收已过滤的合法候选；友方优先伤者，敌方优先近者，同分按稳定 ID。</summary>
    internal static class SkillQuickTarget
    {
        internal static UnitState Choose(UnitState caster, IEnumerable<UnitState> candidates,
            bool woundedFirst, int rangeCm = -1)
        {
            UnitState best = null;
            long bestDistance = long.MaxValue;
            foreach (var candidate in candidates)
            {
                if (candidate == null) continue;
                long x = (long)candidate.PosXCm() - caster.PosXCm();
                long z = (long)candidate.PosZCm() - caster.PosZCm();
                long distance = x * x + z * z;
                if (rangeCm >= 0 && distance > (long)rangeCm * rangeCm) continue;
                int health = best != null && woundedFirst
                    ? ((long)candidate.hp * Math.Max(1, best.maxHp)).CompareTo((long)best.hp * Math.Max(1, candidate.maxHp)) : 0;
                if (best != null && (health > 0 || (health == 0 && (distance > bestDistance
                    || (distance == bestDistance && string.CompareOrdinal(candidate.unitId, best.unitId) >= 0))))) continue;
                best = candidate;
                bestDistance = distance;
            }
            return best;
        }
    }
}
