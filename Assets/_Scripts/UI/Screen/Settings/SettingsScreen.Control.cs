// ==================== SettingsScreen.Control.cs（操作设置：按键绑定） ====================
using UnityEngine;
using GIC.Framework;
using GIC.Data;
namespace GIC.UI
{


    public partial class SettingsScreen
    {
        private void InitControlSettings()
        {
            if (!Application.isMobilePlatform && confirmPrimaryKeyItem != null)
            {
                AddBattleSkillKey(KeyAction.BattleSkill, SkillType.Normal);
                AddBattleSkillKey(KeyAction.BattleBurst, SkillType.Burst);
            }

            closeUIPrimaryKeyItem?.Setup(KeyAction.CloseUI, 0, "CloseUI");
            closeUIPrimaryKeyItem?.Initialize();

            closeUISecondaryKeyItem?.Setup(KeyAction.CloseUI, 1, "CloseUI");
            closeUISecondaryKeyItem?.Initialize();

            confirmPrimaryKeyItem?.Setup(KeyAction.Confirm, 0, "Confirm");
            confirmPrimaryKeyItem?.Initialize();

            confirmSecondaryKeyItem?.Setup(KeyAction.Confirm, 1, "Confirm");
            confirmSecondaryKeyItem?.Initialize();
        }

        private void AddBattleSkillKey(KeyAction action, SkillType skill)
        {
            // 复用操作设置的现有按键行，交给其父级列表排版。
            var row = Instantiate(confirmPrimaryKeyItem, confirmPrimaryKeyItem.transform.parent);
            row.name = action.ToString();
            row.Setup(action, 0, skill.ToString(), nameof(SkillType));
            row.Initialize();
        }
    }
}
