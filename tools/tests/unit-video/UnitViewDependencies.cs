// Game-only dependencies for compiling the complete view against genuine engine assemblies.
// No UnityEngine types are replaced in this compilation pass.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.UI { }
namespace GIC.Framework
{
    public sealed class AudioManager
    {
        public static AudioManager Instance;
        public void PlaySFXOneShot(AudioClip clip, float volume) { }
    }
}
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
    public enum UnitName { FavoniusBanner, GoodHunter, AlchemyWorkshop, FavoniusCathedral, KnightsOfFavonius, ProtocolCore }
    public class UnitState
    {
        public bool isUnderConstruction;
        public int hp, constructionStartTick, constructionFinishTick, constructionStep;
    }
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
    public sealed class BattleBoard : MonoBehaviour
    {
        public object Map;
        public bool UsesPaintedSurface;
        public float GetUnitSurfaceHeightAtWorld(float x, float z, bool followsSurface) => 0f;
        public float GetFootprintHeight(float x, float z, float radius) => 0f;
    }
    public class RTSFlowController { public const int BattleClockStartMinutes = 360; }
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
        public const int AvatarSortingOrder = 10, BaseDiscSortingOrder = -1, TicksPerSecond = 20, BattleClockMinutesPerSecond = 1;
    }
    public static class BattleViewTween { public static IEnumerator Over(float duration, Action<float> step) => null; }
    public class BuildingModelView : MonoBehaviour
    {
        public float DisplayHeight;
        public float FootprintRadius;
        public bool IsVisible;
        public static BuildingModelView Create(Transform parent, GameObject model, float width) => null;
        public void SetVisible(bool visible) { }
        public void SetTint(Color color) { }
        public void SetStructurePose(float height, Vector3 lean) { }
        public void SetStructureSurface(float wear, float repair, float hit, bool building, float collapseLight = 1f) { }
        public Vector3 WorkFrontPoint(float side) => Vector3.zero;
        public void SetNightEmission(float factor) { }
        public void SetDissolveAlpha(float alpha) { }
        public bool TryGetWorldCorners(Vector3[] corners) => false;
    }
    public static class BattleViewFactory
    {
        internal const float StandeeTiltDegrees = 55f;
        public static Shader ChromaKeyShader => null;
        public static Material DiscOutlineMaterial => null;
        public static Sprite SoulGlowSprite() => null;
        public static Material CreateChromaKeyMaterial() => null;
        public static Material CreateTransparentUnlitMaterial(Color color) => null;
        public static GameObject CreateDisc(Transform parent, string name, Material material) => null;
        public static GameObject CreateRing(Transform parent, string name, Material material) => null;
    }
}
