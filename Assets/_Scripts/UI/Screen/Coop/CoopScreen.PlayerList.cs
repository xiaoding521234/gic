// ==================== CoopScreen.PlayerList.cs（玩家行列表刷新 + 房间信息面板 + 地图预览联动） ====================
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Linq;
using GIC.Battle;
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
        [SerializeField] private LobbySeatSettings seatSettings;
        [SerializeField] private LobbySeatActions seatActions;

        private readonly Dictionary<string, PlayerRowView> _playerRows = new Dictionary<string, PlayerRowView>();
        internal const int VisibleSeatSlots = 8;
        private readonly List<LobbyVacantSeatView> _emptySeats = new List<LobbyVacantSeatView>();
        private string _selectedSeatId;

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
            mapViewButton.onClick.AddListener(ToggleBattlefieldView);
            copyAddressText.SetSingleEntry(new LocalizedString("UIText", "Coop_CopyAddress"));
            profileButtonText.SetSingleEntry(new LocalizedString("UIText", "Profile_Title"));
            refreshServersText.SetSingleEntry(new LocalizedString("UIText", "Coop_Refresh"));
        }

        private string RoomAddress => _currentState == RoomState.Host ? _network.GetLocalIP() : _netMgr.networkAddress;
        private string RoomEndpoint => $"{RoomAddress}:{_network.GetCurrentPort()}";

        private int LobbyCapacity => RoomLobbyRules.Capacity(CurrentSpawnZoneCount(), _netMgr != null ? _netMgr.maxPlayers : 6);

        private void ToggleSelfReady()
        {
            if (isClosing || _currentState != RoomState.ConnectedClient) return;
            string id = _playerManager.SelfPlayerID;
            if (RoomLobbyRules.RequiresReady(_playerManager.GetPlayerInfo(id)))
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
            if (_playerRows.TryGetValue(playerID, out var rowUI))
                rowUI.RefreshFromPlayerInfo(updatedInfo, CanManageSeat(updatedInfo));
            else RefreshPlayerList();
            if (playerID == _selectedSeatId) PresentSelectedSeat(updatedInfo);
            if (playerID == seatActions.TargetId) seatActions.Refresh(_playerManager.SelfPlayerID, updatedInfo);
            RefreshLobbyActions();
            if (mapPreview.isActiveAndEnabled)
                mapPreview.RefreshPlayersOnly(_playerManager.GetAllPlayers());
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

            var map = GetSelectedMapConfig();
            _roomBoard?.SetSingleEntry(map == null ? "—" : string.IsNullOrEmpty(map.mapName) ? map.name : map.mapName);
            mapRulesText.SetSingleEntry(new LocalizedString("UIText", "Coop_TeamChoices"));
            mapRulesText.AddStaticEntry($" · {LobbyCapacity}");
            mapRulesText.AddEntry(new LocalizedString("UIText", "Coop_SeatsUnit"));
        }

        /// <summary>房间可视件全量刷新（名册行+地图预览）——状态切换/地图变化/名册增删统一入口
        /// （2026-10-11 联机批：行出生点选项数与预览标记都吃当前权威地图）</summary>
        internal void RefreshRoomVisuals()
        {
            RefreshPlayerList();
            RefreshBattlefieldView();
            RefreshLobbyActions();
        }

        void RefreshPlayerList()
        {
            if (_playerManager == null) return;
            var players = _playerManager.GetAllPlayers().OrderByDescending(p => p.IsHost).ThenBy(p => p.IsAI).ThenBy(p => p.PlayerID, System.StringComparer.Ordinal).ToList();
            var ids = new HashSet<string>(players.Select(p => p.PlayerID));
            if (seatActions.TargetId != null && !ids.Contains(seatActions.TargetId)) seatActions.DismissImmediately();
            foreach (string id in _playerRows.Keys.Where(id => !ids.Contains(id)).ToList())
            {
                var row = _playerRows[id];
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
                _playerRows.Remove(id);
            }
            string self = _playerManager.SelfPlayerID;
            foreach (var player in players)
            {
                if (!_playerRows.TryGetValue(player.PlayerID, out var row))
                {
                    row = Instantiate(playerRowPrefab, playerListContent).GetComponent<PlayerRowView>();
                    _playerRows.Add(player.PlayerID, row);
                    row.Setup(player.PlayerID, SelectSeat, ShowSeatActions);
                }
                row.RefreshFromPlayerInfo(player, CanManageSeat(player));
                row.transform.SetAsLastSibling();
            }
            int openCount = Mathf.Max(0, LobbyCapacity - players.Count);
            int visibleCount = Mathf.Max(0, VisibleSeatSlots - players.Count);
            while (_emptySeats.Count < visibleCount)
            {
                var seat = Instantiate(emptySeatPrefab, playerListContent).GetComponent<LobbyVacantSeatView>();
                seat.Bind(OnAddAIPlayerClick);
                _emptySeats.Add(seat);
            }
            for (int i = 0; i < _emptySeats.Count; i++)
            {
                var seat = _emptySeats[i];
                seat.gameObject.SetActive(i < visibleCount);
                if (i >= visibleCount) continue;
                seat.Present(i < openCount, _currentState == RoomState.Host);
                seat.transform.SetAsLastSibling();
            }
            if (_selectedSeatId == null || !ids.Contains(_selectedSeatId))
                _selectedSeatId = ids.Contains(self) ? self : null;
            PresentSelectedSeat(_selectedSeatId == null ? null : _playerManager.GetPlayerInfo(_selectedSeatId));
        }

        private void SelectSeat(string id)
        {
            if (isClosing || _currentState == RoomState.DisconnectedClient || !_playerRows.ContainsKey(id)) return;
            _selectedSeatId = id;
            PresentSelectedSeat(_playerManager.GetPlayerInfo(id));
        }

        private bool CanManageSeat(PlayerInfo target) => _currentState == RoomState.Host
            && RoomLobbyRules.CanKickSeat(_playerManager.SelfPlayerID, target);

        private void ShowSeatActions(string id, RectTransform anchor)
        {
            if (!IsRoomViewActive || !_playerRows.ContainsKey(id)) return;
            var target = _playerManager.GetPlayerInfo(id);
            if (!CanManageSeat(target)) return;
            seatSettings.DismissDropdowns();
            seatActions.Open(_playerManager.SelfPlayerID, target, anchor, OnSeatAction);
        }

        private void OnSeatAction(string id, bool reminder)
        {
            if (!IsRoomViewActive || !_playerRows.ContainsKey(id)) return;
            var target = _playerManager.GetPlayerInfo(id);
            if (!CanManageSeat(target)) return;
            if (!reminder)
            {
                EventBusHub.Instance.Send(new KickPlayerRequestEvent { TargetPlayerID = id });
                return;
            }

            if (!RoomLobbyRules.CanRemindSeat(_playerManager.SelfPlayerID, target)) return;
            string key = _roomManager?.SendReadyReminder(id);
            if (key != null) PopupManager.Instance?.ShowToast(new LocalizedString("UIText", key));
        }

        private void PresentSelectedSeat(PlayerInfo player)
        {
            foreach (var pair in _playerRows) pair.Value.SetSelected(pair.Key == player?.PlayerID);
            string actor = _playerManager.SelfPlayerID;
            string target = player?.PlayerID;
            bool host = _currentState == RoomState.Host;
            bool canEdit = RoomLobbyRules.CanEdit(actor, target, selfOnly: !host);
            seatSettings.Present(player, CurrentSpawnZoneCount(), canEdit, player?.IsAI == true && CanManageSeat(player));
        }

        private void RefreshLobbyActions()
        {
            if (_currentState == RoomState.DisconnectedClient || _playerManager == null) return;
            var players = _playerManager.GetAllPlayers().ToList();
            bool host = _currentState == RoomState.Host;
            var self = players.Find(p => p.PlayerID == _playerManager.SelfPlayerID);
            string block = RoomLobbyRules.StartBlock(players, LobbyCapacity, CurrentSpawnZoneCount());
            seatCountText.SetSingleEntry(new LocalizedString("UIText", "Coop_ReadyArea"));
            seatCountText.AddStaticEntry($"  {players.Count} / {LobbyCapacity}");
            int guests = players.Count(RoomLobbyRules.RequiresReady);
            readinessText.gameObject.SetActive(guests > 0);
            if (guests > 0)
            {
                readinessText.SetSingleEntry(new LocalizedString("UIText", "Coop_GuestReadiness"));
                readinessText.AddStaticEntry($"  {players.Count(p => RoomLobbyRules.RequiresReady(p) && p.IsReady)} / {guests}");
            }
            launchHint.SetSingleEntry(new LocalizedString("UIText", block ?? (host ? "Coop_ReadyToLaunch" : "Coop_WaitForHostStart")));
            if (startButton != null) startButton.interactable = host && block == null;
            readyToggleButton.interactable = !host && RoomLobbyRules.RequiresReady(self);
            if (!host)
                readyToggleText.SetSingleEntry(new LocalizedString("UIText", self?.IsReady == true ? "Coop_CancelReady" : "Coop_Prepare"));
            addAIPlayerButton.interactable = players.Count < LobbyCapacity;
        }

        /// <summary>当前权威地图出生区数（出生下拉选项源；空图兜底 8=枚举上限）</summary>
        internal int CurrentSpawnZoneCount()
        {
            var map = GetSelectedMapConfig();
            return map != null && map.spawnZones != null ? Mathf.Min(8, map.spawnZones.Count) : 0;
        }

        void ClearPlayerList()
        {
            seatActions.DismissImmediately();
            _playerRows.Clear();
            _emptySeats.Clear();
            _selectedSeatId = null;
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
