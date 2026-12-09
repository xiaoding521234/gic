using System;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Data
{
    // 保持旧资产的枚举值：0 的丘坡不再生效，1 的岩崖改作平面岩纹。
    public enum BattleLandformKind { None = 0, Rock = 1, Trail = 2, Shoal = 3, Basin = 4 }
    public enum BattleSceneryKind { JadeGrove, GoldenGrove, Scrub, Boulder, RiverStone, Waystone }

    [Serializable]
    public struct BattleLandform
    {
        public BattleLandformKind kind;
        public Vector2 center;
        public Vector2 radii;
        public float rotation;
        public float strength;
    }

    [Serializable]
    public struct BattleSceneryPatch
    {
        public BattleSceneryKind kind;
        public Vector2 center;
        public Vector2 radii;
        public float rotation;
        [Range(1, 64)] public int count;
        [Range(0.04f, 6f)] public float scale;
    }

    /// <summary>战区内的纯视觉景观。坐标单位为米，以战场西南角为 (0, 0)。</summary>
    [CreateAssetMenu(menuName = "Game/Battle Landscape", fileName = "BattleLandscape")]
    public sealed class BattleLandscapeProfile : ScriptableObject
    {
        [Header("植被")]
        public int seed = 1907;
        [Range(0.10f, 1.3f)] public float grassScale = 1f;
        [Range(0f, 1f)] public float grassCoverage = 1f;

        [Header("水下地形（不影响通行）")]
        [Range(0.6f, 5f)] public float shelfWidth = 2.2f;
        [Range(0.18f, 1.2f)] public float maximumDepth = 0.46f;
        [Range(0f, 1f)] public float waterClarity = 0.82f;
        [Range(0f, 1f)] public float shorePebbles = 0.43f;

        [Header("材质覆写（空则使用战场默认材质）")]
        public Material ground;
        public Material lake;
        public Material meadow;

        [Header("平面地貌、水深和道具笔划")]
        public List<BattleLandform> landforms = new List<BattleLandform>();
        public List<BattleSceneryPatch> scenery = new List<BattleSceneryPatch>();
    }
}
