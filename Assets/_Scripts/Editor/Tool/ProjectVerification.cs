using System;
using System.Collections.Generic;
using System.IO;
using GIC.Battle;
using GIC.Data;
using GIC.Data.Event;
using GIC.Framework;
using GIC.Tool;
using GIC.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.Editor
{
    /// <summary>Batch and menu entry points for the same regression checks.</summary>
    public static class ProjectVerification
    {
        public const string SuccessMarker = "[GIC.Verify] PASS";

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("RunBatch requires -batchmode");
            EditorApplication.Exit(RunChecks() ? 0 : 1);
        }

        [MenuItem("Tools/TG/工程回归检查")]
        public static void RunMenu() => RunChecks();

        [MenuItem("Tools/TG/事件路由自检")]
        private static void RunEventRoutingMenu()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before checking event routing.");
            VerifyEventLifecycle();
            VerifyOfflineEventRouting();
            VerifyNetworkEventRouting();
            Debug.Log("[GIC.EventRouting] PASS");
        }

        private static bool RunChecks()
        {
            try
            {
                Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode before running regressions");
                string buildError = GicBuildPreflight.Validate();
                Require(buildError == null, buildError);
                VerifyBattleStartExchange();
                VerifyPendingBattleLaunch();
                VerifyEventLifecycle();
                VerifyOfflineEventRouting();
                VerifyNetworkEventRouting();
                VerifySaveCopies();
                VerifyConstellationRowOverflow();
                VerifySkillDescriptionBinding();
                LobbyPresentationSelfTest.Run();
                BattleTerrainGeometrySelfTest.Run();
                BuildingPresentationSelfTest.Run();
                var aiDeck = AiDeckActionSelfTest.Run();
                Debug.Log(aiDeck);
                Require(!aiDeck.Contains("FAIL") && aiDeck.Contains("PASS"), "AI deck action regression failed");
                ReplayRunner.CheckDeckRotation();
                var frameSync = ReplayRunner.FrameSyncPipelineSelfTest();
                Debug.Log(frameSync);
                Require(!frameSync.Contains("FAIL") && frameSync.Contains("PASS"), "Frame sync regression failed");
                var amber = ReplayRunner.AmberTickSelfTest();
                Debug.Log(amber);
                Require(!amber.Contains("FAIL") && amber.Contains("PASS"), "Amber tick skill regression failed");
                var kits = ReplayRunner.CharacterKitsSelfTest();
                Debug.Log(kits);
                Require(!kits.Contains("FAIL") && kits.Contains("PASS"), "Character kit regression failed");
                var controls = ReplayRunner.DirectControlsSelfTest();
                Debug.Log(controls);
                Require(!controls.Contains("FAIL") && controls.Contains("PASS"), "Direct controls regression failed");
                var collisions = ReplayRunner.MovementCollisionSelfTest();
                Debug.Log(collisions);
                Require(!collisions.Contains("FAIL") && collisions.Contains("PASS"), "Movement collision regression failed");
                var combat = ReplayRunner.CombatRulesSelfTest();
                Debug.Log(combat);
                Require(!combat.Contains("FAIL") && combat.Contains("PASS"), "Combat rules regression failed");
                var replay = ReplayRunner.SelfTest();
                Debug.Log(replay);
                Require(!replay.Contains("FAIL") && replay.Contains("PASS"), "Replay regression failed");
                Debug.Log(SuccessMarker);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[GIC.Verify] FAIL {e}");
                return false;
            }
        }

        private static void VerifySkillDescriptionBinding()
        {
            var root = new GameObject("SkillDescriptionBindingCheck") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            var description = root.AddComponent<TextCombiner>();
            try
            {
                var skill = new SkillConfig.SkillData { skillID = SkillName.Kaeya_HiddenStrength, skillType = SkillType.Enso };
                var parameters = new[] { new SkillParam(SkillParamKey.Damage, 42, SkillBaseType.Fixed) };
                SkillDetailView.BindDescription(description, skill, parameters);
                Require(description.entries.Count == 2
                    && description.entries[0].localizedString.TableReference.TableCollectionName == TableName.UIText.ToString()
                    && description.entries[0].localizedString.TableEntryReference.Key == "Battle_EnsoSwitchHint"
                    && IsDescription(description.entries[1], "\n\n"),
                    "Outro details must show the localized switch hint followed by the skill description.");
                Require(description.textProcessor("{Damage}") == "<color=#FFD700>42</color>",
                    "Skill detail binding lost its parameter formatter.");

                skill.skillType = SkillType.Normal;
                skill.skillID = SkillName.Kaeya_Frostgnaw;
                SkillDetailView.BindDescription(description, skill, parameters);
                Require(description.entries.Count == 1 && IsDescription(description.entries[0], ""),
                    "Opening a regular skill after an outro must clear the hint and its separator.");
                SkillDetailView.BindDescription(description, skill, parameters, showBaselineHint: true);
                Require(description.entries.Count == 2 && IsDescription(description.entries[0], "")
                    && description.entries[1].localizedString.TableEntryReference.Key == "Skill_BaseValuesHint"
                    && description.entries[1].leadingSeparator == "\n\n", "The library must label baseline values separately.");

                bool IsDescription(TextEntry entry, string separator)
                    => entry.localizedString.TableReference.TableCollectionName == TableName.SkillDescription.ToString()
                        && entry.localizedString.TableEntryReference.Key == skill.skillID.ToString()
                        && entry.leadingSeparator == separator;
            }
            finally
            {
                description.ClearAllEntries();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public static void VerifyBattleStartExchange()
        {
            string fingerprint = new string('a', 64);
            string[] seats = { "1", "2" };
            var exchange = new BattleStartExchange("match", seats, fingerprint);
            seats[1] = "3"; // The exchange owns its roster, not the caller's array.
            var online = new HashSet<string> { "1", "2", "3" };
            bool IsOnline(string id) => online.Contains(id);
            ClientDeckEvent Deck(string id, string matchId = "match")
                => new ClientDeckEvent { MatchId = matchId, SourcePlayerID = id,
                    RulesVersion = BattleStartMessage.CurrentRulesVersion, RulesFingerprint = fingerprint };
            ClientBattleReadyEvent Ready(string id, string matchId = "match")
                => new ClientBattleReadyEvent { MatchId = matchId, SourcePlayerID = id,
                    RulesVersion = BattleStartMessage.CurrentRulesVersion, RulesFingerprint = fingerprint };

            exchange.MarkDisconnected("3"); // An unlisted connection leaving is not a launch failure.
            Require(exchange.CanContinue("match", IsOnline) && !exchange.CanContinue("old", IsOnline),
                "A fresh launch could not enter scene loading with decks and ready messages pending");
            Require(!exchange.TryAcceptDeck(Deck("1", "old")) && !exchange.TryMarkReady(Ready("1", "old"))
                && !exchange.TryAcceptDeck(Deck("3")) && !exchange.TryMarkReady(Ready("3")),
                "Stale or unlisted seat advanced the battle exchange");
            var p1Deck = Deck("1");
            p1Deck.Entries.Add(new HandCard(new CardId(ItemName.Mora), 0)); // Depleted deck entry is a no-op.
            Require(exchange.TryMarkReady(Ready("1")) && exchange.TryAcceptDeck(Deck("2"))
                && !exchange.IsReady("match", IsOnline, out bool failed) && !failed,
                "Partial deck/ready exchange did not keep waiting");
            Require(exchange.TryAcceptDeck(p1Deck) && !exchange.TryAcceptDeck(Deck("1"))
                && exchange.GetDeck("1") == p1Deck && exchange.TryMarkReady(Ready("2"))
                && !exchange.TryMarkReady(Ready("2")), "Deck/ready messages were not accepted exactly once");
            Require(exchange.IsReady("match", IsOnline, out _) && !exchange.TryStart("other", IsOnline),
                "All ready seats must only start the matching launch");
            online.Remove("2");
            Require(!exchange.IsReady("match", IsOnline, out failed) && failed && !exchange.TryStart("match", IsOnline),
                "A ready player disconnected before start but was still admitted");
            online.Add("2");
            Require(!exchange.CanContinue("match", IsOnline), "A reused seat revived an aborted launch");

            var interrupted = new BattleStartExchange("interrupted", new[] { "2" }, fingerprint);
            interrupted.MarkDisconnected("2");
            Require(!interrupted.CanContinue("interrupted", IsOnline)
                && !interrupted.TryMarkReady(Ready("2", "interrupted"))
                && !interrupted.TryAcceptDeck(Deck("2", "interrupted")),
                "Disconnect during scene handoff still accepted late deck/ready messages");

            var next = new BattleStartExchange("next", new[] { "1" }, fingerprint);
            Require(!next.TryMarkReady(Ready("1")) && !next.TryAcceptDeck(Deck("1"))
                && next.TryMarkReady(Ready("1", "next")) && next.TryAcceptDeck(Deck("1", "next"))
                && next.TryStart("next", IsOnline) && !next.TryStart("next", IsOnline),
                "A new launch reused old state or completed twice");

            var incompatible = new BattleStartExchange("match", seats, fingerprint);
            var oldDeck = Deck("1", "old");
            oldDeck.RulesVersion = 0; // An unversioned peer serializes no rules field.
            Require(!incompatible.TryAcceptDeck(oldDeck) && !incompatible.RulesMismatch,
                "A stale deck aborted a different match");
            oldDeck.MatchId = "match";
            Require(!incompatible.TryAcceptDeck(oldDeck) && incompatible.RulesMismatch
                && !incompatible.CanContinue("match", IsOnline), "An unversioned peer was not rejected");
            var wrongReady = Ready("1");
            wrongReady.RulesVersion++;
            incompatible = new BattleStartExchange("match", seats, fingerprint);
            Require(!incompatible.TryMarkReady(wrongReady) && incompatible.RulesMismatch
                && !incompatible.TryStart("match", IsOnline), "A future rules version was not rejected");

            foreach (string bad in new[] { null, new string('b', 64) })
            {
                var deck = Deck("1");
                deck.RulesFingerprint = bad;
                incompatible = new BattleStartExchange("match", seats, fingerprint);
                Require(!incompatible.TryAcceptDeck(deck) && incompatible.RulesMismatch
                    && !incompatible.TryStart("match", IsOnline), "Same-version deck with different/missing content was not rejected");

                var ready = Ready("1");
                ready.RulesFingerprint = bad;
                incompatible = new BattleStartExchange("match", seats, fingerprint);
                Require(incompatible.TryAcceptDeck(Deck("1")) && !incompatible.TryMarkReady(ready)
                    && incompatible.RulesMismatch && !incompatible.TryStart("match", IsOnline),
                    "Same-version ready with different/missing content was not rejected");
            }
        }

        public static void VerifyPendingBattleLaunch()
        {
            var previous = BattleLaunchConfig.Current;
            try
            {
                var failed = new BattleLaunchConfig();
                var next = new BattleLaunchConfig();
                BattleLaunchConfig.Prepare(failed);
                Require(BattleLaunchConfig.CancelPending(failed) && BattleLaunchConfig.Current == null,
                    "Failed scene switch left a pending battle launch behind");

                BattleLaunchConfig.Prepare(next);
                Require(!BattleLaunchConfig.CancelPending(failed) && BattleLaunchConfig.Take() == next
                    && !BattleLaunchConfig.CancelPending(next) && BattleLaunchConfig.Take() == null,
                    "Old transition changed the new launch or a config was consumed twice");
            }
            finally { BattleLaunchConfig.Prepare(previous); }
        }

        public static void VerifyEventLifecycle()
        {
            foreach (bool immediate in new[] { true, false })
            {
                var bus = new LocalEventBus();
                var calls = new List<string>();
                var panel = new object();
                var reopened = new TraceHandler(10, () => calls.Add("reopened"));
                bus.Subscribe(new TraceHandler(20, () =>
                {
                    calls.Add("close");
                    bus.UnsubscribeAllForOwner(panel);
                    bus.Subscribe(reopened, panel);
                }), panel);
                bus.Subscribe(new TraceHandler(10, () => calls.Add("stale")), panel);
                bus.Subscribe(new TraceHandler(5, () => calls.Add("tail")));

                bus.Send(new BaseEvent { Immediate = immediate });
                bus.Tick();
                bus.Tick();
                Require(string.Join(",", calls) == "close,tail", $"Dispatch skipped or invoked a closed handler (immediate={immediate})");
                calls.Clear();
                bus.Send(new BaseEvent { Immediate = immediate });
                bus.Tick();
                bus.Tick();
                Require(string.Join(",", calls) == "reopened,tail", $"Reopened panel did not receive exactly one callback (immediate={immediate})");
            }
        }

        private static void VerifyOfflineEventRouting()
        {
            var root = new GameObject("OfflineEventRoutingCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var hub = root.AddComponent<EventBusHub>();
                var bus = hub.LocalEventBus;
                var players = new PlayerManager();
                var context = new ApplicationContext();
                context.Register(players);
                context.Inject(hub);

                var delivered = new List<BaseEvent>();
                bus.Subscribe(new EventProbe<OnSceneActivatedEvent>(delivered.Add));
                bus.Subscribe(new EventProbe<OnBackpackCategorySyncEvent>(delivered.Add));
                bus.Subscribe(new EventProbe<OnGoBackEvent>(delivered.Add));
                bus.Subscribe(new EventProbe<SetPlayerNameRequestEvent>(delivered.Add));

                // 未绑定的本地总线，以及 APK 中已绑引用但从未激活的 Mirror 场景物体。
                CheckLocalEvents("no transport", PlayerID.Unknown);
                var dormant = new GameObject("UnspawnedNetworkEventBus");
                dormant.transform.SetParent(root.transform);
                dormant.SetActive(false);
                dormant.AddComponent<Mirror.NetworkIdentity>();
                var network = dormant.AddComponent<NetworkEventBus>();
                using (var serialized = new SerializedObject(hub))
                {
                    serialized.FindProperty("_networkEventBus").objectReferenceValue = network;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                Require(hub.NetworkEventBus == network && !network.isActiveAndEnabled, "Expected a bound but inactive network bus.");
                CheckLocalEvents("cold boot", PlayerID.Unknown);

                var unavailable = new SetPlayerNameRequestEvent { PlayerName = "Offline check" };
                hub.Publish(unavailable);
                hub.PublishToPlayer("17", unavailable);
                hub.PublishToPlayers(new List<string> { "17" }, unavailable);
                bus.Tick();
                Require(delivered.Count == 0 && !bus.HasQueuedEvents && unavailable.SourcePlayerID == PlayerID.Unknown,
                    "Unavailable network traffic must not be dispatched or attributed locally.");

                players.SetSelfPlayerID("23");
                CheckLocalEvents("assigned seat with inactive transport", "23");
                players.ClearPlayers();
                CheckLocalEvents("back offline", PlayerID.Unknown);

                void CheckLocalEvents(string stage, string expectedSender)
                {
                    var hall = new OnSceneActivatedEvent { SceneName = "MainHall", Immediate = true, Source = EventSource.Network };
                    var backpack = new OnBackpackCategorySyncEvent { Tab = BackpackTab.Character, Immediate = true, SourcePlayerID = "17" };
                    var back = new OnGoBackEvent { FromScene = "Backpack", ToScene = "MainHall" };
                    hub.Publish(hall);
                    hub.Publish(backpack);
                    hub.Publish(back);
                    Require(delivered.Count == 2 && delivered[0] == hall && delivered[1] == backpack && bus.QueuedEventCount == 1,
                        $"{stage}: immediate UI events did not dispatch once before the queued return.");
                    bus.Tick();
                    bus.Tick();
                    Require(delivered.Count == 3 && delivered[2] == back && !bus.HasQueuedEvents
                        && hall.Source == EventSource.Local && back.Source == EventSource.Local
                        && hall.SourcePlayerID == expectedSender && back.SourcePlayerID == expectedSender && backpack.SourcePlayerID == "17",
                        $"{stage}: local event order, source ID or sender preservation changed.");
                    delivered.Clear();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyNetworkEventRouting()
        {
            var none = NetworkEventBus.SendRoute.Unavailable;
            var client = NetworkEventBus.SendRoute.Client;
            var server = NetworkEventBus.SendRoute.Server;
            Check("inactive scene object", none, enabled: false, clientStarted: true, connected: true, ready: true);
            Check("offline or connecting", none);
            Check("connected before spawn", none, connected: true, ready: true);
            Check("spawned before ready", none, clientStarted: true, connected: true);
            Check("client ready", client, clientStarted: true, connected: true, ready: true);
            Check("connection dropped", none, clientStarted: true, ready: true);
            Check("client stopped before connection flags clear", none, connected: true, ready: true);
            Check("host not spawned; do not use client loopback", none, serverActive: true, clientStarted: true, connected: true, ready: true);
            Check("host startup without local client", server, serverActive: true, serverStarted: true);
            Check("host with local client", server, serverActive: true, serverStarted: true, clientStarted: true, connected: true, ready: true);
            Check("server stopped before active flag clears", none, serverActive: true);
            Check("stale server callback after shutdown", none, serverStarted: true);

            void Check(string stage, NetworkEventBus.SendRoute expected, bool enabled = true, bool serverActive = false,
                bool serverStarted = false, bool clientStarted = false, bool connected = false, bool ready = false)
                => Require(NetworkEventBus.ResolveSendRoute(enabled, serverActive, serverStarted, clientStarted, connected, ready) == expected,
                    $"{stage}: invalid network event route.");
        }

        public static void VerifySaveCopies()
        {
            var directory = Path.Combine(Path.GetTempPath(), "gic-save-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "test.json");
                const string oldSave = "{\"saveVersion\":12,\"playerName\":\"backup\"}";
                const string newerSave = "{\"saveVersion\":13,\"futureField\":true}";
                var store = new PlayerSaveFile(path, 12);
                Require(store.Read(false, out _) == PlayerSaveFile.State.Missing, "Missing save was not recognized");
                Require(store.TryWrite(oldSave, false), "Initial save failed");
                Require(store.TryWrite("{\"saveVersion\":12}", true), "Backup rotation failed");
                Require(store.Read(true, out var backup) == PlayerSaveFile.State.Valid && backup.playerName == "backup",
                    "Previous primary save was not backed up");
                string originalBackup = File.ReadAllText(path + ".backup");
                File.WriteAllText(path, "{}");
                Require(store.Read(false, out _) == PlayerSaveFile.State.Invalid, "Invalid save was misclassified as outdated");
                Require(store.TryWrite(oldSave, false) && File.ReadAllText(path + ".backup") == originalBackup,
                    "Restoring a valid backup replaced it with a corrupt primary");
                File.WriteAllText(path, "{}");
                Require(store.TryWrite(oldSave, true) && File.ReadAllText(path + ".backup") == originalBackup,
                    "A newly corrupted primary was rotated over a valid backup");

                File.WriteAllText(path, newerSave);
                Require(store.Read(false, out _) == PlayerSaveFile.State.Newer && !store.TryWrite(oldSave, true)
                        && File.ReadAllText(path) == newerSave && File.ReadAllText(path + ".backup") == originalBackup,
                    "Version downgrade overwrote the primary or backup");
                File.WriteAllText(path, oldSave);
                File.WriteAllText(path + ".backup", newerSave);
                Require(!store.TryWrite(oldSave, true) && File.ReadAllText(path + ".backup") == newerSave,
                    "Version downgrade overwrote the newer backup");
            }
            finally { Directory.Delete(directory, true); }
        }

        private static void VerifyConstellationRowOverflow()
        {
            var root = new GameObject("ConstellationLayoutCheck", typeof(RectTransform), typeof(Canvas))
                { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var viewport = (RectTransform)root.transform;
                viewport.sizeDelta = new Vector2(750, 400);
                var wall = root.AddComponent<ScrollRect>();
                wall.horizontal = false;
                wall.viewport = viewport;
                var rows = NewRect(viewport, "Tiers");
                rows.anchorMin = new Vector2(0f, 1f);
                rows.anchorMax = Vector2.one;
                rows.pivot = new Vector2(0.5f, 1f);
                rows.anchoredPosition = rows.sizeDelta = Vector2.zero;
                rows.gameObject.AddComponent<VerticalLayoutGroup>().childForceExpandHeight = false;
                rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                wall.content = rows;

                var pair = AddRow(2);
                var trio = AddRow(3);
                LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
                Require(Mathf.Approximately(pair.scroll.content.rect.width, viewport.rect.width) && !pair.next.blocksRaycasts
                    && trio.scroll.content.rect.width > viewport.rect.width && trio.next.blocksRaycasts && !trio.previous.blocksRaycasts,
                    "Only the row that cannot fit should show a right arrow");
                Require(rows.rect.height > viewport.rect.height, "Long cards did not contribute to the outer scroll height");

                trio.scroll.Page(1);
                Require(Mathf.Approximately(trio.scroll.horizontalNormalizedPosition, 1f) && trio.previous.blocksRaycasts
                    && !trio.next.blocksRaycasts && Mathf.Approximately(wall.verticalNormalizedPosition, 1f),
                    "Paging to C must reach the right edge without moving the vertical wall");

                viewport.sizeDelta = new Vector2(1400, 400);
                LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
                var strip = trio.scroll.content;
                Require(Mathf.Approximately(strip.rect.width, viewport.rect.width) && !trio.next.blocksRaycasts
                    && !trio.previous.blocksRaycasts && Mathf.Approximately(strip.anchoredPosition.x, 0f)
                    && Mathf.Approximately(((RectTransform)strip.GetChild(0)).rect.width, ((RectTransform)strip.GetChild(2)).rect.width),
                    "Widening the viewport must reset the scroll and fit three equal cards");

                (ConstellationBranchScroll scroll, CanvasGroup previous, CanvasGroup next) AddRow(int count)
                {
                    var view = NewRect(rows, "BranchViewport");
                    view.gameObject.AddComponent<RectMask2D>();
                    view.gameObject.AddComponent<Image>();
                    var scroll = view.gameObject.AddComponent<ConstellationBranchScroll>();
                    var content = NewRect(view, "Branches");
                    content.anchorMin = Vector2.zero;
                    content.anchorMax = Vector2.one;
                    content.pivot = new Vector2(0f, 1f);
                    content.anchoredPosition = content.sizeDelta = Vector2.zero;
                    content.gameObject.AddComponent<HorizontalLayoutGroup>().spacing = 16f;
                    for (int i = 0; i < count; i++)
                    {
                        var card = NewRect(content, "Card").gameObject.AddComponent<LayoutElement>();
                        card.minWidth = card.preferredWidth = 352f;
                        card.preferredHeight = i == 2 ? 600f : 140f;
                    }
                    scroll.content = content;
                    scroll.viewport = view;
                    scroll.vertical = false;
                    scroll.movementType = ScrollRect.MovementType.Clamped;
                    var previous = NewRect(viewport, "Previous").gameObject.AddComponent<CanvasGroup>();
                    var next = NewRect(viewport, "Next").gameObject.AddComponent<CanvasGroup>();
                    scroll.Bind(wall, previous, next);
                    return (scroll, previous, next);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }

            RectTransform NewRect(Transform parent, string name)
            {
                var value = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                value.SetParent(parent, false);
                return value;
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class TraceHandler : IEventHandler<BaseEvent>
        {
            public int Priority { get; }
            private readonly Action _handle;
            public TraceHandler(int priority, Action handle) { Priority = priority; _handle = handle; }
            public bool CanHandle(BaseEvent evt) => true;
            public void Handle(BaseEvent evt) => _handle();
        }

        private sealed class EventProbe<T> : IEventHandler<T> where T : BaseEvent
        {
            private readonly Action<T> _record;
            public EventProbe(Action<T> record) => _record = record;
            public int Priority => EventPriority.Normal;
            public bool CanHandle(T evt) => true;
            public void Handle(T evt) => _record(evt);
        }
    }
}
