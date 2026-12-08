using UnityEngine;
using UnityEngine.Localization;
using GIC.Tool;
namespace GIC.Data
{


    /// <summary>
    /// 技能标识枚举
    /// </summary>
    public enum SkillName
    {
        [InspectorName("无")]
        None = 0,

        #region 通用技能
        [InspectorName("步行")]
        Common_Walk = 1,

        [InspectorName("飞行")]
        Common_Fly = 2,

        [InspectorName("两栖")]
        Common_Amphibious = 3,
        #endregion

        #region 派蒙 (1001)
        [InspectorName("时间")]
        Paimon_Skill1 = 1001001,

        [InspectorName("空间")]
        Paimon_Skill2 = 1001002,

        #endregion


        #region 安柏 (3001)
        [InspectorName("飞行冠军")]
        Amber_FlyingChampion = 3001001,

        [InspectorName("一箭双丘丘")]
        Amber_DoubleShot = 3001002,

        [InspectorName("箭雨")]
        Amber_ArrowRain = 3001003,

        [InspectorName("百发百中")]
        Amber_Sharpshooter = 3001004,

        [InspectorName("全面侦查")]
        Amber_Scouting = 3001005,

        [InspectorName("一飞双采集！")]
        Amber_C1A_DoubleHarvest = 3001007,

        [InspectorName("敏锐感知")]
        Amber_C1B_KeenSenses = 3001008,

        [InspectorName("迷雾侦查")]
        Amber_C2A_FogScouting = 3001009,

        [InspectorName("是兔兔伯爵！")]
        Amber_C2B_BaronBunny = 3001010,

        [InspectorName("弱点侦查")]
        Amber_C3A_WeaknessScouting = 3001011,

        [InspectorName("循迹觅宝")]
        Amber_C3B_TreasureHunt = 3001012,
        #endregion

        #region 凯亚 (3002)
        [InspectorName("疾行")]
        Kaeya_Move = 3002006,

        [InspectorName("霜袭")]
        Kaeya_Frostgnaw = 3002001,

        [InspectorName("凛冽轮舞")]
        Kaeya_GlacialWaltz = 3002002,

        [InspectorName("隐藏的实力")]
        Kaeya_HiddenStrength = 3002003,

        [InspectorName("冷血之剑")]
        Kaeya_ColdBloodedBlade = 3002004,

        [InspectorName("饮霜")]
        Kaeya_C1A_Frostdrinker = 3002007,

        [InspectorName("霜锋夺势")]
        Kaeya_C1B_FrostTithe = 3002008,

        [InspectorName("削甲寒棱")]
        Kaeya_C2A_Rimebreaker = 3002009,

        [InspectorName("寒棱连舞")]
        Kaeya_C2B_FrostRefrain = 3002010,

        [InspectorName("凛冬封线")]
        Kaeya_C3A_WinterFront = 3002011,

        [InspectorName("碎霜回锋")]
        Kaeya_C3B_ThawingEdge = 3002012,
        #endregion

        #region 芭芭拉 (3003)
        [InspectorName("水之浅唱")]
        Barbara_WaterSerenade = 3003004,

        [InspectorName("闪耀奇迹")]
        Barbara_ShiningMiracle = 3003001,

        [InspectorName("心意注入")]
        Barbara_HeartfeltDevotion = 3003002,

        [InspectorName("元气迸发")]
        Barbara_VitalityBurst = 3003003,

        [InspectorName("疾行")]
        Barbara_Move = 3003006,

        [InspectorName("清沐和声")]
        Barbara_C1A_ClearHarmony = 3003007,

        [InspectorName("跃动水花")]
        Barbara_C1B_DancingDroplets = 3003008,

        [InspectorName("安可节拍")]
        Barbara_C2A_EncoreBeat = 3003009,

        [InspectorName("暖心歌谣")]
        Barbara_C2B_HeartfeltChorus = 3003010,

        [InspectorName("二重合唱")]
        Barbara_C3A_Duet = 3003011,

        [InspectorName("奇迹返场")]
        Barbara_C3B_MiracleEncore = 3003012,

        [InspectorName("歌声之环")]
        Barbara_C0_SongOfLife = 3003013,
        #endregion

        #region 丽莎 (3004)
        [InspectorName("指尖雷暴")]
        Lisa_VioletArc = 3004001,

        [InspectorName("蔷薇的雷光")]
        Lisa_LightningRose = 3004002,

        [InspectorName("蔷薇标记")]
        Lisa_RoseMark = 3004003,

        [InspectorName("脉冲的魔女")]
        Lisa_PulsingWitch = 3004004,

        #endregion

        #region 迪卢克 (3006)
        [InspectorName("逆焰之刃")]
        Diluc_SearingOnslaught = 3006001,

        [InspectorName("黎明")]
        Diluc_Dawn = 3006002,

        [InspectorName("晨曦的传统")]
        Diluc_Tradition = 3006003,

        [InspectorName("罪罚裁断")]
        Diluc_Judgment = 3006004,

        #endregion

        #region 温迪 (3008)
        [InspectorName("风神之诗")]
        Venti_WindOde = 3008001,

        [InspectorName("颂时风若")]
        Venti_WindsGrandOde = 3008002,

        [InspectorName("高天之歌")]
        Venti_SkywardSonnet = 3008003,

        [InspectorName("绪风之拥")]
        Venti_WindEmbrace = 3008004,

        #endregion

        #region 琴 (3011)
        [InspectorName("引领之风")]
        Jean_LeadingWind = 3011001,

        [InspectorName("风压剑")]
        Jean_GaleBlade = 3011002,

        [InspectorName("西风吹拂之时")]
        Jean_DandelionBreeze = 3011003,

        [InspectorName("听凭风引")]
        Jean_FollowTheWind = 3011004,

        [InspectorName("顺风而行")]
        Jean_Tailwind = 3011005,

        #endregion

        #region 诺艾尔 (3012)
        [InspectorName("大扫除")]
        Noelle_SweepingTime = 3012001,

        [InspectorName("要一尘不染才行")]
        Noelle_Spotless = 3012002,

        [InspectorName("护心铠")]
        Noelle_ProtectiveHeart = 3012003,

        [InspectorName("干净利落")]
        Noelle_CleanSweep = 3012004,

        #endregion

        #region 西风骑士 (3017)
        [InspectorName("西风剑术")]
        KnightOfFavonius_Swing = 3017001,

        [InspectorName("西风重击")]
        KnightOfFavonius_PowerSwing = 3017002,
        #endregion

        #region 行秋 (4001)
        [InspectorName("画雨笼山")]
        Xingqiu_FatalRainscreen = 4001001,

        [InspectorName("飞云商会")]
        Xingqiu_FeiyunCommerce = 4001002,

        [InspectorName("雨深闭门")]
        Xingqiu_RaindeepGate = 4001003,

        #endregion

        #region 丘丘人 (10002)
        [InspectorName("挥棒")]
        Hilichurl_Swing = 10002001,

        [InspectorName("全力挥棒")]
        Hilichurl_PowerSwing = 10002002,
        #endregion

        #region empty/旅行者 (11002)
        [InspectorName("风涡剑")]
        Traveler_WindBlade = 11002001,

        [InspectorName("提瓦特煎蛋")]
        Traveler_FriedEgg = 11002002,

        [InspectorName("群星的涡风")]
        Traveler_StarwindVortex = 11002003,

        [InspectorName("甜甜花酿鸡")]
        Traveler_SweetMadame = 11002004,

        #endregion
    }

    /// <summary>
    /// SkillName 扩展方法
    /// </summary>
    public static class SkillNameExtensions
    {

        /// <summary>
        /// 获取技能在本地化表中的 Entry Key
        /// </summary>
        private static string GetEntryKey(this SkillName skillName)
        {
            return skillName.ToString();
        }

        /// <summary>
        /// 创建用于本地化系统的 LocalizedString 对象
        /// </summary>
        private static LocalizedString GetLocalizedString(this SkillName skillName)
        {
            return new LocalizedString(TableName.SkillName.ToString(), skillName.GetEntryKey());
        }

        /// <summary>
        /// 创建 Entry 对象（用于 TextCombiner）
        /// </summary>
        public static TextEntry GetEntry(this SkillName skillName, string leadingSeparator = "")
        {
            LocalizedString localizedString = skillName.GetLocalizedString();
            return new TextEntry(localizedString, leadingSeparator);
        }
    }
}



