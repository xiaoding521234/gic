using System;
using GIC.Battle;
using GIC.Data;
using Mirror;
using UnityEngine;

namespace GIC.Framework
{
    public partial class RoomManager
    {
        private UnitConfig _profileUnits;
        private UnitConfig ProfileUnits => _profileUnits != null ? _profileUnits : (_profileUnits = Resources.Load<UnitConfig>("Configs/UnitConfig"));

        public int RoomCapacity => CapacityFor(FindRoomMap(RoomMapConfigName));

        internal BattleMapConfig FindRoomMap(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Contains("/") || name.Contains("\\")) return null;
            return Resources.Load<BattleMapConfig>("Configs/" + name);
        }

        internal int CapacityFor(BattleMapConfig map)
            => RoomLobbyRules.Capacity(map?.spawnZones?.Count ?? 0, _networkManager != null ? _networkManager.maxPlayers : 6);

        public void ResetLobby()
        {
            ResetBattleExchange();
            RoomMapConfigName = BattleLaunchConfig.DefaultMapName;
            playerManager.ClearPlayers();
        }

        private bool CanEdit(BaseEvent request, string target, bool hostOnly = false, bool selfOnly = false)
            => NetworkServer.active && !IsBattleRoomLocked
                && RoomLobbyRules.CanEdit(request.SourcePlayerID, target, hostOnly, selfOnly)
                && playerManager.GetPlayerInfo(request.SourcePlayerID) != null
                && playerManager.GetPlayerInfo(target) != null;

        private bool ValidChange(BaseEvent request, string target)
        {
            if (request is SetTeamRequestEvent team) return team.Team == TeamType.A || team.Team == TeamType.B;
            if (request is SetColorRequestEvent color) return Enum.IsDefined(typeof(PlayerColor), color.Color);
            if (request is SetSpawnRequestEvent spawn)
                return (int)spawn.SpawnPosition >= 0 && (int)spawn.SpawnPosition <= Math.Min(8, FindRoomMap(RoomMapConfigName)?.spawnZones?.Count ?? 0);
            if (request is ToggleReadyRequestEvent) return playerManager.GetPlayerInfo(target)?.IsAI == false;
            if (request is SetAIConfigRequestEvent ai)
                return playerManager.GetPlayerInfo(target)?.IsAI == true && Enum.IsDefined(typeof(AIDifficulty), ai.AIDifficulty)
                    && Array.IndexOf(AIPersonas, ai.AIPersona) >= 0;
            return true;
        }

        private static readonly string[] AIPersonas = { "狂战士", "守城者", "经济家", "指挥官", "赌徒", "交涉家", "背叛者", "侦察家" };

        private void BroadcastPlayer(PlayerInfo player)
            => EventBusHub.Instance.Send(new UpdatePlayerInfoEvent { UpdatedInfo = player });

        private void ResetReadyAndBroadcast()
        {
            foreach (var player in playerManager.ResetHumanReadiness()) BroadcastPlayer(player);
        }

        private sealed class SetPlayerProfileHandler : IEventHandler<SetPlayerProfileRequestEvent>
        {
            private readonly RoomManager _room;
            public SetPlayerProfileHandler(RoomManager room) => _room = room;
            public bool CanHandle(SetPlayerProfileRequestEvent e) => NetworkServer.active;
            public void Handle(SetPlayerProfileRequestEvent e)
            {
                if (!_room.CanEdit(e, e.SourcePlayerID, selfOnly: true)) return;
                _room.playerManager.SetPlayerProfile(e.SourcePlayerID, PlayerProfileCatalog.Normalize(e.Profile, _room.ProfileUnits));
                _room.BroadcastPlayer(_room.playerManager.GetPlayerInfo(e.SourcePlayerID));
            }
        }
    }
}
