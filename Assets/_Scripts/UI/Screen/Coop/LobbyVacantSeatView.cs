using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>区分当前地图可用的空位与超出容量的装饰席位。</summary>
    public sealed class LobbyVacantSeatView : MonoBehaviour
    {
        [SerializeField] private Button addButton;
        [SerializeField] private GameObject openVisual;
        [SerializeField] private GameObject closedVisual;

        public void Bind(UnityAction addAI) => addButton.onClick.AddListener(addAI);

        public void Present(bool open, bool isHost)
        {
            openVisual.SetActive(open);
            closedVisual.SetActive(!open);
            addButton.interactable = open && isHost;
            addButton.targetGraphic.raycastTarget = open && isHost;
        }
    }
}
