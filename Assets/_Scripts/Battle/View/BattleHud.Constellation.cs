using GIC.Data;
using GIC.Framework;
using GIC.UI;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private ConstellationUpgradeSelection _upgradeSelection;
        private ConstellationDetailView _upgradePicker;

        private Unit FindUpgradeTarget(UnitConfig.UnitData data)
            => DeployUnitExecutor.FindConstellationUpgradeTarget(_session?.Sim, _myPlayerId, data);

        private bool TrySetUpgradeSelection(UnitConfig.UnitData data, Unit target)
        {
            var selection = ConstellationUpgradeSelection.Create(data, target);
            if (selection == null || (selection.RequiresChoice && _canvas == null))
            {
                GICLog.Warn($"[BattleHud] 无法打开 {data.unitName} C{target.ConstellationLevel + 1} 升命选择");
                return false;
            }

            HideConstellationOptions(immediate: true);
            _upgradeSelection = selection;
            if (selection.RequiresChoice)
                _upgradePicker = ConstellationDetailView.ShowChoices(_canvas, data, selection.NextLevel,
                    selection.Options, SelectConstellationOption, OnConfirmButtonClicked, ExitAiming);
            SetTip(selection.RequiresChoice ? "Battle_TipChooseConstellation" : "Battle_TipAimUpgrade");
            return true;
        }

        private bool SelectConstellationOption(int choice)
        {
            if (CombatInputBlocked || _handDrag != null || !UpgradeConfirmationOpen
                || !_upgradeSelection.TrySelect(choice)) return false;
            SetTip("Battle_TipChooseConstellation");
            return true;
        }

        private void RefreshPendingUpgrade()
        {
            if (!UpgradeConfirmationOpen || _upgradeSelection.Matches(_upgradeSelection.Target)) return;

            // 联机的上一张牌可能刚在本端结算。同一角色更新到新一层，旧选择不带入；目标消失则取消。
            var data = _unitConfig?.GetUnitData((UnitName)_deployAimUnit);
            var target = FindUpgradeTarget(data);
            if (target == null || target != _upgradeSelection.Target)
            {
                ExitAiming();
                return;
            }
            if (target.ConstellationLevel >= ConstellationApplier.MaxConstellation)
            {
                ShowBattleToast("Battle_ConstellationMax");
                ExitAiming();
                return;
            }
            if (!TrySetUpgradeSelection(data, target)) ExitAiming();
        }

        private void HideConstellationOptions(bool immediate = false)
        {
            if (_upgradePicker != null) _upgradePicker.Dismiss(immediate: immediate);
            if (immediate) _upgradePicker = null;
            _upgradeSelection = null;
        }
    }
}
