using System;
using System.Collections.Generic;
using UnityEngine;

namespace GIC.Data
{
    public enum BattleLandformKind { Rise, Escarpment, Trail, Shoal, Basin }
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

    /// <summary>与玩法格独立的景观资产。坐标单位为米，以战场西南角为 (0, 0)，可编辑场外布景。</summary>
    [CreateAssetMenu(menuName = "Game/Battle Landscape", fileName = "BattleLandscape")]
    public sealed class BattleLandscapeProfile : ScriptableObject
    {
        [Header("场外景观")]
        [Range(0, 24)] public int backdropMetres;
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

        [Header("地貌和道具笔划")]
        public List<BattleLandform> landforms = new List<BattleLandform>();
        public List<BattleSceneryPatch> scenery = new List<BattleSceneryPatch>();
    }
}
