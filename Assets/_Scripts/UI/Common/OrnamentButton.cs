using System;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>装饰按钮：保留标准按钮行为，前景与底图同步响应交互状态；样式由预制体配置。</summary>
    [AddComponentMenu("GIC/UI/Ornament Button")]
    public sealed class OrnamentButton : Button
    {
        [SerializeField] private Graphic[] foregroundGraphics = Array.Empty<Graphic>();
        [SerializeField] private ColorBlock foregroundColors = ColorBlock.defaultColorBlock;
        [SerializeField] private Graphic[] accentGraphics = Array.Empty<Graphic>();
        [SerializeField] private ColorBlock accentColors = ColorBlock.defaultColorBlock;

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            ApplyForeground(foregroundGraphics, StateColor(foregroundColors, state));
            ApplyForeground(accentGraphics, StateColor(accentColors, state));
        }

        private static Color StateColor(ColorBlock palette, SelectionState state)
        {
            switch (state)
            {
                case SelectionState.Highlighted: return palette.highlightedColor;
                case SelectionState.Pressed: return palette.pressedColor;
                case SelectionState.Selected: return palette.selectedColor;
                case SelectionState.Disabled: return palette.disabledColor;
                default: return palette.normalColor;
            }
        }

        private static void ApplyForeground(Graphic[] graphics, Color tint)
        {
            if (graphics == null) return;
            foreach (var graphic in graphics)
                if (graphic != null) graphic.color = tint;
        }
    }
}
