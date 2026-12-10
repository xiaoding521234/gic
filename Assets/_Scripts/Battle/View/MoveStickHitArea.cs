using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.Battle
{
    public sealed class MoveStickHitArea : Image, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RectTransform _button;
        private float _radiusSquared;
        private Func<bool> _canBeginDrag;

        public event Action<PointerEventData> DragBegan;
        public event Action<PointerEventData> DragMoved;
        public event Action<PointerEventData> DragEnded;

        public static MoveStickHitArea Create(RectTransform canvas, RectTransform button, float radius, Func<bool> canBeginDrag)
        {
            var area = new GameObject("MoveStickHitArea", typeof(MoveStickHitArea)).GetComponent<MoveStickHitArea>();
            area._button = button;
            radius = Mathf.Max(16f, radius);
            area._radiusSquared = radius * radius;
            area._canBeginDrag = canBeginDrag;

            // Stay behind every HUD control. Only the raycast below defines the effective circle.
            var rect = area.rectTransform;
            rect.SetParent(canvas, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            area.color = Color.clear;
            area.canvasRenderer.cullTransparentMesh = true;
            return area;
        }

        public override bool Raycast(Vector2 screenPoint, Camera eventCamera)
        {
            if (_button == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform, screenPoint, eventCamera, out var point)) return false;

            var center = (Vector2)rectTransform.InverseTransformPoint(_button.TransformPoint(_button.rect.center));
            return (point - center).sqrMagnitude <= _radiusSquared && _canBeginDrag() && base.Raycast(screenPoint, eventCamera);
        }

        public void OnBeginDrag(PointerEventData eventData) => DragBegan?.Invoke(eventData);
        public void OnDrag(PointerEventData eventData) => DragMoved?.Invoke(eventData);
        public void OnEndDrag(PointerEventData eventData) => DragEnded?.Invoke(eventData);
    }
}
