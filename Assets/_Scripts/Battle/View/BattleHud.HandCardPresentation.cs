using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GIC.Data;
using GIC.Framework;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>手牌的角色共享 CD、无限来源、就绪高闪与长按/单击手势。</summary>
    public partial class BattleHud
    {
        private int _presentedReadyTick;
        private int _presentedCooldownStartTick;

        private static RectTransform StretchOverlay(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private TextMeshProUGUI CreateHandText(Transform parent, string name, Vector2 position,
            Vector2 size, float fontSize)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = BattleViewFactory.WorldTextFont;
            text.fontSize = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        private void BuildHandCardPresentation(HandCardSlot slot)
        {
            var maskRt = StretchOverlay(slot.rt, "CharacterCardCooldown");
            var mask = maskRt.gameObject.AddComponent<Image>();
            mask.color = new Color(0.02f, 0.025f, 0.04f, 0.64f);
            mask.type = Image.Type.Filled;
            mask.fillMethod = Image.FillMethod.Vertical;
            // 暗区从底部向上收缩，等价于亮区从上到下恢复。
            mask.fillOrigin = (int)Image.OriginVertical.Bottom;
            mask.fillAmount = 0f;
            mask.raycastTarget = false;
            mask.enabled = false;
            slot.cooldownMask = mask;

            var text = CreateHandText(maskRt, "CooldownSeconds", Vector2.zero, Vector2.zero, 30f);
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            text.rectTransform.anchoredPosition = Vector2.zero;
            text.rectTransform.sizeDelta = new Vector2(120f, 50f);
            text.color = Color.white;
            text.text = string.Empty;
            slot.cooldownText = text;

            var flashRt = StretchOverlay(slot.rt, "CooldownReadyFlash");
            var flash = flashRt.gameObject.AddComponent<Image>();
            flash.color = new Color(1f, 0.88f, 0.45f, 0f);
            flash.raycastTarget = false;
            slot.readyFlash = flash;

            if (slot.source == (int)HandCardSource.InitialInfinite)
            {
                var mark = CreateHandText(slot.rt, "InfiniteInitialCard", new Vector2(30f, -55f),
                    new Vector2(44f, 38f), 31f);
                mark.text = "∞";
                mark.color = Palette.高亮金;
                slot.infiniteMark = mark;
            }
            if (slot.source == (int)HandCardSource.Action || slot.source == (int)HandCardSource.Constellation)
            {
                var badge = CreateHandText(slot.rt, "ActionCardBadge", new Vector2(-18f, -18f),
                    new Vector2(120f, 34f), 22f);
                badge.alignment = TextAlignmentOptions.Left;
                badge.color = slot.source == (int)HandCardSource.Constellation ? Palette.高亮金 : Palette.暖金;
                badge.text = slot.source == (int)HandCardSource.Constellation ? "命座" : ActionCardKindLabel(slot.actionKind);
            }
        }

        private void UpdateHandCardPresentation()
        {
            var sim = _session?.Sim;
            if (sim == null) return;
            int now = sim.CurrentTick;
            int readyTick = sim.GetCharacterCardReadyTick(_myPlayerId);

            if (readyTick != _presentedReadyTick)
            {
                _presentedReadyTick = readyTick;
                _presentedCooldownStartTick = now;
            }
            int duration = Math.Max(1, readyTick - _presentedCooldownStartTick);
            int remaining = Math.Max(0, readyTick - now);
            float fraction = Mathf.Clamp01(remaining / (float)duration);

            foreach (var slot in _handCardSlots)
            {
                if (slot?.cooldownMask == null) continue;
                var data = slot.isUnit ? _unitConfig?.GetUnitData((UnitName)slot.unitValue) : null;
                bool isCharacter = data != null && data.IsCharacter;
                bool cooling = isCharacter && remaining > 0 && !_alchemyMode;
                slot.cooldownMask.enabled = cooling;
                slot.cooldownMask.fillAmount = fraction;
                slot.cooldownText.text = cooling ? Mathf.CeilToInt(remaining / (float)BattleMetrics.TicksPerSecond).ToString() : string.Empty;
                if (slot.cooling && !cooling && !_alchemyMode) FlashHandCardReady(slot);
                slot.cooling = cooling;
            }
        }

        private void FlashHandCardReady(HandCardSlot slot)
        {
            if (!isActiveAndEnabled || slot?.readyFlash == null) return;
            if (slot.flashRoutine != null) StopCoroutine(slot.flashRoutine);
            slot.flashRoutine = StartCoroutine(FlashHandCardReadyRoutine(slot));
        }

        private IEnumerator FlashHandCardReadyRoutine(HandCardSlot slot)
        {
            const float duration = 0.38f;
            float elapsed = 0f;
            while (elapsed < duration && slot?.readyFlash != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI) * 0.82f;
                slot.readyFlash.color = new Color(1f, 0.88f, 0.45f, alpha);
                yield return null;
            }
            if (slot?.readyFlash != null) slot.readyFlash.color = new Color(1f, 0.88f, 0.45f, 0f);
            if (slot != null) slot.flashRoutine = null;
        }

        /// <summary>长按打开卡牌详情；单击在 OnHandCardClicked 中走快速打出。</summary>
        private void OpenHandCardDetailsForSlot(HandCardSlot slot)
        {
            if (slot == null || slot.rt == null || CombatInputBlocked || _alchemyMode || DeckBackpackOpen || ConstellationConfirmationOpen) return;
            if (_handDrag != null) return;
            if (PopupOpen) ClosePopup();
            UiSfx.Play(UiSfxKind.CardFlip, 0.46f);
            if (HandCardDetailOpen && _handCardDetailSource == slot) CloseHandCardDetail();
            else OpenHandCardDetail(slot);
        }

        /// <summary>单击快速操作：待购产卡先购买且不换组；无功能物品直接炼金；其它卡走快速打出。</summary>
        private static string ActionCardKindLabel(int kind) => kind switch
        {
            1 => "路线",
            2 => "协奏",
            3 => "跟随",
            4 => "攻防",
            _ => "行动",
        };

        private bool SubmitSpecialHandCard(HandCardSlot slot, ActionType type)
        {
            var action = new ActionData
            {
                playerId = _myPlayerId,
                actionType = type,
                actionSkillId = slot.actionSkillId,
                actionOwnerUnit = slot.actionOwnerUnit,
                actionKind = slot.actionKind,
                actionTargetX = slot.actionTargetX,
                actionTargetZ = slot.actionTargetZ,
                actionTargetSet = slot.actionKind == 1 || slot.actionKind == 3 || slot.actionKind == 4,
                targetUnitId = slot.actionTargetUnitId,
            };
            return SubmitDealtCardAction(action, slot);
        }

        private void EnterActionCardTargetAim(HandCardSlot slot)
        {
            if (slot.actionKind == 2 || slot.actionKind == 4)
            {
                var action = new ActionData { playerId = _myPlayerId, actionType = ActionType.PlayActionCard,
                    actionSkillId = slot.actionSkillId, actionOwnerUnit = slot.actionOwnerUnit,
                    actionKind = slot.actionKind, actionTargetX = 0, actionPrefersBurst = slot.actionKind == 2 ? 0 : 0,
                    actionPrefersDefense = slot.actionKind == 4 ? 0 : 0, actionTargetSet = true };
                if (!SubmitDealtCardAction(action, slot)) ShowBattleToast("Battle_DeckActionRejected");
                return;
            }
            SetPlayedHandCard(slot);
            _state = HudState.Aiming;
            _deployAimUnit = 0;
            if (slot.actionKind == 3 && !string.IsNullOrEmpty(slot.actionTargetUnitId))
            {
                var action = new ActionData { playerId = _myPlayerId, actionType = ActionType.PlayActionCard,
                    actionSkillId = slot.actionSkillId, actionOwnerUnit = slot.actionOwnerUnit,
                    actionKind = slot.actionKind, targetUnitId = slot.actionTargetUnitId, actionTargetSet = true };
                SubmitDealtCardAction(action, slot);
                ExitAiming();
                return;
            }
            SetTip(slot.actionKind == 1 ? "Battle_ActionRouteTip" : slot.actionKind == 4 ? "Battle_ActionPolicyTip" : "Battle_ActionFollowTip");
            ApplyStateVisibility();
        }

        private void QuickPlayHandCard(HandCardSlot slot)
        {
            if (slot == null || slot.rt == null || CombatInputBlocked || DeckBackpackOpen || !InDealZoneState || _pendingCardRequest != 0) return;
            if (slot.source == (int)HandCardSource.Constellation)
            {
                SubmitSpecialHandCard(slot, ActionType.PlayActionCard);
                return;
            }
            if (slot.source == (int)HandCardSource.Action)
            {
                if (slot.actionKind is 1 or 2 or 3 or 4) { EnterActionCardTargetAim(slot); return; }
                SubmitSpecialHandCard(slot, ActionType.PlayActionCard);
                return;
            }
            var block = GetHandPlayBlockReason(slot);
            if (!slot.isUnit && block == HandPlayBlockReason.UnsupportedItem)
            {
                CloseHandCardDetail();
                var sim = _session?.Sim;
                if (!SubmitAlchemy(slot) && sim != null && MyDeck is BattleCardBelt belt
                    && belt.AlchemyCharges <= 0)
                    SetTip("Battle_AlchemyCooling");
                return;
            }
            if (slot.source == (int)HandCardSource.Produced)
            {
                var produced = MyDeck?.FindDealt(slot.instanceId, slot.dealGroup);
                int due = BattleSimState.ProducedDueCost(produced, _unitConfig, _itemConfig);
                if (due > 0)
                {
                    if (MyMora < due)
                    {
                        ShowBattleToast(HandPlayBlockToastKey(HandPlayBlockReason.Mora));
                        return;
                    }
                    CloseHandCardDetail();
                    if (!SubmitDealtCardAction(new ActionData { playerId = _myPlayerId,
                        actionType = ActionType.PurchaseProducedCard }, slot))
                        ShowBattleToast("Battle_DeckActionRejected");
                    return;
                }
            }
            if (block != HandPlayBlockReason.None)
            {
                ShowBattleToast(HandPlayBlockToastKey(block));
                return;
            }
            if (!slot.isUnit)
            {
                // 物品仍需合法目标，保留现有目标选择流程。
                HandleHandCardPlayed(slot);
                return;
            }

            var data = _unitConfig?.GetUnitData((UnitName)slot.unitValue);
            if (data == null || _session == null) return;
            var action = new ActionData
            {
                playerId = _myPlayerId,
                actionType = ActionType.DeployUnit,
                deployUnitName = slot.unitValue,
                deployCardSource = slot.source,
            };

            var target = FindUpgradeTarget(data);
            if (target != null)
            {
                action.targetUnitId = target.GetUnitComponent<UnitIdentity>()?.UnitID;
                action.constellationLevel = target.ConstellationLevel + 1;
                action.constellationChoice = 0;
            }
            else
            {
                // 客户端没有 Host Unit 时，用快照识别同名角色，避免快速打出误走“新部署”。
                var snapshot = _session.Player?.LiveUnitSnapshot;
                UnitState same = null;
                if (data.IsCharacter && data.starLevel >= 3 && snapshot?.units != null)
                    foreach (var unit in snapshot.units)
                        if (unit.playerId == _myPlayerId && unit.unitName == data.unitName.ToString()
                            && unit.isSoul == 0) { same = unit; break; }
                if (same != null)
                {
                    action.targetUnitId = same.unitId;
                    action.constellationLevel = same.constellation + 1;
                    action.constellationChoice = 0;
                }
                else
                {
                    if (!FindQuickDeployPoint(data, out var point))
                    {
                        ShowBattleToast("Battle_DeployUnavailable");
                        return;
                    }
                    action.deployAtPoint = true;
                    action.deployX = point.x;
                    action.deployZ = point.y;
                    action.deployCell = BattleCell.FromCm(point.x, point.y);
                    var preferred = ConstellationRules.PreferredOption(data.GetConstellationOptions(0));
                    if (preferred != null) action.constellationChoice = (int)preferred.skill.data.skillID;
                }
            }

            CloseHandCardDetail();
            if (!SubmitDealtCardAction(action, slot)) ShowBattleToast("Battle_DeployUnavailable");
        }

        /// <summary>
        /// 右键点击手牌卡快速炼金：右键默认绑定 CloseUI（会走 BattleScreen.Close 开退出确认），
        /// 由 BattleScreen.Close 先询问本方法；指针落在手牌卡上时消费右键并直接提交炼金，不弹退出确认。
        /// </summary>
        internal bool TryQuickAlchemyFromRightClick()
        {
            if (!Input.GetMouseButtonDown(1)) return false;
            if (_canvas == null || _handCardSlots.Count == 0) return false;
            if (!InDealZoneState || DeckBackpackOpen || CombatInputBlocked || _layoutEditing) return false;
            if (_handDrag != null || _shopDrag != null) return false;
            Vector2 screen = Input.mousePosition;
            HandCardSlot hit = null;
            for (int i = _handCardSlots.Count - 1; i >= 0; i--)
            {
                var s = _handCardSlots[i];
                if (s?.rt == null || !s.rt.gameObject.activeInHierarchy) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(s.rt, screen, null)) continue;
                hit = s;
                break;
            }
            if (hit == null) return false;
            if (hit.longPress != null && hit.longPress.ConsumeLongPress()) return true;
            if (hit.source == (int)HandCardSource.Constellation) return true;
            if (hit.source == (int)HandCardSource.Action)
            {
                if (_pendingCardRequest != 0) return true;
                if (!SubmitDealtCardAction(new ActionData { playerId = _myPlayerId,
                    actionType = ActionType.DestroyActionCard }, hit)) ShowBattleToast("Battle_DeckActionRejected");
                return true;
            }
            if (_pendingCardRequest != 0) return true; // 请求在途：吞掉右键，不开退出确认
            if (HandCardDetailOpen) CloseHandCardDetail();
            if (PopupOpen) ClosePopup();
            if (!SubmitAlchemy(hit))
            {
                if (MyDeck is BattleCardBelt belt && belt.AlchemyCharges <= 0)
                    SetTip("Battle_AlchemyCooling");
                else
                    ShowBattleToast("Battle_DeckActionRejected");
            }
            return true;
        }

        private bool FindQuickDeployPoint(UnitConfig.UnitData data, out Vector2Int point)
        {
            point = default;
            var snapshot = _session?.Player?.LiveUnitSnapshot;
            if (snapshot?.units == null) return false;
            var anchors = new List<UnitState>();
            foreach (var unit in snapshot.units)
                if (unit.playerId == _myPlayerId && unit.isCorpse == 0 && !unit.isUnderConstruction
                    && IsBuildingAnchorState(unit)) anchors.Add(unit);
            anchors.Sort((a, b) => string.CompareOrdinal(a.unitId, b.unitId));
            bool deployBuilding = data.unitType == UnitType.Building;
            foreach (var anchor in anchors)
            {
                Enum.TryParse<UnitName>(anchor.unitName, out var anchorName);
                int radius = DeployUnitExecutor.DeployRadiusOf(_unitConfig.GetUnitData(anchorName), deployBuilding);
                for (int r = 0; r <= radius; r += 25)
                {
                    int segments = r == 0 ? 1 : 24;
                    for (int i = 0; i < segments; i++)
                    {
                        float angle = i * Mathf.PI * 2f / segments;
                        int x = anchor.PosXCm() + Mathf.RoundToInt(Mathf.Cos(angle) * r);
                        int y = anchor.PosZCm() + Mathf.RoundToInt(Mathf.Sin(angle) * r);
                        if (!IsQuickDeployPointValid(x, y, data)) continue;
                        point = new Vector2Int(x, y);
                        return true;
                    }
                }
            }
            return false;
        }

        private bool IsBuildingAnchorState(UnitState state)
            => state != null && Enum.TryParse<UnitName>(state.unitName, out var name)
                && _unitConfig != null && _unitConfig.TryGetUnitData(name, out var data)
                && data.unitType == UnitType.Building;

        private bool IsQuickDeployPointValid(int x, int y, UnitConfig.UnitData data)
        {
            var sim = _session?.Sim;
            return sim != null && DeployUnitExecutor.IsDeployPointValid(sim, _myPlayerId, x, y, data);
        }

        /// <summary>手牌长按：0.45 秒打开详情；随后的 Button 点击由 ConsumeLongPress 吞掉。</summary>
        private sealed class HandCardLongPressHandler : MonoBehaviour,
            IPointerDownHandler, IPointerUpHandler, IBeginDragHandler
        {
            private BattleHud _hud;
            private HandCardSlot _slot;
            private bool _pressed;
            private bool _longTriggered;
            private float _pressedAt;

            public void Setup(BattleHud hud, HandCardSlot slot)
            {
                _hud = hud;
                _slot = slot;
            }

            private void Update()
            {
                if (!_pressed || _longTriggered) return;
                if (Time.unscaledTime - _pressedAt < 0.45f) return;
                _pressed = false;
                _longTriggered = true;
                _hud.OpenHandCardDetailsForSlot(_slot);
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left) return;
                _pressed = true;
                _longTriggered = false;
                _pressedAt = Time.unscaledTime;
            }

            public void OnPointerUp(PointerEventData eventData) => _pressed = false;
            public void OnBeginDrag(PointerEventData eventData) => _pressed = false;

            public bool ConsumeLongPress()
            {
                bool value = _longTriggered;
                _longTriggered = false;
                return value;
            }
        }
    }
}
