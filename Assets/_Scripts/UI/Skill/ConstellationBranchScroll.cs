using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>Scrolls one tier horizontally and routes vertical input to the card wall.</summary>
    internal sealed class ConstellationBranchScroll : ScrollRect
    {
        private const float EdgeTolerance = 0.5f;
        private ScrollRect _wall;
        private CanvasGroup _previous;
        private CanvasGroup _next;
        private ScrollRect _dragTarget;
        private PointerEventData _drag;

        private float Range => Mathf.Max(0f, content.rect.width - viewport.rect.width);
        private float Offset => -content.anchoredPosition.x;

        // Report natural height but not minimum width: the parent must stay within the viewport.
        public override float preferredHeight => content != null ? LayoutUtility.GetPreferredHeight(content) : -1f;
        public override int layoutPriority => 1;

        internal void Bind(ScrollRect wall, CanvasGroup previous, CanvasGroup next)
        {
            _wall = wall;
            _previous = previous;
            _next = next;
            UpdateArrows();
        }

        public override void SetLayoutHorizontal()
        {
            base.SetLayoutHorizontal();
            if (content == null || viewport == null) return;
            float range = Mathf.Max(0f, LayoutUtility.GetMinWidth(content) - viewport.rect.width);
            content.sizeDelta = new Vector2(range, 0f);
            // Clamp to the new range on resize, resetting to the left when everything fits.
            SetContentAnchoredPosition(new Vector2(Mathf.Clamp(content.anchoredPosition.x, -range, 0f), 0f));
            UpdateArrows();
        }

        internal void Page(int direction)
        {
            if (!CanHandleInput() || Range <= EdgeTolerance) return;
            StopMovement();
            float step = Mathf.Max(1f, viewport.rect.width - 16f);
            horizontalNormalizedPosition = Mathf.Clamp01((Offset + direction * step) / Range);
            UpdateArrows();
        }

        public override void OnScroll(PointerEventData data)
        {
            if (!CanHandleInput()) return;
            bool trackpadPan = Mathf.Abs(data.scrollDelta.x) > Mathf.Abs(data.scrollDelta.y);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Range > EdgeTolerance && (trackpadPan || shift)) base.OnScroll(data);
            else if (!trackpadPan) _wall.OnScroll(data);
        }

        public override void OnInitializePotentialDrag(PointerEventData data)
        {
            if (!CanHandleInput() || _drag != null) return;
            base.OnInitializePotentialDrag(data);
            _wall.OnInitializePotentialDrag(data);
        }

        public override void OnBeginDrag(PointerEventData data)
        {
            if (!CanHandleInput() || _drag != null || data.button != PointerEventData.InputButton.Left) return;
            var delta = data.position - data.pressPosition;
            _drag = data;
            _dragTarget = Range > EdgeTolerance && Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? this : _wall;
            var position = data.position;
            data.position = data.pressPosition;
            try
            {
                if (_dragTarget == this) base.OnBeginDrag(data);
                else _wall.OnBeginDrag(data);
            }
            finally { data.position = position; }
        }

        public override void OnDrag(PointerEventData data)
        {
            if (data != _drag || !CanHandleInput()) return;
            if (_dragTarget == this) base.OnDrag(data);
            else _dragTarget.OnDrag(data);
        }

        public override void OnEndDrag(PointerEventData data)
        {
            if (data == _drag) EndDrag();
        }

        internal void StopScrolling()
        {
            EndDrag();
            StopMovement();
        }

        protected override void OnDisable()
        {
            EndDrag();
            base.OnDisable();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            UpdateArrows();
        }

        private bool CanHandleInput() => IsActive() && _wall != null && _wall.isActiveAndEnabled;

        private void EndDrag()
        {
            if (_drag == null) return;
            if (_dragTarget == this) base.OnEndDrag(_drag);
            else if (_dragTarget != null) _dragTarget.OnEndDrag(_drag);
            _drag = null;
            _dragTarget = null;
        }

        private void UpdateArrows()
        {
            if (content == null || viewport == null) return;
            SetArrowVisible(_previous, Offset > EdgeTolerance);
            SetArrowVisible(_next, Range - Offset > EdgeTolerance);
        }

        private static void SetArrowVisible(CanvasGroup arrow, bool visible)
        {
            if (arrow == null || arrow.blocksRaycasts == visible) return;
            arrow.blocksRaycasts = arrow.interactable = visible;
            arrow.alpha = visible ? 1f : 0f;
        }
    }
}
