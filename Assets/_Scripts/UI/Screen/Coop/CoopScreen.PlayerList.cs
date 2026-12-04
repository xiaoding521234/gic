// ==================== CoopScreen.PlayerList.cs（玩家行列表刷新 + 房间信息面板 + 地图预览联动） ====================
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Linq;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    public partial class CoopScreen
    {
        [Header("房间席位与操作栏")]
        [SerializeField] private GameObject emptySeatPrefab;
        [SerializeField] private TextCombiner seatCountText;
        [SerializeField] private TextCombiner readinessText;
        [SerializeField] private TextCombiner launchHint;
        [SerializeField] private TextCombiner mapRulesText;
        [SerializeField] private Button readyToggleButton;
        [SerializeField] private TextCombiner readyToggleText;
        [SerializeField] private Button copyAddressButton;
        [SerializeField] private TextCombiner copyAddressText;
        [SerializeField] private Button profileButton;
        [SerializeField] private TextCombiner profileButtonText;
        [SerializeField] private Button refreshServersButton;
        [SerializeField] private TextCombiner refreshServersText;
        private readonly Dictionary<string, PlayerRowView> _playerRows = new Dictionary<string, PlayerRowView>();
        private readonly List<GameObject> _emptySeats = new List<GameObject>();

        private void InitLobbyPresentation()
        {
            readyToggleButton.onClick.AddListener(ToggleSelfReady);
            copyAddressButton.onClick.AddListener(() =>
            {
                GUIUtility.systemCopyBuffer = RoomEndpoint;
                PopupManager.Instance?.ShowToast(new LocalizedString("UIText", "Coop_AddressCopied"));
            });
            profileButton.onClick.AddListener(() => { if (!isClosing) UIManager.Instance.Open(Screens.Settings, "profile"); });
            refreshServersButton.onClick.AddListener(() => { if (!isClosing && !_startingHost && !_joining) RefreshServers(); });
            copyAddressText.SetSingleEntry(new LocalizedString("UIText", "Coop_CopyAddress"));
            profileButtonText.SetSingleEntry(new LocalizedString("UIText", "Profile_Title"));
            refreshServersText.SetSingleEntry(new LocalizedString("UIText", "Coop_Refresh"));
        }

        private string RoomAddress => _currentState == RoomState.Host ? _network.GetLocalIP() : _netMgr.networkAddress;
        private string RoomEndpoint => $"{RoomAddress}:{_network.GetCurrentPort()}";

        private int LobbyCapacity => RoomLobbyRules.Capacity(CurrentSpawnZoneCount(), _netMgr != null ? _netMgr.maxPlayers : 6);

        private void ToggleSelfReady()
        {
            if (isClosing || _currentState == RoomState.DisconnectedClient) return;
            string id = _playerManager.SelfPlayerID;
            if (_playerManager.GetPlayerInfo(id) != null)
                EventBusHub.Instance.Send(new ToggleReadyRequestEvent { TargetPlayerID = id });
        }
        #region PlayerManager evt

        void OnPlayerCountChanged(int count)
        {
            if (_currentState != RoomState.DisconnectedClient) RefreshRoomVisuals();
        }

        void OnPlayerInfoUpdated(string playerID, PlayerInfo updatedInfo)
        {
            if (_currentState == RoomState.DisconnectedClient) return;
            if (_playerRows.TryGetValue(playerID, out var rowUI)) rowUI.RefreshFromPlayerInfo(updatedInfo);
            else RefreshPlayerList();
            RefreshLobbyActions();
            // 出生点/颜色变化 → 地图预览标记同步（轻刷新——纹理/标记零重建）
            mapPreview?.RefreshPlayersOnly(_playerManager?.GetAllPlayers());
        }

        #endregion

        #region UI 更新

        void UpdateRoomPanel()
        {
            if (_roomIP != null)
            {
                _roomIP.ClearAllEntries();
                _roomIP.AddStaticEntry(RoomEndpoint);
            }

            if (_roomPort != null)
            {
                _roomPort.ClearAllEntries();
                _roomPort.AddStaticEntry($":{_network.GetCurrentPort()}");
            }

            if (_roomBoard != null && boardDropdown && boardDropdown.options.Count > boardDropdown.value)
            {
                _roomBoard.ClearAllEntries();
                _roomBoard.AddStaticEntry(boardDropdown.options[boardDropdown.value].text);
            }
            mapRulesText.SetSingleEntry(new LocalizedString("UIText", "Coop_MapRules"));
            mapRulesText.AddStaticEntry($" · {LobbyCapacity}");
            mapRulesText.AddEntry(new LocalizedString("UIText", "Coop_SeatsUnit"));
        }

        /// <summary>房间可视件全量刷新（名册行+地图预览）——状态切换/地图变化/名册增删统一入口
        /// （2026-10-11 联机批：行出生点选项数与预览标记都吃当前权威地图）</summary>
        internal void RefreshRoomVisuals()
        {
            RefreshPlayerList();
            mapPreview?.Refresh(GetSelectedMapConfig(), _playerManager?.GetAllPlayers());
            RefreshLobbyActions();
        }

        void RefreshPlayerList()
        {
            if (_playerManager == null) return;
            int zoneCount = CurrentSpawnZoneCount();
            var players = _playerManager.GetAllPlayers().OrderByDescending(p => p.IsHost).ThenBy(p => p.IsAI).ThenBy(p => p.PlayerID, System.StringComparer.Ordinal).ToList();
            var ids = new HashSet<string>(players.Select(p => p.PlayerID));
            foreach (string id in _playerRows.Keys.Where(id => !ids.Contains(id)).ToList())
            {
                var row = _playerRows[id];
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
                _playerRows.Remove(id);
            }
            foreach (var player in players)
            {
                if (!_playerRows.TryGetValue(player.PlayerID, out var row))
                {
                    row = Instantiate(playerRowPrefab, playerListContent).GetComponent<PlayerRowView>();
                    _playerRows.Add(player.PlayerID, row);
                    row.Setup(player, zoneCount);
                }
                else { row.SetSpawnZoneCount(zoneCount); row.RefreshFromPlayerInfo(player); }
                row.transform.SetAsLastSibling();
            }
            int emptyCount = Mathf.Max(0, LobbyCapacity - players.Count);
            while (_emptySeats.Count < emptyCount)
            {
                var seat = Instantiate(emptySeatPrefab, playerListContent);
                seat.GetComponent<Button>().onClick.AddListener(OnAddAIPlayerClick);
                _emptySeats.Add(seat);
            }
            for (int i = 0; i < _emptySeats.Count; i++)
            {
                _emptySeats[i].SetActive(i < emptyCount);
                _emptySeats[i].GetComponent<Button>().interactable = _currentState == RoomState.Host;
                _emptySeats[i].transform.SetAsLastSibling();
            }
        }

        private void RefreshLobbyActions()
        {
            if (_currentState == RoomState.DisconnectedClient || _playerManager == null) return;
            var players = _playerManager.GetAllPlayers().ToList();
            bool host = _currentState == RoomState.Host;
            var self = players.Find(p => p.PlayerID == _playerManager.SelfPlayerID);
            string block = RoomLobbyRules.StartBlock(players, LobbyCapacity, CurrentSpawnZoneCount());
            seatCountText.SetSingleEntry(new LocalizedString("UIText", "Coop_Seats"));
            seatCountText.AddStaticEntry($"  {players.Count} / {LobbyCapacity}");
            readinessText.SetSingleEntry(new LocalizedString("UIText", "Coop_Readiness"));
            readinessText.AddStaticEntry($"  {players.Count(p => p.IsReady || p.IsAI)} / {players.Count}");
            launchHint.SetSingleEntry(new LocalizedString("UIText", block ?? "Coop_AllReady"));
            if (startButton != null)
            {
                startButton.interactable = host ? block == null : self != null;
                _startGameText?.SetSingleEntry(new LocalizedString("UIText", host ? "StartGame" : self?.IsReady == true ? "Coop_CancelReady" : "Coop_Prepare"));
            }
            readyToggleButton.gameObject.SetActive(host);
            readyToggleButton.interactable = self != null;
            readyToggleText.SetSingleEntry(new LocalizedString("UIText", self?.IsReady == true ? "Coop_CancelReady" : "Coop_Prepare"));
            addAIPlayerButton.interactable = players.Count < LobbyCapacity;
            foreach (var seat in _emptySeats)
                if (seat.activeSelf) seat.GetComponent<Button>().interactable = host && players.Count < LobbyCapacity;
        }

        /// <summary>当前权威地图出生区数（出生下拉选项源；空图兜底 8=枚举上限）</summary>
        internal int CurrentSpawnZoneCount()
        {
            var map = GetSelectedMapConfig();
            return map != null && map.spawnZones != null ? Mathf.Min(8, map.spawnZones.Count) : 0;
        }

        void ClearPlayerList()
        {
            _playerRows.Clear();
            _emptySeats.Clear();
            if (playerListContent == null) return;
            for (int i = 0; i < playerListContent.childCount; i++)
            {
                playerListContent.GetChild(i).gameObject.SetActive(false);
                Destroy(playerListContent.GetChild(i).gameObject);
            }
        }

        #endregion
    }
}
