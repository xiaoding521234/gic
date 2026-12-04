// PlayerRowView.cs - 玩家行 UI（房间名册行）
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using UnityEngine.Localization;
using GIC.Framework;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    public class PlayerRowView : MonoBehaviour
    {
        [Header("玩家信息")]
        public LocalizedDropdown nameDropdown;
        public LocalizedDropdown spawnDropdown;
        public LocalizedDropdown colorDropdown;
        public LocalizedDropdown teamDropdown;

        [Header("准备")]
        public Button readyButton;
        public TextCombiner readyButtonText;
        [SerializeField] private PlayerAvatarView avatar;
        [SerializeField] private TextCombiner playerNameText;
        [SerializeField] private TextCombiner roleText;
        [SerializeField] private TextCombiner aiSummary;
        [SerializeField] private GameObject selfHighlight;
        [SerializeField] private GameObject readyIndicator;
        [SerializeField] private Image playerColorAccent;
        [SerializeField] private TextCombiner spawnLabel;
        [SerializeField] private TextCombiner colorLabel;
        [SerializeField] private TextCombiner teamLabel;

        private PlayerInfo _player;
        [Autowired] private PlayerManager _playerManager;
        private bool _isHost;
        private bool _isSelf;

        public string PlayerID => _player?.PlayerID;

        private const int ACTION_KICK = 1;

        /// <summary>出生点可选数（当前地图出生区数，Setup 传入；出生选项=Random+1..N，2026-10-11 联机批）</summary>
        private int _spawnZoneCount = 8;

        private bool _isInitializing = false;

        /// <summary>Setup（名册行装配）。spawnZoneCount=当前地图出生区数（出生下拉按图裁剪）</summary>
        public void Setup(PlayerInfo player, int spawnZoneCount = 8)
        {
            _player = player;
            _spawnZoneCount = Mathf.Max(0, spawnZoneCount);
            Wargame.Instance.Context.Inject(this);

            _isSelf = _playerManager.IsSelfPlayer(player.PlayerID);
            _isHost = Mirror.NetworkServer.active;

            _isInitializing = true;

            InitNameDropdown();
            InitSpawnDropdown();
            InitColorDropdown();
            InitTeamDropdown();
            spawnLabel.SetSingleEntry(new LocalizedString("UIText", "SpawnPosition"));
            colorLabel.SetSingleEntry(new LocalizedString("UIText", "Color"));
            teamLabel.SetSingleEntry(new LocalizedString("UIText", "Team"));

            RefreshUI();
            BindButtons();

            _isInitializing = false;
        }

        public void RefreshFromPlayerInfo(PlayerInfo updatedInfo)
        {
            _player = updatedInfo;
            _isInitializing = true;

            // 重新初始化名称 dropdown（名称/行动项可能已更新——AI 增删与就绪态在此列）
            InitNameDropdown();

            spawnDropdown.SetValueWithoutNotify(GetCurrentSpawnIndex());
            colorDropdown.SetValueWithoutNotify((int)_player.Color - 1);
            teamDropdown.SetValueWithoutNotify((int)_player.Team);

            RefreshUI();
            _isInitializing = false;
        }

        public void SetSpawnZoneCount(int count)
        {
            count = Mathf.Clamp(count, 0, 8);
            if (_spawnZoneCount == count) return;
            _spawnZoneCount = count;
            _isInitializing = true;
            InitSpawnDropdown();
            _isInitializing = false;
        }

        void RefreshUI()
        {
            avatar.Show(_player.Profile);
            playerNameText.SetSingleEntry(_player.PlayerName);
            roleText.SetSingleEntry(new LocalizedString("UIText", _player.IsAI ? "Coop_AISeat" : _player.IsHost ? "Coop_HostSeat" : "Coop_PlayerSeat"));
            if (_isSelf) roleText.AddEntry(new LocalizedString("UIText", "Coop_You"), " · ");
            selfHighlight.SetActive(_isSelf);
            readyIndicator.SetActive(_player.IsReady || _player.IsAI);
            playerColorAccent.color = _player.Color.ToColor();
            readyButtonText.SetSingleEntry(new LocalizedString("UIText", _player.IsAI ? "Coop_AutoReady" : _player.IsReady ? "Coop_Ready" : "Coop_NotReady"));
            aiSummary.gameObject.SetActive(_player.IsAI);
            if (_player.IsAI)
            {
                aiSummary.SetSingleEntry(new LocalizedString("UIText", "AI_Difficulty_" + _player.AIDifficulty));
                aiSummary.AddEntry(new LocalizedString("UIText", "AI_Persona_" + _player.AIPersona), " · ");
            }
            nameDropdown.gameObject.SetActive(_isHost && !_isSelf);

            bool canEdit = _isSelf || _isHost;
            spawnDropdown.SetInteractable(canEdit);
            colorDropdown.SetInteractable(canEdit);
            teamDropdown.SetInteractable(canEdit);
            readyButton.interactable = _isSelf; // AI 行恒不可点（AI 恒就绪=登记时置位）
        }

        void InitNameDropdown()
        {
            nameDropdown.ClearOptions();
            nameDropdown.RemoveAllListeners();

            if (_isHost && !_isSelf)
            {
                if (_player.IsAI)
                {
                    // 管理菜单保留稳定索引：1..4 难度、5..12 人格、13 移除。
                    // 使用本地化引用而非预先求值的字符串，设置中切换语言后仍可刷新。
                    var nameOptions = new List<TextEntry>
                    {
                        // 名称、当前难度与人格在玩家卡片上独立呈现。
                        new TextEntry(new LocalizedString("UIText", "Coop_Manage"), ""),
                    };
                    for (int d = 0; d < AIDifficultyCount; d++)
                        nameOptions.Add(new TextEntry(new LocalizedString("UIText", "AI_Difficulty_" + (AIDifficulty)d), ""));
                    for (int p = 0; p < AIPersonaNames.Length; p++)
                        nameOptions.Add(new TextEntry(new LocalizedString("UIText", "AI_Persona_" + AIPersonaNames[p]), ""));
                    nameOptions.Add(new TextEntry(new LocalizedString("UIText", "Coop_RemoveAI"), ""));

                    nameDropdown.SetOptionsFromEntries(nameOptions);
                    nameDropdown.SetInteractable(true);
                    nameDropdown.AddListener(OnNameActionSelected);
                    _kickActionIndex = ACTION_REMOVE_AI;
                }
                else
                {
                    var nameOptions = new List<TextEntry>
                    {
                        new TextEntry(new LocalizedString("UIText", "Coop_Manage"), ""),
                        new TextEntry(new LocalizedString("UIText", "Kick"), "")
                    };
                    nameDropdown.SetOptionsFromEntries(nameOptions);
                    nameDropdown.SetInteractable(true);
                    nameDropdown.AddListener(OnNameActionSelected);
                    _kickActionIndex = ACTION_KICK;
                }
            }
            else
            {
                var nameOptions = new List<TextEntry>
                {
                    new TextEntry(null, _player.PlayerName)
                };
                nameDropdown.SetOptionsFromEntries(nameOptions);
                nameDropdown.SetInteractable(false);
            }

            nameDropdown.SetValueWithoutNotify(0);
        }

        // 真人菜单仅保留实际可用的踢出；AI 菜单保持 4 难度 + 8 人格 + 移除。
        private int _kickActionIndex = ACTION_KICK;
        private const int ACTION_REMOVE_AI = 13;

        // AI 配置选择器选项区（2026-10-12 选择器批）：0=名字 | 1..4 难度 | 5..12 人格 | 13 移除
        private const int AI_DIFF_BASE = 1;
        private const int AI_PERSONA_BASE = 5;

        private const int AIDifficultyCount = 4;

        /// <summary>人格原型名序（**数据身份**=与 Resources/Configs/AI/Persona_{名} 资产对应；
        /// OnNameActionSelected 直接发此名经网络事件；改人格资产集=同步此表+选项区索引。
        /// 显示名走 AI_Persona_{资产名} 本地化，此数组不是显示文案）</summary>
        private static readonly string[] AIPersonaNames =
            { "狂战士", "守城者", "经济家", "指挥官", "赌徒", "交涉家", "背叛者", "侦察家" };

        void InitSpawnDropdown()
        {
            var spawnEntries = new List<TextEntry>();

            var randomLocalized = new LocalizedString(TableName.UIText.ToString(), "Random");
            spawnEntries.Add(new TextEntry(randomLocalized, ""));

            // 出生选项数=当前地图出生区数（2026-10-11 联机批：房间选点=进局内落位 RA2 式）
            for (int i = 1; i <= Mathf.Min(8, _spawnZoneCount); i++)
            {
                spawnEntries.Add(new TextEntry(null, i.ToString()));
            }

            spawnDropdown.SetOptionsFromEntries(spawnEntries);

            spawnDropdown.SetValueWithoutNotify(GetCurrentSpawnIndex());
            spawnDropdown.RemoveAllListeners();
            spawnDropdown.AddListener(OnSpawnSelected);
        }

        int GetCurrentSpawnIndex()
        {
            return (int)_player.SpawnPosition;
        }

        void InitColorDropdown()
        {
            colorDropdown.SetOptionsFromEnum<PlayerColor>();

            colorDropdown.SetValueWithoutNotify((int)_player.Color - 1);
            colorDropdown.RemoveAllListeners();
            colorDropdown.AddListener(OnColorSelected);

        }

        void InitTeamDropdown()
        {
            // 队伍仅 A/B（2026-10-11 联机拍板：开局限两方——引擎按异队=敌对，
            // 3+ 队=混战语义未实测；旧全枚举 9 队选项退役）
            var teamEntries = new List<TextEntry>
            {
                new TextEntry(null, TeamType.A.ToString()),
                new TextEntry(null, TeamType.B.ToString()),
            };

            teamDropdown.SetOptionsFromEntries(teamEntries);

            int teamValue = (int)_player.Team;
            teamDropdown.SetValueWithoutNotify(teamValue <= 1 ? teamValue : 1); // 旧 C..I 值回落 B（防御）
            teamDropdown.RemoveAllListeners();
            teamDropdown.AddListener(OnTeamSelected);
        }

        void OnNameActionSelected(int index)
        {
            if (_isInitializing) return;

            if (_player.IsAI && index >= AI_DIFF_BASE && index < AI_PERSONA_BASE + AIPersonaNames.Length)
            {
                // AI 配置选择（2026-10-12 选择器批）：难度 1..4 / 人格 5..12 → 服务器改档广播，
                // 未选维保持当前值（AI 行两类配置一次只动一个）
                var difficulty = _player.AIDifficulty;
                var persona = _player.AIPersona;
                if (index >= AI_DIFF_BASE && index < AI_DIFF_BASE + AIDifficultyCount)
                    difficulty = (AIDifficulty)(index - AI_DIFF_BASE);
                else if (index >= AI_PERSONA_BASE)
                    persona = AIPersonaNames[index - AI_PERSONA_BASE];
                EventBusHub.Instance.Send(new SetAIConfigRequestEvent
                {
                    TargetPlayerID = _player.PlayerID,
                    AIDifficulty = difficulty,
                    AIPersona = persona,
                });
            }
            else if (index == _kickActionIndex)
            {
                EventBusHub.Instance.Send(new KickPlayerRequestEvent { TargetPlayerID = _player.PlayerID });
            }

            // 重置为玩家名称（选项 0）
            nameDropdown.SetValueWithoutNotify(0);
        }

        void OnSpawnSelected(int index)
        {
            if (_isInitializing) return;

            var spawn = (SpawnPositionType)index;
            EventBusHub.Instance.Send(new SetSpawnRequestEvent
            {
                PlayerID = _player.PlayerID,
                SpawnPosition = spawn,
            });
        }

        void OnColorSelected(int index)
        {
            if (_isInitializing) return;

            var color = (PlayerColor)(index + 1);
            EventBusHub.Instance.Send(new SetColorRequestEvent
            {
                TargetPlayerID = _player.PlayerID,
                Color = color,
            });
        }

        void OnTeamSelected(int index)
        {
            if (_isInitializing) return;

            var team = (TeamType)index;
            EventBusHub.Instance.Send(new SetTeamRequestEvent
            {
                TargetPlayerID = _player.PlayerID,
                Team = team,
            });
        }

        void BindButtons()
        {
            readyButton.onClick.RemoveAllListeners();
            readyButton.onClick.AddListener(OnReadyClick);
        }

        void OnReadyClick()
        {
            EventBusHub.Instance.Send(new ToggleReadyRequestEvent { TargetPlayerID = _player.PlayerID });
        }

        void OnDestroy()
        {
            if (nameDropdown != null) nameDropdown.RemoveAllListeners();
            if (spawnDropdown != null) spawnDropdown.RemoveAllListeners();
            if (colorDropdown != null) colorDropdown.RemoveAllListeners();
            if (teamDropdown != null) teamDropdown.RemoveAllListeners();
            if (readyButton != null) readyButton.onClick.RemoveAllListeners();
        }
    }
}
