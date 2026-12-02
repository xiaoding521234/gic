using GIC.Data;

namespace GIC.Battle
{
    internal static class BattleHudStatus
    {
        internal static bool CanParticipate(BattlePhase phase, bool eliminated, BattleOverMessage result)
            => phase == BattlePhase.Selecting && !eliminated && result == null;

        internal static string TipKey(string actionTip, bool editing, BattlePhase phase, bool eliminated,
            BattleOverMessage result, TeamType myTeam)
        {
            if (editing) return "Battle_LayoutHint";
            if (result != null)
                return result.IsDraw ? "Battle_Draw" : (TeamType)result.winnerTeam == myTeam ? "Battle_Victory" : "Battle_Defeat";
            if (phase == BattlePhase.Finished) return "Battle_Finished";
            return eliminated ? "Battle_EliminatedSpectating" : actionTip;
        }
    }
}
