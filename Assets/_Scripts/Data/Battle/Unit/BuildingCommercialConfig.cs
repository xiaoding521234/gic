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
    /// 建筑产卡沿用配置里的品种；现役循环牌库按手牌组轮换计数，旧货仓仍读取秒数与库存。
    /// completionGiftCards 仅标记完工批次的品种，循环牌库同样需要为该批卡支付摩拉。
    /// </summary>
    [Serializable]
    public class BuildingCommercialConfig
    {
        public List<BuildingStockCardConfig> stockCards = new List<BuildingStockCardConfig>();
        public int restockIntervalSeconds;
        /// <summary>现役产卡的常规周期，单位为所属玩家的有效手牌组轮换次数；0=无周期产线。</summary>
        public int productionGroupInterval;
        /// <summary>首次产卡所需轮换数；0=沿用常规周期。达到产出上限的轮换不计入。</summary>
        public int initialProductionGroupInterval;
        /// <summary>牌库与当前手牌中同种待购 Produced 卡的上限；已购及普通来源不计，0=沿用每座建筑一张的默认上限。</summary>
        public int productionDeckCap;
        public BuildingRestockMode restockMode;
        public List<CardId> completionGiftCards = new List<CardId>();
        public List<BuildingUpgradeConfig> upgrades = new List<BuildingUpgradeConfig>();
    }
}
