using System;
using System.Collections.Generic;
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
            VerifyProfiles();
            VerifyRosterSnapshots();
            VerifySenderIdentity();
            VerifyRequestBoundary();
            VerifyPrefabs();
            VerifyControlStyles();
            VerifyButtonStates();
            Debug.Log("[GIC.Lobby] PASS: rules, profiles, snapshots, authority, prefab wiring, control art, and button states.");
        }

        private static PlayerInfo Player(string id, TeamType team, bool ready = true, bool ai = false)
            => new PlayerInfo { PlayerID = id, Team = team, Color = id == "0" ? PlayerColor.Red : PlayerColor.Blue, IsReady = ready, IsAI = ai };

        internal static void VerifyRules()
        {
            Require(RoomLobbyRules.Capacity(4, 6) == 4 && RoomLobbyRules.Capacity(8, 6) == 6
                && RoomLobbyRules.Capacity(0, 6) == 0 && RoomLobbyRules.Capacity(99, 99) == 8, "Capacity diverged from map/network limits.");
            var host = Player("0", TeamType.A);
            var guest = Player("1", TeamType.B);
            var players = new List<PlayerInfo> { host, guest };
            Require(RoomLobbyRules.StartBlock(players, 4) == null, "Valid two-team roster did not pass.");
            guest.IsReady = false;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_NotAllReady", "Unready guest was admitted.");
            guest.IsAI = true;
            Require(RoomLobbyRules.StartBlock(players, 4) == null, "AI readiness must be automatic.");
            guest.Team = TeamType.A;
            Require(RoomLobbyRules.StartBlock(players, 4) == "Coop_NeedTwoTeams", "One-team game was admitted.");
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
        }

        internal static void VerifyProfiles()
        {
            var units = Resources.Load<UnitConfig>("Configs/UnitConfig");
            Require(units != null && PlayerProfileCatalog.Avatars(units).Count > 0, "Profile portrait catalog is empty.");
            var normalized = PlayerProfileCatalog.Normalize(new PlayerProfile { avatarId = int.MaxValue, frameId = "../../external" }, units);
            Require(PlayerProfileCatalog.IsAvailableAvatar(units, normalized.avatarId) && normalized.frameId == "traveler", "Invalid IDs escaped the catalog boundary.");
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
            Require(legacy.profile != null && PlayerProfileCatalog.IsKnownFrame(legacy.profile.frameId), "Old save without profile did not receive defaults.");
        }

        internal static void VerifyRosterSnapshots()
        {
            var manager = new PlayerManager();
            var snapshot = Player("1", TeamType.B);
            snapshot.SpawnPosition = (SpawnPositionType)3;
            snapshot.AIDifficulty = AIDifficulty.Grandmaster;
            snapshot.AIPersona = "侦察家";
            snapshot.Profile = new PlayerProfile { avatarId = (int)UnitName.Amber, frameId = "wind" };
            manager.RegisterPlayer("1", "Guest", TeamType.B, PlayerColor.Blue, false, "LAN", snapshot: snapshot);
            var player = manager.GetPlayerInfo("1");
            Require(player.IsReady && (int)player.SpawnPosition == 3 && player.AIPersona == "侦察家"
                && player.Profile.frameId == "wind", "Late join reconstructed a partial roster snapshot.");
            manager.RegisterPlayer("AI_1", "AI", TeamType.A, PlayerColor.Red, false, "AI", isAI: true);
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
                    if (!(behaviour is CoopScreen || behaviour is PlayerRowView || behaviour is PlayerAvatarView
                        || behaviour is ProfileOptionView || behaviour is PlayerProfilePicker || behaviour is LobbyServerView)) continue;
                    var serialized = new SerializedObject(behaviour);
                    var property = serialized.GetIterator();
                    while (property.NextVisible(true))
                        if (property.propertyType == SerializedPropertyType.ObjectReference && property.name != "m_Script")
                            Require(property.objectReferenceValue != null, "Missing reference: " + path + "/" + behaviour.GetType().Name + "." + property.propertyPath);
                }
            }
            var seat = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/CoopScreen/PlayerRow.prefab");
            Require(seat.GetComponentInChildren<CircularPortraitImage>(true) != null, "Player portrait is not circular.");
            foreach (var dropdown in seat.GetComponentsInChildren<TMP_Dropdown>(true))
                Require(dropdown.template != null && dropdown.captionText != null && dropdown.itemText != null, "Seat dropdown template is incomplete.");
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
