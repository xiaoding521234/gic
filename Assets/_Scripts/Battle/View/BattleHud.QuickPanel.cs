using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.UI;
using TMPro;

namespace GIC.Battle
{
    /// <summary>
    /// 快捷面板分件（2026-10-06 用户拍板「左边加上快捷面板，每行显示 角色头像+爆发技能+势力技能，
    /// 点击该行则选中该角色并丝滑移动相机使其居中；魔神优先排前面，伙伴其次，眷属无需放入；
    /// 需要支持上下滚动」）。
    /// 结构真源=BattleHud.prefab Slots/quick（QuickPanel→QuickScroll→QuickViewport→QuickContent
    /// 四层滚动壳，镜像手牌壳命名与参数——Elastic 0.1/灵敏度 30）；行=运行时建（QueueSlot 头像牌
    /// +Skill.prefab 图标实例×2——复用 SkillIconView 全链：InitWithData 元素色底/SetConditionDimmed
    /// 资源不足置暗/SetResourceProgress 底面水位〔决策四十八在面板行内同样生效〕）。
    /// 成员/次序签名（含存亡）随快照更新，变化才重建行；支付显示跟随本端结算即时刷新。
    /// 行点击与 PC 数字键共用此行列表及 SelectUnit 选中链；镜头持续跟随所选立牌。
    /// </summary>
    public partial class BattleHud
    {
        private RectTransform _quickContent;
        private ScrollRect _quickScroll;
        private GameObject _skillIconPrefab; // Skill.prefab（行内技能图标实例源，懒加载）
        private readonly List<QuickRow> _quickRows = new List<QuickRow>();
        private string _quickSignature; // 成员/次序签名（含存亡）——变化才重建行

        private const float 快捷行高 = 116f;
        private const float 快捷图标尺寸 = 88f; // 爆发/势力图标与头像同尺寸
        private const float 快捷头像横向偏移 = -100f;
        private const float 快捷爆发横向偏移 = 0f;
        private const float 快捷势力横向偏移 = 100f;
        private const float 快捷头像原生尺寸 = 64f; // QueueSlot 原生 64×64——缩放走 localScale（描环同比）
        private const int QuickShortcutCount = 10;

        private static int QuickShortcutDigit(int rowIndex) => (rowIndex + 1) % QuickShortcutCount;

        /// <summary>快捷面板行（重建时整行销毁重铺；就地刷新只改内容不换件）</summary>
        private class QuickRow
        {
            public string unitId;
            public RectTransform rt;
            public CanvasGroup group; // 尸体行整体降透明
            public Image bg;         // 行底=选中高亮兼点击射线承接
            public Image avatar;
            public Image ring;
            public SkillIconView burstView;
            public SkillIconView factionView;
            public SkillConfig.SkillData burstSkill;
            public SkillConfig.SkillData factionSkill;
        }

        /// <summary>快捷面板壳寻址（Build 分件 ResolveHudReferences 调；结构真源=prefab，
        /// 代码只寻址——改摆位/尺寸在编辑器拖槽。**无背景**：2026-10-06 同日目检拍板
        /// 「该面板不需要背景」——QuickPanel 纯容器无 Image，行件（头像牌/技能键）直接浮在画面上）</summary>
        private void ResolveQuickPanel()
        {
            if (!_layoutByKey.TryGetValue("quick", out var def))
            {
                GICLog.Warn("[BattleHud] 布局槽缺失：quick——快捷面板不显示");
                return;
            }
            var shell = def.content.Find("QuickScroll");
            _quickScroll = shell?.GetComponent<ScrollRect>();
            _quickContent = shell != null ? shell.Find("QuickViewport/QuickContent") as RectTransform : null;
            if (_quickScroll == null || _quickContent == null)
                GICLog.Warn("[BattleHud] 快捷面板滚动壳不完整（需 QuickScroll(ScrollRect)/QuickViewport(RectMask2D)/QuickContent）");
        }

        private GameObject _quickRowPrefab; // 行模板（QuickRow.prefab——2026-10-26 fix-batch2 ①c：壳入 prefab，行高/监听/内容运行时接线）

        /// <summary>快照驱动刷新（RefreshFromSnapshot 调）：收录→签名比对→重建/就地刷新</summary>
        private void RefreshQuickPanel(BattleSnapshot snapshot)
        {
            if (_quickContent == null) return;
            var included = CollectQuickUnits(snapshot);
            var signature = string.Join(",", included.ConvertAll(u => u.unitId + (u.isCorpse != 0 ? "*" : "")));
            if (signature != _quickSignature)
            {
                RebuildQuickRows(included);
                _quickSignature = signature;
            }
            RefreshQuickRowStates(included);
            UpdateQuickSelectionHighlight();
        }

        /// <summary>收录口径（拍板）：己方单位 ∧ 魔神/伙伴（**眷属不入**）∧ 非协议核心（纯查看键无技能行）；
        /// 排序=魔神前/伙伴后 → 活体前/尸体垫底 → 快照序稳定（成员死亡只在同层级内沉底，其余行不动）</summary>
        private List<UnitState> CollectQuickUnits(BattleSnapshot snapshot)
        {
            var result = new List<UnitState>();
            if (snapshot?.units == null) return result;
            var ranked = new List<(UnitState u, int tierRank, int alive, int idx)>();
            int idx = 0;
            foreach (var u in snapshot.MainWorldUnits()) // 主世界域单源（②④迁移：灵魂不入快捷面板=维度隔离）
            {
                if (u == null || u.playerId != _myPlayerId) continue;
                var data = TryGetUnitData(u.unitName);
                if (data == null || data.unitType == UnitType.Building) continue; // 协议核心=纯查看且无爆发/势力技能
                var tier = TierOfUnit(u);
                if (tier != UnitTier.Archon && tier != UnitTier.Companion) continue; // 眷属不入（拍板）
                ranked.Add((u, tier == UnitTier.Archon ? 0 : 1, u.isCorpse != 0 ? 1 : 0, idx++));
            }
            return ranked.OrderBy(t => t.tierRank).ThenBy(t => t.alive).ThenBy(t => t.idx)
                .Select(t => t.u).ToList();
        }

        /// <summary>重建行（签名变化时；先清后铺）——行=透明射线底 Button + QueueSlot 头像 + Skill 图标×2</summary>
        private void RebuildQuickRows(List<UnitState> units)
        {
            foreach (var row in _quickRows)
                if (row.rt != null) Destroy(row.rt.gameObject);
            _quickRows.Clear();
            if (units.Count == 0) return;

            if (_avatarTilePrefab == null)
                _avatarTilePrefab = Resources.Load<GameObject>("Prefabs/Battle/QueueSlot");
            if (_avatarTilePrefab == null)
            {
                GICLog.Warn("[BattleHud] QueueSlot.prefab 未找到——快捷面板不显示");
                return;
            }
            if (_skillIconPrefab == null)
                _skillIconPrefab = Resources.Load<GameObject>("Prefabs/UI/Skill/Skill");
            if (_skillIconPrefab == null)
            {
                GICLog.Warn("[BattleHud] Skill.prefab 未找到（Prefabs/UI/Skill/Skill）——快捷面板不显示");
                return;
            }

            if (_quickRowPrefab == null)
                _quickRowPrefab = Resources.Load<GameObject>("Prefabs/Battle/QuickRow");
            if (_quickRowPrefab == null)
            {
                GICLog.Warn("[BattleHud] QuickRow.prefab 未找到（Resources/Prefabs/Battle/）——快捷面板不显示");
                return;
            }

            foreach (var u in units)
            {
                var data = TryGetUnitData(u.unitName);
                if (data == null) continue;

                // 行模板=QuickRow.prefab（2026-10-26 fix-batch2 ①c：壳件/默认色/无过渡已烘焙——
                // 行高/监听/头像与技能图标=运行时数据绑定）
                var rowGo = Instantiate(_quickRowPrefab, _quickContent, false);
                rowGo.name = "Quick_" + u.unitId;
                var rt = (RectTransform)rowGo.transform;
                var le = rowGo.GetComponent<LayoutElement>();
                le.minHeight = 快捷行高;
                le.preferredHeight = 快捷行高;
                le.flexibleHeight = 0f;
                var bg = rowGo.GetComponent<Image>(); // 透明射线底（clear+raycast）已烘焙——选中高亮时改色
                var button = rowGo.GetComponent<Button>(); // transition=None 已烘焙（底图=高亮载体，勿被 tint 覆盖）
                var group = rowGo.GetComponent<CanvasGroup>();
                var unitId = u.unitId;
                button.onClick.AddListener(() => OnQuickRowClicked(unitId));

                // 头像牌（QueueSlot 复用——Plate/AvatarMask/Avatar/Ring 契约，raycastTarget 全关）
                var tile = Instantiate(_avatarTilePrefab, rt, false);
                tile.name = "Avatar";
                var tileRt = (RectTransform)tile.transform;
                tileRt.anchorMin = tileRt.anchorMax = tileRt.pivot = new Vector2(0.5f, 0.5f);
                tileRt.anchoredPosition = new Vector2(快捷头像横向偏移, 0f);
                tileRt.localScale = Vector3.one * (快捷图标尺寸 / 快捷头像原生尺寸);

                var burstView = AttachQuickSkillIcon(rt, "Burst", 快捷爆发横向偏移);
                var factionView = AttachQuickSkillIcon(rt, "Faction", 快捷势力横向偏移);
                if (!Application.isMobilePlatform && _quickRows.Count < QuickShortcutCount)
                    AddQuickShortcutLabel(rt, QuickShortcutDigit(_quickRows.Count));

                _quickRows.Add(new QuickRow
                {
                    unitId = u.unitId,
                    rt = rt,
                    group = group,
                    bg = bg,
                    avatar = tileRt.Find("AvatarMask/Avatar")?.GetComponent<Image>(),
                    ring = tileRt.Find("Ring")?.GetComponent<Image>(),
                    burstView = burstView,
                    factionView = factionView,
                });
            }
        }

        private void AddQuickShortcutLabel(RectTransform row, int digit)
        {
            var badge = new GameObject("SelectKey", typeof(Image));
            var rect = (RectTransform)badge.transform;
            rect.SetParent(row, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(快捷头像横向偏移 - 34f, 40f);
            rect.sizeDelta = new Vector2(28f, 28f);
            var background = badge.GetComponent<Image>();
            background.color = Palette.按钮底盘;
            background.raycastTarget = false;

            var label = new GameObject("Digit", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var labelRect = label.rectTransform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            label.font = BattleViewFactory.WorldTextFont;
            label.fontSize = 22f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Palette.高亮金;
            label.raycastTarget = false;
            label.text = digit.ToString();
        }

        private void UpdateQuickSelectionInput()
        {
            if (Application.isMobilePlatform || !Input.anyKeyDown
                || _quickContent == null || !_quickContent.gameObject.activeInHierarchy) return;

            int count = Mathf.Min(_quickRows.Count, QuickShortcutCount);
            for (int i = 0; i < count; i++)
            {
                int digit = QuickShortcutDigit(i);
                if (!Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + digit))
                    && !Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad0 + digit))) continue;
                OnQuickRowClicked(_quickRows[i].unitId);
                break;
            }
        }

        /// <summary>行内技能图标（Skill.prefab 实例=宿主本体）：同 rect 88×88；**SelectButton 必拆**——
        /// 否则图标区域点击被键内 Button 吞掉，行点击失效（行 Button 是唯一入口）</summary>
        private SkillIconView AttachQuickSkillIcon(RectTransform rowRt, string nodeName, float x)
        {
            var inst = Instantiate(_skillIconPrefab, rowRt, false);
            inst.name = nodeName;
            var iconRt = (RectTransform)inst.transform;
            iconRt.anchorMin = iconRt.anchorMax = iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(x, 0f);
            iconRt.sizeDelta = new Vector2(快捷图标尺寸, 快捷图标尺寸);

            var view = inst.GetComponent<SkillIconView>();
            var selectButton = inst.GetComponent<SelectButton>();
            if (selectButton != null)
            {
                view.selectButton = null; // 行点击唯一入口=行 Button；键内 SelectButton 吞点击必拆
                Destroy(selectButton);
            }
            return view;
        }

        /// <summary>就地刷新（签名不变时；序=CollectQuickUnits 同序）——头像/描环/存亡透明度/技能图标链</summary>
        private void RefreshQuickRowStates(List<UnitState> units)
        {
            for (int i = 0; i < _quickRows.Count && i < units.Count; i++)
            {
                var row = _quickRows[i];
                var u = units[i];
                var data = TryGetUnitData(u.unitName);
                if (data == null) continue;
                bool dead = u.isCorpse != 0;
                row.group.alpha = dead ? 0.55f : 1f; // 尸体行整体降透明（头像另有尸体灰染）
                if (row.avatar != null)
                {
                    MissingImageGuard.Assign(row.avatar, data.avatar); // 头像缺失兜底（2026-10-06 全位点接入）
                    row.avatar.color = dead ? Palette.立牌尸体灰 : Color.white; // 尸体灰染（拖动头像盘同款）
                }
                if (row.ring != null) // 描环=归属玩家色（执行预览/拖动头像盘同口径；session 门面=Roster 房间色优先）
                {
                    var pc = BattlePlayerColors.Resolve(_session, _myPlayerId, u.playerId);
                    row.ring.color = new Color(pc.r, pc.g, pc.b, 0.8f);
                }
                var burst = FindSkillByType(data, SkillType.Burst);
                var faction = FindQuickFactionSkill(data);
                BindQuickSkillIcon(row.burstView, ref row.burstSkill, burst, data);
                BindQuickSkillIcon(row.factionView, ref row.factionSkill, faction, data);
            }
        }

        private void BindQuickSkillIcon(SkillIconView view, ref SkillConfig.SkillData boundSkill,
            SkillConfig.SkillData skill, UnitConfig.UnitData unitData)
        {
            if (view == null) return;
            bool has = skill != null;
            if (view.gameObject.activeSelf != has) view.gameObject.SetActive(has);
            if (has && boundSkill != skill) view.InitWithData(skill, unitData, ViewType.OnlyDisplay, null);
            boundSkill = skill;
        }

        /// <summary>单位技能表取指定类型首条（无= null）</summary>
        private static SkillConfig.SkillData FindSkillByType(UnitConfig.UnitData unitData, SkillType type)
        {
            return unitData.skills?.FirstOrDefault(s => s != null && s.data != null && s.data.skillType == type)?.data;
        }

        /// <summary>势力技能取条目：延奏优先、回落契约（契约键尚无 HUD 入口与 AI 档〔docs/11 挂账〕
        /// ——面板与现存 enso 键同口径，契约实装批后自然带上）</summary>
        private static SkillConfig.SkillData FindQuickFactionSkill(UnitConfig.UnitData unitData)
        {
            return FindSkillByType(unitData, SkillType.Enso) ?? FindSkillByType(unitData, SkillType.Contract);
        }

        /// <summary>从速览选中角色，视角切回角色所在的主世界。</summary>
        private void OnQuickRowClicked(string unitId)
        {
            if (CombatInputBlocked || BattleBrowseOverlayOpen || _handDrag != null || _shopView?.IsDragging == true) return;
            var player = _session.Player;
            var unit = player?.LiveUnitSnapshot?.units?.FirstOrDefault(x => x?.unitId == unitId);
            if (unit == null || unit.playerId != _myPlayerId || unit.dimension != (int)BattleDimension.MainWorld) return;
            player.SetDimensionView(BattleDimension.MainWorld);
            if (_selectedUnitId == unitId) SubmitCharacterSwitch(unitId, repeatSelection: true);
            else SelectUnit(unitId);
        }

        /// <summary>选中行高亮（SelectUnit/DeselectUnit/快照刷新三处驱动；选中=高亮金低透明底）</summary>
        private void UpdateQuickSelectionHighlight()
        {
            var gold = Palette.高亮金;
            foreach (var row in _quickRows)
            {
                if (row.bg == null) continue;
                row.bg.color = row.unitId == _selectedUnitId
                    ? new Color(gold.r, gold.g, gold.b, 0.25f)
                    : Color.clear;
            }
        }

    }
}
