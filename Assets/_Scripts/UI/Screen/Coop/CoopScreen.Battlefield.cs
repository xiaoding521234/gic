using GIC.Data;
using GIC.Tool;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

namespace GIC.UI
{
    public partial class CoopScreen
    {
        [SerializeField] private LobbyMapCover mapCover;
        [SerializeField] private Button mapViewButton;
        [SerializeField] private TextCombiner mapViewText;

        private readonly LobbyCoverIntro _coverIntro = new LobbyCoverIntro();
        private BattleMapConfig _shownMap;
        private bool _coverLoading;

        private bool IsRoomViewActive => isActiveAndEnabled && !isClosing && _currentState != RoomState.DisconnectedClient
            && roomPanel.activeInHierarchy;

        private void RefreshBattlefieldView()
        {
            if (!IsRoomViewActive) return;
            var map = GetSelectedMapConfig();
            var players = _playerManager?.GetAllPlayers();
            if (_shownMap == map)
            {
                if (map != null) mapPreview.RefreshPlayersOnly(players);
                return;
            }

            _shownMap = map;
            _coverIntro.CoverReplaced();
            mapPreview.gameObject.SetActive(map != null);
            mapPreview.Refresh(map, players);
            var anchor = map != null ? _positionManager?.GetPositionData(map.position) : null;
            _coverLoading = anchor != null;
            mapCover.SnapOpacity(_coverLoading && _coverIntro.WantsCover);
            // The cover is a still from this anchor; keep the selected period for this card until the map changes.
            mapCover.Load(anchor, TimeUtility.GetCurrentTimePeriodQuiet(), () => OnCoverResolved(map));
            RefreshMapViewButton();
        }

        private void OnCoverResolved(BattleMapConfig map)
        {
            if (!IsRoomViewActive || _shownMap != map) return;
            _coverLoading = false;
            if (map != null && !mapCover.IsAvailable)
            {
                _coverIntro.SkipMissingCover();
                mapCover.SnapOpacity(false);
            }
            mapCover.FinishLoading();
            RefreshMapViewButton();
        }

        private void ToggleBattlefieldView()
        {
            if (!IsRoomViewActive || !mapViewButton.gameObject.activeInHierarchy) return;
            _coverIntro.ToggleManually();
            RefreshMapViewButton();
        }

        private void RefreshMapViewButton()
        {
            bool show = _shownMap != null && !_coverLoading && mapCover.IsAvailable;
            mapViewButton.gameObject.SetActive(show);
            if (show)
                mapViewText.SetSingleEntry(new LocalizedString("UIText", _coverIntro.WantsCover ? "Coop_MapPreview" : "Coop_MapCover"));
        }

        private void TickBattlefieldView()
        {
            if (_shownMap == null || !IsRoomViewActive) return;
            double now = Time.unscaledTimeAsDouble;
            if (!_coverLoading && mapCover.IsAvailable && mapCover.IsFullyShown && _switchRoutine == null)
                _coverIntro.CoverFullyShown(now);
            if (_coverIntro.TryAutoSwitch(now)) RefreshMapViewButton();
            mapCover.FadeToward(_coverIntro.WantsCover && (_coverLoading || mapCover.IsAvailable), Time.unscaledDeltaTime);
        }

        private void ResetBattlefieldView(bool leaveRoom = false)
        {
            _shownMap = null;
            _coverLoading = false;
            _coverIntro.Reset();
            mapViewButton.gameObject.SetActive(false);
            // Let the final artwork leave with the room's exit animation. OnDisable releases its media.
            if (leaveRoom) return;
            mapCover.Clear();
            mapCover.SnapOpacity(false);
        }
    }

    internal sealed class LobbyCoverIntro
    {
        private const double HoldSeconds = 2.0;
        private bool _pending = true;
        private double _switchAt = double.PositiveInfinity;
        internal bool WantsCover { get; private set; } = true;

        internal void CoverReplaced() => _switchAt = double.PositiveInfinity;

        internal void CoverFullyShown(double now)
        {
            if (_pending && double.IsPositiveInfinity(_switchAt)) _switchAt = now + HoldSeconds;
        }

        internal bool TryAutoSwitch(double now)
        {
            if (!_pending || now < _switchAt) return false;
            SkipMissingCover();
            return true;
        }

        internal void SkipMissingCover()
        {
            _pending = false;
            WantsCover = false;
        }

        internal void ToggleManually()
        {
            _pending = false;
            WantsCover = !WantsCover;
        }

        internal void Reset()
        {
            _pending = true;
            WantsCover = true;
            CoverReplaced();
        }
    }
}
