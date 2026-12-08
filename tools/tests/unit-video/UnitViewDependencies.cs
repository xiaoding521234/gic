// Game-only dependencies for compiling the complete view against genuine engine assemblies.
// No UnityEngine types are replaced in this compilation pass.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.UI { }
namespace GIC.Tool
{
    public static class MissingImageGuard { public static Sprite Ensure(Sprite value) => value; }
}
namespace GIC.Data
{
    public struct BattleCell { }
    public enum TeamType { A, B }
    public enum ElementType { Physical }
    public enum BattleDimension { MainWorld, LeyLine }
    public class BuffState
    {
        public int type, level, remainingTurns, sourceSkillId;
        public string buffKey, sourceUnitId;
    }
    public class BattlePalette
    {
        public static BattlePalette Instance;
        public Color 灵魂蓝, 立牌尸体灰, 冻结冰色, 受击闪红;
    }
}
namespace GIC.Battle
{
    internal static class BattleTerrainSurface { internal static float Hash01(int x, int z, int salt) => 0.5f; }
    public partial class BattleHud
    {
        private string _selectedUnitId, _myPlayerId;
        private BattleSession _session;
        private UnitView _skillVideoWarmView;
        private enum SkillType { Normal }
        private sealed class SkillButtonDef { internal bool IsMove; internal SkillType type; }
        private sealed class SkillData { internal SkillType skillType; internal VideoClip 当前动作片; }
        private sealed class BattleSession { internal PlayerView Player; }
        private sealed class PlayerView { internal IReadOnlyDictionary<string, UnitView> Views; }
        private SkillData GetSelectedSkillData(SkillButtonDef def) => null;
    }
    public static class BattleCommand { public const int EquipKindWeapon = 0, EquipKindAccessory = 1; }
    public static class BattleMetrics
    {
        public const float UnitCylinderDiameter = 0.42f;
        public const int AvatarSortingOrder = 10, BaseDiscSortingOrder = -1;
    }
    public static class BattleViewTween { public static IEnumerator Over(float duration, Action<float> step) => null; }
    public class BuildingModelView : MonoBehaviour
    {
        public float DisplayHeight;
        public bool IsVisible;
        public static BuildingModelView Create(Transform parent, GameObject model, float width) => null;
        public void SetVisible(bool visible) { }
        public void SetTint(Color color) { }
        public void SetNightEmission(float factor) { }
        public void SetDissolveAlpha(float alpha) { }
        public bool TryGetWorldCorners(Vector3[] corners) => false;
    }
    public static class BattleViewFactory
    {
        public static Shader ChromaKeyShader => null;
        public static Material DiscOutlineMaterial => null;
        public static Sprite SoulGlowSprite() => null;
        public static Material CreateChromaKeyMaterial() => null;
        public static Material CreateTransparentUnlitMaterial(Color color) => null;
        public static GameObject CreateDisc(Transform parent, string name, Material material) => null;
        public static GameObject CreateRing(Transform parent, string name, Material material) => null;
    }
}
