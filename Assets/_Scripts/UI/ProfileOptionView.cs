using System;
using GIC.Data;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    public sealed class ProfileOptionView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private PlayerAvatarView avatar;
        [SerializeField] private TextCombiner label;
        [SerializeField] private GameObject selected;

        public void Setup(PlayerProfile profile, LocalizedString title, Action choose)
        {
            avatar.Show(profile);
            label.SetSingleEntry(title);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => choose());
        }

        public void SetSelected(bool value) => selected.SetActive(value);
    }
}
