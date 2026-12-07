using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using Mirror;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    public partial class SettingsScreen
    {
        [Header("玩家资料")]
        [SerializeField] private PlayerAvatarView profilePreview;
        [SerializeField] private Button editProfileButton;
        [SerializeField] private TextCombiner editProfileText;
        [SerializeField] private TextCombiner profileHint;
        [SerializeField] private PlayerProfilePicker profilePickerPrefab;
        private PlayerProfilePicker _profilePicker;

        private void InitProfileSettings()
        {
            editProfileButton.onClick.AddListener(ShowProfilePicker);
            editProfileText.SetSingleEntry(new LocalizedString("UIText", "Profile_EditAppearance"));
            profileHint.SetSingleEntry(new LocalizedString("UIText", "Profile_AppearanceHint"));
            RefreshProfilePreview();
        }

        private void RefreshProfilePreview() => profilePreview?.Show(_saveManager.CurrentSave.profile);

        private void ShowProfilePicker()
        {
            if (profilePickerPrefab == null) return;
            if (_profilePicker == null)
                _profilePicker = Instantiate(profilePickerPrefab, accountSettings.GetComponentInParent<Canvas>().transform);
            var save = _saveManager.CurrentSave;
            _profilePicker.Show(save.profile, save.EnumerateOwnedUnitIds(), profile =>
            {
                _saveManager.ModifyNow(current => current.profile = profile.Copy());
                RefreshProfilePreview();
                if (NetworkClient.isConnected)
                    EventBusHub.Instance.Send(new SetPlayerProfileRequestEvent { Profile = profile.Copy() });
            });
        }
    }
}
