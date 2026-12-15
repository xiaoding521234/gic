using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        [MenuItem("Tools/TG/移动碰撞自检")]
        public static void MovementCollisionSelfTestMenu() => ReportResult(MovementCollisionSelfTest(), "移动碰撞自检");

        public static string MovementCollisionSelfTest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.IsRecording)
                return "FAIL：只能在非播放、非录制状态运行碰撞自检";
            EnsureEditorConfigs();
            var report = new StringBuilder("移动碰撞自检（20 Hz）");
            int failures = 0, cases = 0;
            void RunCase(string title, Action test)
            {
                cases++;
                try { test(); failures += Check(report, title, true, ""); }
                catch (Exception e) { failures += Check(report, title, false, e.Message); }
            }
            RunCase("最后一厘米不进硬挡，v7 仍用录制时的旧规则", VerifyLastMovementStep);
            RunCase("连续顶推不压进建筑，既有重叠按重量分离", VerifyPushNearCore);
            RunCase("点水面钳到岸边，同拍化冰更新可达性", VerifyWaterClamp);
            RunCase("途中结冰恢复原落点，不必重复点地", VerifyClampedRouteReopens);
            RunCase("在途固定障碍消散，恢复原落点；停稳后不重启", VerifyClampedBodyDisappears);
            RunCase("完全不可达的新落点不会吞掉原路径", VerifyClampedNoOpKeepsRoute);
            RunCase("点走对向和摇杆对向均侧让，不交换穿透", VerifyHeadOnMovement);
            RunCase("右侧贴建筑，点走和摇杆改走左侧", VerifyOpenShoulder);
            RunCase("右侧只能迈一厘米时，不在死角抖动或顶走友军", () => VerifyOpenShoulder(coreClearanceCm: 1));
            RunCase("地面绕建筑；在途新障碍可重新规划", VerifyStaticDetour);
            RunCase("尸体按原有空地层挡，飞越地面建筑", VerifyCorpsePlanes);
            RunCase("同拍转角播放经过真路点，不补间穿水", VerifyTraceCorner);
            RunCase("慢速对角保持距离，硬控期间路径不偷跑", VerifyPathSpeed);
            RunCase("双端与回放逐拍一致，5 Hz 校正使用发出拍坐标", VerifyCollisionSync);
            RunCase("25cm 窄水跨步，松开后在对岸停止且双端与回放逐拍一致", VerifyFineCrossingSync);
            RunCase("脚下融冰与跨步两岸失效均退回原岸", VerifyFineTerrainRetreat);
            RunCase("连续部署在厘米位置结算，失败不扣费", VerifyFineDeployment);
            RunCase("旗帜和总部使用各自的部署占地与碰撞直径", VerifyBuildingFootprintDeployment);
            RunCase("每座建筑使用独立部署锚半径，角色与建筑均可借非核心锚部署", VerifyDeployAnchorConfiguration);
            RunCase("破雾效率默认/覆写、取最大值、不在视野时续存进度", VerifyFogRates);
            RunCase("未破雾禁止圆体通过和部署，安柏完成后摇杆可通过", VerifyFogTraversal);
            RunCase("同批输入下双端与回放的破雾与移动状态一致", VerifyFogSync);
            return report.Append(failures == 0 ? $"\nPASS：{cases}/{cases}" : $"\nFAIL：{failures}/{cases} 项不通过").ToString();
        }

        private static void VerifyFogRates()
        {
            var data = new UnitConfig.UnitData { starLevel = 2 };
            Expect(data.GetEffectiveFogEfficiency() == 50 && data.GetEffectiveFogEfficiency(UnitTier.Companion) == 100,
                "眷属默认 50%，普通角色默认 100%");
            data.破雾效率 = 150;
            Expect(data.GetEffectiveFogEfficiency() == 150, "显式配置须覆盖眷属默认效率");
            var config = Resources.Load<UnitConfig>("Configs/UnitConfig");
            Expect(config?.GetUnitData(UnitName.Amber)?.GetEffectiveFogEfficiency() == 120, "安柏资产未设为 120%");
            var book = new BattleFogExploration(3, 1);
            var a = book.For(TeamType.A);
            var b = book.For(TeamType.B);
            var c = book.For(TeamType.C);
            var cell = new BattleCell(1, 0);
            for (int tick = 1; tick <= 320; tick++)
            {
                book.BeginTick();
                a.Offer(cell, 0, 100);
                a.Offer(cell, 0, 200);
                a.Offer(cell, 0, 50);
                b.Offer(cell, 0, 50);
                c.Offer(cell, 0, 100);
                book.Advance();
                Expect(a.IsOpen(1, 0) == (tick >= 80) && b.IsOpen(1, 0) == (tick >= 320) && c.IsOpen(1, 0) == (tick >= 160),
                    $"第 {tick} 拍破雾效率叠加、越队共享或早开格");
            }
            book.BeginTick();
            a.Offer(new BattleCell(2, 0), 0, 100);
            book.Advance();
            book.BeginTick();
            int prior = a.WorkAt(2);
            book.Advance();
            Expect(prior == 100 && a.WorkAt(2) == prior && a.RateAt(2) == 0, "离开视野后仍在推进或进度被清空");
            for (int tick = 2; tick <= 319; tick++)
            {
                book.BeginTick();
                a.Offer(new BattleCell(2, 0), 0, 50);
                book.Advance();
                Expect(a.IsOpen(2, 0) == (tick == 319), $"切换到 50% 继续破雾时，第 {tick} 拍状态不正确");
            }
            var dense = BattleFog.SurfaceState(0f, 0f);
            var thinning = BattleFog.SurfaceState(0.5f, 0f);
            var finalVeil = BattleFog.SurfaceState(1f, 0f);
            var fading = BattleFog.SurfaceState(1f, 0.5f);
            Expect(dense.r < thinning.r && thinning.r < finalVeil.r
                && dense.g - thinning.g > thinning.g - finalVeil.g && finalVeil.g >= 158,
                "雾团应逐渐散开，对战雾底保留非线性下限");
            Expect(dense.a == 255 && thinning.a == 255 && finalVeil.a == 255
                && fading.a > 0 && fading.a < 255 && BattleFog.SurfaceState(1f, 1f).a == 0,
                "任务底盖必须在确认破雾后才开始消散");
        }

        private static void VerifyFogTraversal()
        {
            using var f = new AmberTickFixture(fog: BattleFogMode.Skirmish, replay: true, fineTerrain: true);
            var sim = f.Sim;
            var cell = new BattleCell(2, 3);
            var target = new Vector2Int(cell.CenterXCm, cell.CenterYCm);
            var deploy = new Vector2Int(150, 50);
            int bank = 200 - CollisionRadius(f.Caster);
            Expect(sim.IsFogExplored(TeamType.A, sim.GetPosition(f.Caster)) && !sim.IsFogExplored(TeamType.A, cell),
                "初始站位之外的视野不应立即破雾");
            foreach (ForceType force in new[] { ForceType.Walk, ForceType.Fly })
                Expect(!RTSPathfinder.IsReachable(sim, 150, 350, target.x, target.y, force, CollisionRadius(f.Caster)),
                    "寻路不应通过未破雾区块");
            Expect(DeployUnitExecutor.CheckDeployPoint(sim, AmberTickFixture.P1, deploy, f.Caster.RawData)
                == BattleTerrainRules.Placement.Unexplored, "部署绕过迷雾门控");
            f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
            f.StepTo(133);
            Expect(sim.GetPosCm(f.Caster).x == bank && !sim.IsFogExplored(TeamType.A, cell), "在破雾前越过了锁定边界");
            f.StepTo(134);
            Expect(sim.GetPosCm(f.Caster).x == bank && sim.IsFogExplored(TeamType.A, cell)
                && !sim.IsFogExplored(TeamType.B, cell), "安柏 120% 效率须恰在 134 拍开格，且仅本队开格");
            Expect(BattleHeuristics.PathReachable(sim, f.Caster, target.x, target.y), "开格后寻路仍使用旧阻挡图");
            f.StepTo(135);
            Expect(sim.GetPosCm(f.Caster).x > bank, "破雾后持续摇杆没有恢复移动");
        }

        private static void VerifyFogSync()
        {
            using var host = new AmberTickFixture(fog: BattleFogMode.Mission, networked: true);
            using var client = new AmberTickFixture(fog: BattleFogMode.Mission, networked: true, host: false);
            using var replay = new AmberTickFixture(fog: BattleFogMode.Mission, networked: true, replay: true);
            host.Hold(host.Caster, AmberTickFixture.P1, 1000, 0);
            for (int tick = 1; tick <= 65; tick++)
            {
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"迷雾联机推进失败 tick={tick}");
                var batch = BattleJsonSerializer.Instance.Deserialize<InputBatchMessage>(
                    BattleJsonSerializer.Instance.Serialize(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                    $"探索或位移在第 {tick} 拍分叉");
            }
        }

        private static int CollisionRadius(Unit unit)
            => Mathf.RoundToInt(BattleMetrics.CylinderDiameterOf(unit) * CellMetrics.CellSizeCm * 0.5f);

        private static int CoreContactDistance(AmberTickFixture fixture, Unit unit)
            => CollisionRadius(unit) + CollisionRadius(fixture.Sim.GetLivingCore(AmberTickFixture.P1));

        private static long MovementDistanceSq(Vector2Int a, Vector2Int b)
        {
            long x = (long)a.x - b.x, z = (long)a.y - b.y;
            return x * x + z * z;
        }

        private static void VerifyLastMovementStep()
        {
            foreach (bool swept in new[] { false, true })
            {
                int format = swept ? ReplayHeaderLine.SweptMovementFormat : ReplayHeaderLine.SkillBufferFormat;
                using var f = new AmberTickFixture(format: format, replay: true);
                var unit = f.Spawn(0, UnitName.Kaeya, 183, 150);
                unit.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 60);
                f.MoveTo(unit, AmberTickFixture.P1, 186, 150);
                var path = f.Sim.ActiveMovers.Single();
                // Place the contact at 185cm regardless of the core's configured size.
                f.Spawn(0, UnitName.ProtocolCore, 185 + CoreContactDistance(f, unit), 150);
                f.StepTo(1);
                Expect(path.Blocked == swept && path.Arrived != swept
                    && f.Sim.GetPosCm(unit) == new Vector2Int(swept ? 185 : 186, 150), "末步落点或版本闸错误");
            }
        }

        private static void VerifyPushNearCore()
        {
            using var f = new AmberTickFixture(replay: true);
            var a = f.Spawn(0, UnitName.Kaeya, 137, 150);
            var b = f.Spawn(0, UnitName.Kaeya, 185, 150);
            int contact = CoreContactDistance(f, b);
            var corePos = new Vector2Int(185 + contact, 150);
            var core = f.Spawn(0, UnitName.ProtocolCore, corePos.x, corePos.y);
            f.StepTo(1);
            Expect(f.Sim.GetPosCm(a) == new Vector2Int(135, 150) && f.Sim.GetPosCm(b) == new Vector2Int(185, 150),
                "贴墙一方没有合法退路，另一方应让出重叠");
            f.Hold(a, AmberTickFixture.P1, 1000, 0);
            for (int i = 2; i <= 60; i++)
            {
                f.StepTo(i);
                Expect(MovementDistanceSq(f.Sim.GetPosCm(b), f.Sim.GetPosCm(core)) >= (long)contact * contact,
                    $"第 {i} 拍把同队单位压进建筑");
            }
            Expect(f.Sim.GetPosCm(core) == corePos, "建筑被推动");

            using var open = new AmberTickFixture(replay: true);
            a = open.Spawn(0, UnitName.Kaeya, 325, 250);
            b = open.Spawn(1, UnitName.Hilichurl, 335, 250);
            open.StepTo(1);
            Expect(open.Sim.GetPosCm(a) == new Vector2Int(324, 250)
                && open.Sim.GetPosCm(b) == new Vector2Int(340, 250), "同拍的反重量分摊应为 1cm : 5cm");
        }

        private static void VerifyWaterClamp()
        {
            using var f = new AmberTickFixture(replay: true);
            var walker = f.Spawn(0, UnitName.Kaeya, 150, 150);
            var map = f.Sim.Map;
            map.SetTile(3, 1, TileType.Water);
            Expect(!BattleHeuristics.PathReachable(f.Sim, walker, 350, 150), "AI 不应把水中精确目标当作可达");
            f.MoveTo(walker, AmberTickFixture.P1, 350, 150);
            f.StepTo(40);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(299, 150), "水格钳制不是可达的岸边停点");
            Expect(!BattleHeuristics.PathReachable(f.Sim, walker, 350, 150), "尚未冻结的水中站位可达");
            map.SetTile(3, 1, TileType.ThinIce);
            Expect(BattleHeuristics.PathReachable(f.Sim, walker, 350, 150), "同拍冻结仍命中旧地形缓存");
            f.MoveTo(walker, AmberTickFixture.P1, 350, 150);
            f.StepTo(60);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(350, 150), "薄冰实际推进与可达性不符");
            map.SetTile(3, 1, TileType.Water);
            f.MoveTo(walker, AmberTickFixture.P1, 450, 150);
            f.StepTo(85);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(450, 150), "脚下融冰后无法撤回陆地");

            f.Sim.SetPosCm(walker, 3, 150);
            f.Hold(walker, AmberTickFixture.P1, -1000, 0);
            f.StepTo(87);
            var state = f.Sim.TakeSnapshot(f.Sim.CurrentSecond).units.Single(u => u.unitId == AmberTickFixture.Id(walker));
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(0, 150) && state.PosXCm() == 0 && state.PosZCm() == 150,
                "地图边缘发生越界，或合法的 0cm 被误当作缺省值");
        }

        private static void VerifyClampedBodyDisappears()
        {
            const int goalX = 450, goalZ = 150;
            foreach (bool enRoute in new[] { true, false })
            {
                using var f = new AmberTickFixture(replay: true);
                var walker = f.Spawn(0, UnitName.Kaeya, 150, goalZ);
                var wall = f.Spawn(1, UnitName.ProtocolCore, goalX, goalZ);
                f.MoveTo(walker, AmberTickFixture.P1, goalX, goalZ);
                f.StepTo(enRoute ? 5 : 60);
                var clamped = f.Sim.GetPosCm(walker);
                Expect(clamped.x > 150 && clamped.x < goalX
                    && f.Sim.IsUnitMoving(AmberTickFixture.Id(walker)) == enRoute, "未形成预期的在途或停止状态");
                f.Sim.RemoveUnit(wall);
                f.StepTo(130);
                Expect(f.Sim.GetPosCm(walker) == (enRoute ? new Vector2Int(goalX, goalZ) : clamped),
                    enRoute ? "拆除障碍后仍停在钳制点" : "已停稳的单位自动走动");
            }
        }

        private static void VerifyOpenShoulder() => VerifyOpenShoulder(coreClearanceCm: 0);

        private static void VerifyOpenShoulder(int coreClearanceCm)
        {
            foreach (bool useStick in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                var walker = f.Spawn(0, UnitName.Kaeya, 125, 150);
                var ally = f.Spawn(0, UnitName.Kaeya, 175, 150);
                int coreZ = 150 - CoreContactDistance(f, walker) - coreClearanceCm;
                var core = f.Spawn(0, UnitName.ProtocolCore, 125, coreZ);
                int allyTouch = CollisionRadius(walker) + CollisionRadius(ally);
                int coreTouch = CollisionRadius(walker) + CollisionRadius(core);
                if (useStick) f.Hold(walker, AmberTickFixture.P1, 1000, 0);
                else f.MoveTo(walker, AmberTickFixture.P1, 325, 150);
                bool choseLeft = false;
                for (int tick = 1; tick <= 55; tick++)
                {
                    f.StepTo(tick);
                    var pos = f.Sim.GetPosCm(walker);
                    choseLeft |= pos.y > 150;
                    Expect(MovementDistanceSq(pos, f.Sim.GetPosCm(core)) >= (long)coreTouch * coreTouch
                        && MovementDistanceSq(pos, f.Sim.GetPosCm(ally)) >= (long)allyTouch * allyTouch,
                        $"第 {tick} 拍侧让时穿过单位");
                }
                Expect(choseLeft && f.Sim.GetPosCm(ally) == new Vector2Int(175, 150)
                    && f.Sim.GetPosCm(walker).x > 175, $"{(useStick ? "摇杆" : "点走")}未从左侧绕过；"
                    + $"移动者 {f.Sim.GetPosCm(walker)}，友军 {f.Sim.GetPosCm(ally)}");
            }
        }

        private static void VerifyHeadOnMovement()
        {
            foreach (bool useStick in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                var a = f.Spawn(0, UnitName.Kaeya, 125, 150);
                var b = f.Spawn(0, UnitName.Kaeya, 176, 150);
                int touching = CollisionRadius(a) + CollisionRadius(b);
                a.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 80);
                b.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 80);
                if (useStick) f.Hold(a, AmberTickFixture.P1, 1000, 0);
                else f.MoveTo(a, AmberTickFixture.P1, 300, 150);
                f.MoveTo(b, AmberTickFixture.P1, 50, 150);
                bool oppositeShoulders = false;
                for (int i = 1; i <= 100; i++)
                {
                    f.StepTo(i);
                    var pa = f.Sim.GetPosCm(a);
                    var pb = f.Sim.GetPosCm(b);
                    Expect(MovementDistanceSq(pa, pb) >= (long)touching * touching, $"第 {i} 拍同层友军穿身");
                    oppositeShoulders |= pa.y < 150 && pb.y > 150;
                }
                Expect(oppositeShoulders && f.Sim.GetPosCm(b) == new Vector2Int(50, 150)
                    && (useStick ? f.Sim.GetPosCm(a).x >= 300 : f.Sim.GetPosCm(a) == new Vector2Int(300, 150)),
                    "未让到不同侧，或接触后未继续原方向/目标");
            }

            using var bridge = new AmberTickFixture(replay: true);
            for (int x = 0; x < bridge.Sim.Map.width; x++) bridge.Sim.Map.SetTile(x, 0, TileType.Water);
            var light = bridge.Spawn(0, UnitName.Hilichurl, 125, 102);
            var heavy = bridge.Spawn(0, UnitName.Kaeya, 176, 102);
            bridge.MoveTo(light, AmberTickFixture.P1, 300, 102);
            bridge.StepTo(80);
            Expect(bridge.Sim.GetPosCm(light) == new Vector2Int(300, 102)
                && bridge.Sim.GetPosCm(heavy) == new Vector2Int(176, 102), "临水一侧不可走时，应从另一侧绕过重友军");
        }

        private static void VerifyClampedRouteReopens()
        {
            using var f = new AmberTickFixture(replay: true);
            var walker = f.Spawn(0, UnitName.Kaeya, 150, 150);
            var map = f.Sim.Map;
            map.SetTile(3, 1, TileType.Water);
            f.MoveTo(walker, AmberTickFixture.P1, 350, 150);
            var mover = f.Sim.ActiveMovers.Single();
            Expect(mover.WaypointsCm.Last().x == 299, "测试前置：目标应先钳到岸边");

            f.StepTo(10);
            map.SetTile(7, 5, TileType.ThinIce);
            f.StepTo(11);
            Expect(f.Sim.ActiveMovers.Single() == mover && mover.WaypointsCm.Last().x == 299,
                "无关地形变化不应取消原路线或改变停点");

            map.SetTile(3, 1, TileType.ThinIce);
            f.StepTo(40);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(350, 150) && !f.Sim.IsUnitMoving(AmberTickFixture.Id(walker)),
                "薄冰已开放原落点，但单位仍在岸边结束原指令");
        }

        private static void VerifyClampedNoOpKeepsRoute()
        {
            using var f = new AmberTickFixture(replay: true);
            for (int z = 0; z < f.Sim.Map.height; z++) f.Sim.Map.SetTile(3, z, TileType.Water);
            var walker = f.Spawn(0, UnitName.Kaeya, 299, 150);
            f.MoveTo(walker, AmberTickFixture.P1, 150, 150);
            var route = f.Sim.ActiveMovers.Single();
            f.MoveTo(walker, AmberTickFixture.P1, 350, 150); // Legal prefix would be exactly the current position.
            Expect(f.Sim.ActiveMovers.Single() == route && f.Commands(BattleCommandType.Move).Count() == 1,
                "新指令只钳到原地，却替换了仍然合法的旧路线");
            f.StepTo(30);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(150, 150), "被拒绝的改道使单位原地停下");
        }

        private static void VerifyStaticDetour()
        {
            foreach (bool afterIssuing in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                var walker = f.Spawn(0, UnitName.Kaeya, 150, 250);
                Unit Build() => f.Spawn(0, UnitName.ProtocolCore, 350, 250);
                var core = afterIssuing ? null : Build();
                f.MoveTo(walker, AmberTickFixture.P1, 550, 250);
                if (afterIssuing) { f.StepTo(12); core = Build(); }
                long radius = CollisionRadius(walker) + CollisionRadius(core);
                bool detoured = false;
                for (int i = f.Flow.CurrentTick + 1; i <= 140; i++)
                {
                    f.StepTo(i);
                    var p = f.Sim.GetPosCm(walker);
                    Expect(MovementDistanceSq(p, f.Sim.GetPosCm(core)) >= radius * radius, $"第 {i} 拍走进建筑");
                    detoured |= p.y != 250;
                }
                Expect(detoured && f.Sim.GetPosCm(walker) == new Vector2Int(550, 250), "地面寻路未绕过建筑");
            }
        }

        private static void VerifyCorpsePlanes()
        {
            foreach (bool samePlane in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true);
                var map = f.Sim.Map;
                for (int z = 0; z < map.height; z++)
                for (int x = 0; x < map.width; x++)
                    if (z != 1 || x < 1 || x > 3) map.SetTile(x, z, TileType.None);
                f.Sim.SetPosCm(f.Caster, 150, 150);
                f.Spawn(0, UnitName.ProtocolCore, 300, 150);
                var body = f.Spawn(1, samePlane ? UnitName.Amber : UnitName.Kaeya, 250, 150);
                Expect(BattleHeuristics.PathReachable(f.Sim, f.Caster, 350, 150), "存活单位不该进入静态图");
                f.Sim.ApplyDamage(body, body.GetUnitComponent<UnitStats>().HP);
                Expect(f.Sim.ResolveDeaths(new[] { body }).Count == 1, "测试尸体未生成");
                Expect(BattleHeuristics.PathReachable(f.Sim, f.Caster, 350, 150) != samePlane, "尸体的空地层或同拍失效错误");
                f.MoveTo(f.Caster, AmberTickFixture.P1, 350, 150);
                f.StepTo(45);
                Expect(f.Sim.GetPosCm(f.Caster) == new Vector2Int(samePlane ? 200 : 350, 150), "飞行的寻路和实际碰撞不一致");
            }
        }

        private static void VerifyTraceCorner()
        {
            using var f = new AmberTickFixture(replay: true);
            var walker = f.Spawn(0, UnitName.Kaeya, 99, 199);
            walker.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 200);
            f.Sim.Map.SetTile(1, 1, TileType.Water);
            f.Sim.ActiveMoversInternal.Add(new RTSMoveState
            {
                Unit = walker, UnitId = AmberTickFixture.Id(walker),
                WaypointsCm = new List<Vector2IntCm> { new Vector2IntCm(99, 203), new Vector2IntCm(105, 203) },
            });
            f.StepTo(1);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(105, 203), "未在单拍执行两段路点");
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var trace = typeof(BattleSimState).GetMethod("MovementTraceOf", flags)?.Invoke(f.Sim, new object[] { AmberTickFixture.Id(walker) });
            var points = trace?.GetType().GetField("Points", flags)?.GetValue(trace) as List<Vector2Int>;
            Expect(points != null && points.SequenceEqual(new[] { new Vector2Int(99, 199), new Vector2Int(99, 203), new Vector2Int(105, 203) }),
                "客户端轨迹没有保留确认转角");
            var sample = typeof(BattlePlayer).GetMethod("SampleMovementTrace", BindingFlags.NonPublic | BindingFlags.Static);
            Expect(sample?.Invoke(null, new object[] { points, 0.4f }) is Vector2 p && p == new Vector2(99, 203), "插值切了直线捷径");

            // The continuous line clears this corner, but a rounded waypoint can fall one centimeter inside it.
            f.Sim.Map.SetTile(2, 4, TileType.Water);
            walker = f.Spawn(0, UnitName.Kaeya, 204, 396);
            walker.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 20);
            Expect(BattleHeuristics.PathReachable(f.Sim, walker, 195, 404), "安全擦角线应可达");
            f.MoveTo(walker, AmberTickFixture.P1, 195, 404);
            f.StepTo(20);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(195, 404), "整数厘米取整导致合法路径卡死在格角");
        }

        private static void VerifyPathSpeed()
        {
            using var f = new AmberTickFixture(replay: true);
            var walker = f.Spawn(0, UnitName.Kaeya, 150, 150);
            walker.GetUnitComponent<UnitStats>().SetBaseValue(StatType.MoveSpeed, 50);
            f.MoveTo(walker, AmberTickFixture.P1, 550, 550);
            f.StepTo(20);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(185, 185), "对角每拍丢掉了小数移速");
            var status = walker.GetUnitComponent<UnitStatus>();
            status.SetStatus(StatusType.Stunned, true);
            f.StepTo(30);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(185, 185), "受控单位沿既有路径偷跑");
            status.SetStatus(StatusType.Stunned, false);
            f.StepTo(50);
            Expect(f.Sim.GetPosCm(walker) == new Vector2Int(221, 221), "恢复后错误补走暂停期间的步数");
        }

        private static void VerifyCollisionSync()
        {
            using var host = new AmberTickFixture(networked: true);
            using var client = new AmberTickFixture(networked: true, host: false);
            using var replay = new AmberTickFixture(networked: true, replay: true);
            Unit front = null, back = null;
            foreach (var f in new[] { host, client, replay })
            {
                var a = f.Spawn(0, UnitName.Kaeya, 330, 350);
                var b = f.Spawn(0, UnitName.Kaeya, 378, 350);
                if (f == host) { back = a; front = b; }
            }
            Expect(StepBothTo(host.Flow, host.Wire, client.Flow, 1)
                && replay.Flow.StepReplay(host.Wire.FindBatch(1)) && host.Sim.GetPosCm(front) == new Vector2Int(379, 350),
                "初始重叠没有在第一拍让位");
            host.Hold(front, AmberTickFixture.P1, 1000, 0);
            host.MoveTo(back, AmberTickFixture.P1, 330, 500);
            for (int tick = 2; tick <= 41; tick++)
            {
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"联机推进失败 tick={tick}");
                var batch = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                    $"位移状态不一致 tick={tick}");
                if (tick == UnitSeparationSystem.PushEmitIntervalTicks)
                {
                    var pos = host.Sim.GetPosCm(front);
                    var push = host.Commands(BattleCommandType.Move).SingleOrDefault(c => c.Tick == tick
                        && c.Command.metadata == BattleCommand.MovePushed && c.Command.actorUnitId == AmberTickFixture.Id(front));
                    Expect(pos.x > 379 && push.Command?.hitX == pos.x && push.Command.hitY == pos.y, "发出了过期的推挤坐标");
                }
            }
            foreach (var f in new[] { client, replay })
            {
                string diff = DiffSegments(host.Wire.Segments, f.Wire.Segments);
                Expect(diff.StartsWith("PASS", StringComparison.Ordinal), diff);
            }
        }

        private static void VerifyFineCrossingSync()
        {
            using var host = new AmberTickFixture(networked: true, fineTerrain: true);
            using var client = new AmberTickFixture(networked: true, host: false, fineTerrain: true);
            using var replay = new AmberTickFixture(networked: true, replay: true, fineTerrain: true);
            Unit walker = null;
            foreach (var f in new[] { host, client, replay })
            {
                var unit = f.Spawn(0, UnitName.Kaeya, 120, 400);
                Expect(CollisionRadius(unit) == 25, "样例步行单位的半径不是 25cm");
                for (int z = 0; z < f.Sim.Map.TerrainHeight; z++) f.Sim.Map.ApplyTerrainChange(6, z, TileType.Water);
                if (f == host) walker = unit;
            }

            host.Hold(walker, AmberTickFixture.P1, 1000, 0);
            bool released = false;
            var previous = new Vector2Int(120, 400);
            for (int tick = 1; tick <= 30; tick++)
            {
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"联机未推进到 {tick}");
                var batch = BattleJsonSerializer.Instance.Deserialize<InputBatchMessage>(
                    BattleJsonSerializer.Instance.Serialize(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                    $"细地形跨步状态在第 {tick} 拍分叉");
                var pos = host.Sim.GetPosCm(walker);
                Expect(pos.x - previous.x is >= 0 and <= 5 && pos.y == 400, $"第 {tick} 拍超出原移动预算或偏离跨步方向");
                previous = pos;
                if (!released && pos.x > 125)
                {
                    Expect(host.Sim.WaterCrossings.IsCrossing(walker), "手操越过发现的地形阻挡但没有跨步登记");
                    host.Hold(walker, AmberTickFixture.P1, 0, 0, release: true);
                    released = true;
                }
            }
            Expect(released && previous == new Vector2Int(200, 400) && !host.Sim.WaterCrossings.IsCrossing(walker),
                "松开后应走完整次跨步，并停在对岸第一个合法的圆占地位置");
        }

        private static void VerifyFineTerrainRetreat()
        {
            foreach (bool midStride in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: true, fineTerrain: true);
                var walker = f.Spawn(0, UnitName.Kaeya, 125, 400);
                var map = f.Sim.Map;
                for (int z = 0; z < map.TerrainHeight; z++)
                for (int x = 6; x <= (midStride ? 8 : 9); x++) map.ApplyTerrainChange(x, z, TileType.Water);
                for (int z = 15; z <= 16; z++)
                for (int x = 6; x <= (midStride ? 8 : 9); x++)
                    if (!midStride || x != 7) map.ApplyTerrainChange(x, z, TileType.ThinIce);

                int goal = midStride ? 300 : 240;
                f.MoveTo(walker, AmberTickFixture.P1, goal, 400);
                for (int tick = 1; tick <= 32; tick++)
                {
                    f.StepTo(tick);
                    if (midStride ? f.Sim.WaterCrossings.IsCrossing(walker) : f.Sim.GetPosCm(walker).x == goal) break;
                }
                Expect(midStride ? f.Sim.WaterCrossings.IsCrossing(walker) : f.Sim.GetPosCm(walker).x == goal,
                    "融化前应当正在两段薄冰之间跨步，或站在冰桥上");
                for (int z = 15; z <= 16; z++)
                for (int x = 6; x <= (midStride ? 8 : 9); x++)
                    map.ApplyTerrainChange(x, z, map.MeltedTerrain(x, z));
                f.StepTo(f.Flow.CurrentTick + 1);
                Expect(!f.Sim.WaterCrossings.IsCrossing(walker) && f.Sim.GetPosCm(walker) == new Vector2Int(125, 400),
                    "融冰时不能送到更近的对岸，也不能留在水里不动");
            }
        }

        private static void VerifyFineDeployment()
        {
            using var f = new AmberTickFixture(fineTerrain: true);
            var player = AmberTickFixture.P1;
            var name = UnitName.Hilichurl;
            f.Sim.GainCard(player, new CardId(name), 1);
            f.Sim.ApplyMoraDelta(player, 1000);
            int before = f.Sim.GetMora(player), beforeCount = f.Sim.Units.Count;
            const int x = 190, z = 62;
            f.Sim.Map.ApplyTerrainChange(7, 2, TileType.Water);
            var input = new ActionData { playerId = player, actionType = ActionType.DeployUnit, deployUnitName = (int)name,
                deployAtPoint = true, deployX = x, deployZ = z, deployCell = BattleCell.FromCm(x, z), deployRequestId = 1 };
            var confirmed = new List<(int Id, bool Applied)>();
            f.Flow.OnPointDeploymentResolved += (action, applied) => confirmed.Add((action.deployRequestId, applied));
            Expect(f.Flow.OnSubmitAction(input) && f.Sim.GetMora(player) == before && f.Sim.Units.Count == beforeCount
                && confirmed.SequenceEqual(new[] { (1, false) }), "拒绝非法地形且不得扣费");
            f.Sim.Map.ApplyTerrainChange(7, 2, TileType.Plain);
            input.deployRequestId = 2;
            Expect(f.Flow.OnSubmitAction(input) && f.Sim.GetMora(player) < before && f.Sim.Units.Count == beforeCount + 1
                && confirmed.SequenceEqual(new[] { (1, false), (2, true) })
                && f.Sim.Units.Values.Any(unit => f.Sim.GetPosCm(unit) == new Vector2Int(x, z)),
                "合法部署必须保留厘米落点，并对这次请求发出成功结果");
        }

        private static void VerifyDeployAnchorConfiguration()
        {
            const string player = AmberTickFixture.P1;
            using var f = new AmberTickFixture(fineTerrain: true);
            var config = Resources.Load<UnitConfig>("Configs/UnitConfig");
            var core = config.GetUnitData(UnitName.ProtocolCore);
            Expect(core.deployAnchorBuildingRadiusCm == 300 && core.deployAnchorCharacterRadiusCm == 200
                && DeployUnitExecutor.DeployRadiusOf(core, true) == 300
                && DeployUnitExecutor.DeployRadiusOf(core, false) == 200,
                "协议核心的建筑/角色部署锚半径必须为 300/200cm");
            foreach (var name in new[] { UnitName.FavoniusBanner, UnitName.GoodHunter,
                UnitName.KnightsOfFavonius, UnitName.FavoniusCathedral, UnitName.AlchemyWorkshop })
            {
                var data = config.GetUnitData(name);
                Expect(data.deployAnchorBuildingRadiusCm == 200 && data.deployAnchorCharacterRadiusCm == 100,
                    $"{name} 的建筑/角色部署锚半径必须为 200/100cm");
            }

            var role = config.GetUnitData(UnitName.Hilichurl);
            var building = config.GetUnitData(UnitName.FavoniusBanner);
            var point = new Vector2Int(600, 150);
            bool Role() => DeployUnitExecutor.IsDeployPointValid(f.Sim, player, point.x, point.y, role);
            bool Building() => DeployUnitExecutor.IsDeployPointValid(f.Sim, player, point.x, point.y, building);
            Expect(!Role() && !Building(), "远离核心且没有其它自有建筑锚点时不得部署");
            f.Spawn(1, UnitName.FavoniusBanner, 500, 50);
            Expect(!Role() && !Building(), "其他玩家的建筑不得作为部署锚点");
            var own = f.Spawn(0, UnitName.FavoniusBanner, 500, 150);
            Expect(Role() && Building(), "角色与建筑都应能借非核心的自有完工建筑部署");
            var snapshot = f.Sim.TakeSnapshot(0);
            Expect(DeployUnitExecutor.IsDeployPointValid(f.Sim.Map, snapshot, config, player, point.x, point.y, role)
                && DeployUnitExecutor.IsDeployPointValid(f.Sim.Map, snapshot, config, player, point.x, point.y, building),
                "客户端快照预览必须与 Host 使用同一非核心锚点规则");
            own.IsUnderConstruction = true;
            Expect(!Role() && !Building(), "施工中建筑不得作为部署锚点");
            own.IsUnderConstruction = false;

            int original = own.RawData.deployAnchorCharacterRadiusCm;
            try
            {
                own.RawData.deployAnchorCharacterRadiusCm = 50;
                Expect(!Role() && Building(), "单座建筑的角色半径覆盖须独立生效，建筑半径不受影响");
            }
            finally
            {
                own.RawData.deployAnchorCharacterRadiusCm = original;
                own.IsUnderConstruction = false;
            }
        }

        private static void VerifyBuildingFootprintDeployment()
        {
            using var f = new AmberTickFixture(fineTerrain: true);
            const string player = AmberTickFixture.P1;
            var core = f.Sim.GetLivingCore(player);
            var center = new Vector2Int(250, 150);
            f.Sim.SetPosCm(core, center.x, center.y);
            var config = Resources.Load<UnitConfig>("Configs/UnitConfig");
            var flag = config.GetUnitData(UnitName.FavoniusBanner);
            var headquarters = config.GetUnitData(UnitName.KnightsOfFavonius);
            int coreRadius = RTSMovementSystem.RadiusCmOf(core);
            var flagContact = center + new Vector2Int(coreRadius + DeployUnitExecutor.RadiusOf(flag), 0);
            var hqContact = center + new Vector2Int(coreRadius + DeployUnitExecutor.RadiusOf(headquarters), 0);
            BattleTerrainRules.Placement Check(Vector2Int point, UnitConfig.UnitData data)
                => DeployUnitExecutor.CheckDeployPoint(f.Sim, player, point, data);

            Expect(Check(flagContact, flag) == BattleTerrainRules.Placement.Allowed
                && Check(flagContact - Vector2Int.right, flag) == BattleTerrainRules.Placement.Occupied
                && Check(flagContact, headquarters) == BattleTerrainRules.Placement.Occupied
                && Check(hqContact, headquarters) == BattleTerrainRules.Placement.Allowed,
                "部署必须在各自圆体的接触边界放行，不能让大建筑挤进小建筑的落点");
            var edge = new Vector2Int(50, center.y);
            Expect(Check(edge, flag) == BattleTerrainRules.Placement.Allowed
                && Check(edge, headquarters) == BattleTerrainRules.Placement.OutsideMap,
                "靠边部署须校验整个建筑占地，而不是只校验圆心");

            var building = f.Spawn(0, headquarters.unitName, hqContact.x, hqContact.y);
            var state = f.Sim.BuildUnitState(AmberTickFixture.Id(building), building);
            Expect(RTSMovementSystem.RadiusCmOf(building) == DeployUnitExecutor.RadiusOf(headquarters)
                && BattleMetrics.CylinderDiameterOf(state) == headquarters.受击圆柱直径,
                "部署、落地后的碰撞和快照底座必须同读总部的直径");
        }
    }
}
