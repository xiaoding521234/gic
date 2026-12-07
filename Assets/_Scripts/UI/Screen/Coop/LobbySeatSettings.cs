using System;
using System.Collections.Generic;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    /// <summary>复用同一组输入控件编辑当前席位，联机请求与房间权限规则保持不变。</summary>
    public sealed class LobbySeatSettings : MonoBehaviour
    {
        [SerializeField] private GameObject fields;
        [SerializeField] private TextCombiner selectionLabel;
        [SerializeField] private TextCombiner seatStatus;
        [SerializeField] private TextCombiner aiSummary;
        [SerializeField] private LocalizedDropdown spawnDropdown;
        [SerializeField] private LocalizedDropdown colorDropdown;
        [SerializeField] private LocalizedDropdown teamDropdown;
        [SerializeField] private LocalizedDropdown manageDropdown;
        [SerializeField] private Image colorSwatch;

        private const int DifficultyCount = 4;
        private const int FirstPersona = 1 + DifficultyCount;
        private static readonly TeamType[] TeamChoices = { TeamType.A, TeamType.B, TeamType.Independent };
        private static readonly string[] Personas =
            { "狂战士", "守城者", "经济家", "指挥官", "赌徒", "交涉家", "背叛者", "侦察家" };

        private PlayerInfo _player;
        private string _playerId;
        private int _spawnCount = -1;
        private bool _canEdit;
        private bool _canManage;
        private bool _bound;

        private static LocalizedString Loc(string key) => new LocalizedString("UIText", key);

        internal static TextEntry TeamEntry(TeamType team) => team == TeamType.Independent
            ? new TextEntry(Loc("Coop_IndependentTeam"), "")
            : new TextEntry(null, team.ToString());

        private void BindOnce()
        {
            if (_bound) return;
            _bound = true;
            colorDropdown.SetOptionsFromEnum<PlayerColor>();
            var teams = new List<TextEntry>(TeamChoices.Length);
            foreach (var team in TeamChoices) teams.Add(TeamEntry(team));
            teamDropdown.SetOptionsFromEntries(teams);
            spawnDropdown.AddListener(OnSpawnSelected);
            colorDropdown.AddListener(OnColorSelected);
            teamDropdown.AddListener(OnTeamSelected);
            manageDropdown.AddListener(OnManageSelected);
        }

        public void Present(PlayerInfo player, int spawnCount, bool canEdit, bool canConfigureAI)
        {
            string id = player?.PlayerID;
            bool newSeat = id != _playerId;
            bool newMenu = _canManage != canConfigureAI;
            if (newSeat || spawnCount != _spawnCount || canEdit != _canEdit || newMenu) DismissDropdowns();

            _player = player;
            _playerId = id;
            _canEdit = canEdit;
            _canManage = canConfigureAI;
            fields.SetActive(player != null);
            selectionLabel.SetSingleEntry(Loc("Coop_SeatSettings"));
            if (player == null) return;

            BindOnce();
            if (spawnCount != _spawnCount)
            {
                _spawnCount = spawnCount;
                var options = new List<TextEntry> { new TextEntry(Loc("Random"), "") };
                for (int i = 1; i <= spawnCount; i++) options.Add(new TextEntry(null, i.ToString()));
                spawnDropdown.SetOptionsFromEntries(options);
            }

            selectionLabel.AddStaticEntry(" · " + player.PlayerName);
            seatStatus.SetSingleEntry(Loc(player.IsHost ? "Coop_ReadyNotRequired" : player.IsAI ? "Coop_AutoReady"
                : player.IsReady ? "Coop_Ready" : "Coop_NotReady"));
            colorSwatch.color = player.Color.ToColor();
            aiSummary.gameObject.SetActive(player.IsAI);
            if (player.IsAI)
            {
                aiSummary.SetSingleEntry(Loc("AI_Difficulty_" + player.AIDifficulty));
                aiSummary.AddEntry(Loc("AI_Persona_" + player.AIPersona), " · ");
            }

            spawnDropdown.SetValueWithoutNotify((int)player.SpawnPosition);
            colorDropdown.SetValueWithoutNotify((int)player.Color - 1);
            teamDropdown.SetValueWithoutNotify(Math.Max(0, Array.IndexOf(TeamChoices, player.Team)));
            spawnDropdown.SetInteractable(canEdit);
            colorDropdown.SetInteractable(canEdit);
            teamDropdown.SetInteractable(canEdit);
            manageDropdown.gameObject.SetActive(canConfigureAI);
            if (canConfigureAI && newMenu) BuildManageOptions();
        }

        internal void DismissDropdowns()
        {
            CloseMenu(spawnDropdown);
            CloseMenu(colorDropdown);
            CloseMenu(teamDropdown);
            CloseMenu(manageDropdown);
        }

        private static void CloseMenu(LocalizedDropdown field)
        {
            var menu = field.Dropdown;
            // Hide() 会保留淡出的旧选项；切席时立即清掉，避免旧菜单编辑新席位。
            if (!menu.IsExpanded) return;
            menu.enabled = false;
            menu.enabled = true;
        }

        private void BuildManageOptions()
        {
            var options = new List<TextEntry> { new TextEntry(Loc("Coop_AISettings"), "") };
            for (int i = 0; i < DifficultyCount; i++)
                options.Add(new TextEntry(Loc("AI_Difficulty_" + (AIDifficulty)i), ""));
            foreach (string persona in Personas)
                options.Add(new TextEntry(Loc("AI_Persona_" + persona), ""));
            manageDropdown.SetOptionsFromEntries(options);
            manageDropdown.SetValueWithoutNotify(0);
        }

        private void OnSpawnSelected(int index)
        {
            if (!_canEdit || _player == null) return;
            EventBusHub.Instance.Send(new SetSpawnRequestEvent
                { PlayerID = _playerId, SpawnPosition = (SpawnPositionType)index });
        }

        private void OnColorSelected(int index)
        {
            if (!_canEdit || _player == null) return;
            EventBusHub.Instance.Send(new SetColorRequestEvent
                { TargetPlayerID = _playerId, Color = (PlayerColor)(index + 1) });
        }

        private void OnTeamSelected(int index)
        {
            if (!_canEdit || _player == null || (uint)index >= (uint)TeamChoices.Length) return;
            EventBusHub.Instance.Send(new SetTeamRequestEvent
                { TargetPlayerID = _playerId, Team = TeamChoices[index] });
        }

        private void OnManageSelected(int index)
        {
            if (!_canManage || _player?.IsAI != true || index <= 0 || index >= FirstPersona + Personas.Length) return;
            EventBusHub.Instance.Send(new SetAIConfigRequestEvent
            {
                TargetPlayerID = _playerId,
                AIDifficulty = index < FirstPersona ? (AIDifficulty)(index - 1) : _player.AIDifficulty,
                AIPersona = index >= FirstPersona ? Personas[index - FirstPersona] : _player.AIPersona,
            });
            manageDropdown.SetValueWithoutNotify(0);
        }
    }
}
