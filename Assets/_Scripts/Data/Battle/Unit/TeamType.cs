namespace GIC.Data
{


    /// <summary>
    /// 对局实际队伍 A 至 I；Independent 仅用于房间选择。
    /// </summary>
    public enum TeamType
    {
        A = 0,
        B = 1,
        C = 2,
        D = 3,
        E = 4,
        F = 5,
        G = 6,
        H = 7,
        I = 8,
        Independent = 9,
    }

    internal static class TeamTypeExtensions
    {
        internal static bool IsBattleTeam(this TeamType team)
            => (int)team >= (int)TeamType.A && (int)team <= (int)TeamType.I;
    }
}
