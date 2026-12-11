using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GIC.Battle;
using GIC.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GIC.Editor
{
    public static partial class ReplayRunner
    {
        [MenuItem("Tools/TG/双手操控与施法僵直自检")]
        public static void DirectControlsSelfTestMenu() => ReportResult(DirectControlsSelfTest(), "双手操控与施法僵直自检");

        public static string DirectControlsSelfTest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BattleRecorder.IsRecording)
                return "FAIL：只能在非播放、非录制状态运行操控自检";
            EnsureEditorConfigs();

            var report = new StringBuilder("双手操控与施法僵直自检（20 Hz）");
            int failures = 0, cases = 0;
            void RunCase(string name, Action test)
            {
                cases++;
                try { test(); failures += Check(report, name, true, ""); }
                catch (Exception e) { failures += Check(report, name, false, e.Message); }
            }

            RunCase("移动圆形起拖区独立于图标，随布局移动且不接管点击", VerifyMoveStickHitArea);
            RunCase("任意起手/松手顺序，两个手势不串触点", VerifyPointerCapture);
            RunCase("战技前后摇停步；结束后按最新方向续走", () =>
            {
                using var f = new AmberTickFixture();
                f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
                f.StepTo(4);
                var castPos = f.Sim.GetPosCm(f.Caster);
                Expect(castPos == new Vector2Int(170, 350), "按住右方应在施法前连续走四拍");
                f.Cast(SkillName.Amber_DoubleShot);
                f.StepTo(10);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos && f.Effects(BattleCommand.EffectKindTickProjectileLaunch)
                    .SequenceEqual(new[] { 10 }), "前摇禁止自走，首箭仍按计划离弦");
                f.Hold(f.Caster, AmberTickFixture.P1, 0, 1000);
                f.StepTo(30);
                f.Sim.ApplyEnergy(f.Caster, 30);
                int energy = f.CasterStats.Energy;
                f.Cast(SkillName.Amber_ArrowRain);
                f.StepTo(33);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos && f.CasterStats.Energy == energy
                    && f.Commands(BattleCommandType.SkillCast).Count() == 1, "最后一拍后摇仍锁移动和下一次施法");
                f.StepTo(34);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos + new Vector2Int(0, 5), "恢复首拍仅执行最新方向");
            });

            RunCase("爆发后摇松手；恢复时不会沿旧方向滑走", () =>
            {
                using var f = new AmberTickFixture();
                f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
                f.StepTo(2);
                var castPos = f.Sim.GetPosCm(f.Caster);
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(SkillName.Amber_ArrowRain);
                f.StepTo(34);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos && f.Effects(BattleCommand.EffectKindTickLineImpact).Length == 4,
                    "四波打完仍在后摇");
                f.Hold(f.Caster, AmberTickFixture.P1, 0, 0);
                f.StepTo(43);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos, "后摇松手不续走");
                f.Hold(f.Caster, AmberTickFixture.P1, -1000, 0);
                f.StepTo(44);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos + new Vector2Int(-5, 0), "恢复后接受新的走位");
            });

            RunCase("无元能的爆发不进僵直，移动不中断", () =>
            {
                using var f = new AmberTickFixture();
                f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
                f.StepTo(2);
                var before = f.Sim.GetPosCm(f.Caster);
                f.Cast(SkillName.Amber_ArrowRain);
                f.StepTo(3);
                Expect(f.Sim.GetPosCm(f.Caster) == before + new Vector2Int(5, 0)
                    && !f.Commands(BattleCommandType.SkillCast).Any(), "未获施法权的指令不能锁走位或播动作");
            });

            RunCase("施法打断点击寻路；后摇期间不偷跑，恢复后也不补走", () =>
            {
                using var f = new AmberTickFixture();
                f.Move(f.Caster, AmberTickFixture.P1, 495);
                f.StepTo(3);
                var castPos = f.Sim.GetPosCm(f.Caster);
                Expect(f.Sim.ActiveMovers.Count == 1 && castPos.y > 350, "点击寻路未启动");
                f.Cast(SkillName.Amber_DoubleShot);
                Expect(!f.Sim.ActiveMovers.Any() && f.Commands(BattleCommandType.Move).Any(c =>
                    c.Tick == 3 && c.Command.path.Count == 0 && c.Command.hitY == castPos.y), "缺少路径停点");
                f.Move(f.Caster, AmberTickFixture.P1, 495);
                f.StepTo(45);
                Expect(f.Sim.GetPosCm(f.Caster) == castPos, "旧路径或僵直期间提交的路径被错误恢复");
            });

            RunCase("回中不把控制权交给 AI；切人后旧松手不打断新角色", VerifyControlHandoffs);
            RunCase("对角同速；直控不穿地形或敌方碰撞体", VerifyDirectMovementBounds);
            RunCase("未标记预输入的技能及 v6 回放保留旧施法互斥", VerifyCastLockBoundary);
            RunCase("v6 房主、客机与回放逐拍一致；断线清理未封存方向", VerifyDirectControlsSync);
            RunCase("战技与爆发双向预输入；最新有效瞄准在恢复首拍执行一次", VerifyBufferedAmberCombo);
            RunCase("取消、受控或死亡后不补放", VerifyBufferedSkillCancellation);
            RunCase("释放时资源不足立即丢弃，不等回能", VerifyBufferedSkillCostRecheck);
            RunCase("v7 房主、客机与回放逐拍一致；恢复同拍可换招或撤销", VerifyBufferedSkillSync);
            RunCase("断线时清除已缓存技能和未封存的换招", VerifyBufferedSkillDisconnect);
            report.Append(failures == 0 ? $"\nPASS：{cases}/{cases}" : $"\nFAIL：{failures}/{cases} 项不通过");
            return report.ToString();
        }

        private static void VerifyMoveStickHitArea()
        {
            var root = new GameObject("MoveStickHitAreaCheck", typeof(RectTransform));
            try
            {
                var canvas = (RectTransform)root.transform;
                canvas.sizeDelta = new Vector2(1920f, 1080f);
                canvas.localScale = Vector3.one * 0.75f;
                var button = (RectTransform)new GameObject("Move", typeof(RectTransform)).transform;
                button.SetParent(canvas, false);
                button.sizeDelta = Vector2.one * 187f;
                bool canDrag = true;
                var area = MoveStickHitArea.Create(canvas, button, 240f, () => canDrag);
                bool Hit(Vector3 world) => area.Raycast(RectTransformUtility.WorldToScreenPoint(null, world), null);
                Vector3 AtOffset(float x, float y) => button.TransformPoint(button.rect.center)
                    + canvas.TransformVector(new Vector3(x, y, 0));

                Expect(Hit(AtOffset(239f, 0f)) && Hit(AtOffset(160f, 160f)), "图标外、圆内的触点也应能起拖");
                Expect(!Hit(AtOffset(241f, 0f)) && !Hit(AtOffset(200f, 200f)), "圆外与外接矩形四角不能起拖");
                Expect(area.color.a == 0f && button.sizeDelta == Vector2.one * 187f
                    && area.transform.GetSiblingIndex() < button.GetSiblingIndex(), "热区应透明且排在控件后方");
                Expect(ExecuteEvents.GetEventHandler<IDragHandler>(area.gameObject) == area.gameObject
                    && ExecuteEvents.GetEventHandler<IPointerClickHandler>(area.gameObject) == null,
                    "扩展区只接拖动，不触发按钮点按");

                var oldCenter = AtOffset(0f, 0f);
                button.anchoredPosition = new Vector2(320f, 60f);
                button.localScale = Vector3.one * 0.6f;
                Expect(!Hit(oldCenter) && Hit(AtOffset(239f, 0f)) && !Hit(AtOffset(241f, 0f)),
                    "热区应跟随移动键位置，半径不随图标缩放");
                canDrag = false;
                Expect(!Hit(AtOffset(0f, 0f)), "不允许移动时扩展区不能拦截指针");

                var release = new PointerEventData(EventSystem.current)
                    { pointerId = 2, position = RectTransformUtility.WorldToScreenPoint(null, AtOffset(350f, 0f)) };
                bool ended = false;
                area.DragEnded += e => ended = e == release;
                ExecuteEvents.Execute(area.gameObject, release, ExecuteEvents.endDragHandler);
                Expect(ended, "已捕获的拖动在圈外松手也要转发结束事件");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyPointerCapture()
        {
            foreach (bool moveFirst in new[] { true, false })
                foreach (bool moveReleaseFirst in new[] { true, false })
                {
                    BattleDragCapture move = default, aim = default;
                    if (moveFirst)
                        Expect(move.TryCapture(2, aim) && !aim.TryCapture(2, move) && aim.TryCapture(4, move), "左手先按");
                    else
                        Expect(aim.TryCapture(4, move) && !move.TryCapture(4, aim) && move.TryCapture(2, aim), "右手先按");
                    Expect(move.Owns(2) && aim.Owns(4) && !move.TryCapture(5, aim) && !aim.TryCapture(5, move),
                        "第三个触点不能抢占任一手势");
                    if (moveReleaseFirst) move.Clear(); else aim.Clear();
                    Expect(move.Owns(2) != moveReleaseFirst && aim.Owns(4) == moveReleaseFirst,
                        "松手只释放自己的手势");
                }
        }

        private static void VerifyControlHandoffs()
        {
            using var f = new AmberTickFixture(replay: true);
            var next = f.Spawn(0, UnitName.Kaeya, 260, 450);
            ActionData AiMove(Unit unit) => new ActionData { playerId = AmberTickFixture.P1, unitId = AmberTickFixture.Id(unit),
                actionType = ActionType.Move, targetX = 440, targetZ = 450 };

            f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
            f.StepTo(2);
            f.Hold(f.Caster, AmberTickFixture.P1, 0, 0);
            var stopped = f.Sim.GetPosCm(f.Caster);
            f.ReplayAiActions[3] = new List<ActionData> { AiMove(f.Caster) };
            f.StepTo(4);
            Expect(f.Sim.GetPosCm(f.Caster) == stopped && !f.Sim.ActiveMovers.Any(), "回中后 AI 不能抢方向");

            f.Hold(next, AmberTickFixture.P1, 1000, 0);
            f.Hold(f.Caster, AmberTickFixture.P1, 0, 0, release: true);
            f.ReplayAiActions[5] = new List<ActionData> { AiMove(f.Caster), AiMove(next) };
            f.StepTo(6);
            Expect(f.Sim.GetPosCm(next) == new Vector2Int(270, 450)
                && f.Sim.ActiveMovers.Count == 1 && f.Sim.ActiveMovers[0].UnitId == f.CasterId,
                "新角色保持手操、原角色应归还 AI");
        }

        private static void VerifyDirectMovementBounds()
        {
            using var straight = new AmberTickFixture();
            using var diagonal = new AmberTickFixture();
            var origin = straight.Sim.GetPosCm(straight.Caster);
            straight.Hold(straight.Caster, AmberTickFixture.P1, 1000, 0);
            diagonal.Hold(diagonal.Caster, AmberTickFixture.P1, 1000, 1000);
            straight.StepTo(20);
            diagonal.StepTo(20);
            Expect(straight.Sim.GetPosCm(straight.Caster) - origin == new Vector2Int(100, 0)
                && diagonal.Sim.GetPosCm(diagonal.Caster) - origin == new Vector2Int(70, 70), "斜走不能比直走更快");

            using var terrain = new AmberTickFixture();
            terrain.Sim.SetPosCm(terrain.Caster, 195, 395);
            terrain.Sim.Map.SetTile(2, 3, TileType.None);
            terrain.Sim.Map.SetTile(1, 4, TileType.None);
            terrain.Hold(terrain.Caster, AmberTickFixture.P1, 1000, 1000);
            terrain.StepTo(12);
            Expect(terrain.Sim.GetPosition(terrain.Caster).Equals(new BattleCell(1, 3)), "不能直穿两堵墙的斜角");

            using var enemy = new AmberTickFixture();
            enemy.Spawn(1, UnitName.Amber, 240, 350); // Equal weight and radius on both sides.
            enemy.Hold(enemy.Caster, AmberTickFixture.P1, 1000, 0);
            enemy.StepTo(30);
            int radius = Mathf.RoundToInt(BattleMetrics.CylinderDiameterOf(enemy.Caster) * CellMetrics.CellSizeCm * 0.5f);
            int contact = 240 - 2 * radius;
            int x = enemy.Sim.GetPosCm(enemy.Caster).x;
            Expect(x <= contact && x > contact - 5, "应在敌方碰撞圆边界停止");
        }

        private static void VerifyCastLockBoundary()
        {
            foreach (bool burstFirst in new[] { false, true })
            {
                int format = burstFirst ? ReplayHeaderLine.DirectControlsFormat : ReplayHeaderLine.DeckRotationFormat - 1;
                using var f = new AmberTickFixture(format: format, replay: true);
                var first = burstFirst ? SkillName.Amber_ArrowRain : SkillName.Amber_DoubleShot;
                var next = burstFirst ? SkillName.Amber_DoubleShot : SkillName.Amber_ArrowRain;
                int unlockTick = burstFirst ? 41 : 30;
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(first);
                foreach (int tick in new[] { 1, unlockTick - 1 })
                {
                    f.StepTo(tick);
                    int energy = f.CasterStats.Energy;
                    f.Cast(next, buffered: burstFirst); // 即使 v6 中出现新字段，也不改变该版演算。
                    Expect(f.CasterStats.Energy == energy && f.Commands(BattleCommandType.SkillCast).Count() == 1,
                        $"{first} 锁定期间第 {tick} 拍不能接 {next} 或扣资源");
                }
                f.StepTo(unlockTick);
                Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1, "早按的技能不能在恢复时自动补放");
                f.Cast(next);
                Expect(f.Commands(BattleCommandType.SkillCast).Select(c => c.Tick).SequenceEqual(new[] { 0, unlockTick }),
                    $"{first} 恢复首拍的新输入应能释放 {next}");
            }
        }

        private static void VerifyDirectControlsSync()
        {
            const int v6 = ReplayHeaderLine.DirectControlsFormat;
            using var host = new AmberTickFixture(networked: true, format: v6);
            using var client = new AmberTickFixture(networked: true, host: false, format: v6);
            using var replay = new AmberTickFixture(networked: true, replay: true, format: v6);
            foreach (var f in new[] { host, client, replay }) f.Sim.ApplyEnergy(f.Caster, 30);

            host.Hold(host.Caster, AmberTickFixture.P1, 1000, 0);
            client.Hold(client.Target, AmberTickFixture.P2, 0, 1000);
            Expect(host.Flow.ReceiveInputCommand(client.Wire.LastInputCommand, AmberTickFixture.P2), "客机移动输入未受理");
            for (int tick = 1; tick <= 81; tick++)
            {
                if (tick == 4) host.Cast(SkillName.Amber_DoubleShot);
                if (tick == 9) host.Hold(host.Caster, AmberTickFixture.P1, 0, 1000);
                if (tick == 26)
                {
                    client.Hold(client.Target, AmberTickFixture.P2, -1000, 0);
                    Expect(host.Flow.ReceiveInputCommand(client.Wire.LastInputCommand, AmberTickFixture.P2), "掉线前指令未入队");
                    host.Flow.ReceivePlayerDisconnect(AmberTickFixture.P2);
                }
                if (tick == 32 || tick == 36) host.Cast(SkillName.Amber_ArrowRain);
                if (tick == 59) host.Hold(host.Caster, AmberTickFixture.P1, 0, 0);
                Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"联机推进失败 tick={tick}");
                var batch = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                    $"输入、僵直或坐标状态不一致 tick={tick}");
                if (tick == 27)
                    Expect(batch.inputs.Count == 1 && batch.inputs[0].action.releaseMoveControl,
                        "断线后首个可写拍只应有交权，不能保留未封存的方向");
            }

            Expect(host.Commands(BattleCommandType.SkillCast).Select(c => c.Tick).SequenceEqual(new[] { 5, 37 })
                && host.Sim.GetPosCm(host.Caster) == new Vector2Int(165, 360)
                && host.Sim.GetPosCm(host.Target) == new Vector2Int(750, 475), "开锁/停步实际拍与预期不符");
            Expect(client.Wire.LastHashReport?.tick == 80, "缺少客机 hash 上报");
            host.Flow.ReceiveHashReport(client.Wire.LastHashReport);
            Expect(host.Flow.LastDesyncTick < 0, "房主 hash 比对失败");
            foreach (var f in new[] { client, replay })
            {
                string diff = DiffSegments(host.Wire.Segments, f.Wire.Segments);
                Expect(diff.StartsWith("PASS", StringComparison.Ordinal), diff);
            }
        }

        private static void VerifyBufferedAmberCombo()
        {
            foreach (bool burstFirst in new[] { false, true })
            {
                using var f = new AmberTickFixture(replay: burstFirst);
                var first = burstFirst ? SkillName.Amber_ArrowRain : SkillName.Amber_DoubleShot;
                var next = burstFirst ? SkillName.Amber_DoubleShot : SkillName.Amber_ArrowRain;
                var nextType = burstFirst ? SkillType.Normal : SkillType.Burst;
                int ready = burstFirst ? 41 : 30;
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Hold(f.Caster, AmberTickFixture.P1, 1000, 0);
                var origin = f.Sim.GetPosCm(f.Caster);
                f.Cast(first, -1000, 0, buffered: true);
                f.StepTo(1);
                int stamina = f.Sim.GetStamina(AmberTickFixture.P1), energy = f.CasterStats.Energy;
                int unqueuedHash = RTSFlowController.ComputeStateHash(f.Sim);
                f.Cast(next, 0, -1000, buffered: true);
                Expect(f.Sim.HasBufferedSkills && RTSFlowController.ComputeStateHash(f.Sim) != unqueuedHash
                    && f.Sim.GetStamina(AmberTickFixture.P1) == stamina && f.CasterStats.Energy == energy,
                    "前摇已接纳下一招，但未支付资源；待放意图应纳入 hash");

                f.StepTo(ready - 1);
                f.Cast(next, 0, 1000, buffered: true);
                f.Cast(first, 1000, 0, buffered: true); // 冷却中的无效输入不能挤掉有效下一招。
                Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1
                    && !f.Sim.IsSkillOnCooldown(f.CasterId, nextType), "后摇末帧不能偷跑或起 CD");
                f.StepTo(ready);
                var cast = f.Commands(BattleCommandType.SkillCast).Last();
                Expect(cast.Tick == ready && cast.Command.value == (int)next
                    && cast.Command.aimX == 0 && cast.Command.aimZ == 1000
                    && f.Sim.IsSkillOnCooldown(f.CasterId, nextType) && !f.Sim.HasBufferedSkills
                    && f.Sim.GetPosCm(f.Caster) == origin, "没有按最新有效方向在恢复首拍接招，或两招间偷走一步");
                f.StepTo(ready + 50);
                Expect(f.Commands(BattleCommandType.SkillCast).Select(c => c.Tick).SequenceEqual(new[] { 0, ready }),
                    "预输入应只消费一次");
            }
        }

        private static void VerifyBufferedSkillCancellation()
        {
            foreach (int reason in new[] { 0, 1, 2 })
            {
                using var f = new AmberTickFixture(replay: true);
                f.Sim.ApplyEnergy(f.Caster, 30);
                f.Cast(SkillName.Amber_DoubleShot, -1000, 0);
                f.StepTo(5);
                f.Cast(SkillName.Amber_ArrowRain, buffered: true);
                Expect(f.Sim.HasBufferedSkills, "应先建立有效的预输入");
                var status = f.Caster.GetUnitComponent<UnitStatus>();
                if (reason == 0) f.CancelBufferedSkill();
                else if (reason == 1)
                {
                    status.SetStatus(StatusType.Stunned, true);
                    f.StepTo(6);
                    status.SetStatus(StatusType.Stunned, false); // 硬控在解锁前消失，也不能补刀。
                }
                else
                {
                    f.Sim.ApplyDamage(f.Caster, f.CasterStats.HP);
                    Expect(f.Sim.ResolveDeaths(new[] { f.Caster }).Count == 1, "未进入死亡态");
                    status.SetStatus(StatusType.Dead, false);
                    f.Sim.ApplyHeal(f.Caster, 100);
                }
                Expect(!f.Sim.HasBufferedSkills, $"取消原因 {reason} 未清除预输入");
                f.StepTo(45);
                Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1, $"取消原因 {reason} 仍自动补放");
            }
        }

        private static void VerifyBufferedSkillCostRecheck()
        {
            using var f = new AmberTickFixture();
            f.Cast(SkillName.Amber_DoubleShot, -1000, 0);
            f.StepTo(5);
            f.Cast(SkillName.Amber_ArrowRain, buffered: true);
            Expect(!f.Sim.HasBufferedSkills, "确认时不足的爆发不收进缓冲");
            f.Sim.ApplyEnergy(f.Caster, 30);
            f.Cast(SkillName.Amber_ArrowRain, buffered: true);
            Expect(f.Sim.HasBufferedSkills, "元能充足仍未接纳预输入");
            f.Sim.ApplyEnergy(f.Caster, -30);
            f.StepTo(30);
            Expect(!f.Sim.HasBufferedSkills && !f.Sim.IsSkillOnCooldown(f.CasterId, SkillType.Burst),
                "恢复首拍资源不足不能起手或留下待放意图");
            f.Sim.ApplyEnergy(f.Caster, 30);
            f.StepTo(55);
            Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1, "资源补齐后不应突然出招");
        }

        private static void VerifyBufferedSkillSync()
        {
            const int v7 = ReplayHeaderLine.SkillBufferFormat;
            foreach (bool cancel in new[] { false, true })
            {
                using var host = new AmberTickFixture(networked: true, format: v7);
                using var client = new AmberTickFixture(networked: true, host: false, format: v7);
                using var replay = new AmberTickFixture(networked: true, replay: true, format: v7);
                Unit guest = null;
                foreach (var f in new[] { host, client, replay })
                {
                    var caster = f.Spawn(1, UnitName.Amber, 850, 450);
                    if (f == client) guest = caster;
                    f.Sim.ApplyEnergy(caster, 30);
                    f.Sim.ApplyEnergy(f.Caster, 30);
                }
                string guestId = AmberTickFixture.Id(guest);
                void ClientCast(SkillName skill)
                {
                    client.Cast(skill, 1000, 0, buffered: true, caster: guest, playerId: AmberTickFixture.P2);
                    Expect(host.Flow.ReceiveInputCommand(client.Wire.LastInputCommand, AmberTickFixture.P2), "客机技能输入未接纳");
                }

                host.Cast(SkillName.Amber_DoubleShot, -1000, 0, buffered: true);
                ClientCast(SkillName.Amber_ArrowRain);
                for (int tick = 1; tick <= 61; tick++)
                {
                    if (tick == 7)
                    {
                        host.Cast(SkillName.Amber_ArrowRain, 0, -1000, buffered: true);
                        ClientCast(SkillName.Amber_DoubleShot);
                    }
                    if (tick == 31) // 两拍输入延迟：本次换招或取消恰好进入恢复拍 32。
                    {
                        if (cancel) host.CancelBufferedSkill();
                        else
                        {
                            host.Cast(SkillName.Amber_ArrowRain, -1000, 0, buffered: true);
                            host.Cast(SkillName.Amber_ArrowRain, 0, 1000, buffered: true);
                        }
                    }

                    Expect(StepBothTo(host.Flow, host.Wire, client.Flow, tick), $"联机推进失败 tick={tick}");
                    var batch = JsonUtility.FromJson<InputBatchMessage>(JsonUtility.ToJson(host.Wire.FindBatch(tick)));
                    Expect(replay.Flow.StepReplay(batch) && SameState(host.Sim, client.Sim) && SameState(host.Sim, replay.Sim),
                        $"预输入状态不一致 tick={tick}");
                }

                var casts = host.Commands(BattleCommandType.SkillCast).ToArray();
                Expect(casts.Where(c => c.Command.actorUnitId == guestId).Select(c => c.Tick).SequenceEqual(new[] { 2, 43 }),
                    "客机箭雨后应在第 43 拍接双射，不在恢复后再发请求");
                var hostCasts = casts.Where(c => c.Command.actorUnitId == host.CasterId).ToArray();
                Expect(cancel ? hostCasts.Length == 1
                    : hostCasts.Length == 2 && hostCasts[1].Tick == 32 && hostCasts[1].Command.aimZ == 1000,
                    "恢复同拍的取消或更新应先于起手");
                foreach (var f in new[] { client, replay })
                {
                    string diff = DiffSegments(host.Wire.Segments, f.Wire.Segments);
                    Expect(diff.StartsWith("PASS", StringComparison.Ordinal), diff);
                }
            }
        }

        private static void VerifyBufferedSkillDisconnect()
        {
            using var f = new AmberTickFixture(networked: true);
            f.Sim.ApplyEnergy(f.Caster, 30);
            f.Cast(SkillName.Amber_DoubleShot, -1000, 0, buffered: true);
            f.StepTo(3);
            f.Cast(SkillName.Amber_ArrowRain, buffered: true);
            f.StepTo(6);
            Expect(f.Sim.HasBufferedSkills, "断线前应已有一条待放意图");
            f.Cast(SkillName.Amber_ArrowRain, -1000, 0, buffered: true);
            f.Flow.ReceivePlayerDisconnect(AmberTickFixture.P1);
            f.StepTo(8);
            Expect(!f.Sim.HasBufferedSkills && f.Wire.FindBatch(8).inputs.Count == 1
                && f.Wire.FindBatch(8).inputs[0].action.releaseMoveControl, "断线的可写拍只应保留交权命令");
            f.StepTo(48);
            Expect(f.Commands(BattleCommandType.SkillCast).Count() == 1, "断线后不能执行缓存技能");
        }
    }
}
