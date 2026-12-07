using System;
using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>外观选择弹层：暂存选择、实时预览、确认后一次保存；返回/关闭不提交。</summary>
    public sealed class PlayerProfilePicker : MonoBehaviour, IClosable
    {
        [SerializeField] private PlayerAvatarView preview;
        [SerializeField] private TextCombiner title;
        [SerializeField] private TextCombiner hint;
        [SerializeField] private TextCombiner selectedName;
        [SerializeField] private TextCombiner selectedTitle;
        [SerializeField] private TextCombiner avatarTabText;
        [SerializeField] private TextCombiner frameTabText;
        [SerializeField] private TextCombiner titleTabText;
        [SerializeField] private TextCombiner cancelText;
        [SerializeField] private TextCombiner applyText;
        [SerializeField] private Button avatarTab;
        [SerializeField] private Button frameTab;
        [SerializeField] private Button titleTab;
        [SerializeField] private GameObject avatarTabSelected;
        [SerializeField] private GameObject frameTabSelected;
        [SerializeField] private GameObject titleTabSelected;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button applyButton;
        [SerializeField] private Transform content;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private ProfileOptionView optionPrefab;
        [Autowired] private InputManager _input;
        private PlayerProfile _draft;
        private Action<PlayerProfile> _apply;
        private readonly List<ProfileOptionView> _options = new List<ProfileOptionView>();
        private readonly List<int> _avatarIds = new List<int>();
        private List<string> _titleIds;
        private enum Tab { Avatars, Frames, Titles }
        private Tab _tab;
        private bool _initialized;

        public void Show(PlayerProfile profile, IEnumerable<int> ownedUnitIds, Action<PlayerProfile> apply)
        {
            if (!_initialized)
            {
                Wargame.Instance?.Context?.Inject(this);
                avatarTab.onClick.AddListener(() => SwitchTab(Tab.Avatars));
                frameTab.onClick.AddListener(() => SwitchTab(Tab.Frames));
                titleTab.onClick.AddListener(() => SwitchTab(Tab.Titles));
                cancelButton.onClick.AddListener(Close);
                applyButton.onClick.AddListener(Apply);
                title.SetSingleEntry(new LocalizedString("UIText", "Profile_Title"));
                avatarTabText.SetSingleEntry(new LocalizedString("UIText", "Profile_Avatar"));
                frameTabText.SetSingleEntry(new LocalizedString("UIText", "Profile_Frame"));
                titleTabText.SetSingleEntry(new LocalizedString("UIText", "Profile_Titles"));
                cancelText.SetSingleEntry(new LocalizedString("UIText", "Profile_Cancel"));
                applyText.SetSingleEntry(new LocalizedString("UIText", "Profile_Apply"));
                _initialized = true;
            }
            var units = PlayerAvatarView.Units;
            _draft = PlayerProfileCatalog.Normalize(profile, units);
            _titleIds = PlayerTitleCatalog.Unlocked(units, ownedUnitIds);
            // The development save reset preserves equipped cosmetics even if the card collection was reset.
            if (!_titleIds.Contains(_draft.titleId)) _titleIds.Add(_draft.titleId);
            _apply = apply;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _input?.RegisterClosable(this);
            ShowOptions(Tab.Avatars);
        }

        private void SwitchTab(Tab tab)
        {
            if (_tab != tab) ShowOptions(tab);
        }

        private void ShowOptions(Tab tab)
        {
            _tab = tab;
            foreach (var item in _options) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            _options.Clear();
            _avatarIds.Clear();
            avatarTabSelected.SetActive(tab == Tab.Avatars);
            frameTabSelected.SetActive(tab == Tab.Frames);
            titleTabSelected.SetActive(tab == Tab.Titles);
            hint.SetSingleEntry(new LocalizedString("UIText", tab == Tab.Titles ? "Profile_TitleHint" : "Profile_AppearanceHint"));
            if (tab == Tab.Frames)
            {
                foreach (string id in PlayerProfileCatalog.FrameIds)
                {
                    var item = Instantiate(optionPrefab, content);
                    var profile = _draft.Copy(); profile.frameId = id;
                    item.Setup(profile, new LocalizedString("UIText", "Profile_Frame_" + id), () =>
                    {
                        _draft.frameId = id;
                        RefreshSelection();
                    });
                    _options.Add(item);
                }
            }
            else if (tab == Tab.Titles)
            {
                foreach (string id in _titleIds)
                {
                    var item = Instantiate(optionPrefab, content);
                    var profile = _draft.Copy();
                    profile.avatarId = (int)PlayerTitleCatalog.Character(id);
                    item.Setup(profile, PlayerTitleCatalog.Label(id), () =>
                    {
                        _draft.titleId = id;
                        RefreshSelection();
                    });
                    _options.Add(item);
                }
            }
            else
            {
                foreach (var unit in PlayerProfileCatalog.Avatars(PlayerAvatarView.Units))
                {
                    int id = (int)unit.unitName;
                    var item = Instantiate(optionPrefab, content);
                    var profile = _draft.Copy(); profile.avatarId = id;
                    item.Setup(profile, new LocalizedString("UnitName", unit.unitName.ToString()), () =>
                    {
                        _draft.avatarId = id;
                        RefreshSelection();
                    });
                    _options.Add(item);
                    _avatarIds.Add(id);
                }
            }
            scroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
            scroll.verticalNormalizedPosition = 1f;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            preview.Show(_draft);
            selectedName.SetSingleEntry(new LocalizedString("UnitName", ((UnitName)_draft.avatarId).ToString()));
            selectedTitle.SetSingleEntry(PlayerTitleCatalog.Label(_draft.titleId));
            for (int i = 0; i < _options.Count; i++)
                _options[i].SetSelected(_tab switch
                {
                    Tab.Frames => PlayerProfileCatalog.FrameIds[i] == _draft.frameId,
                    Tab.Titles => _titleIds[i] == _draft.titleId,
                    _ => _avatarIds[i] == _draft.avatarId,
                });
        }

        private void Apply()
        {
            var profile = _draft.Copy();
            var callback = _apply;
            Close();
            callback?.Invoke(profile);
        }

        public void Close()
        {
            _apply = null;
            gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            _input?.UnregisterClosable(this);
            _apply = null;
        }
    }
}
