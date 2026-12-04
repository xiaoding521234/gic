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
        [SerializeField] private TextCombiner avatarTabText;
        [SerializeField] private TextCombiner frameTabText;
        [SerializeField] private TextCombiner cancelText;
        [SerializeField] private TextCombiner applyText;
        [SerializeField] private Button avatarTab;
        [SerializeField] private Button frameTab;
        [SerializeField] private GameObject avatarTabSelected;
        [SerializeField] private GameObject frameTabSelected;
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
        private bool _frames;
        private bool _initialized;

        public void Show(PlayerProfile profile, Action<PlayerProfile> apply)
        {
            if (!_initialized)
            {
                Wargame.Instance?.Context?.Inject(this);
                avatarTab.onClick.AddListener(() => ShowOptions(false));
                frameTab.onClick.AddListener(() => ShowOptions(true));
                cancelButton.onClick.AddListener(Close);
                applyButton.onClick.AddListener(Apply);
                title.SetSingleEntry(new LocalizedString("UIText", "Profile_Title"));
                hint.SetSingleEntry(new LocalizedString("UIText", "Profile_Hint"));
                avatarTabText.SetSingleEntry(new LocalizedString("UIText", "Profile_Avatar"));
                frameTabText.SetSingleEntry(new LocalizedString("UIText", "Profile_Frame"));
                cancelText.SetSingleEntry(new LocalizedString("UIText", "Profile_Cancel"));
                applyText.SetSingleEntry(new LocalizedString("UIText", "Profile_Apply"));
                _initialized = true;
            }
            _draft = PlayerProfileCatalog.Normalize(profile, PlayerAvatarView.Units);
            _apply = apply;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _input?.RegisterClosable(this);
            ShowOptions(false);
        }

        private void ShowOptions(bool frames)
        {
            _frames = frames;
            foreach (var item in _options) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            _options.Clear();
            _avatarIds.Clear();
            avatarTabSelected.SetActive(!frames);
            frameTabSelected.SetActive(frames);
            if (frames)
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
            scroll.verticalNormalizedPosition = 1f;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            preview.Show(_draft);
            selectedName.SetSingleEntry(new LocalizedString("UnitName", ((UnitName)_draft.avatarId).ToString()));
            for (int i = 0; i < _options.Count; i++)
                _options[i].SetSelected(_frames ? PlayerProfileCatalog.FrameIds[i] == _draft.frameId : _avatarIds[i] == _draft.avatarId);
            if (!_frames) return;
            for (int i = 0; i < _options.Count; i++)
            {
                string frameId = PlayerProfileCatalog.FrameIds[i];
                var profile = _draft.Copy(); profile.frameId = frameId;
                _options[i].Setup(profile, new LocalizedString("UIText", "Profile_Frame_" + frameId), () =>
                {
                    _draft.frameId = frameId;
                    RefreshSelection();
                });
            }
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
