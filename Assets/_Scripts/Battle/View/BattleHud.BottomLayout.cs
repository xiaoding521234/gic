using UnityEngine;
using UnityEngine.UI;

namespace GIC.Battle
{
    /// <summary>
    /// 底部手牌区布局（2026-12-20 改版）：炼金台与牌库固定在屏幕底部中间；标准手牌贴炼金台左侧向左展开；
    /// 商店区贴牌库右侧；手牌预告贴手牌区左下角、商店预告贴商店区右下角。
    /// 采用 Unity 自带布局组件驱动（HorizontalLayoutGroup + ContentSizeFitter）：
    /// CenterPlates=炼金台+牌库居中；HandCluster=手牌预告+手牌（右缘锚定、向左自动扩展）；
    /// RightCluster=商店区+商店预告（左缘锚定、向右自动扩展）。手牌扩充时预告区由布局组自动让位，不再手写坐标。
    /// </summary>
    public partial class BattleHud
    {
        [Header("底部手牌区布局（炼金台/牌库居中固定）")]
        [Tooltip("炼金台与牌库之间的水平间距（画布单位）")]
        [SerializeField] private float 侧板间距 = 32f;
        [Tooltip("炼金台/牌库底边相对 HandZone 底边的偏移（画布单位；负=略低于手牌底边）")]
        [SerializeField] private float 侧板底边偏移 = -5.5f;
        [Tooltip("手牌/商店/预告/侧板之间的水平间距（画布单位）")]
        [SerializeField] private float 底部区间间距 = 18f;
        [Tooltip("发牌区标题与底部金线跟随手牌中心的平滑速度")]
        [SerializeField] private float 布局让位速度 = 10f;

        private const float SidePlateWidth = 158f;
        private const float SidePlateHeight = 139f;
        private const float HandCardNativeHeight = 240f;

        private RectTransform _centerPlates, _handCluster, _rightCluster, _dealRail, _handPreviewZone, _shopPreviewZone;
        private float _handCenterX, _dealRailX;
        private bool _bottomLayoutReady;

        private float HandShellScale => _handCardsRect != null ? Mathf.Max(0.01f, Mathf.Abs(_handCardsRect.localScale.x)) : 0.7f;
        private float HandCardW => 手牌卡宽 * HandShellScale;
        private float HandCardGap => 手牌卡间距 * HandShellScale;
        private float HandRowWidth(int count) => count > 0 ? count * HandCardW + (count - 1) * HandCardGap : 0f;
        private float HandCardH => 手牌窗口高 * HandShellScale;

        private float CenterPlatesWidth => SidePlateWidth * 2f + 侧板间距;

        /// <summary>手牌最后一张卡右缘（HandZone 局部 X）：炼金台左侧留白处。</summary>
        private float HandRightEdgeX => -(CenterPlatesWidth * 0.5f + 底部区间间距);
        /// <summary>商店区左缘：牌库右侧留白处。</summary>
        private float ShopLeftEdgeX => CenterPlatesWidth * 0.5f + 底部区间间距;

        private float PreviewScaleValue => Mathf.Max(0.05f, 预告卡缩放);
        private float PreviewCardW => 手牌卡宽 * PreviewScaleValue;
        private float PreviewCardGap => 手牌卡间距 * PreviewScaleValue;
        private float PreviewStep => PreviewCardW + PreviewCardGap;
        private float PreviewReservedWidth => PreviewStep * 2f - PreviewCardGap;
        private float PreviewCardH => HandCardNativeHeight * PreviewScaleValue;

        private float ShopScaleValue => Mathf.Max(0.05f, 商店区卡牌缩放);
        private float ShopCardW => 手牌卡宽 * ShopScaleValue;
        private float ShopCardGap => 商店区卡间距 * ShopScaleValue;
        private float ShopStep => ShopCardW + ShopCardGap;
        private float ShopReservedWidth => ShopStep * 2f - ShopCardGap;
        private float ShopCardH => HandCardNativeHeight * ShopScaleValue;

        private float HandCenterX(int count) => HandRightEdgeX - HandRowWidth(count) * 0.5f;

        private void BuildBottomLayout()
        {
            BuildBottomBarContainers();
            BuildPreviewZones();
            ApplyBottomLayoutNow();
        }

        private static RectTransform CreateBarContainer(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private void BuildBottomBarContainers()
        {
            if (_handZone == null) return;

            // 中间固定：炼金台 + 牌库（居中水平布局，不随两侧扩展移动）
            if (_centerPlates == null)
            {
                _centerPlates = CreateBarContainer(_handZone, "CenterPlates");
                _centerPlates.anchorMin = _centerPlates.anchorMax = new Vector2(0.5f, 0f);
                _centerPlates.pivot = new Vector2(0.5f, 0f);
                _centerPlates.anchoredPosition = new Vector2(0f, 侧板底边偏移);
                _centerPlates.sizeDelta = new Vector2(CenterPlatesWidth, SidePlateHeight);
                var layout = _centerPlates.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.childAlignment = TextAnchor.MiddleCenter;
                layout.spacing = 侧板间距;
                layout.childControlWidth = false;
                layout.childControlHeight = false;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;
                var fit = _centerPlates.gameObject.AddComponent<ContentSizeFitter>();
                fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            if (_alchemyTarget != null && _alchemyTarget.parent != _centerPlates)
                _alchemyTarget.SetParent(_centerPlates, false);
            if (_deckButton != null && _deckButton.transform.parent != _centerPlates)
                _deckButton.transform.SetParent(_centerPlates, false);

            // 左侧：手牌预告 + 标准手牌（右缘锚定在炼金台左侧，手牌扩充时整组向左展开）
            if (_handCluster == null)
            {
                _handCluster = CreateBarContainer(_handZone, "HandCluster");
                _handCluster.anchorMin = _handCluster.anchorMax = new Vector2(0.5f, 0f);
                _handCluster.pivot = new Vector2(1f, 0f);
                _handCluster.anchoredPosition = new Vector2(HandRightEdgeX, 0f);
                _handCluster.sizeDelta = new Vector2(0f, HandCardH);
                var layout = _handCluster.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.childAlignment = TextAnchor.LowerRight;
                layout.spacing = 底部区间间距;
                layout.childControlWidth = false;
                layout.childControlHeight = false;
                layout.childScaleWidth = true;
                layout.childScaleHeight = true;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;
                var fit = _handCluster.gameObject.AddComponent<ContentSizeFitter>();
                fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            }
            if (_handCardsRect != null && _handCardsRect.parent != _handCluster)
                _handCardsRect.SetParent(_handCluster, false);

            // 右侧：商店区 + 商店预告（左缘锚定在牌库右侧，向右展开）
            if (_rightCluster == null)
            {
                _rightCluster = CreateBarContainer(_handZone, "RightCluster");
                _rightCluster.anchorMin = _rightCluster.anchorMax = new Vector2(0.5f, 0f);
                _rightCluster.pivot = new Vector2(0f, 0f);
                _rightCluster.anchoredPosition = new Vector2(ShopLeftEdgeX, 0f);
                _rightCluster.sizeDelta = new Vector2(0f, ShopCardH);
                var layout = _rightCluster.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.childAlignment = TextAnchor.LowerLeft;
                layout.spacing = 底部区间间距;
                layout.childControlWidth = false;
                layout.childControlHeight = false;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;
                var fit = _rightCluster.gameObject.AddComponent<ContentSizeFitter>();
                fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            }
            if (_producedHandZone != null && _producedHandZone.parent != _rightCluster)
                _producedHandZone.SetParent(_rightCluster, false);
        }

        /// <summary>布局跳变点（构建/首次重建）立即对齐并强制刷新布局组。</summary>
        private void ApplyBottomLayoutNow()
        {
            int count = _handCardSlots.Count;
            _handCenterX = HandCenterX(count);
            _dealRailX = _handCenterX;
            _bottomLayoutReady = true;
            if (_handContent != null) _handContent.anchoredPosition = Vector2.zero;
            if (_centerPlates != null) _centerPlates.anchoredPosition = new Vector2(0f, 侧板底边偏移);
            if (_handCluster != null) _handCluster.anchoredPosition = new Vector2(HandRightEdgeX, 0f);
            if (_rightCluster != null) _rightCluster.anchoredPosition = new Vector2(ShopLeftEdgeX, 0f);
            RebuildBottomLayout();
            ApplyBottomLayoutSmoothedValues();
        }

        /// <summary>强制立即重算三组布局（手牌槽宽/预告数量变化后调用，避免一帧延迟）。</summary>
        private void RebuildBottomLayout()
        {
            if (_centerPlates != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_centerPlates);
            if (_handCluster != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_handCluster);
            if (_rightCluster != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_rightCluster);
        }

        /// <summary>每帧平滑：发牌区标题与底部金线跟随手牌中心（手牌扩充时平滑左移）。</summary>
        private void UpdateBottomLayout()
        {
            int count = _handCardSlots.Count;
            float targetCenter = HandCenterX(count);
            if (!_bottomLayoutReady)
            {
                _handCenterX = targetCenter;
                _dealRailX = targetCenter;
                _bottomLayoutReady = true;
            }
            else
            {
                float dt = Time.unscaledDeltaTime;
                float k = 1f - Mathf.Exp(-Mathf.Max(1f, 布局让位速度) * dt);
                _handCenterX = Mathf.Lerp(_handCenterX, targetCenter, k);
                _dealRailX = _handCenterX;
                if (Mathf.Abs(_handCenterX - targetCenter) < 0.05f) _handCenterX = targetCenter;
            }
            ApplyBottomLayoutSmoothedValues();
        }

        private void ApplyBottomLayoutSmoothedValues()
        {
            if (_dealRail != null)
                _dealRail.anchoredPosition = new Vector2(_dealRailX, -57f);
            if (_handTextCombiner != null)
                ((RectTransform)_handTextCombiner.transform).anchoredPosition = new Vector2(_handCenterX, 118f);
        }

        /// <summary>画布底部中间的世界坐标（轮换退场/入场动画的共同落点）。</summary>
        private Vector3 CanvasBottomCenterWorld()
        {
            var canvasRt = (RectTransform)_canvas.transform;
            return canvasRt.TransformPoint(new Vector3(0f, -canvasRt.rect.height * 0.5f, 0f));
        }
    }
}
