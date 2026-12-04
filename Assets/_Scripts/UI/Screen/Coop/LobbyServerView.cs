using System;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    public sealed class LobbyServerView : MonoBehaviour
    {
        [SerializeField] private TextCombiner hostName;
        [SerializeField] private TextCombiner endpoint;
        [SerializeField] private TextCombiner occupancy;
        [SerializeField] private TextCombiner joinLabel;
        [SerializeField] private Button joinButton;

        public void Setup(string host, string address, int count, int capacity, Action join)
        {
            hostName.SetSingleEntry(host);
            endpoint.SetSingleEntry(address);
            occupancy.SetSingleEntry(capacity > 0 ? $"{count} / {capacity}" : "—");
            bool full = capacity > 0 && count >= capacity;
            joinLabel.SetSingleEntry(new LocalizedString("UIText", full ? "Coop_Full" : "Coop_Join"));
            joinButton.interactable = !full;
            joinButton.onClick.RemoveAllListeners();
            joinButton.onClick.AddListener(() => join());
        }
    }
}
