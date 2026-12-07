using System;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>One popover for the whole room, outside the seat grid's clip rect.</summary>
    public sealed class LobbySeatActions : MonoBehaviour, IClosable, IPointerClickHandler
    {
        [SerializeField] private RectTransform menu;
        [SerializeField] private CanvasGroup fade;
        [SerializeField] private Button kick;
        [SerializeField] private Button remind;
        [SerializeField] private TextCombiner kickLabel;
        [SerializeField] private TextCombiner remindLabel;
        [Autowired] private InputManager _input;

        private RectTransform _anchor;
        private Action<string, bool> _onAction;
        private bool _open;
        private Vector2 _rest;
        private Vector2 _slide;
        private float _visibility;
        internal string TargetId { get; private set; }

        private void Awake()
        {
            kick.onClick.AddListener(() => Choose(reminder: false));
            remind.onClick.AddListener(() => Choose(reminder: true));
            kickLabel.SetSingleEntry(new LocalizedString("UIText", "Coop_KickSeat"));
            remindLabel.SetSingleEntry(new LocalizedString("UIText", "Coop_RemindSeat"));
        }

        internal void Open(string actor, PlayerInfo target, RectTransform anchor, Action<string, bool> onAction)
        {
            if (!RoomLobbyRules.CanKickSeat(actor, target)) return;
            _anchor = anchor;
            _onAction = onAction;
            TargetId = target.PlayerID;
            _open = true;
            gameObject.SetActive(true);
            Refresh(actor, target);
            fade.interactable = true;
            fade.blocksRaycasts = true;
            PlaceMenu();
            ApplyMotion();
            if (_input == null) Wargame.Instance?.Context?.Inject(this);
            _input?.RegisterClosable(this);
            (remind.interactable ? remind : kick).Select();
        }

        internal void Refresh(string actor, PlayerInfo target)
        {
            if (!_open) return;
            if (target?.PlayerID != TargetId || !RoomLobbyRules.CanKickSeat(actor, target))
            {
                DismissImmediately();
                return;
            }
            remind.interactable = RoomLobbyRules.CanRemindSeat(actor, target);
        }

        private void LateUpdate()
        {
            if (_anchor == null || !_anchor.gameObject.activeInHierarchy)
            {
                DismissImmediately();
                return;
            }
            _visibility = Mathf.MoveTowards(_visibility, _open ? 1f : 0f, Time.unscaledDeltaTime / (_open ? 0.19f : 0.13f));
            if (!_open && _visibility <= 0f) DismissImmediately();
            else
            {
                PlaceMenu();
                ApplyMotion();
            }
        }

        private void PlaceMenu()
        {
            var overlay = (RectTransform)transform;
            var bounds = overlay.rect;
            var edge = _anchor.rect;
            var lower = overlay.InverseTransformPoint(_anchor.TransformPoint(new Vector3(edge.xMax, edge.yMin)));
            var upper = overlay.InverseTransformPoint(_anchor.TransformPoint(new Vector3(edge.xMax, edge.yMax)));
            const float gap = 8f;
            bool above = lower.y - gap - menu.rect.height < bounds.yMin + gap;
            float right = Mathf.Clamp(lower.x, bounds.xMin + menu.rect.width + gap, bounds.xMax - gap);
            float top = above ? upper.y + gap + menu.rect.height : lower.y - gap;
            top = Mathf.Clamp(top, bounds.yMin + menu.rect.height + gap, bounds.yMax - gap);
            _rest = new Vector2(right, top) - bounds.center;
            _slide = new Vector2(0f, above ? -8f : 8f);
        }

        private void ApplyMotion()
        {
            float t = Mathf.SmoothStep(0f, 1f, _visibility);
            fade.alpha = t;
            menu.anchoredPosition = _rest + _slide * (1f - t);
        }

        private void Choose(bool reminder)
        {
            if (!_open) return;
            string id = TargetId;
            var callback = _onAction;
            Close();
            callback?.Invoke(id, reminder);
        }

        public void OnPointerClick(PointerEventData eventData) => Close();

        public void Close()
        {
            if (!_open) return;
            _open = false;
            _onAction = null;
            TargetId = null;
            fade.interactable = false;
            _input?.UnregisterClosable(this);
            if (_anchor != null && _anchor.TryGetComponent<Button>(out var trigger)) trigger.Select();
        }

        internal void DismissImmediately() => gameObject.SetActive(false);

        private void OnDisable()
        {
            _input?.UnregisterClosable(this);
            _open = false;
            TargetId = null;
            _onAction = null;
            _anchor = null;
            _visibility = 0f;
        }
    }
}
