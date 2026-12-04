using System;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Data
{
    /// <summary>玩家外观独立于战斗角色；网络只传稳定 ID，不传资源路径或图片。</summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        public int avatarId = (int)UnitName.Amber;
        public string frameId = "traveler";

        public PlayerProfile Copy() => new PlayerProfile { avatarId = avatarId, frameId = frameId };

        public void EnsureValid()
        {
            if (!Enum.IsDefined(typeof(UnitName), avatarId)) avatarId = (int)UnitName.Amber;
            frameId = PlayerProfileCatalog.IsKnownFrame(frameId) ? frameId : "traveler";
        }
    }

    /// <summary>外观目录：复用角色裸头像，但由专用圆形控件呈现，不修改角色头像牌。</summary>
    public static class PlayerProfileCatalog
    {
        public static readonly string[] FrameIds = { "none", "traveler", "wind", "tide", "starlight" };

        public static bool IsKnownFrame(string id) => Array.IndexOf(FrameIds, id) >= 0;

        public static bool IsAvailableAvatar(UnitConfig config, int id)
        {
            if (config == null) return false;
            foreach (var unit in config.unitDataList)
                if (unit != null && (int)unit.unitName == id && HasPortrait(unit))
                    return true;
            return false;
        }

        public static List<UnitConfig.UnitData> Avatars(UnitConfig config)
        {
            var result = new List<UnitConfig.UnitData>();
            var seen = new HashSet<int>();
            if (config != null)
                foreach (var unit in config.unitDataList)
                    if (unit != null && HasPortrait(unit) && seen.Add((int)unit.unitName))
                        result.Add(unit);
            return result;
        }

        public static PlayerProfile Normalize(PlayerProfile profile, UnitConfig config)
        {
            var copy = profile?.Copy() ?? new PlayerProfile();
            copy.EnsureValid();
            if (!IsAvailableAvatar(config, copy.avatarId))
            {
                var avatars = Avatars(config);
                copy.avatarId = IsAvailableAvatar(config, (int)UnitName.Amber) ? (int)UnitName.Amber
                    : avatars.Count > 0 ? (int)avatars[0].unitName : (int)UnitName.Amber;
            }
            return copy;
        }

        public static Sprite Portrait(UnitConfig config, int id)
        {
            if (config != null)
                foreach (var unit in config.unitDataList)
                    if (unit != null && (int)unit.unitName == id && HasPortrait(unit))
                        return unit.avatar;
            return null;
        }

        private static bool HasPortrait(UnitConfig.UnitData unit)
            => unit.unitType == UnitType.Character && unit.avatar != null
                && !string.Equals(unit.avatar.name, "null", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(unit.avatar.name, "missing_image", StringComparison.OrdinalIgnoreCase);
    }
}
