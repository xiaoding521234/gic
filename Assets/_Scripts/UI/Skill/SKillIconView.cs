using UnityEngine;
using UnityEngine.UI;
using TMPro;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    public class SkillIconView : MonoBehaviour
    {
        public Image skillIcon;
        public Image skillCircle;
        public Image skillBadge;
        public SelectButton selectButton;

        private OrbitBeamsUi _selectBeams; // 选中态两束元素色环绕弧光（打钩图 2026-09-27 全项目退役，运行时建件勿入 prefab）
        private Color _elementColor = Color.white;
        private ElementType _elementType;
        private SkillChargeGraphic _energyCue;
        private bool _burstCharged;
        private float _conditionFactor = 1f;

        // 使用条件不足置暗的四图基准色（SetConditionDimmed 用——InitWithData 每次刷新时缓存）
        private Color _baseIconColor = Color.white;
        private Color _baseBadgeColor = Color.white;
        private Color _baseBadgeFillColor = Color.white;
        private Color _baseCircleColor = SkillCircleColor.colorAvailable;

        private Image _badgeFill; // 底面资源进度填充件（懒建，Badge 之上/IconMask 之下）

        private ViewType viewType;
        private SkillConfig.SkillData skillData;
        private UnitConfig.UnitData unitData;

        public SkillDetailView skillDetailView;

        private static SkillConfig.SkillData _constellationEntry;

        /// <summary>命座入口只供展示，不占角色技能索引，也不作为技能进入结算。</summary>
        internal static SkillConfig.SkillData ConstellationEntryFor(UnitConfig.UnitData unit)
        {
            if (unit?.HasConstellation != true) return null;
            return _constellationEntry ??= new SkillConfig.SkillData
            {
                icon = Resources.Load<Sprite>("UI/Skills/constellation"),
                skillType = SkillType.Talent,
                技能标签 = SkillTag.Constellation,
            };
        }

        /// <summary>底面空槽轨道暗化系数（2026-10-06 拍板「消耗键底面按资源百分比自下而上填色」；
        /// 同日目检「太暗，亮一点点」0.3→0.4）：底板由实心元素色改为暗元素色轨道+进度填充件双层——
        /// 满进度时填充件整圆盖住轨道，视觉与旧版实心底板恒等；进度不足时上方露出暗轨=「空缺」一眼可辨</summary>
        private const float BadgeTrackFactor = 0.4f;

        public void Awake()
        {
            if (selectButton != null)
                selectButton.onSelectedChanged.AddListener(OnSelectedChanged);
        }

        public void InitWithData(SkillConfig.SkillData skillData, UnitConfig.UnitData unitData, ViewType viewType, SkillDetailView skillDetailView)
        {
            if (this.skillData != skillData || this.unitData != unitData) SetEnergyCue(default, false);
            this.viewType = viewType;
            this.skillData = skillData;
            this.unitData = unitData;
            this.skillDetailView = skillDetailView;

            // 元素染色（2026-09-10 拍板：图案保持白色不染，底图染亮元素色；色值=配置文件。
            // 2026-09-10 晚曾试"图案染提亮元素色"，用户目检后取消——勿再主动提案）
            // 底图为白基底圆板，乘色后即完整元素亮色；无 unitData 回退物理灰防白底白图
            _elementType = unitData?.selfElement ?? ElementType.Physical;
            Color elementColor = ElementFactionConfig.Instance.GetElementColor(_elementType);
            if (skillIcon != null)
            {
                MissingImageGuard.Assign(skillIcon, skillData.icon); // 技能图标缺失兜底（2026-10-06 拍板全位点接入）
                skillIcon.color = Color.white;
            }
            if (skillBadge != null)
            {
                // 底板=空槽轨道（暗元素色）：消耗键底面按资源百分比自下而上填色（2026-10-06 拍板）
                skillBadge.color = Darken(elementColor, BadgeTrackFactor);
                var fill = EnsureBadgeFill();
                if (fill != null) fill.color = elementColor;
            }
            _elementColor = elementColor; // 选中弧光同元素色（与战斗 BattleHud.SelectedElementColor 同源）

            if (skillData.skillType.IsActive())
            {
                if (skillCircle != null)
                    skillCircle.color = SkillCircleColor.colorAvailable;
            }
            else
            {
                if (skillCircle != null)
                    skillCircle.color = SkillCircleColor.colorPassive;
            }

            // 基准色缓存：InitWithData 每次刷新都重写各图颜色=基准重置点，置暗在该点之上叠加
            //（战斗 HUD 刷新序恒为 InitWithData → SetConditionDimmed → SetResourceProgress）
            _baseIconColor = skillIcon != null ? skillIcon.color : Color.white;
            _baseBadgeColor = skillBadge != null ? skillBadge.color : Color.white;
            _baseBadgeFillColor = _badgeFill != null ? _badgeFill.color : Color.white;
            _baseCircleColor = skillCircle != null ? skillCircle.color : SkillCircleColor.colorAvailable;
            _conditionFactor = 1f;
            RefreshCircleTint();
        }

        /// <summary>使用条件不足整体置暗（2026-10-04 战斗 HUD 拍板「不止图标，包括底面、圆环」）：
        /// 图标/轨道/进度填充/色环各图基准色统一乘暗系数——RGB 乘、alpha 不动（变暗非变透明）；与层级门控
        /// CanvasGroup 半透明为正交机制，两源同键命中时视觉叠加（拍板「两者可以同时叠加」）。
        /// 须在 InitWithData 之后调用（基准色随刷新重写入）；背包等非战斗消费方不调用恒为亮态。</summary>
        public void SetConditionDimmed(bool dimmed, float factor)
        {
            factor = Mathf.Clamp01(factor);
            float f = dimmed ? factor : 1f;
            if (skillIcon != null) skillIcon.color = Darken(_baseIconColor, f);
            if (skillBadge != null) skillBadge.color = Darken(_baseBadgeColor, f);
            if (_badgeFill != null) _badgeFill.color = Darken(_baseBadgeFillColor, f);
            _conditionFactor = f;
            RefreshCircleTint();
        }

        /// <summary>底面资源进度填充件（懒建，2026-10-06 拍板「爆发/延奏/契约等消耗键底面按百分比
        /// 自下而上填色」）：与 Badge 同 rect 的圆形 Filled 图（Vertical/自底部），插在 Badge 之上、
        /// IconMask 之下——Mask 只裁子级，本件不受 IconMask 裁剪；元素色在 InitWithData 赋给本件
        /// （Badge 本体转为暗元素色空槽轨道）。默认满填=非战斗消费方（背包/详情）视觉恒等旧版实心底板。</summary>
        private Image EnsureBadgeFill()
        {
            if (_badgeFill != null) return _badgeFill;
            if (skillBadge == null) return null;
            var go = new GameObject("BadgeFill", typeof(Image));
            var rt = (RectTransform)go.transform;
            var badgeRt = (RectTransform)skillBadge.transform;
            rt.SetParent(badgeRt.parent, false);
            rt.SetSiblingIndex(badgeRt.GetSiblingIndex() + 1); // Badge 之上、IconMask 之下（渲染序=sibling 序）
            rt.anchorMin = badgeRt.anchorMin;
            rt.anchorMax = badgeRt.anchorMax;
            rt.offsetMin = badgeRt.offsetMin;
            rt.offsetMax = badgeRt.offsetMax;
            var img = go.GetComponent<Image>();
            img.sprite = skillBadge.sprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Vertical;
            img.fillOrigin = (int)Image.OriginVertical.Bottom;
            img.fillAmount = 1f;
            img.raycastTarget = false;
            _badgeFill = img;
            return img;
        }

        /// <summary>资源进度填充（0~1；战斗消耗键刷新时由 BattleHud 驱动——元能/摩拉/物品消耗按
        /// min(持有/需求) 自下而上填色，体力不参与；敌方查看态不填充恒满=同置灰拍板「查看态无消耗语义」）。
        /// 只写 fillAmount 不碰颜色——置暗态由 SetConditionDimmed 统一管理，两调用先后无耦合</summary>
        public void SetResourceProgress(float progress01)
        {
            var fill = EnsureBadgeFill();
            if (fill != null) fill.fillAmount = Mathf.Clamp01(progress01);
        }

        internal void SetEnergyCue(SkillType type, bool charged)
        {
            bool burst = charged && type == SkillType.Burst;
            if (_burstCharged != burst)
            {
                _burstCharged = burst;
                RefreshCircleTint();
            }
            if (!charged)
            {
                if (_energyCue != null && _energyCue.gameObject.activeSelf) _energyCue.gameObject.SetActive(false);
                return;
            }
            if (skillBadge == null) return;
            if (_energyCue == null)
                _energyCue = SkillChargeGraphic.Create((RectTransform)skillBadge.transform, skillCircle?.transform);
            _energyCue.SetCharge(type, _elementType, _elementColor);
            if (!_energyCue.gameObject.activeSelf) _energyCue.gameObject.SetActive(true);
        }

        private void RefreshCircleTint()
        {
            if (skillCircle == null) return;
            var tint = _burstCharged ? BurstReadyArt.Rim(_elementType, _elementColor) : _baseCircleColor;
            skillCircle.color = Darken(tint, _conditionFactor);
        }

        /// <summary>RGB 乘暗系数、alpha 保持（Color 运算符连 alpha 一起乘=变透明，非本拍板语义）</summary>
        private static Color Darken(Color c, float factor) =>
            new Color(c.r * factor, c.g * factor, c.b * factor, c.a);

        // ==================== P4-D CD 转圈（决策九十五蓝图 §7「CD 转圈+剩余秒数」） ====================

        private Image _cdOverlay;        // 懒建：Radial360 暗半透扇形（Icon 区整圆覆盖、按钮内最顶）
        private TMP_Text _cdSecondsText; // 懒建：剩余秒数（整数向上取整）
        private static Sprite _cdCircleSprite;

        /// <summary>是否已建 CD 视觉件（消费方防每帧空写——无 CD 键永不懒建）</summary>
        public bool HasCooldownVisual => _cdOverlay != null;

        /// <summary>CD 白圆 sprite（程序生成单实例常驻——Filled Image 需要 sprite，纯色运行时生成零资产依赖）</summary>
        private static Sprite CdCircleSprite
        {
            get
            {
                if (_cdCircleSprite == null)
                {
                    const int size = 128, radius = 62;
                    var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            float dx = x - size * 0.5f + 0.5f, dy = y - size * 0.5f + 0.5f;
                            tex.SetPixel(x, y, dx * dx + dy * dy <= radius * radius
                                ? Color.white : Color.clear);
                        }
                    tex.Apply();
                    _cdCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f);
                }
                return _cdCircleSprite;
            }
        }

        /// <summary>CD 状态驱动（P4-D）：remainSeconds<=0=无 CD（两件隐藏）；否则径向遮罩自 12 点方向
        /// 顺时针按 剩余/总时长 收缩+中心剩余秒数（整数向上取整）。totalSeconds<=0 按 1 防除零。
        /// 背包等非战斗消费方不调用恒隐；调用方（BattleHud）每帧驱动，幂等无闪烁</summary>
        public void SetCooldown(float remainSeconds, float totalSeconds)
        {
            bool active = remainSeconds > 0f;
            var overlay = EnsureCdOverlay();
            if (overlay != null)
            {
                overlay.gameObject.SetActive(active);
                if (active)
                {
                    float total = totalSeconds > 0f ? totalSeconds : 1f;
                    overlay.fillAmount = Mathf.Clamp01(remainSeconds / total);
                }
            }
            var text = EnsureCdSecondsText();
            if (text != null)
            {
                text.gameObject.SetActive(active);
                if (active) text.text = Mathf.CeilToInt(remainSeconds).ToString();
            }
        }

        private Image EnsureCdOverlay()
        {
            if (_cdOverlay != null) return _cdOverlay;
            if (skillIcon == null) return null;
            var iconRt = (RectTransform)skillIcon.transform;
            var go = new GameObject("CdOverlay", typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(iconRt.parent, false);
            rt.SetAsLastSibling(); // 按钮内最顶——CD 遮罩恒盖图标（选中弧光/描边为组件级不受影响）
            rt.anchorMin = iconRt.anchorMin;
            rt.anchorMax = iconRt.anchorMax;
            rt.offsetMin = iconRt.offsetMin;
            rt.offsetMax = iconRt.offsetMax;
            var img = go.GetComponent<Image>();
            img.sprite = CdCircleSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top; // 12 点起
            img.fillClockwise = true;
            img.color = new Color(0f, 0f, 0f, 0.62f); // 暗半透（推荐「转圈遮罩」业界常态——不遮名条）
            img.raycastTarget = false;
            _cdOverlay = img;
            return img;
        }

        private TMP_Text EnsureCdSecondsText()
        {
            if (_cdSecondsText != null) return _cdSecondsText;
            if (skillIcon == null) return null;
            var iconRt = (RectTransform)skillIcon.transform;
            var go = new GameObject("CdSeconds", typeof(TMPro.TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(iconRt.parent, false);
            rt.SetAsLastSibling();
            rt.anchorMin = iconRt.anchorMin;
            rt.anchorMax = iconRt.anchorMax;
            rt.offsetMin = iconRt.offsetMin;
            rt.offsetMax = iconRt.offsetMax;
            var text = go.GetComponent<TMPro.TextMeshProUGUI>();
            text.font = GIC.Battle.BattleViewFactory.WorldTextFont;
            text.fontSize = 64f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            _cdSecondsText = text;
            return text;
        }

        /// <summary>选中态=两束元素色环绕弧光（2026-09-27 拍板全项目统一：打钩图退役、
        /// 战斗/背包同表现；战斗屏 OnlyDisplay 不走此链——由 BattleHud.SetAimSelectRing 驱动同款弧光。
        /// Toggle→SelectButton 改版同日：视觉订阅 onSelectedChanged 状态事件）</summary>
        private void OnSelectedChanged(bool isSelected)
        {
            if(viewType == ViewType.OnlyDisplay)
            {
                return;
            }

            SetSelectBeams(isSelected);

            if (isSelected && viewType == ViewType.Display)
            {
                skillDetailView.ShowDetails(skillData, unitData, this);
            }
        }

        /// <summary>选中弧光亮/灭（元素色=InitWithData 染底图同色；首次点亮懒建）</summary>
        private void SetSelectBeams(bool on)
        {
            if (!on)
            {
                if (_selectBeams != null) _selectBeams.gameObject.SetActive(false);
                return;
            }
            if (_selectBeams == null)
                _selectBeams = OrbitBeamsUi.Create((RectTransform)transform);
            if (_selectBeams != null)
            {
                _selectBeams.SetColor(_elementColor);
                _selectBeams.gameObject.SetActive(true);
            }
        }

        public void OnReselect()
        {
            if(viewType == ViewType.OnlyDisplay)
            {
                return;
            }
        }

        private void OnDestroy()
        {
            if (selectButton != null)
                selectButton.onSelectedChanged.RemoveListener(OnSelectedChanged);
        }


        public void SetSelected(bool isSelected)
        {
            if (selectButton != null)
                selectButton.SetSelected(isSelected);
        }

        public bool IsSelected()
        {
            return selectButton != null && selectButton.Selected;
        }
    }

    /// <summary>技能圈三色（主动橙/不可用米白/被动紫）=SkillIconView 组件级固有视觉（背包/战斗同色），
    /// 非战斗域全局配色——刻意不入 BattlePalette（本组件在 UI 层，读 Battle 域资产=反向依赖）。
    /// 归属随 B7 域内化（SkillIconView 归属定案）再统一裁决，已登记 docs/11。</summary>
    public static class SkillCircleColor
    {
        public static Color colorAvailable = "FF9800".FromHex();
        public static Color colorUnavailable = "ECE5D8".FromHex();
        public static Color colorPassive = "9C27B0".FromHex();
    }
}
