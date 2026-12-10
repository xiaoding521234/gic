using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GIC.Battle;
using GIC.Data;
using UnityEngine;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        private static void VerifyHeadquartersVitals()
        {
            using var f = new AmberTickFixture(replay: true);
            var headquarters = f.Spawn(0, UnitName.KnightsOfFavonius, 350, 150);
            var data = headquarters.RawData;
            var stats = headquarters.GetUnitComponent<UnitStats>();
            string id = AmberTickFixture.Id(headquarters);
            int start = data.效果阈值 - 1;
            int max = stats.GetStatStruct(StatType.Energy).Max;
            int remaining = Math.Min(max, start + data.效果数值) - data.效果阈值;
            f.Sim.ApplyEnergy(headquarters, start - stats.Energy);

            WithVitalPlayer(f, player =>
            {
                var view = AddVitalView(player, id);
                SyncFixturePresentation(player);
                Expect(view.EnergyCurrent == start && view.EnergyMax == max, "The bar must start at the confirmed energy");

                int second = data.effectIntervalSeconds;
                f.StepTo(second * BattleMetrics.TicksPerSecond);
                var beat = f.Wire.Segments.Single(s => s.turnEnd != 0 && s.turnNumber == second);
                var knight = beat.commands.Single(c => c.type == BattleCommandType.Summon && c.buildingSourceId == id);
                Expect(knight.summonUnit.unitName == data.召唤单位.ToString() && stats.Energy == remaining,
                    "The headquarters must still pay the configured cost and summon a knight");

                // Supply a stand-in for the summoned view so no board or art is needed in Edit Mode.
                AddVitalView(player, knight.summonUnit.unitId);
                var snapshot = new SnapshotMessage { snapshot = f.Sim.TakeSnapshot(second) };
                player.OnSnapshot(snapshot);
                SyncFixturePresentation(player);
                Expect(view.EnergyCurrent == remaining, "The bar must show the balance left by the summon");
                Expect(!VitalPlayback(player, "PlaySegmentCoroutine", beat).MoveNext(),
                    "The real-time summon must not wait for the old end-of-round delay");
                Expect(view.EnergyCurrent == remaining, "The end-of-second commands must not charge or spend a second time");

                var gain = BattleCommand.StatChange(id, 0, 0, BattleCommand.StatKindEnergy, data.效果数值);
                gain.launchMs = 150;
                var delayed = VitalPlayback(player, "PlayEnergyFeedbackCoroutine", view, gain);
                Expect(delayed.MoveNext() && !delayed.MoveNext() && view.EnergyCurrent == remaining,
                    "Delayed energy feedback must not increase the bar again");

                f.Sim.ApplyEnergy(headquarters, 1);
                SyncFixturePresentation(player);
                player.OnSnapshot(snapshot);
                Expect(view.EnergyCurrent == remaining + 1, "Genuine recharge is visible without a new snapshot and is not overwritten by an older one");
            });
        }

        private static void VerifyLateVitalFeedback()
        {
            using var f = new AmberTickFixture(replay: true);
            var building = f.Spawn(0, UnitName.KnightsOfFavonius, 350, 150);
            var stats = building.GetUnitComponent<UnitStats>();
            WithVitalPlayer(f, player =>
            {
                var tower = AddVitalView(player, AmberTickFixture.Id(building));
                tower.ConfigureBuilding(null, null, null, UnitName.KnightsOfFavonius, core: false);
                var target = AddVitalView(player, AmberTickFixture.Id(f.Target));
                SyncFixturePresentation(player);

                int damage = stats.HP - 30;
                f.Sim.ApplyDamage(building, damage);
                f.Sim.ApplyDamage(f.Target, f.TargetStats.HP - 10);
                f.Sim.ApplyHeal(f.Target, 20);
                var damagePlayback = VitalPlayback(player, "PlayDamageCoroutine", tower, -damage, .25f, false,
                    0, 0, false, false, null, false, Vector3.zero);
                var healPlayback = VitalPlayback(player, "PlayDamageCoroutine", target, 20, .30f, true,
                    0, 0, false, false, null, false, Vector3.zero);
                Expect(damagePlayback.MoveNext() && healPlayback.MoveNext(), "The feedback must be delayed in this fixture");

                var snapshot = f.Sim.TakeSnapshot(1);
                player.OnSnapshot(new SnapshotMessage { snapshot = snapshot });
                SyncFixturePresentation(player);
                Expect(tower.Hp == 30 && target.Hp == 30, "The bars must show the confirmed HP before delayed feedback resumes");
                Expect(!damagePlayback.MoveNext() && !healPlayback.MoveNext() && tower.Hp == 30 && target.Hp == 30,
                    "Delayed damage or healing must not reapply HP changes from the snapshot");

                f.Sim.ApplyHeal(building, 7);
                f.Sim.ApplyDamage(f.Target, 5);
                SyncFixturePresentation(player);
                Expect(tower.Hp == 37 && target.Hp == 25, "Actual damage and healing must update HP without waiting for a snapshot");
                player.OnSnapshot(new SnapshotMessage { snapshot = snapshot });
                Expect(tower.Hp == 37 && target.Hp == 25, "Older snapshots must not replace current HP");

                f.Sim.ApplyDamage(f.Target, f.TargetStats.HP);
                f.Sim.ResolveDeaths(new[] { f.Target });
                SyncFixturePresentation(player);
                Expect(target.Hp == 0 && target.IsCorpse, "A real lethal hit must empty the bar and show a corpse");
                var corpse = new SnapshotMessage { snapshot = f.Sim.TakeSnapshot(2) };
                f.Target.GetUnitComponent<UnitStatus>().SetStatus(StatusType.Dead, false);
                f.Sim.ApplyHeal(f.Target, 12);
                SyncFixturePresentation(player);
                player.OnSnapshot(corpse);
                Expect(target.Hp == 12 && !target.IsCorpse, "A revived unit must not return to the corpse pose or lose its HP");
            });
        }

        private static void VerifyConfirmedUnitPresentation()
        {
            using var f = new AmberTickFixture(replay: true);
            var building = f.Spawn(0, UnitName.KnightsOfFavonius, 350, 150);
            string buildingId = AmberTickFixture.Id(building), targetId = AmberTickFixture.Id(f.Target);
            BuildingConstructionSystem.Begin(building, f.Flow.CurrentTick);
            var config = (FreezeBuffConfig)BuffConfig.OfType(BuffType.Freeze);
            var freeze = new FreezeBuff(config);
            var equip = f.Target.GetUnitComponent<UnitEquipment>();
            Expect(equip.EquipAccessory(ItemName.BaronBunny, out var slot), "Fixture needs a removable accessory");
            f.Sim.ApplyBuff(f.Target, freeze, f.Caster);
            f.Sim.AttachElement(f.Target, ElementType.Hydro);
            f.Sim.EnsureHarvestChannel(targetId, new BattleCell(7, 3), 0, 60, out _);
            var oldSnapshot = f.Sim.TakeSnapshot(0);

            WithVitalPlayer(f, player =>
            {
                var target = AddVitalView(player, targetId);
                var tower = AddVitalView(player, buildingId);
                tower.ConfigureBuilding(null, null, null, UnitName.KnightsOfFavonius, core: false);
                player.RefreshConfirmedPresentation();
                Expect(target.IsFrozen && target.Buffs.Count == 1 && target.Equips.Count == 1
                    && target.AttachedElement == ElementType.Hydro && player.FindLiveUnit(targetId).harvestActive == 1
                    && IsBuildingViewUnderConstruction(tower), "Initial states must be shown");

                f.Sim.RemoveBuff(f.Target, freeze);
                f.Sim.AttachElement(f.Target, ElementType.Pyro);
                equip.UnequipAccessory(slot);
                f.Sim.CancelHarvestChannel(targetId);
                f.TargetStats.SetBaseValue(StatType.Sanity, 71);
                f.Target.ConstellationLevel = 2;
                f.Sim.SetPosCm(f.Target, 688, 331);
                BuildingConstructionSystem.Advance(building, building.ConstructionFinishTick);

                var late = new Segment { tickImpact = true, commands =
                {
                    new BattleCommand { type = BattleCommandType.ApplyBuff, targetUnitId = targetId,
                        buffType = (int)BuffType.Freeze, launchMs = 400 },
                    new BattleCommand { type = BattleCommandType.ElementAttach, targetUnitId = targetId,
                        metadata = (int)ElementType.Hydro, launchMs = 400 },
                    new BattleCommand { type = BattleCommandType.EquipItem, targetUnitId = targetId,
                        value = (int)ItemName.BaronBunny, metadata = BattleCommand.EquipKindAccessory },
                    new BattleCommand { type = BattleCommandType.HarvestChannelStart, actorUnitId = targetId,
                        value = 0, metadata = 60 },
                } };
                player.ObserveConfirmedSegment(late); // A different segment in the same tick invalidates the read cache.
                player.RefreshConfirmedPresentation();
                player.OnSnapshot(new SnapshotMessage { snapshot = oldSnapshot });
                Expect(!VitalPlayback(player, "PlaySegmentCoroutine", late).MoveNext(), "Old status commands must not schedule writes");
                var state = player.FindLiveUnit(targetId);
                Expect(!target.IsFrozen && target.Buffs.Count == 0 && target.Equips.Count == 0
                    && target.AttachedElement == ElementType.Pyro && target.SanityCurrent == f.TargetStats.Sanity
                    && target.ConstellationLevel == 2 && state.harvestActive == 0 && state.PosXCm() == 688
                    && state.PosZCm() == 331 && !IsBuildingViewUnderConstruction(tower),
                    "Unit view, targeting data and construction must preserve newer confirmed state");
                Expect(oldSnapshot.units.Single(u => u.unitId == targetId).buffs.Count == 1,
                    "Refreshing the live cache must not mutate a captured snapshot");

                f.Sim.RemoveUnit(f.Target);
                SyncFixturePresentation(player);
                player.OnSnapshot(new SnapshotMessage { snapshot = oldSnapshot });
                Expect(target.Hp == 0 && player.FindLiveUnit(targetId) == null,
                    "An already retired unit must not return to target selection");
            });
        }

        private static bool IsBuildingViewUnderConstruction(UnitView view)
            => ((BuildingConstructionVisual)typeof(UnitView).GetField("_construction", VitalPlaybackFlags).GetValue(view)).Active;

        private static void VerifyConfirmedEconomyAndCooldown()
        {
            using var f = new AmberTickFixture(replay: true);
            const string id = AmberTickFixture.P1;
            var apple = new CardId(ItemName.Apple);
            f.Sim.GainCard(id, apple, 1);
            f.Sim.ApplyMoraDelta(id, 35);
            var earlier = f.Sim.TakeSnapshot(0);

            WithVitalPlayer(f, player =>
            {
                WithPresentationBoard(player, f.Sim.Map.Clone(), board =>
                {
                    var hud = player.gameObject.AddComponent<BattleHud>();
                    var session = new BattleSession();
                    typeof(BattleSession).GetProperty(nameof(BattleSession.Player)).SetValue(session, player);
                    typeof(BattleSession).GetProperty(nameof(BattleSession.Flow)).SetValue(session, f.Flow);
                    typeof(BattleSession).GetProperty(nameof(BattleSession.Sim)).SetValue(session, f.Sim);
                    typeof(BattleHud).GetField("_session", VitalPlaybackFlags).SetValue(hud, session);
                    typeof(BattleHud).GetField("_myPlayerId", VitalPlaybackFlags).SetValue(hud, id);
                    var refresh = typeof(BattleHud).GetMethod("RefreshConfirmedHud", VitalPlaybackFlags);
                    int Shown(string field) => (int)typeof(BattleHud).GetField(field, VitalPlaybackFlags).GetValue(hud);
                    refresh.Invoke(hud, null);
                    int cards = Shown("_shownHandCount");

                    f.Cast(SkillName.Amber_DoubleShot); // Same-tick submission before any new snapshot.
                    int cd = f.Sim.SkillCdRemainTicks(f.CasterId, SkillType.Normal);
                    Expect(cd > 0 && player.FindLiveUnit(f.CasterId).attackCdRemainTicks == cd,
                        "Starting a cast at the same tick must invalidate the earlier ready state");
                    f.Sim.ApplyStaminaDelta(id, 7);
                    f.Sim.ApplyMoraDelta(id, -14);
                    f.Sim.LoseCard(id, apple, 1);
                    f.Sim.SetCharacterCardReadyTick(id, 30);
                    f.StepTo(1);
                    refresh.Invoke(hud, null);
                    int stamina = f.Sim.GetStamina(id);
                    var stale = new Segment { tickImpact = true, commands =
                    {
                        new BattleCommand { type = BattleCommandType.ItemGain, targetUnitId = id,
                            metadata = (int)ItemName.Apple, value = 1 },
                        new BattleCommand { type = BattleCommandType.CardPlay, targetUnitId = id,
                            characterCardReadyTick = 0 },
                        new BattleCommand { type = BattleCommandType.StatChange, targetUnitId = id,
                            metadata = BattleCommand.StatKindStamina, value = 7, launchMs = 350 },
                    } };
                    player.OnSnapshot(new SnapshotMessage { snapshot = earlier });
                    player.ObserveConfirmedSegment(stale);
                    Expect(!VitalPlayback(player, "PlaySegmentCoroutine", stale).MoveNext(), "Stale balances must not schedule a second grant");
                    refresh.Invoke(hud, null);
                    Expect(Shown("_shownMora") == 21 && Shown("_shownStamina") == stamina
                        && Shown("_shownHandCount") == cards - 1 && f.Sim.GetCharacterCardReadyTick(id) == 30
                        && player.FindLiveUnit(f.CasterId).attackCdRemainTicks == cd - 1,
                        "The economy, hand and tick-based cooldown must not be rewritten by earlier facts");
                    typeof(BattleHud).GetField("_session", VitalPlaybackFlags).SetValue(hud, null);
                });
            });
        }

        private static void VerifyConfirmedTerrainAndResourceViews()
        {
            using var f = new AmberTickFixture(replay: true, fineTerrain: true);
            var map = f.Sim.Map;
            var ice = new BattleCell(5, 4);
            var pile = new BattleCell(1, 1);
            map.ApplyTerrainChange(ice.x, ice.y, TileType.Swamp);
            Expect(f.Sim.TryAddResourceNode(new ResourceNodeState { cell = pile,
                kind = (int)ResourceNodeKind.MoraPile, remainingCharges = 2 }), "Fixture needs a resource node");
            WithVitalPlayer(f, player => WithPresentationBoard(player, map.Clone(), board =>
            {
                var views = (Dictionary<BattleCell, GameObject>)typeof(BattleBoard)
                    .GetField("_resourceNodeViews", VitalPlaybackFlags).GetValue(board);
                board.SyncResourceNodes(f.Sim.ResourceNodes, null);
                var first = views[pile];
                f.Sim.TryHarvestResourceNode(pile);
                board.SyncResourceNodes(f.Sim.ResourceNodes, null);
                Expect(views[pile] == first && !first.transform.GetChild(1).gameObject.activeSelf,
                    "An ordinary harvest should hide a coin without rebuilding the node");
                f.Sim.TryHarvestResourceNode(pile);
                Expect(f.Sim.TryAddResourceNode(new ResourceNodeState { cell = pile,
                    kind = (int)ResourceNodeKind.BannerChest, remainingCharges = 1 }), "Fixture needs a same-cell replacement");
                board.SyncResourceNodes(f.Sim.ResourceNodes, null);
                var chest = views[pile];
                map.ApplyTerrainChange(ice.x, ice.y, TileType.ThinIce);
                board.SyncTerrain(map, null);
                Expect(board.Map.GetTerrain(ice.x, ice.y) == TileType.ThinIce, "A real freeze must appear");
                map.ApplyTerrainChange(ice.x, ice.y, TileType.Swamp);
                board.SyncTerrain(map, null);
                var stale = new Segment { tickImpact = true, commands =
                {
                    new BattleCommand { type = BattleCommandType.TerrainChange, cell = ice,
                        value = (int)TileType.ThinIce, launchMs = 400 },
                    new BattleCommand { type = BattleCommandType.BannerChestOpen, cell = pile },
                } };
                player.ObserveConfirmedSegment(stale);
                Expect(!VitalPlayback(player, "PlaySegmentCoroutine", stale).MoveNext(), "Earlier tile and chest commands are not state writes");
                var lateHarvest = VitalPlayback(player, "PlayHarvestFeedbackCoroutine", new BattleCommand
                { type = BattleCommandType.ResourceHarvest, cell = pile, metadata = 0, launchMs = 400 });
                Expect(lateHarvest.MoveNext() && !lateHarvest.MoveNext(), "Harvest feedback must finish after its presentation delay");
                Expect(board.Map.GetTerrain(ice.x, ice.y) == TileType.Swamp && views[pile] == chest
                    && chest.GetComponent<BannerChestView>() != null, "Old harvest/freeze playback must not touch the replacement node or new terrain");
                f.Sim.TryHarvestResourceNode(pile);
                board.SyncResourceNodes(f.Sim.ResourceNodes, null);
                Expect(!views.ContainsKey(pile), "A real depletion must still retire the resource view");
            }));
        }

        private static void WithPresentationBoard(BattlePlayer player, BattleMapData map, Action<BattleBoard> test)
        {
            var go = new GameObject("Presentation board regression");
            go.transform.SetParent(player.transform, false);
            var board = go.AddComponent<BattleBoard>();
            board.Build(map);
            player.UseBoard(board);
            test(board);
        }

        // Direct fixture mutations do not go through Flow. Notify the same read-cache boundary as a settled segment.
        private static void SyncFixturePresentation(BattlePlayer player)
        {
            player.ObserveConfirmedSegment(new Segment());
            player.RefreshConfirmedPresentation();
        }

        private const BindingFlags VitalPlaybackFlags = BindingFlags.Instance | BindingFlags.NonPublic;

        private static IEnumerator VitalPlayback(BattlePlayer player, string method, params object[] args)
            => (IEnumerator)typeof(BattlePlayer).GetMethod(method, VitalPlaybackFlags).Invoke(player, args);

        private static void WithVitalPlayer(AmberTickFixture fixture, Action<BattlePlayer> test)
        {
            var root = new GameObject("UnitVitals regression") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            try
            {
                var player = root.AddComponent<BattlePlayer>();
                player.Bind(fixture.Flow);
                // Drive only the relevant coroutines manually; keep scene audio and VFX disabled.
                typeof(BattlePlayer).GetField("_currentDimension", VitalPlaybackFlags)
                    .SetValue(player, BattleDimension.LeyLine);
                test(player);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static UnitView AddVitalView(BattlePlayer player, string id)
        {
            var go = new GameObject(id);
            go.transform.SetParent(player.transform, false);
            var view = go.AddComponent<UnitView>();
            view.SetDimensionVisible(false);
            ((Dictionary<string, UnitView>)player.Views).Add(id, view);
            return view;
        }
    }
}
