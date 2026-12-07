using System;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>准备区席位显示实时战术摘要；编辑集中在下方的席位设置。</summary>
    public sealed class PlayerRowView : MonoBehaviour
    {
        [SerializeField] private Button seatButton;
        [SerializeField] private PlayerAvatarView avatar;
        [SerializeField] private TextCombiner playerNameText;
        [SerializeField] private TextCombiner titleText;
        [SerializeField] private TextCombiner spawnText;
        [SerializeField] private TextCombiner teamText;
        [SerializeField] private Image colorSwatch;
        [SerializeField] private Button moreButton;
        [SerializeField] private GameObject hostBadge;
        [SerializeField] private GameObject readyIndicator;
        [SerializeField] private GameObject waitingIndicator;
        [SerializeField] private GameObject selectedAccent;

        private string _shownTitle;
        internal RectTransform MoreAnchor => (RectTransform)moreButton.transform;

        public void Setup(string playerId, Action<string> selectSeat, Action<string, RectTransform> openActions)
        {
            seatButton.onClick.AddListener(() => selectSeat(playerId));
            moreButton.onClick.AddListener(() => openActions(playerId, MoreAnchor));
        }

        public void RefreshFromPlayerInfo(PlayerInfo player, bool canManage)
        {
            avatar.Show(player.Profile);
            playerNameText.SetSingleEntry(player.PlayerName);
            string titleId = player.IsAI ? "ai" : PlayerTitleCatalog.Normalize(player.Profile?.titleId, PlayerAvatarView.Units);
            if (_shownTitle != titleId)
            {
                _shownTitle = titleId;
                titleText.SetSingleEntry(player.IsAI ? new LocalizedString("UIText", "Coop_AIPracticeTitle")
                    : PlayerTitleCatalog.Label(titleId));
            }
            if (player.SpawnPosition == SpawnPositionType.Random)
                spawnText.SetSingleEntry(new LocalizedString("UIText", "Random"));
            else
                spawnText.SetSingleEntry(((int)player.SpawnPosition).ToString());
            teamText.SetSingleEntry(LobbySeatSettings.TeamEntry(player.Team));
            colorSwatch.color = player.Color.ToColor();

            bool needsReady = RoomLobbyRules.RequiresReady(player);
            hostBadge.SetActive(player.IsHost);
            moreButton.gameObject.SetActive(canManage);
            readyIndicator.SetActive(player.IsAI || (needsReady && player.IsReady));
            waitingIndicator.SetActive(needsReady && !player.IsReady);
        }

        public void SetSelected(bool selected) => selectedAccent.SetActive(selected);
    }
}
