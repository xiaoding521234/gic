using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GIC.UI
{
    /// <summary>Routes taps on TMP links without intercepting scroll drags.</summary>
    internal sealed class SkillLinkClick : MonoBehaviour, IPointerClickHandler
    {
        private TextMeshProUGUI _text;
        private Action<string> _onLink;

        internal static void Bind(TextMeshProUGUI text, Action<string> onLink)
        {
            var handler = text.GetComponent<SkillLinkClick>();
            if (handler == null) handler = text.gameObject.AddComponent<SkillLinkClick>();
            handler._text = text;
            handler._onLink = onLink;
            text.raycastTarget = true;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging || eventData.button != PointerEventData.InputButton.Left) return;
            var id = FindLink(_text, eventData.position, eventData.pressEventCamera);
            if (id != null) _onLink?.Invoke(id);
        }

        internal static string FindLink(TextMeshProUGUI text, Vector2 position, Camera camera)
        {
            if (text == null) return null;
            int index = TMP_TextUtilities.FindIntersectingLink(text, position, camera);
            return index >= 0 ? text.textInfo.linkInfo[index].GetLinkID() : null;
        }
    }
}
