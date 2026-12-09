using System;
using System.Collections.Generic;

namespace GIC.Data
{
    /// <summary>货仓周期补货方式。AllEligible=所有未满商品各补一张；RandomOneEligible=从未满商品中随机补一张。</summary>
    public enum BuildingRestockMode
    {
        AllEligible = 0,
        RandomOneEligible = 1,
    }

    /// <summary>建筑升级效果类型。执行层按类型读取统一的数值、半径和时间字段。</summary>
    public enum BuildingUpgradeEffectKind
    {
        None = 0,
        CoreRestockAcceleration = 1,
        CorePeriodicResources = 2,
        CoreVisionExposure = 3,
        BannerRange = 4,
        BannerEnergy = 5,
        RestaurantStamina = 6,
        RestaurantRandomCard = 7,
        AlchemyMora = 8,
        AlchemyPurchaseRefund = 9,
        CathedralHealing = 10,
        CathedralOverflowSanity = 11,
    }

    /// <summary>单种商品的完工补货与每座完工建筑提供的储备上限。</summary>
    [Serializable]
    public class BuildingStockCardConfig
    {
        public CardId card;
        public int initialStock = 1;
        public int stockCap = 1;
    }

    /// <summary>建筑实例升级选项。mutexGroup 非空且相同的选项在同一建筑上互斥。</summary>
    [Serializable]
    public class BuildingUpgradeConfig
    {
        public string optionId = "A";
        public int cost;
        public string mutexGroup;
        public BuildingUpgradeEffectKind effect;
        public int value;
        public int secondaryValue;
        public int radiusCm;
        public int durationSeconds;
    }

    /// <summary>
    /// 建筑经营配置。货仓按玩家与建筑类型共享；每座完工建筑贡献一份 stockCap。
    /// completionGiftCards 在完工时直接以 0 摩拉部署来源加入手牌，不进入货仓。
    /// </summary>
    [Serializable]
    public class BuildingCommercialConfig
    {
        public List<BuildingStockCardConfig> stockCards = new List<BuildingStockCardConfig>();
        public int restockIntervalSeconds;
        public BuildingRestockMode restockMode;
        public List<CardId> completionGiftCards = new List<CardId>();
        public List<BuildingUpgradeConfig> upgrades = new List<BuildingUpgradeConfig>();
    }
}
