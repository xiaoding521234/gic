using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.UI;

namespace GIC.Battle
{
    /// <summary>
    /// BattleHud 顶栏分件（prefab 装配，运行时只做寻址接线；结构改在 prefab 编辑器里做）：
    /// 战斗时钟/我方信息块（左上角摩拉·体力物品牌计数，B6d）/设置钮的引用解析 + 运行时刷新。
    /// 寻址依赖 Build 分件先建好的布局槽表（槽内控件名=构建命名）。
    /// 顶栏不显示敌方信息块（敌人的资源等不显示）。
    /// 即时制下没有攻速队列条、选择倒计时与回合中枢（均为回合制/攻速分桶语义）；
    /// 战斗时钟为主显示，QueueSlot.prefab 仍作为头顶条 Buff 徽章行的嵌套件复用。
    /// </summary>
    public partial class BattleHud
    {
        // 顶栏：战斗时钟（本地化 = TextCombiner；数字 = 静态条目）
        private TMP_Text _clockText;
        private TextCombiner _clockCombiner;

        // 我方资源（B6d 经济闭环）：左上角 myinfo 块的摩拉/体力=物品牌计数
        // 「体力/摩拉实际也是手牌（物品牌）+屏幕左上角显示数量」——公用组件 ItemCounterChip
        // （抽自祈愿界面货币显示改造公用化）。计数只读本端模拟余额。
        private ItemCounterChip _myMoraChip;
        private ItemCounterChip _myStaminaChip;
        private int _shownMora = -1;
        private int _shownStamina = -1;
        private int MyMora => _session?.Sim?.GetMora(_myPlayerId) ?? 0;

        private void ResolveTopBar()
        {
            // 战斗时钟（独立时钟 6:00 起 +20/回合；即时制=每秒 +1 分钟）
            _clockText = FindSlotText("clock", "ClockText");
            _clockCombiner = FindSlotCombiner("clock", "ClockText");
            RecolorText(_clockCombiner, Palette.文字米白);

            // 我方信息块（左上角）：accent=我的玩家色（「单位显示的颜色应当是玩家色」
            // ——roster 命中=房间选色、调试直开回落我方玩家色[0]），体力/摩拉换物品牌计数 chip（B6d——
            // 结构契约=槽内 MoraChip/StaminaChip 两枚 ItemCounterChip；**图标初始化挪到 Bind 注入后**——
            // ResolveHudReferences 先于 Wargame.Context.Inject 跑，此处 _itemConfig 尚为 null，
            // 注入前 InitItem 图标为空；空图标走 missing_image 占位而非隐藏图标节点）。
            if (_layoutByKey.TryGetValue("myinfo", out var myinfo))
            {
                ResolveBlockChrome(myinfo.content, BattlePlayerColors.Resolve(_session, _myPlayerId, _myPlayerId));
                _myMoraChip = FindChip(myinfo.content, "MoraChip");
                _myStaminaChip = FindChip(myinfo.content, "StaminaChip");
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：myinfo");

            // 退出钮（槽键 exit，图标 close_button，点击链=BattleExitConfirmDialog 确认；
            // 布局编辑期点击让位——入口钮接管编辑开关）
            if (_layoutByKey.TryGetValue("exit", out var exit))
            {
                var button = exit.content.GetComponent<Button>();
                if (button != null)
                    button.onClick.AddListener(() => { if (!_layoutEditing) _onCloseBattle?.Invoke(); });
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：exit");

            // 设置钮（开真设置界面（UIManager 池化面板，跨场景存活可战斗内打开）；
            // ESC/右键走 IClosable 栈顶=设置开着先关设置；
            // 打开态经 BrowseUiOpen 聚合=单人局浏览自动暂停（N0）同口径）
            if (_layoutByKey.TryGetValue("settings", out var gear))
            {
                var button = gear.content.GetComponent<Button>();
                if (button != null)
                    button.onClick.AddListener(() =>
                    {
                        if (_layoutEditing) return;
                        if (UIManager.Instance != null && UIManager.Instance.IsOpen(Screens.Settings)) return; // 幂等（Open 已防重入，双保险）
                        UIManager.Instance?.Open(Screens.Settings);
                    });
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：settings");

            // 维度切换钮（决策九十一）：主世界↔地脉观察视角循环——纯客户端视角
            // （战斗逻辑/协议/Host 零感知，LAN 各端独立）；瞄准会话先收（地脉=纯观察），交互自动
            // 切回守卫见 ReturnToMainWorldForAim。槽=退出钮正下方右缘同列（prefab Slots/dimension）
            if (_layoutByKey.TryGetValue("dimension", out var dimension))
            {
                var button = dimension.content.GetComponent<Button>();
                if (button != null)
                    button.onClick.AddListener(OnDimensionButtonClicked);
            }
            else GICLog.Warn("[BattleHud] 布局槽缺失：dimension");
        }

        // 纯文本件（turn/clock 槽内容=文本本体）与容器件（槽内容包子级文本）两种结构并存，
        // 寻址先自检内容本体名、再下探子级——三类文本件结构不同，须按本体名区分容器件与文本件
        private TMP_Text FindSlotText(string key, string contentName)
        {
            if (!_layoutByKey.TryGetValue(key, out var def) || def.content == null) return null;
            return (def.content.name == contentName
                ? def.content.GetComponent<TMP_Text>()
                : def.content.Find(contentName)?.GetComponent<TMP_Text>())
                ?? WarnIfNull<TMP_Text>(key, contentName);
        }

        private TextCombiner FindSlotCombiner(string key, string contentName)
        {
            if (!_layoutByKey.TryGetValue(key, out var def) || def.content == null) return null;
            return (def.content.name == contentName
                ? def.content.GetComponent<TextCombiner>()
                : def.content.Find(contentName)?.GetComponent<TextCombiner>())
                ?? WarnIfNull<TextCombiner>(key, contentName);
        }

        private static T WarnIfNull<T>(string key, string contentName) where T : Component
        {
            GICLog.Warn($"[BattleHud] 槽 {key} 寻不到控件 {contentName}（<{typeof(T).Name}>），对应显隐将失效");
            return null;
        }

        /// <summary>信息块 chrome 解析（我方块）：队营色 accent 下划线（Palette 活色）。
        /// myinfo 只含摩拉/体力 chip + accent 下划线，协议核心不做顶栏显示</summary>
        private void ResolveBlockChrome(RectTransform root, Color accent)
        {
            // 队营色 accent 下划线（Palette 活色）
            var accentImage = root.Find("Accent")?.GetComponent<Image>();
            if (accentImage != null) accentImage.color = accent;
        }

        /// <summary>信息块内寻物品牌计数 chip（B6d 结构契约：槽内 MoraChip/StaminaChip）</summary>
        private ItemCounterChip FindChip(RectTransform root, string chipName)
        {
            var chip = root.Find(chipName)?.GetComponent<ItemCounterChip>();
            if (chip == null)
                GICLog.Warn($"[BattleHud] myinfo 槽寻不到 {chipName}（<ItemCounterChip>），左上角资源计数将不显示");
            return chip;
        }

        /// <summary>左上角 chip 图标初始化（B6d：Bind 在 Wargame.Context.Inject 之后调用——
        /// _itemConfig 属 [Autowired] 注入，寻址阶段（ResolveHudReferences）拿不到；图标走 ItemConfig 单源）</summary>
        private void InitMyResourceChipIcons()
        {
            if (_itemConfig == null)
                GICLog.Warn("[BattleHud] ItemConfig 未注入（DI 容器缺 ItemConfig Bean？）——左上角 chip 图标将不显示");
            if (_myMoraChip != null) _myMoraChip.InitItem(_itemConfig, ItemName.Mora);
            if (_myStaminaChip != null) _myStaminaChip.InitItem(_itemConfig, ItemName.Stamina);
        }

        private void RefreshMyResourceChips(PlayerResourceState resource)
        {
            int mora = resource?.mora ?? 0, stamina = resource?.stamina ?? 0;
            if (_shownMora != mora)
            {
                _shownMora = mora;
                _myMoraChip?.SetCount(mora);
            }
            if (_shownStamina != stamina)
            {
                _shownStamina = stamina;
                _myStaminaChip?.SetCount(stamina);
            }
        }
    }
}
