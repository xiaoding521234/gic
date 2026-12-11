using GIC.Data;
using GIC.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine.UI;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        [SerializeField, Min(16f), Tooltip("移动摇杆起拖热区的半径（画布单位），不改变按钮或摇杆的大小")]
        private float _moveStickActivationRadius = 240f;
        [SerializeField, Min(16f)] private float _moveStickRadius = 128f;
        [SerializeField, Range(0f, 0.9f)] private float _moveStickDeadZone = 0.22f;

        private BattleDragCapture _movePointer, _aimPointer;
        private Vector2 _movePress, _moveCenter;
        private Vector2Int _moveStickDirection, _sentMoveDirection;
        private string _directMoveUnitId;
        private bool _moveKeysNeedRelease;
        private GameObject _moveWheel;
        private RectTransform _moveKnob;
        private Vector2 _aimPointerScreen, _dragPressLocal;
        private int _dragPreviewRevision = -1;
        private bool _applicationPaused;
        private bool _skillConfirmationSent;

        private bool _dragAiming => _aimPointer.PointerId.HasValue;
        private bool CombatInputBlocked => !isActiveAndEnabled || _applicationPaused || !Application.isFocused || InputLocks.IsLocked
            || _layoutEditing || !PlayerCanParticipate || ConstellationOpen || TextEntryFocused();
        private int? BufferedSkillSlot => _skillConfirmationSent
            ? _session?.Sim?.SkillInputs.SlotFor(_myPlayerId, _selectedUnitId) : null;

        private bool SubmitSkillConfirmation(ActionData action)
        {
            var sim = _session?.Sim;
            if (sim == null || CombatInputBlocked) return false;
            var caster = sim.GetUnit(action.unitId);
            action.isPlayerDirectControl = BattleHeuristics.TierOf(caster) == UnitTier.Companion;
            switch (SkillExecutor.CheckReadiness(sim, action, caster, out _, out _))
            {
                case SkillExecutor.Readiness.MissingResources:
                    ShowBattleToast("Battle_NotEnoughResources");
                    return false;
                case SkillExecutor.Readiness.Cooldown:
                    ShowBattleToast("Battle_SkillOnCooldown");
                    return false;
                case SkillExecutor.Readiness.Unavailable:
                    return false;
            }

            action.bufferSkill = sim.SkillBufferEnabled;
            if (!_session.SubmitAction(action)) return false;
            _skillConfirmationSent = action.bufferSkill;
            return true;
        }

        private void CancelBufferedSkill()
        {
            // 联机确认可能还在路上；不能只看本端已经演算出来的待放标记。
            if (!_skillConfirmationSent) return;
            _skillConfirmationSent = false;
            if (_session?.Phase == BattlePhase.Selecting)
                _session.SubmitAction(new ActionData { playerId = _myPlayerId, actionType = ActionType.CancelSkillBuffer });
        }

        private void RefreshBufferedSkillFeedback()
        {
            int? slot = BufferedSkillSlot;
            SkillType? type = slot.HasValue
                ? _session.Sim.GetUnit(_selectedUnitId)?.Skills[slot.Value]?.RawData?.skillType : null;
            foreach (var def in _skillButtons)
            {
                bool show = def.type == type;
                if (show && def.bufferedMark == null)
                {
                    var mark = new GameObject("BufferedSkillMark", typeof(Image));
                    var rect = (RectTransform)mark.transform;
                    rect.SetParent(def.rect, false);
                    rect.anchorMin = rect.anchorMax = new Vector2(0.82f, 0.82f);
                    rect.sizeDelta = new Vector2(20f, 20f);
                    rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    def.bufferedMark = mark.GetComponent<Image>();
                    def.bufferedMark.color = Palette.高亮金;
                    def.bufferedMark.raycastTarget = false;
                }
                if (def.bufferedMark != null && def.bufferedMark.gameObject.activeSelf != show)
                    def.bufferedMark.gameObject.SetActive(show);
            }
            bool showCancel = _layoutEditing || _state == HudState.Aiming || slot.HasValue;
            if (_cancelButton != null && _cancelButton.gameObject.activeSelf != showCancel)
                SetLayoutWidgetActive("cancel", showCancel);
        }

        private static bool TextEntryFocused()
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            return selected != null && (selected.GetComponent<TMP_InputField>()?.isFocused == true
                || selected.GetComponent<InputField>()?.isFocused == true);
        }

        private Unit SelectedControllableUnit()
        {
            var unit = _session?.Sim?.GetUnit(_selectedUnitId);
            return DirectMovementSystem.CanControl(unit, _myPlayerId) ? unit : null;
        }

        private void ResolveMoveStickHitArea()
        {
            var def = _moveDef;
            if (def?.rect == null) return;
            var area = MoveStickHitArea.Create(CanvasRect, def.rect, _moveStickActivationRadius, CanBeginMoveDrag);
            area.DragBegan += e => OnSkillButtonDragBegin(def, e);
            area.DragMoved += e => OnSkillButtonDrag(def, e);
            area.DragEnded += e => OnSkillButtonDragEnd(def, e);
        }

        private bool CanBeginMoveDrag() => _moveDef?.rect != null && _moveDef.rect.gameObject.activeInHierarchy
            && !CombatInputBlocked && !BrowseUiOpen && _keyboardSkillDef == null && _deployAimUnit == 0
            && (_moveDef.button == null || _moveDef.button.IsInteractable()) && SelectedControllableUnit() != null;

        private void BeginMoveDrag(PointerEventData pointer)
        {
            if (!CanBeginMoveDrag() || CanvasRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, pointer.pressPosition, null, out var press)
                || !_movePointer.TryCapture(pointer.pointerId, _aimPointer)) return;

            _movePress = press;
            ReturnToMainWorldForAim();
            if (_aimDef?.IsMove == true) ExitAiming(); // Only retire the click-to-move preview, never a skill drag.
            ShowMoveWheel();
            UpdateMoveDrag(pointer.position);
            UpdateDirectMovement();
        }

        private void UpdateMoveDrag(Vector2 screen)
        {
            if (CanvasRect == null
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, null, out var pos)) return;
            var offset = pos - _movePress;
            var dir = offset.normalized;
            float radius = Mathf.Max(16f, _moveStickRadius);
            var direction = offset.magnitude > radius * _moveStickDeadZone
                ? new Vector2Int(Mathf.RoundToInt(dir.x * 1000), Mathf.RoundToInt(dir.y * 1000)) : Vector2Int.zero;
            // Avoid network traffic for sub-5-degree finger jitter; neutral is always sent immediately.
            if (direction == Vector2Int.zero || _moveStickDirection == Vector2Int.zero
                || direction.x * _moveStickDirection.x + direction.y * _moveStickDirection.y < 996_000)
                _moveStickDirection = direction;
            if (_moveKnob != null) _moveKnob.anchoredPosition = _moveCenter + Vector2.ClampMagnitude(offset, radius);
        }

        private void ShowMoveWheel()
        {
            if (CanvasRect == null || _moveDef?.rect == null) return;
            float radius = Mathf.Max(16f, _moveStickRadius);
            if (_moveWheel == null)
            {
                var prefab = Resources.Load<GameObject>("Prefabs/Battle/DragAimWheel");
                if (prefab == null) return;
                _moveWheel = Instantiate(prefab, CanvasRect, false);
                _moveWheel.name = "MoveJoystick";
                _moveWheel.transform.SetAsLastSibling();
            }
            // Reuse the HUD's wheel art, but never move the actual button or participate in raycasts.
            var root = (RectTransform)_moveWheel.transform;
            var fill = BindWheelDisc(root, "BigFill", radius * (1f - 大盘填充内缩比例),
                new Color(Palette.按钮底盘.r, Palette.按钮底盘.g, Palette.按钮底盘.b, 0.45f));
            var ring = BindWheelDisc(root, "BigRing", radius, Palette.高亮金);
            _moveKnob = BindWheelDisc(root, "SmallDisc", 32f * 实心盘贴图补偿, Palette.瞄准已选色);
            var key = _moveDef.rect;
            _moveCenter = CanvasRect.InverseTransformPoint(key.TransformPoint(key.rect.center));
            var rect = CanvasRect.rect;
            float inset = radius + 32f;
            _moveCenter.x = rect.width > inset * 2 ? Mathf.Clamp(_moveCenter.x, rect.xMin + inset, rect.xMax - inset) : rect.center.x;
            _moveCenter.y = rect.height > inset * 2 ? Mathf.Clamp(_moveCenter.y, rect.yMin + inset, rect.yMax - inset) : rect.center.y;
            if (fill != null) fill.anchoredPosition = _moveCenter;
            if (ring != null) ring.anchoredPosition = _moveCenter;
            _moveWheel.SetActive(true);
        }

        private void EndMoveDrag()
        {
            _movePointer.Clear();
            _moveStickDirection = Vector2Int.zero;
            if (_moveWheel != null) _moveWheel.SetActive(false);
        }

        private void UpdateDirectMovement()
        {
            if (CombatInputBlocked || BrowseUiOpen
                || _session.Player?.CurrentDimension != BattleDimension.MainWorld)
            {
                SuspendMovement(releaseControl: false);
                return;
            }

            if (SelectedControllableUnit() == null)
            {
                SuspendMovement(releaseControl: true);
                return;
            }
            bool w = Input.GetKey(KeyCode.W), a = Input.GetKey(KeyCode.A);
            bool s = Input.GetKey(KeyCode.S), d = Input.GetKey(KeyCode.D);
            if (!(w || a || s || d)) _moveKeysNeedRelease = false;
            var keyboard = _moveKeysNeedRelease ? Vector2Int.zero
                : new Vector2Int((d ? 1000 : 0) - (a ? 1000 : 0), (w ? 1000 : 0) - (s ? 1000 : 0));
            var desired = _movePointer.PointerId.HasValue ? _moveStickDirection : keyboard;
            if (desired != Vector2Int.zero) SendMoveIntent(_selectedUnitId, desired);
            else if (_directMoveUnitId != null && _sentMoveDirection != Vector2Int.zero)
                SendMoveIntent(_directMoveUnitId, Vector2Int.zero);
        }

        private void SendMoveIntent(string unitId, Vector2Int direction)
        {
            if (_directMoveUnitId == unitId && _sentMoveDirection == direction) return;
            if (!SubmitMoveIntent(unitId, direction, releaseControl: false)) return;
            _directMoveUnitId = unitId;
            _sentMoveDirection = direction;
        }

        private bool SubmitMoveIntent(string unitId, Vector2Int direction, bool releaseControl)
            => _session?.Phase == BattlePhase.Selecting && _session.SubmitAction(new ActionData
            {
                playerId = _myPlayerId,
                unitId = unitId,
                actionType = ActionType.Move,
                moveContinuous = true,
                releaseMoveControl = releaseControl,
                aimX = direction.x,
                aimZ = direction.y,
            });

        private void SuspendMovement(bool releaseControl)
        {
            EndMoveDrag();
            _moveKeysNeedRelease = true;
            if (_directMoveUnitId == null) return;
            if (releaseControl)
            {
                SubmitMoveIntent(_directMoveUnitId, Vector2Int.zero, releaseControl: true);
                _directMoveUnitId = null;
                _sentMoveDirection = Vector2Int.zero;
            }
            else if (_sentMoveDirection != Vector2Int.zero)
                SendMoveIntent(_directMoveUnitId, Vector2Int.zero);
        }

        private void UpdateCombatInput()
        {
            bool blocked = CombatInputBlocked;
            if (blocked || (BrowseUiOpen && !PopupOpen)) CancelBufferedSkill();
            if (_movePointer.PointerId is int move && PointerLost(move)) EndMoveDrag();
            if (_dragAiming && (blocked || BrowseUiOpen || PointerLost(_aimPointer.PointerId.Value)
                || (_session?.Sim is BattleSimState sim && !BattleSimState.CanAct(sim.GetUnit(_selectedUnitId)))))
                ExitAiming();
            UpdateDirectMovement();
            if (_dragAiming && _session?.Flow != null && _dragPreviewRevision != _session.Flow.ConfirmedRevision)
                UpdateDragAimPreview(_aimPointerScreen);
        }

        private static bool PointerLost(int pointerId)
        {
            // Let uGUI deliver the ordinary up event regardless of its Update ordering relative to the HUD.
            if (pointerId < 0) return !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0);
            for (int i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.fingerId == pointerId) return touch.phase == TouchPhase.Canceled;
            }
            return true;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) { SetAlchemyMode(false); InterruptCombatInput(releaseControl: false); }
        }

        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            if (paused) { SetAlchemyMode(false); InterruptCombatInput(releaseControl: false); }
        }

        private void OnDisable()
        {
            CloseDeckBackpack();
            SetAlchemyMode(false);
            InterruptCombatInput(releaseControl: true);
            if (_constellationSelection != null) ExitAiming();
            HideConstellationOptions(immediate: true);
            StopHandReturn();
            if (_camera != null) _camera.SetFramingTarget(null);
        }

        private void InterruptCombatInput(bool releaseControl)
        {
            CancelSkillButtonPresses();
            CancelBufferedSkill();
            CancelHandCardDrag();
            SuspendMovement(releaseControl);
            if (_keyboardSkillDef != null || _dragAiming || _aimDef?.IsMove == false) ExitAiming();
        }
    }
}
