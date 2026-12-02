using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GIC.Framework;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    /// <summary>
    /// 卡牌详情面板容器 — 管理公用字段，按 CardType 委托给对应子面板
    /// </summary>
    public class CardDetailView : MonoBehaviour
    {
        public CardType cardType => _saveData?.cardType ?? card?.cardType ?? CardType.Unit;
        public Card card;
        public SaveCardData saveCardData => _saveData ?? card?.saveCardData;
        public Image top;
        public TextCombiner cardName;
        public Image bottomImage;
        public GameObject stars;
        public TextCombiner tags;
        public Transform tagContainer;
        public TextCombiner description;

        /// <summary>建筑效果描述文本（2026-10-24 决策八十六追记三追拍「效果描述位于数据面板前面、tag 后面」：
        /// 结构位=Content 下 Tags 与 SkillPanel 之间（建筑无技能行，效果块顶技能区视觉位）——
        /// 仅建筑且 建筑效果≠None 时由 UnitDetailPanel 显式启用；角色/物品恒隐藏</summary>
        public TextCombiner buildingEffect;
        public RectTransform descriptionContent;
        public Button skinButton;
        public TextMeshProUGUI skin;

        [Header("子面板（场景中挂载）")]
        [SerializeField] private UnitDetailPanel unitDetailPanel;
        [SerializeField] private ItemDetailPanel itemDetailPanel;

        private ICardDetailPanel _activePanel;
        private ICardViewStrategy _strategy;
        private SaveCardData _saveData;
        private ScrollRect _scroll;

        /// <summary>
        /// 只读模式：隐藏皮肤切换、使用按钮等，用于无实体卡的详情浏览
        /// </summary>
        public bool IsReadOnly { get; private set; }

        private void Awake()
        {
            skinButton.onClick.AddListener(OnSkinButtonClicked);

            // 注入公用字段引用
            if (unitDetailPanel != null)
                unitDetailPanel.InjectCommon(top, bottomImage, stars, cardName, tags, description, buildingEffect);
            if (itemDetailPanel != null)
                itemDetailPanel.InjectCommon(top, bottomImage, stars, cardName, tags, description);
        }

        public void Init(Card c)
        {
            if (IsReadOnly && skinButton != null) skinButton.gameObject.SetActive(true);
            IsReadOnly = false;
            card = c;
            _saveData = null;
            _strategy = CardViewStrategyFactory.Get(cardType);

            // 切换子面板
            SwitchPanel(cardType);
            _activePanel?.Init(c);

            RefreshSkinDisplay();
            RebuildLayout();
            ResetScrollToTop();
        }

        /// <summary>
        /// 不依赖 Card 组件的只读详情（战斗手牌、未拥有的关联卡等）
        /// </summary>
        public void Init(SaveCardData data)
        {
            IsReadOnly = true;

            card = null;
            _saveData = data;
            _strategy = CardViewStrategyFactory.Get(cardType);

            EnsureInjected();
            // 只读模式标签容器回填：Init(Card) 路径容器随 Card 的详情视图自带，本路径拿不到——
            // 把自身 tagContainer 注给角色子面板（无则角色卡不显示标签芯片，2026-10-10 战斗手牌详情接入）
            if (unitDetailPanel != null) unitDetailPanel.TagContainer = tagContainer;
            SwitchPanel(cardType);
            _activePanel?.Init(data, true);

            // 只读模式：隐藏皮肤按钮
            if (skinButton != null) skinButton.gameObject.SetActive(false);

            RebuildLayout();
            ResetScrollToTop();
        }

        private void EnsureInjected()
        {
            if (unitDetailPanel != null)
                unitDetailPanel.InjectCommon(top, bottomImage, stars, cardName, tags, description, buildingEffect);
            if (itemDetailPanel != null)
                itemDetailPanel.InjectCommon(top, bottomImage, stars, cardName, tags, description);
        }

        private void SwitchPanel(CardType type)
        {
            if (unitDetailPanel != null) unitDetailPanel.SetActive(type == CardType.Unit);
            if (itemDetailPanel != null) itemDetailPanel.SetActive(type == CardType.Item);

            // 标签显示模式：角色用 tagContainer（方形背景芯片），物品不显示描述区标签
            if (tags != null) tags.gameObject.SetActive(false);
            if (tagContainer != null) tagContainer.gameObject.SetActive(type == CardType.Unit);

            _activePanel = type switch
            {
                CardType.Unit => unitDetailPanel,
                CardType.Item => itemDetailPanel,
                _ => null,
            };
        }

        private void OnSkinButtonClicked()
        {
            if (saveCardData == null || _strategy == null) return;

            if (card == null)
            {
                PopupManager.Instance.ShowToast(new UnityEngine.Localization.LocalizedString(TableName.PopupText.ToString(), "Skin_OnlyOne"));
                return;
            }

            int totalSkins = _strategy.GetTotalSkins(card);
            if (totalSkins <= 1)
            {
                PopupManager.Instance.ShowToast(new UnityEngine.Localization.LocalizedString(TableName.PopupText.ToString(), "Skin_OnlyOne"));
                return;
            }

            // 存档写纪律（批3②修复）：skin 落存档必须经 Modify 标脏——此前直写 SaveCardData 实例
            // 绕过标脏，换肤后退出可能不落盘；Modify 闭包改捕获实例（SaveManager 注释同款先例）
            int newSkin = (card.saveCardData.skin + 1) % totalSkins;
            var saveManager = Wargame.Instance?.Context?.Get<SaveManager>();
            if (saveManager != null)
                saveManager.Modify(_ => card.saveCardData.skin = newSkin);
            else
                card.saveCardData.skin = newSkin; // 无容器兜底（理论不可达）
            _strategy.ApplySkin(card, card.saveCardData.skin);
            RefreshSkinDisplay();

            card.PlayLightBand();
        }

        private void RefreshSkinDisplay()
        {
            if (saveCardData == null || _strategy == null)
            {
                skin.gameObject.SetActive(false);
                return;
            }

            if (card == null)
            {
                skin.gameObject.SetActive(false);
                return;
            }

            int totalSkins = _strategy.GetTotalSkins(card);
            skin.gameObject.SetActive(totalSkins > 0);
            skin.text = $"{card.saveCardData.skin + 1}/{totalSkins}";
        }

        public void RebuildLayout()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(descriptionContent);
        }

        /// <summary>换卡/重开面板时滚动区归顶——名称栏以外的全部内容都在滚动区，归顶保证头部（立绘/星级）可见</summary>
        private void ResetScrollToTop()
        {
            if (_scroll == null) _scroll = GetComponentInChildren<ScrollRect>(true);
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }
    }

}


