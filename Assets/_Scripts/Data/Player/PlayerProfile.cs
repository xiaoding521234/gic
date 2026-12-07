using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;

namespace GIC.Data
{
    /// <summary>玩家外观独立于战斗角色；网络只传稳定 ID，不传资源路径或图片。</summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        public int avatarId = (int)UnitName.Amber;
        public string frameId = "traveler";
        public string titleId = PlayerTitleCatalog.DefaultId;

        public PlayerProfile Copy() => new PlayerProfile { avatarId = avatarId, frameId = frameId, titleId = titleId };

        public void EnsureValid()
        {
            if (!Enum.IsDefined(typeof(UnitName), avatarId)) avatarId = (int)UnitName.Amber;
            frameId = PlayerProfileCatalog.IsKnownFrame(frameId) ? frameId : "traveler";
            if (!PlayerTitleCatalog.TryGetUnit(titleId, out _)) titleId = PlayerTitleCatalog.DefaultId;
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
            copy.titleId = PlayerTitleCatalog.Normalize(copy.titleId, config);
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

    /// <summary>称号以来源命名空间和稳定 ID 存储；联机同步 ID，不同步译文或解锁凭证。</summary>
    public static class PlayerTitleCatalog
    {
        private const string UnitPrefix = "unit:";
        public const string DefaultId = UnitPrefix + "3001";

        public static string ForUnit(UnitName unit) => UnitPrefix + ((int)unit).ToString(CultureInfo.InvariantCulture);

        internal static bool TryGetUnit(string id, out UnitName unit)
        {
            unit = default;
            if (id == null || !id.StartsWith(UnitPrefix, StringComparison.Ordinal)
                || !int.TryParse(id.AsSpan(UnitPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                || !Enum.IsDefined(typeof(UnitName), number)) return false;
            unit = (UnitName)number;
            return ForUnit(unit) == id;
        }

        public static string Normalize(string id, UnitConfig config)
            => TryGetUnit(id, out var unit) && IsCharacter(config, unit) ? id : DefaultId;

        public static List<string> Unlocked(UnitConfig config, IEnumerable<int> ownedUnitIds)
        {
            var titles = new List<string> { DefaultId };
            if (ownedUnitIds == null) return titles;
            foreach (int id in new SortedSet<int>(ownedUnitIds))
            {
                var unit = (UnitName)id;
                if (unit != UnitName.Amber && IsCharacter(config, unit)) titles.Add(ForUnit(unit));
            }
            return titles;
        }

        public static UnitName Character(string id) => TryGetUnit(id, out var unit) ? unit : UnitName.Amber;

        public static LocalizedString Label(string id) => new LocalizedString("UnitTitle", Character(id).ToString());

        private static bool IsCharacter(UnitConfig config, UnitName unit)
            => config != null && config.TryGetUnitData(unit, out var data) && data?.unitType == UnitType.Character;
    }
}
