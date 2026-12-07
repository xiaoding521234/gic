using GIC.Data;
using GIC.Framework;
using GIC.UI;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private ConstellationSelection _constellationSelection;
        private ConstellationDetailView _constellationPicker;

        private Unit FindUpgradeTarget(UnitConfig.UnitData data)
            => DeployUnitExecutor.FindConstellationUpgradeTarget(_session?.Sim, _myPlayerId, data);

        private bool TrySetConstellationSelection(UnitConfig.UnitData data, Unit target)
        {
            var selection = ConstellationSelection.Create(data, target);
            if (selection == null || (selection.RequiresChoice && _canvas == null))
            {
                GICLog.Warn($"[BattleHud] 无法准备 {data?.unitName} 的命座选择");
                return false;
            }

            HideConstellationOptions(immediate: true);
            _constellationSelection = selection;
            if (selection.RequiresChoice)
            {
                _constellationPicker = ConstellationDetailView.ShowChoices(_canvas, data, selection.Level,
                    selection.Options, SelectConstellationOption, OnConfirmButtonClicked, ExitAiming);
                SetTip("Battle_TipChooseConstellation");
            }
            else SetTip(selection.Level == 0 ? "Battle_TipAimDeploy" : "Battle_TipConfirmConstellation");
            return true;
        }

        private bool SelectConstellationOption(int choice)
        {
            return !CombatInputBlocked && _handDrag == null && ConstellationConfirmationOpen
                && _constellationSelection.TrySelect(choice);
        }

        private void RefreshPendingUpgrade()
        {
            if (!ConstellationConfirmationOpen || _constellationSelection.Level == 0) return;
            var data = _unitConfig?.GetUnitData((UnitName)_deployAimUnit);
            var target = FindUpgradeTarget(data);
            if (_constellationSelection.Matches(target)) return;
            if (target == null || target != _constellationSelection.Target)
            {
                ExitAiming();
                return;
            }
            if (target.ConstellationLevel >= UnitConfig.MaxConstellation)
            {
                ShowBattleToast("Battle_ConstellationMax");
                ExitAiming();
                return;
            }
            if (!TrySetConstellationSelection(data, target)) ExitAiming();
        }

        private void FinishStartingConstellationSelection()
        {
            _constellationPicker.Dismiss(immediate: true);
            _constellationPicker = null;
            SetLayoutWidgetActive("confirm", false);
            ApplyStateVisibility();
            SetTip("Battle_TipAimDeploy");
        }

        private void HideConstellationOptions(bool immediate = false)
        {
            if (_constellationPicker != null) _constellationPicker.Dismiss(immediate: immediate);
            if (immediate) _constellationPicker = null;
            _constellationSelection = null;
        }
    }
}
