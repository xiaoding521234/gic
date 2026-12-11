using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>沿横向牌带拖一张牌。浮层只搬卡图，布局与逻辑顺序等确认后再更新。</summary>
    internal sealed class DeckCardReorderDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RectTransform _strip, _art, _ghost, _originalParent;
        private RectTransform _candidate;
        private ScrollRect _scroll;
        private Action<RectTransform> _drop;
        private Action<bool> _dragging;
        private Camera _camera;
        private Vector2 _screen;
        private Vector3 _artPosition, _artScale;
        private Quaternion _artRotation;
        private int _artIndex;
        private bool _canLift;

        internal void Bind(RectTransform strip, RectTransform art, Action<RectTransform> drop,
            Action<bool> dragging = null)
        {
            _strip = strip;
            _art = art;
            _drop = drop;
            _dragging = dragging;
            _canLift = art != transform;
            _scroll = strip != null ? strip.GetComponentInParent<ScrollRect>() : null;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || _ghost != null || _strip == null || _art == null) return;
            var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (canvas == null) return;
            e.eligibleForClick = false;
            GetComponent<HoverTiltEffect>()?.Suspend();
            _scroll?.StopMovement();
            _camera = e.pressEventCamera;
            _ghost = new GameObject("DeckCardDrag", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            _ghost.SetParent(canvas.transform, false);
            _ghost.GetComponent<CanvasGroup>().blocksRaycasts = false;
            _ghost.sizeDelta = _art.rect.size;
            if (_canLift)
            {
                _originalParent = (RectTransform)_art.parent;
                _artPosition = _art.anchoredPosition3D;
                _artScale = _art.localScale;
                _artRotation = _art.localRotation;
                _artIndex = _art.GetSiblingIndex();
                _art.SetParent(_ghost, true);
                _art.localPosition = Vector3.zero;
                _art.localScale *= 1.06f;
                _art.localRotation = Quaternion.Euler(0, 0, -6f);
            }
            else
            {
                // 局前复用对象池；不把原卡从布局中抽走，用星级光框标出拖动位置。
                var mark = _ghost.gameObject.AddComponent<Image>();
                mark.color = new Color(1f, 0.83f, 0.54f, 0.38f);
                mark.raycastTarget = false;
                _ghost.sizeDelta = new Vector2(6f, _art.rect.height * Mathf.Abs(_art.lossyScale.y / canvas.transform.lossyScale.y));
            }
            _dragging?.Invoke(true);
            UiSfx.Play(UiSfxKind.Pickup, 0.35f);
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (_ghost == null) return;
            _screen = e.position;
            UpdateDrop();
        }

        private void Update()
        {
            if (_ghost == null || _scroll == null || _scroll.viewport == null) return;
            var viewport = _scroll.viewport;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, _screen, _camera, out var local)
                || !viewport.rect.Contains(local)) return;
            float range = _strip.rect.width - viewport.rect.width;
            if (range <= 0f) return;
            const float edge = 58f;
            float drive = Mathf.Clamp01(1f - (viewport.rect.xMax - local.x) / edge)
                - Mathf.Clamp01(1f - (local.x - viewport.rect.xMin) / edge);
            if (drive == 0f) return;
            _scroll.horizontalNormalizedPosition = Mathf.Clamp01(_scroll.horizontalNormalizedPosition
                + Time.unscaledDeltaTime * drive * 740f / range);
            UpdateDrop();
        }

        private void UpdateDrop()
        {
            _candidate = null;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)_ghost.parent, _screen, _camera, out var world))
                _ghost.position = world;
            var hitRect = _scroll != null && _scroll.viewport != null ? _scroll.viewport : _strip;
            if (!RectTransformUtility.RectangleContainsScreenPoint(hitRect, _screen, _camera)) return;
            float nearest = float.PositiveInfinity;
            foreach (Transform child in _strip)
            {
                if (child is not RectTransform slot || !child.gameObject.activeSelf) continue;
                var center = RectTransformUtility.WorldToScreenPoint(_camera, slot.TransformPoint(slot.rect.center));
                float distance = Mathf.Abs(center.x - _screen.x);
                if (distance >= nearest) continue;
                nearest = distance;
                _candidate = slot;
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (_ghost == null) return;
            OnDrag(e);
            var target = _candidate;
            ResetDrag();
            if (target != null && target != transform) _drop?.Invoke(target);
        }

        private void OnDisable() => ResetDrag();

        private void ResetDrag()
        {
            if (_ghost == null) return;
            if (_art != null && _originalParent != null)
            {
                _art.SetParent(_originalParent, false);
                _art.SetSiblingIndex(_artIndex);
                _art.anchoredPosition3D = _artPosition;
                _art.localScale = _artScale;
                _art.localRotation = _artRotation;
            }
            _originalParent = null;
            _ghost.gameObject.SetActive(false);
            Destroy(_ghost.gameObject);
            _ghost = null;
            _dragging?.Invoke(false);
            GetComponent<HoverTiltEffect>()?.Resume();
        }
    }
}
