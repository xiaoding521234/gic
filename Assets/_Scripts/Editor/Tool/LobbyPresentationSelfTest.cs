using System;
using System.Collections.Generic;
using System.Linq;
using GIC.Battle;
using GIC.Data;
using GIC.Framework;
using GIC.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GIC.Editor
{
    public static class LobbyPresentationSelfTest
    {
        [MenuItem("Tools/TG/联机界面/房间与外观回归检查")]
        public static void Run()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before checking lobby assets.");
            VerifyRules();
            VerifyIndependentTeams();
            VerifyProfiles();
            VerifyRosterSnapshots();
            VerifySenderIdentity();
            VerifyRequestBoundary();
            VerifyPrefabs();
            VerifyMapCard();
            VerifyCoverIntro();
            VerifyVacancyStates();
            VerifyControlStyles();
            VerifyButtonStates();
            Debug.Log("[GIC.Lobby] PASS: rules, profiles, snapshots, authority, map card, prefab wiring, control art, and button states.");
        }

        private static PlayerInfo Player(string id, TeamType team, bool ready = true, bool ai = false)
            => new PlayerInfo { PlayerID = id, Team = team, Color = id == PlayerID.Host ? PlayerColor.Red : PlayerColor.Blue,
                IsHost = id == PlayerID.Host, IsReady = ready, IsAI = ai };

        internal static void VerifyRules()
        {
            Require(RoomLobbyRules.Capacity(4, 6) == 4 && RoomLobbyRules.Capacity(8, 6) == 6
                && RoomLobbyRules.Capacity(0, 6) == 0 && RoomLobbyRules.Capacity(99, 99) == 8, "Capacity diverged from map/network limits.");
            var host = Player("0", TeamType.A, ready: false);
            var guest = Player("1", TeamType.B);
            var players = new List<PlayerInfo> { host, guest };
            Require(!RoomLobbyRules.RequiresReady(host) && RoomLobbyRules.RequiresReady(guest)
                && RoomLobbyRules.StartBlock(players, 4) == null, "Unready host was not exempt.");
            guest.IsReady = false;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_GuestsNeedReady", "Unready guest was admitted.");
            guest.IsAI = true;
            Require(!RoomLobbyRules.RequiresReady(guest) && RoomLobbyRules.StartBlock(players, 4) == null,
                "The host must be able to launch against AI without either seat toggling ready.");
            guest.Team = TeamType.A;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_NeedOpponents", "One-team game was admitted.");
            guest.Team = TeamType.C;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_InvalidTeamChoice", "A battle-only team was admitted to the room.");
            guest.Team = TeamType.B;
            guest.Color = host.Color;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_ColorConflict", "Duplicate player colors were admitted.");
            guest.Color = PlayerColor.Blue;
            host.SpawnPosition = guest.SpawnPosition = SpawnPositionType.Zone1;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_SpawnConflict", "Duplicate spawns were admitted.");
            guest.SpawnPosition = (SpawnPositionType)8;
            Require(RoomLobbyRules.StartBlock(players, 6, 8) == null, "Seat limit incorrectly restricted valid map spawn choices.");
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_InvalidSpawn", "Stale spawn did not block start.");
            Require(RoomLobbyRules.StartBlock(players, 0) == "Coop_NoUsableMap", "Missing map did not block start.");
            Require(RoomLobbyRules.CanEdit("0", "1") && RoomLobbyRules.CanEdit("1", "1")
                && !RoomLobbyRules.CanEdit("1", "0") && !RoomLobbyRules.CanEdit("1", "2")
                && !RoomLobbyRules.CanEdit("1", "1", hostOnly: true)
                && !RoomLobbyRules.CanEdit("0", "1", selfOnly: true)
                && !RoomLobbyRules.CanEdit(PlayerID.Unknown, "1"), "Room edit permissions regressed.");
            guest.IsAI = false;
            Require(RoomLobbyRules.CanKickSeat(PlayerID.Host, guest) && RoomLobbyRules.CanRemindSeat(PlayerID.Host, guest)
                && !RoomLobbyRules.CanKickSeat(PlayerID.Host, host) && !RoomLobbyRules.CanRemindSeat(PlayerID.Host, host)
                && !RoomLobbyRules.CanKickSeat("1", guest) && !RoomLobbyRules.CanRemindSeat("1", guest), "Seat action permissions regressed.");
            guest.IsReady = true;
            var ai = Player("AI_1", TeamType.A, ready: false, ai: true);
            Require(!RoomLobbyRules.CanRemindSeat(PlayerID.Host, guest) && !RoomLobbyRules.CanRemindSeat(PlayerID.Host, ai)
                && RoomLobbyRules.CanKickSeat(PlayerID.Host, ai), "A ready guest or an AI could be reminded to ready up.");
        }

        private static void VerifyIndependentTeams()
        {
            var host = Player(PlayerID.Host, TeamType.A, ready: false);
            var guest = Player("1", TeamType.B);
            var solo1 = Player("AI_1", TeamType.Independent, ready: false, ai: true);
            var solo2 = Player("AI_2", TeamType.Independent, ready: false, ai: true);
            solo1.Color = PlayerColor.Green;
            solo2.Color = PlayerColor.Yellow;
            var mixed = new[] { host, guest, solo1, solo2 };
            Require(RoomLobbyRules.IsTeamChoice(TeamType.Independent) && !RoomLobbyRules.IsTeamChoice(TeamType.I)
                && !TeamType.Independent.IsBattleTeam(), "Lobby and battle team types were not kept separate.");
            Require(RoomLobbyRules.StartBlock(mixed, 4) == null, "Mixed room could not start.");
            Require(RoomLobbyRules.StartBlock(new[] { solo1, solo2 }, 4) == null
                && RoomLobbyRules.StartBlock(new[] { solo1 }, 4) == "Coop_NeedOpponents",
                "Independent choices were not counted as separate opponents.");

            var randomState = UnityEngine.Random.state;
            try
            {
                var launch = BattleLaunchConfig.BuildFromRoster(null, mixed);
                var reversed = BattleLaunchConfig.BuildFromRoster(null, mixed.Reverse()).Players.ToDictionary(p => p.PlayerId, p => p.Team);
                Require(launch.Players.Select(p => p.PlayerId).SequenceEqual(mixed.Select(p => p.PlayerID))
                    && launch.Players[0].Team == TeamType.A && launch.Players[1].Team == TeamType.B,
                    "Team resolution changed shared teams or spawn order.");
                Require(launch.Players.Select(p => p.Team).Distinct().Count() == 4
                    && launch.Players.All(p => p.Team.IsBattleTeam() && p.Team == reversed[p.PlayerId])
                    && solo1.Team == TeamType.Independent && solo2.Team == TeamType.Independent,
                    "Solo teams collided, depended on enumeration order, or rewrote the room roster.");

                var payload = new StartBattleEvent { Players = launch.Players };
                var restored = NetworkEventRegistry.Unpack(NetworkEventRegistry.Pack(payload, PlayerID.Host)) as StartBattleEvent;
                Require(restored?.Players != null && restored.Players.Select(p => p.Team).SequenceEqual(launch.Players.Select(p => p.Team)),
                    "The LAN launch did not carry the resolved teams.");

                var allSolo = Enumerable.Range(0, 8).Select(i =>
                {
                    var player = Player(i == 0 ? PlayerID.Host : "AI_" + i, TeamType.Independent, ready: false, ai: i != 0);
                    player.Color = (PlayerColor)(i + 1);
                    return player;
                }).ToArray();
                Require(RoomLobbyRules.StartBlock(allSolo, 8) == null
                    && BattleLaunchConfig.BuildFromRoster(null, allSolo).Players.Select(p => p.Team).Distinct().Count() == 8,
                    "A full independent room ran out of distinct teams.");
            }
            finally { UnityEngine.Random.state = randomState; }
        }

        internal static void VerifyProfiles()
        {
            var units = Resources.Load<UnitConfig>("Configs/UnitConfig");
            Require(units != null && PlayerProfileCatalog.Avatars(units).Count > 0, "Profile portrait catalog is empty.");
            var normalized = PlayerProfileCatalog.Normalize(new PlayerProfile { avatarId = int.MaxValue, frameId = "../../external", titleId = "../../external" }, units);
            Require(PlayerProfileCatalog.IsAvailableAvatar(units, normalized.avatarId) && normalized.frameId == "traveler"
                && normalized.titleId == PlayerTitleCatalog.DefaultId, "Invalid IDs escaped the catalog boundary.");
            foreach (string id in PlayerProfileCatalog.FrameIds)
            {
                normalized.frameId = id;
                var json = JsonUtility.ToJson(normalized);
                var restored = JsonUtility.FromJson<PlayerProfile>(json);
                Require(restored.avatarId == normalized.avatarId && restored.frameId == id, "Profile round-trip lost a frame.");
            }
            var copy = normalized.Copy(); copy.frameId = "none";
            Require(normalized.frameId == "starlight", "Profile picker draft mutated the saved selection.");
            var legacy = JsonUtility.FromJson<PlayerSaveData>("{\"saveVersion\":12,\"playerName\":\"Legacy\"}");
            legacy.EnsureValid();
            Require(legacy.profile != null && PlayerProfileCatalog.IsKnownFrame(legacy.profile.frameId)
                && legacy.profile.titleId == PlayerTitleCatalog.DefaultId, "Old save without profile did not receive defaults.");
            var initial = Resources.Load<InitialSaveConfig>("Configs/InitialSaveConfig");
            var titles = PlayerTitleCatalog.Unlocked(units, initial.initialUnits.Where(entry => entry.count > 0).Select(entry => (int)entry.unit));
            string kaeya = PlayerTitleCatalog.ForUnit(UnitName.Kaeya);
            Require(titles.Contains(kaeya) && titles.Contains(PlayerTitleCatalog.ForUnit(UnitName.Barbara))
                && !titles.Contains(PlayerTitleCatalog.ForUnit(UnitName.Lisa)), "Starter titles do not follow the starting collection.");
            var save = new PlayerSaveData { profile = new PlayerProfile { titleId = kaeya } };
            var draft = save.profile.Copy();
            draft.titleId = PlayerTitleCatalog.DefaultId;
            var restoredSave = JsonUtility.FromJson<PlayerSaveData>(JsonUtility.ToJson(save));
            restoredSave.EnsureValid();
            var profileRequest = NetworkEventRegistry.Unpack(NetworkEventRegistry.Pack(new SetPlayerProfileRequestEvent
                { Profile = restoredSave.profile }, "1")) as SetPlayerProfileRequestEvent;
            Require(save.profile.titleId == kaeya && profileRequest?.Profile.titleId == kaeya
                && PlayerTitleCatalog.Label(kaeya).TableEntryReference.Key == "Kaeya", "Title failed draft isolation, persistence, or LAN round-trip.");
        }

        internal static void VerifyRosterSnapshots()
        {
            var manager = new PlayerManager();
            var snapshot = Player("1", TeamType.Independent);
            snapshot.SpawnPosition = (SpawnPositionType)3;
            snapshot.AIDifficulty = AIDifficulty.Grandmaster;
            snapshot.AIPersona = "侦察家";
            snapshot.Profile = new PlayerProfile { avatarId = (int)UnitName.Amber, frameId = "wind", titleId = PlayerTitleCatalog.ForUnit(UnitName.Barbara) };
            manager.RegisterPlayer("1", "Guest", TeamType.B, PlayerColor.Blue, false, "LAN", snapshot: snapshot);
            var player = manager.GetPlayerInfo("1");
            Require(player.IsReady && player.Team == TeamType.Independent && (int)player.SpawnPosition == 3 && player.AIPersona == "侦察家"
                && player.Profile.frameId == "wind" && player.Profile.titleId == PlayerTitleCatalog.ForUnit(UnitName.Barbara),
                "Late join reconstructed a partial roster snapshot.");
            manager.RegisterPlayer(PlayerID.Host, "Host", TeamType.A, PlayerColor.Red, true, "LAN");
            manager.RegisterPlayer("AI_1", "AI", TeamType.Independent, PlayerColor.Green, false, "AI", isAI: true);
            manager.ToggleReady(PlayerID.Host);
            manager.ToggleReady("AI_1");
            Require(!manager.GetPlayerInfo(PlayerID.Host).IsReady && manager.GetPlayerInfo("AI_1").IsReady,
                "A readiness request changed an exempt player.");
            Require(!manager.IsSameTeam("1", "AI_1") && manager.IsSameTeam("1", "1"), "Independent seats were treated as allies.");
            Require(manager.ResetHumanReadiness().Count == 1 && !player.IsReady && manager.GetPlayerInfo("AI_1").IsReady,
                "Configuration change reset AI readiness or left a human ready.");
            manager.SetSelfPlayerID("1"); manager.ClearPlayers();
            Require(manager.SelfPlayerID == PlayerID.Offline && manager.GetPlayerCount() == 0, "Reconnection retained stale identity.");
        }

        internal static void VerifyRequestBoundary()
        {
            Require(NetworkEventBus.IsClientRequest(new SetPlayerProfileRequestEvent())
                && NetworkEventBus.IsClientRequest(new ClientDeckEvent())
                && NetworkEventBus.IsClientRequest(new ClientBattleReadyEvent())
                && !NetworkEventBus.IsClientRequest(new AddPlayerEvent())
                && !NetworkEventBus.IsClientRequest(new UpdatePlayerInfoEvent())
                && !NetworkEventBus.IsClientRequest(new UpdateRoomInfoEvent())
                && !NetworkEventBus.IsClientRequest(new SetSelfPlayerEvent())
                && !NetworkEventBus.IsClientRequest(new KickedFromRoomEvent())
                && !NetworkEventBus.IsClientRequest(new ReadyReminderEvent())
                && !NetworkEventBus.IsClientRequest(new StartBattleEvent()), "Client could forge server-owned lobby state.");
        }

        private static void VerifySenderIdentity()
        {
            foreach (string assigned in new[] { null, "", PlayerID.Offline, "17", PlayerID.Host })
            {
                var sender = NetworkEventBus.ResolveSelfConnectionId(server: true, assignedId: assigned);
                var message = NetworkEventRegistry.Pack(new UpdateRoomInfoEvent(), sender);
                Require(message.SenderID == PlayerID.Host && NetworkEventRegistry.Unpack(message)?.SourcePlayerID == PlayerID.Host,
                    "Host room messages must carry the Host ID even before seat assignment or after switching roles.");
            }
            Require(NetworkEventBus.ResolveSelfConnectionId(false, null) == PlayerID.Offline
                && NetworkEventBus.ResolveSelfConnectionId(false, "") == PlayerID.Offline
                && NetworkEventBus.ResolveSelfConnectionId(false, PlayerID.Offline) == PlayerID.Offline
                && NetworkEventBus.ResolveSelfConnectionId(false, "17") == "17",
                "Client sender must use the assigned seat, or remain offline while waiting for it.");
        }

        internal static void VerifyPrefabs()
        {
            foreach (string path in new[]
            {
                "Assets/Resources/Prefabs/UIPanels/CoopScreen.prefab",
                "Assets/Resources/Prefabs/UIPanels/SettingsScreen.prefab",
                "Assets/Resources/Prefabs/CoopScreen/PlayerRow.prefab",
                "Assets/Resources/Prefabs/CoopScreen/ServerButton.prefab",
                "Assets/Resources/Prefabs/CoopScreen/OpenSeat.prefab",
                "Assets/Resources/Prefabs/CoopScreen/PlayerAvatar.prefab",
                "Assets/Resources/Prefabs/CoopScreen/PlayerProfilePicker.prefab",
                "Assets/Resources/Prefabs/CoopScreen/ProfileOption.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentPrimaryButton.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentSecondaryButton.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentDropdown.prefab",
            })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Require(prefab != null, "Missing lobby prefab: " + path);
                foreach (var transform in prefab.GetComponentsInChildren<Transform>(true))
                    Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) == 0, "Missing script in " + path + "/" + transform.name);
                foreach (var behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!(behaviour is CoopScreen || behaviour is PlayerRowView || behaviour is LobbySeatSettings
                        || behaviour is LobbyVacantSeatView || behaviour is PlayerAvatarView
                        || behaviour is ProfileOptionView || behaviour is PlayerProfilePicker || behaviour is LobbyServerView
                        || behaviour is LobbyMapCover || behaviour is LobbySeatActions || behaviour is BattleMapPreviewUI)) continue;
                    var serialized = new SerializedObject(behaviour);
                    var property = serialized.GetIterator();
                    while (property.NextVisible(true))
                        if (property.propertyType == SerializedPropertyType.ObjectReference && property.name != "m_Script")
                            Require(property.objectReferenceValue != null, "Missing reference: " + path + "/" + behaviour.GetType().Name + "." + property.propertyPath);
                }
            }
            var seat = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/CoopScreen/PlayerRow.prefab");
            Require(seat.GetComponentInChildren<CircularPortraitImage>(true) != null, "Player portrait is not circular.");
            var coop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/UIPanels/CoopScreen.prefab");
            var controls = coop.GetComponentInChildren<LobbySeatSettings>(true);
            var dropdowns = controls.GetComponentsInChildren<TMP_Dropdown>(true);
            Require(dropdowns.Length == 4, "Expected a single shared set of tactical fields.");
            foreach (var dropdown in dropdowns)
                Require(dropdown.template != null && dropdown.captionText != null && dropdown.itemText != null, "Seat dropdown template is incomplete.");
            var actions = coop.GetComponentInChildren<LobbySeatActions>(true);
            Require(actions != null && actions.GetComponentInParent<RectMask2D>(true) == null
                && actions.GetComponentsInChildren<Button>(true).Length == 2, "The seat clip rect must not clip the two-action popover.");
        }

        internal static void VerifyCoverIntro()
        {
            var intro = new LobbyCoverIntro();
            Require(intro.WantsCover && !intro.TryAutoSwitch(42), "Cover time started before artwork was visible.");
            intro.CoverFullyShown(42);
            intro.CoverFullyShown(43);
            Require(!intro.TryAutoSwitch(43.999) && intro.TryAutoSwitch(44) && !intro.WantsCover,
                "The cover did not hold for two seconds from its first visible frame.");
            intro.ToggleManually();
            intro.CoverFullyShown(45);
            Require(intro.WantsCover && !intro.TryAutoSwitch(50), "Reopening the cover started a second intro.");
            intro.Reset();
            intro.CoverFullyShown(51);
            intro.ToggleManually();
            intro.ToggleManually();
            Require(!intro.TryAutoSwitch(60) && intro.WantsCover, "Manual switching did not cancel the room intro.");
            intro.Reset();
            intro.CoverFullyShown(61);
            intro.CoverReplaced();
            Require(!intro.TryAutoSwitch(70), "The old cover's timer survived a map change.");
            intro.CoverFullyShown(70);
            Require(intro.TryAutoSwitch(72), "Rejoining or replacing a map did not reset the hold.");
            intro.Reset();
            intro.SkipMissingCover();
            Require(!intro.WantsCover && !intro.TryAutoSwitch(80), "A missing cover did not fall back to tactical mode.");
        }

        private static void VerifyMapCard()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/UIPanels/CoopScreen.prefab");
            var cover = UnityEngine.Object.Instantiate(prefab.GetComponentInChildren<LobbyMapCover>(true));
            var preview = UnityEngine.Object.Instantiate(prefab.GetComponentInChildren<BattleMapPreviewUI>(true));
            var config = ScriptableObject.CreateInstance<BattleMapConfig>();
            try
            {
                var photo = cover.transform.Find("PositionImage").GetComponent<Image>();
                var badge = cover.transform.Find("MapModeBadge").gameObject;
                cover.SetVisible(true);
                Require(!cover.IsAvailable && !photo.enabled && !badge.activeSelf, "The card shows placeholder cover art.");
                photo.sprite = badge.GetComponent<Image>().sprite; // Simulate a completed cover load without Addressables.
                cover.SetVisible(true);
                Require(cover.IsAvailable && photo.enabled && badge.activeSelf, "Loaded cover is not visible.");
                cover.SetVisible(false);
                Require(cover.IsAvailable && !photo.enabled && !badge.activeSelf, "Switching views discarded or leaked the cover visual.");

                const int split = CellMetrics.TerrainCellsPerChunk;
                config.width = 3;
                config.height = 2;
                config.rows.AddRange(new[] { "GGG", "GGG" });
                for (int y = 0; y < 2 * split; y++)
                    config.terrainRows.Add(new string('G', split) + new string(y < split ? 'W' : 'G', split) + new string('G', split));
                config.spawnZones.Add(new SpawnZone { zoneIndex = 1, center = new BattleCell(1, 0) });
                var pixels = BattleMapPreviewTerrain.Rasterize(config.BuildData(), out int width, out int height);
                var water = pixels[(height / 4) * width + width / 2];
                var land = pixels[(height * 3 / 4) * width + width / 2];
                Require(water.b - water.r > 50 && land.r > 160, "The card lost fine terrain or flipped the map's vertical axis.");
                Require(BattleMapPreviewUI.FitInside(new Vector2(270f, 248f), 3, 2) == new Vector2(270f, 180f),
                    "Non-square maps must retain their aspect ratio.");

                var player = new PlayerInfo { SpawnPosition = SpawnPositionType.Zone1, Color = PlayerColor.Blue };
                preview.gameObject.SetActive(true);
                preview.Refresh(config, new[] { player });
                var marker = (RectTransform)preview.transform.Find("TacticalViewport/TacticalBoard/SpawnMarkers/Spawn1");
                var fill = marker.Find("Color").GetComponent<Image>();
                Require(marker.anchorMin == new Vector2(0.5f, 0.25f) && fill.color == player.Color.ToColor(),
                    "Spawn pin does not match the map coordinates or the player color.");
                player.SpawnPosition = SpawnPositionType.Random;
                preview.RefreshPlayersOnly(new[] { player });
                Require(fill.color != player.Color.ToColor(), "Random spawn must not claim a pin.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cover.gameObject);
                UnityEngine.Object.DestroyImmediate(preview.gameObject);
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        private static void VerifyVacancyStates()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/CoopScreen/OpenSeat.prefab");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                instance.hideFlags = HideFlags.HideAndDontSave;
                var seat = instance.GetComponent<LobbyVacantSeatView>();
                var button = instance.GetComponent<Button>();
                seat.Present(open: true, isHost: true);
                Require(button.interactable && button.targetGraphic.raycastTarget
                    && instance.transform.Find("Available").gameObject.activeSelf, "Host cannot use open seat to add AI.");
                seat.Present(open: true, isHost: false);
                Require(!button.interactable && !button.targetGraphic.raycastTarget, "Guest can use the host's add-AI entry.");
                seat.Present(open: false, isHost: true);
                Require(!button.interactable && !button.targetGraphic.raycastTarget
                    && instance.transform.Find("Unavailable").gameObject.activeSelf
                    && !instance.transform.Find("Available").gameObject.activeSelf, "Decorative seat could be used as capacity.");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        internal static void VerifyControlStyles()
        {
            foreach (string path in new[]
            {
                "Assets/Resources/Prefabs/UIPanels/CoopScreen.prefab",
                "Assets/Resources/Prefabs/CoopScreen/PlayerRow.prefab",
                "Assets/Resources/Prefabs/CoopScreen/ServerButton.prefab",
                "Assets/Resources/Prefabs/CoopScreen/OpenSeat.prefab",
                "Assets/Resources/Prefabs/CoopScreen/PlayerProfilePicker.prefab",
                "Assets/Resources/Prefabs/CoopScreen/ProfileOption.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentPrimaryButton.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentSecondaryButton.prefab",
                "Assets/Resources/Prefabs/UI/Button/OrnamentDropdown.prefab",
            })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var button in prefab.GetComponentsInChildren<Button>(true))
                {
                    Require(button is OrnamentButton, "Generic button survived in " + path + "/" + button.name);
                    VerifySpriteStates(button, path);
                    var serialized = new SerializedObject(button);
                    var graphics = serialized.FindProperty("foregroundGraphics");
                    Require(graphics.arraySize > 0, "Button label is not state-driven: " + path + "/" + button.name);
                    for (int i = 0; i < graphics.arraySize; i++)
                        Require(graphics.GetArrayElementAtIndex(i).objectReferenceValue != null, "Missing state-driven foreground.");
                }
                foreach (var dropdown in prefab.GetComponentsInChildren<TMP_Dropdown>(true))
                    VerifySpriteStates(dropdown, path);
            }
            foreach (string path in new[] { "pill_primary_normal", "pill_secondary_normal", "field_normal", "selection_border" })
            {
                var importer = AssetImporter.GetAtPath(LobbyPresentationAssets.ArtDirectory + "/" + path + ".png") as TextureImporter;
                Require(importer != null && importer.textureType == TextureImporterType.Sprite
                    && !importer.mipmapEnabled && importer.spriteBorder.x > 0 && importer.spriteBorder.z > 0,
                    "Control sprite lost its nine-slice import configuration: " + path);
            }
        }

        private static void VerifySpriteStates(Selectable control, string path)
        {
            var image = control.targetGraphic as Image;
            Require(control.transition == Selectable.Transition.SpriteSwap && image != null
                && image.sprite != null && image.type == Image.Type.Sliced
                && AssetDatabase.GetAssetPath(image.sprite).StartsWith(LobbyPresentationAssets.ArtDirectory + "/"),
                "Control uses a placeholder sprite instead of authored art: " + path + "/" + control.name);
            var states = control.spriteState;
            Require(states.highlightedSprite != null && states.pressedSprite != null
                && states.selectedSprite != null && states.disabledSprite != null
                && states.highlightedSprite != states.pressedSprite,
                "Control is missing authored interaction states: " + path + "/" + control.name);
        }

        internal static void VerifyButtonStates()
        {
            GameObject instance = null;
            GameObject temporaryEvents = null;
            try
            {
                var events = EventSystem.current;
                if (events == null)
                {
                    temporaryEvents = new GameObject("LobbyControlTestEvents", typeof(EventSystem));
                    temporaryEvents.hideFlags = HideFlags.HideAndDontSave;
                    events = temporaryEvents.GetComponent<EventSystem>();
                }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/UI/Button/OrnamentPrimaryButton.prefab");
                instance = UnityEngine.Object.Instantiate(prefab);
                instance.hideFlags = HideFlags.HideAndDontSave;
                var button = instance.GetComponent<OrnamentButton>();
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var image = (Image)button.targetGraphic;
                var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left };
                button.OnPointerEnter(pointer);
                Require(image.overrideSprite == button.spriteState.highlightedSprite, "Hover state did not reach the authored sprite.");
                button.OnPointerDown(pointer);
                Require(image.overrideSprite == button.spriteState.pressedSprite, "Pressed state did not reach the authored sprite.");
                button.OnPointerUp(pointer);
                button.OnPointerExit(pointer);
                button.OnSelect(new BaseEventData(events));
                Require(image.overrideSprite == button.spriteState.selectedSprite, "Keyboard focus is not visible.");
                button.OnDeselect(new BaseEventData(events));
                button.interactable = false;
                Require(image.overrideSprite == button.spriteState.disabledSprite, "Disabled state did not reach the authored sprite.");
                var serialized = new SerializedObject(button);
                var label = (Graphic)serialized.FindProperty("foregroundGraphics").GetArrayElementAtIndex(0).objectReferenceValue;
                var disabled = serialized.FindProperty("foregroundColors").FindPropertyRelative("m_DisabledColor").colorValue;
                Require(label.color == disabled, "Disabled label retained its active color.");
                instance.SetActive(false);
                instance.SetActive(true);
                Require(image.overrideSprite == button.spriteState.disabledSprite && label.color == disabled,
                    "Reopening a disabled control restored an active appearance.");
                button.interactable = true;
                var group = instance.AddComponent<CanvasGroup>();
                group.interactable = false;
                Require(image.overrideSprite == button.spriteState.disabledSprite, "Parent interaction gating left the button visually enabled.");
                group.interactable = true;
                Require(image.overrideSprite == image.sprite, "Button did not return to its normal sprite.");
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                if (temporaryEvents != null) UnityEngine.Object.DestroyImmediate(temporaryEvents);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
