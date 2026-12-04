using GIC.Data;
using UnityEngine;

namespace GIC.UI
{
    public sealed class PlayerAvatarView : MonoBehaviour
    {
        [SerializeField] private CircularPortraitImage portrait;
        [SerializeField] private PlayerAvatarFrameGraphic frame;
        private static UnitConfig _units;
        public static UnitConfig Units => _units != null ? _units : (_units = Resources.Load<UnitConfig>("Configs/UnitConfig"));

        public void Show(PlayerProfile profile)
        {
            int id = profile?.avatarId ?? (int)UnitName.Amber;
            if (portrait != null) MissingImageGuard.Assign(portrait, PlayerProfileCatalog.Portrait(Units, id));
            if (frame != null) frame.SetFrame(profile?.frameId ?? "traveler");
        }
    }
}
