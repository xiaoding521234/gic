using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>仅计算响应式单元格尺寸；间距、列数和比例仍由 prefab 配置。</summary>
    [RequireComponent(typeof(GridLayoutGroup))]
    public sealed class LobbySeatGrid : UIBehaviour
    {
        [SerializeField] private float cardAspect = 2.5f;
        [SerializeField] private float fixedCardHeight;

        protected override void OnEnable() { base.OnEnable(); Resize(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Resize(); }

        private void Resize()
        {
            var grid = GetComponent<GridLayoutGroup>();
            if (grid == null) return;
            int columns = Mathf.Max(1, grid.constraintCount);
            float width = (((RectTransform)transform).rect.width - grid.padding.horizontal - grid.spacing.x * (columns - 1)) / columns;
            if (width <= 0f) return;
            float height = fixedCardHeight > 0f ? fixedCardHeight : width / Mathf.Max(0.5f, cardAspect);
            grid.cellSize = new Vector2(width, height);
        }
    }
}
