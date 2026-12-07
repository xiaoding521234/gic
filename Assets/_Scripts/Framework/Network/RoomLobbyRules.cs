using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Data;

namespace GIC.Framework
{
    /// <summary>房间规则单源：席位、开局提示和服务端请求校验共用，UI 不决定权限。</summary>
    public static class RoomLobbyRules
    {
        public static int Capacity(int spawnZones, int networkLimit)
            => Math.Max(0, Math.Min(8, Math.Min(spawnZones, networkLimit)));

        public static bool RequiresReady(PlayerInfo player) => player != null && !player.IsHost && !player.IsAI;

        public static bool CanKickSeat(string actorId, PlayerInfo target)
            => actorId == PlayerID.Host && target != null && !string.IsNullOrEmpty(target.PlayerID)
                && target.PlayerID != actorId && !target.IsHost;

        public static bool CanRemindSeat(string actorId, PlayerInfo target)
            => CanKickSeat(actorId, target) && RequiresReady(target) && !target.IsReady;

        public static bool IsTeamChoice(TeamType team) => team is TeamType.A or TeamType.B or TeamType.Independent;

        public static bool CanEdit(string actorId, string targetId, bool hostOnly = false, bool selfOnly = false)
        {
            if (string.IsNullOrEmpty(actorId) || actorId == PlayerID.Unknown || actorId == PlayerID.Offline
                || string.IsNullOrEmpty(targetId)) return false;
            if (selfOnly) return actorId == targetId;
            return actorId == PlayerID.Host || (!hostOnly && actorId == targetId);
        }

        public static string StartBlock(IReadOnlyCollection<PlayerInfo> players, int capacity, int spawnZones = -1)
        {
            if (capacity < 2) return "Coop_NoUsableMap";
            if (players.Count > capacity) return "Coop_PlayerLimitExceeded";
            if (players.Any(p => (int)p.SpawnPosition < 0 || (int)p.SpawnPosition > (spawnZones < 0 ? capacity : spawnZones)))
                return "Coop_InvalidSpawn";
            if (players.Where(p => p.SpawnPosition != SpawnPositionType.Random).GroupBy(p => p.SpawnPosition).Any(g => g.Count() > 1))
                return "Coop_SpawnConflict";
            if (players.Any(p => !Enum.IsDefined(typeof(PlayerColor), p.Color)) || players.GroupBy(p => p.Color).Any(g => g.Count() > 1))
                return "Coop_ColorConflict";
            if (players.Any(p => !IsTeamChoice(p.Team))) return "Coop_InvalidTeamChoice";
            int teams = players.Count(p => p.Team == TeamType.Independent)
                + (players.Any(p => p.Team == TeamType.A) ? 1 : 0)
                + (players.Any(p => p.Team == TeamType.B) ? 1 : 0);
            if (teams < 2) return "Coop_NeedOpponents";
            if (players.Any(p => RequiresReady(p) && !p.IsReady)) return "Coop_GuestsNeedReady";
            return null;
        }
    }
}
