using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.Battle
{
    /// <summary>Catalog rows distinguish a preview click, details long press and purchase drag.</summary>
    public sealed class BuildingShopOfferButton : Button, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal BuildingShopPanelView panel;
        internal BuildingShopPanelView.Offer offer;
        private PointerEventData _press;
        private int? _dragPointer;
        private float _pressedAt;

        public override void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || _press != null || _dragPointer.HasValue) return;
            base.OnPointerDown(data);
            _press = data;
            _pressedAt = Time.unscaledTime;
        }

        public override void OnPointerUp(PointerEventData data)
        {
            base.OnPointerUp(data);
            if (_press == data) _press = null;
        }

        private void Update()
        {
            if (_press == null || Time.unscaledTime - _pressedAt < .45f || offer?.IsGoods != true) return;
            // A consumed long press cannot also start a drag or click on release.
            _press.eligibleForClick = false;
            _press = null;
            panel.Inspect(offer);
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || _dragPointer.HasValue) return;
            bool eligible = data.eligibleForClick;
            data.eligibleForClick = false;
            if (_press != null && _press != data) return;
            _press = null;
            if (eligible && panel.BeginDrag(offer, data)) _dragPointer = data.pointerId;
        }

        public void OnDrag(PointerEventData data)
        {
            if (_dragPointer == data.pointerId) panel.MoveDrag(offer, data);
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (_dragPointer != data.pointerId) return;
            _dragPointer = null;
            panel.EndDrag(offer, data);
        }

        internal void Cancel()
        {
            if (_press != null) _press.eligibleForClick = false;
            if (_dragPointer.HasValue) panel.CancelDrag(offer);
            _press = null;
            _dragPointer = null;
        }

        protected override void OnDisable()
        {
            Cancel();
            base.OnDisable();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Cancel();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Cancel();
        }
    }
}
