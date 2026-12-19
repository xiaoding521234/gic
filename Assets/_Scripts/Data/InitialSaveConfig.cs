using System;
using System.Collections.Generic;
using UnityEngine;
namespace GIC.Data
{


    /// <summary>
    /// 初始存档配置 — 新档的初始卡牌/货币/卡组数据源（2026-09-05 外置，取代旧 PlayerSaveData.InitCards 硬编码）。
    /// 消费方：SaveManager.ApplyInitialData（CreateNewSave 路径）。资产：Resources/Configs/InitialSaveConfig.asset。
    /// 每条目直接声明 unit/item + 数量 + 所属卡组——无列表顺序依赖，调条目顺序不再引发卡组错乱（旧魔法索引根除）。
    /// </summary>
    [CreateAssetMenu(fileName = "InitialSaveConfig", menuName = "Game/InitialSaveConfig")]
    public class InitialSaveConfig : ScriptableObject
    {
        [Serializable]
        public class UnitEntry
        {
            public UnitName unit = UnitName.Paimon;
            [Min(0)] public int count = 1;
            [InspectorName("所属卡组")] public List<int> decks = new List<int>();
        }

        [Serializable]
        public class ItemEntry
        {
            public ItemName item = ItemName.Mora;
            [Min(0)] public int count = 1;
            [InspectorName("所属卡组")] public List<int> decks = new List<int>();
        }

        [Header("初始角色")]
        [InspectorName("角色条目")]
        public List<UnitEntry> initialUnits = new List<UnitEntry>();

        [Header("初始物品")]
        [InspectorName("物品条目")]
        public List<ItemEntry> initialItems = new List<ItemEntry>();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>开发测试物资条目 — 只发数量、不入卡组（测试便利用，正式版整块编译剔除）</summary>
        [Serializable]
        public class DevTestItemEntry
        {
            public ItemName item = ItemName.Mora;
            [Min(0)] public int count = 1;
        }

        [Header("开发测试（仅编辑器/开发构建生效）")]
        [Tooltip("仅 UNITY_EDITOR/DEVELOPMENT_BUILD 建档时额外发放的测试物资（AddItemCount 合并语义）；正式版编译整块剔除，正式拍板（如命运之缘新档 0/0）不受影响。只发数量不入卡组。测试物资写这里，勿写进上面的正式条目。")]
        [InspectorName("开发测试物品")]
        public List<DevTestItemEntry> devTestItems = new List<DevTestItemEntry>();
#endif

        [Header("默认卡组")]
        [InspectorName("初始选中的卡组")]
        public int defaultDeck = 1;

        [Serializable]
        public class DeckNameEntry
        {
            public int deckId = 0;
            public string name = "";
        }

        [Header("初始卡组名")]
        [Tooltip("新档卡组自定义名（deckId 直接寻址，无条目顺序依赖；未列出的卡组保持未命名，UI 显示本地化默认「卡组N」）。超长在建档时按 CardManager.MaxDeckNameLength 截断。")]
        [InspectorName("卡组命名条目")]
        public List<DeckNameEntry> initialDeckNames = new List<DeckNameEntry>();

        [Serializable]
        public class DeckOrderEntry
        {
            public int deckId = 0;
            public List<CardId> cards = new List<CardId>();
        }

        [Header("初始卡组发牌顺序")]
        [Tooltip("新档卡组内部发牌顺序（写入 SaveProgress.deckCardOrders，CardDeck.ApplyOrder 消费）；未列出的卡组沿用默认排序。")]
        [InspectorName("卡组顺序条目")]
        public List<DeckOrderEntry> initialDeckOrders = new List<DeckOrderEntry>();
    }
}
