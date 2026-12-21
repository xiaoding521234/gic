using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using GIC.Framework;
using GIC.Data;
using GIC.Battle;
using GIC.Tool;
namespace GIC.UI
{


    /// <summary>
    /// 战斗场景控制器（独立根场景，Single 加载）：
    /// 消费 BattleLaunchConfig（联机界面开局）或进入双开调试模式（config 为 null 的调试直开）；
    /// 三形态装配：本地（Host 逻辑 + Client 播放器同进程）/ LAN host（Sim+AI 脑，
    /// 广播开战）/ LAN 客户端（同构模拟，本机演算表现）；AI 玩家自动上交行动。
    /// ESC/右键/结束按钮 → 退出确认弹窗（不应直接退出）。
    /// 五阶段完整回合流程与正式 HUD 在 / 落地（回合制时代里程碑——回合机已于 ，现为即时制 RTSFlowController 秒拍流程）。
    /// </summary>
    public class BattleScreen : ScreenBase
    {
        [Header("战斗组件（场景装配）")]
        [SerializeField] private BattleBoard _board;
        [SerializeField] private BattlePlayer _player;
        [SerializeField] private RTSFlowController _flow;
        [SerializeField] private BattleHud _hud;

        private BattleSession _session;
        private BattleExitConfirmDialog _exitDialog;
        private bool _networkBattle;
        private bool _isLanClient;

        // 战斗地图音乐：按绑定位置取 PositionConfig 昼夜曲池
        [Autowired] private PositionManager _positionManager;

        // 局内手牌构建：读玩家存档当前卡组
        [Autowired] private GIC.Framework.SaveManager _saveManager;
        [Autowired] private GIC.Framework.CardManager _cardManager;

        // ：卡组上报/战斗就绪交换走 RoomManager（LAN）
        [Autowired] private GIC.Framework.RoomManager _roomManager;

        /// <summary>当前对局（调试/测试访问口）</summary>
        public BattleSession Session => _session;

        private void Start()
        {
            RegisterClosableSelf();
            StartCoroutine(AssembleRoutine());
        }

        private void Update()
        {
            if (_isLanClient && !isClosing && !Mirror.NetworkClient.isConnected)
                CloseDisconnectedBattle();
            UpdateCombatMusic();
        }

        /// <summary>
        /// 装配协程（分帧化，"加载不阻塞"）：
        /// 建盘/立牌/面板等同步装配原为一帧 1.1s+ 尖峰（实测），加载页动画整帧冻结——
        /// 重活之间插帧，把单帧尖峰摊薄到多帧；Reveal 收尾不变（装配完毕才揭幕）。
        /// 中途异常协程中断 → SceneFadeOverlay 15s 安全兜底自动揭幕，不会卡死加载页。
        ///
        /// 改造：三形态装配——
        /// ①本地（调试直开/沙盒）：Host+Client 同进程（CreateLocal，旧 - 链路）；
        /// ②LAN host：CreateHosted（Sim/Flow/AI 脑），开局前等远端「战斗就绪」握手再 StartBattle 广播；
        /// ③LAN 客户端：绑定 HUD 和消息路由后发就绪 → 按 BattleStart 建盘后揭幕。
        /// 名册消费：房间队伍=局内阵营、房间选色=Roster（HUD/描环单源）、出生位置=地图出生区序号
        /// 落位（Random=按序自动分配未占用区）。开局只立协议核心（测试军 ）。
        /// </summary>
        private IEnumerator AssembleRoutine()
        {
            // 消费开局配置（consume-once）：null = 调试直开（双端手动）
            var launchConfig = BattleLaunchConfig.Take();
            _networkBattle = launchConfig?.IsNetworked == true;
            var playerSetups = launchConfig?.Players;
            if (playerSetups == null || playerSetups.Count == 0)
            {
                playerSetups = new List<BattlePlayerSetup>
                {
                    new BattlePlayerSetup { PlayerId = BattleDebugPlayerIds.P1, DisplayName = "玩家P1", IsAI = false },
                    new BattlePlayerSetup { PlayerId = BattleDebugPlayerIds.P2, DisplayName = "玩家P2", Team = TeamType.B },
                };
            }
            _isLanClient = _networkBattle && launchConfig.LocalPlayerId != PlayerID.Host;
            if (!CanContinueBattleStartup(launchConfig)) yield break;

            // 地图：联机入口按配置名加载；调试直开用默认地图（各端资产本地同构）
            var mapConfig = Resources.Load<BattleMapConfig>("Configs/" +
                (launchConfig != null ? launchConfig.MapConfigName : BattleLaunchConfig.DefaultMapName));
            if (mapConfig == null)
            {
                AbortBattleStartup("未找到战斗地图配置");
                yield break;
            }
            var map = mapConfig.BuildData();
            if (map == null)
            {
                AbortBattleStartup("战场地图配置无效");
                yield break;
            }
            RequestBattleMusicData(mapConfig);

            yield return null; // ── 分帧：地图数据就绪/会话创建是重活起点 ──
            if (!CanContinueBattleStartup(launchConfig)) yield break;

            // 组件兜底（场景装配缺失时补挂，便于直接打开场景调试）
            if (_player == null) _player = gameObject.AddComponent<BattlePlayer>();
            // （docs/active/44）：开局配置透传迷雾模式（房间对战=Skirmish/任务=Mission/
            // 调试直开/沙盒=None）——建盘前注入 BattlePlayer（BattleStart 时装配迷雾控制器）。
            // F1 帧同步：客户端也跑 tick 状态机（同构 Sim）；单机/LAN host/LAN client 三形态统一
            if (_flow == null) _flow = gameObject.AddComponent<RTSFlowController>();
            if (_board == null)
            {
                _board = GetComponentInChildren<BattleBoard>();
                if (_board == null)
                {
                    AbortBattleStartup("战斗场景缺少棋盘组件");
                    yield break;
                }
            }

            // 画板由各端已选择的本地地图资产提供，开局同步仍只传玩法地形。
            _board.UseTerrainArt(mapConfig.terrainArt, mapConfig.landscape);
            _player.UseBoard(_board);
            _player.ConfigureFog(launchConfig?.FogMode ?? BattleFogMode.None,
                () => _session?.LocalPlayerId ?? BattleDebugPlayerIds.P1,
                pid => _session != null ? _session.GetTeamOf(pid) : TeamType.A);
            // RTS 相机控制器（滚轮缩放/WASD/中键拖拽，幂等补挂）
            var cameraGo = GameObject.Find("BattleCamera");
            if (cameraGo != null && cameraGo.GetComponent<BattleCameraController>() == null)
                cameraGo.AddComponent<BattleCameraController>();

            // EventSystem 兜底（退出弹窗按钮全死）：EventSystem 活在大厅场景，
            // 随旧根卸载/Single 加载清场消失——战斗场景缺它时全部 UI 按钮点击无法投递
            // （棋盘/相机走 3D 物理射线不受影响，弹窗与 HUD 按钮全瘫）。幂等补挂；
            // 不 DontDestroyOnLoad——退出回大厅随场景卸载消亡，由大厅场景自己的 ES 接管
            if (UnityEngine.EventSystems.EventSystem.current == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
                esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            yield return null; // ── 分帧：兜底/建会话分开（单帧 304ms 实测拆半） ──
            if (!CanContinueBattleStartup(launchConfig)) yield break;

            // ==================== ①本地 / ②LAN host / ③LAN client 装配（F1 帧同步） ====================
            // 逻辑单位隐藏根（Host 侧逻辑对象；表现层为 UnitView；客户端 Sim 也挂此根）
            var logicGo = new GameObject("LogicUnits");
            logicGo.transform.SetParent(transform, false);

            // 战斗种子（配置带种用配置；调试直开随机生成——Host 生成后随 BattleStart 广播）
            int battleSeed = launchConfig != null ? launchConfig.Seed : UnityEngine.Random.Range(0, int.MaxValue);

            if (_networkBattle)
            {
                if (!BattleContentFingerprint.Matches(launchConfig.RulesFingerprint, BattleContentFingerprint.Current()))
                {
                    AbortBattleStartup(BattleStartMessage.RulesMismatchMessage);
                    yield break;
                }
                if (_isLanClient)
                {
                    // F1/F2：客户端也跑同构 Sim；Sim 在收到 BattleStart 后创建（seed/map/roster 随消息到达）
                    _session = BattleSession.CreateClientSim(_player, _flow, logicGo.transform,
                        new MirrorBattleTransport(false, launchConfig.MatchId), launchConfig);
                }
                else
                {
                    _session = BattleSession.CreateHosted(map, _player, _flow, logicGo.transform, launchConfig);
                }
            }
            else
            {
                _session = BattleSession.CreateLocal(map, _player, _flow, logicGo.transform, battleSeed,
                    launchConfig?.Players); // 调试直开 Players=null（无房间名册——色/队回落旧口径）
            }
            Dictionary<string, BattleCell> spawnCells = null;
            if (_session.IsHostSide)
            {
                spawnCells = ResolveSpawnCells(mapConfig, playerSetups);
                yield return AssembleHostRoutine(launchConfig, playerSetups, spawnCells);
            }
            if (!CanContinueBattleStartup(launchConfig)
                || !BindHud(GameObject.Find("BattleCamera")?.GetComponent<BattleCameraController>()))
                yield break;

            if (_isLanClient)
            {
                EventBusHub.Instance.Send(new ClientBattleReadyEvent
                {
                    MatchId = launchConfig.MatchId,
                    RulesVersion = BattleStartMessage.CurrentRulesVersion,
                    RulesFingerprint = launchConfig.RulesFingerprint,
                });
                float deadline = Time.realtimeSinceStartup + 60f;
                while (!isClosing && _session.Phase == BattlePhase.Idle && _session.StartupError == null
                       && Mirror.NetworkClient.isConnected && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (isClosing) yield break;
                if (!Mirror.NetworkClient.isConnected)
                {
                    CloseDisconnectedBattle();
                    yield break;
                }
                if (_session.Phase == BattlePhase.Idle)
                {
                    AbortBattleStartup(_session.StartupError ?? "等待房主开战超时");
                    yield break;
                }
            }
            else
            {
                if (_networkBattle && !_roomManager.TryCompleteBattleExchange(launchConfig.MatchId))
                {
                    AbortBattleStartup(BattleExchangeFailure(launchConfig.MatchId, "远端在开局装配期间掉线"));
                    yield break;
                }
                // HUD 与联机开局门都通过后再建录制，避免一次装配失败覆盖“最新录制”的入口。
                if (BattleRecorder.Enabled && launchConfig?.IsSandbox != true)
                {
                    BattleRecorder.CaptureSetup(battleSeed, launchConfig?.MapConfigName ?? BattleLaunchConfig.DefaultMapName,
                        _session.Sim.Map, (int)_session.Sim.FogMode, playerSetups, spawnCells,
                        _session.Sim.TakeSnapshot(0).resources, _session.IsNetworked);
                }
                _session.StartBattle();
            }

            StartBattleMusic(mapConfig);
            SceneFadeOverlay.Reveal(0.2f);
        }

        private IEnumerator AssembleHostRoutine(BattleLaunchConfig launchConfig, List<BattlePlayerSetup> playerSetups,
            Dictionary<string, BattleCell> spawnCells)
        {
            // 迷雾账本模式注入（「AI 也受雾限」）：Host 侧 AI 探索集与表现层同模式
            //（房间对战=Skirmish/任务=Mission/调试直开=None=AI 不受限）；客户端随开局消息注入
            _session.Sim.FogMode = launchConfig?.FogMode ?? BattleFogMode.None;

            // 名册注册：房间队伍=局内阵营（同队友军/异队敌对，引擎原生语义； ——
            // 旧「按索引硬派 A/B」）
            foreach (var setup in playerSetups)
            {
                if (!_networkBattle) setup.ResolveRules();
                setup.RegisterIn(_session.Sim);
            }

            yield return null; // ── 分帧：会话就绪/立牌是重活起点 ──
            if (!CanContinueBattleStartup(launchConfig)) yield break;

            // 协议核心（Unit 化——第一个建筑，也是玩家基地）：每玩家一枚立于
            // 出生区中心格=胜负判据锚点（docs/02 §2：核心摧毁=战败）；SpawnDebugUnit=UnitFactory
            // 真实链，注册期 BattleSimState 登记核心、快照/客户端立牌自动成立；分帧立牌。
            // 开局仅立协议核心（测试军 ：正式出战走手牌部署 ）
            foreach (var setup in playerSetups)
            {
                if (_session.SpawnDebugUnit(UnitName.ProtocolCore, setup.PlayerId,
                    setup.Team, spawnCells[setup.PlayerId]) == null)
                {
                    AbortBattleStartup("协议核心未能生成");
                    yield break;
                }
                yield return null;
                if (!CanContinueBattleStartup(launchConfig)) yield break;
            }

            // 试招沙盒（时轮编辑器「开一把试招」）：A=编辑单位（层级覆盖 5★ 魔神档全手操）、
            // B=木桩空座（零行动天然等效 Pass，站桩挨打）
            if (launchConfig != null && launchConfig.IsSandbox)
            {
                _session.Sim.SandboxAutoPassPlayerId = playerSetups[1].PlayerId; // 空座沙盒标记（即时制无选择提交，零行动天然等效 Pass；现役消费=BattleSession 玩家计数扣减）
                var allyCenter = spawnCells[playerSetups[0].PlayerId];
                // 试探单位：出生中心东 1 格（中心格已让位协议核心）；木桩同行再东 5 格=十字射程内同屏
                _session.SpawnSandboxUnit(launchConfig.SandboxAllyUnit, playerSetups[0].PlayerId, TeamType.A,
                    allyCenter + new BattleCell(1, 0));
                yield return null;
                if (isClosing) yield break;
                _session.SpawnDebugUnit(launchConfig.SandboxDummyUnit, playerSetups[1].PlayerId, TeamType.B,
                    allyCenter + new BattleCell(6, 0));
            }

            if (_networkBattle)
            {
                float deadline = Time.realtimeSinceStartup + 25f;
                while (!_roomManager.IsBattleExchangeReady(launchConfig.MatchId, out bool failed))
                {
                    if (failed || Time.realtimeSinceStartup >= deadline)
                    {
                        AbortBattleStartup(BattleExchangeFailure(launchConfig.MatchId,
                            failed ? "开局期间有玩家掉线" : "等待玩家上报卡组和就绪超时"));
                        yield break;
                    }
                    yield return null;
                    if (isClosing) yield break;
                }
            }

            foreach (var setup in playerSetups)
            {
                bool remoteHuman = _networkBattle && !setup.IsAI && setup.PlayerId != PlayerID.Host;
                foreach (var entry in BuildDeckForPlayer(setup, remoteHuman))
                {
                    // 牌库装配以「牌」为单位：货币卡也作为真实卡入库（资源池仍由下方初始值单独发放）。
                    _session.Sim.GainDeckCard(setup.PlayerId, entry.AsCardId(), entry.count, source: entry.Source);
                }
                _session.Sim.ApplyMoraDelta(setup.PlayerId, BattleMetrics.InitialMora);
                _session.Sim.ApplyStaminaDelta(setup.PlayerId, BattleMetrics.InitialStamina);
            }
            _session.Sim.DealEmptyHands();

            // AI 玩家配额脑（评分制→D 操控分层收窄：号令/操魔神/空过，docs/32 §6；
            // 眷属/伙伴自主脑在 Host 秒拍流程内联运行（FamiliarBrain/CompanionBrain），非挂件）。
            // 难度已从开局名册注册至本局模拟，脑只需装配人格；
            // 人格按名换资产（缺资产=脑内回落默认 Persona_经济家，见 PlayerQuotaBrain.Persona）
            foreach (var setup in playerSetups)
            {
                if (!setup.IsAI) continue;

                var brainGo = new GameObject($"AIBrain_{setup.PlayerId}");
                brainGo.transform.SetParent(transform, false);
                var brain = brainGo.AddComponent<PlayerQuotaBrain>();
                if (!string.IsNullOrEmpty(setup.AIPersona))
                    brain.人格原型 = Resources.Load<PersonaPack>($"Configs/AI/Persona_{setup.AIPersona}");
                brain.Bind(_session, setup.PlayerId);
                GICLog.Info($"[BattleScreen] AI 玩家就位：{setup.PlayerId}（{setup.DisplayName}，" +
                    $"难度={setup.AIDifficulty} 人格={setup.AIPersona}）");
            }
        }

        /// <summary>
        /// HUD 装配单出口（两形态共用）：prefab 兜底实例化 + 相机守卫（复审②）+ Bind
        /// </summary>
        private bool BindHud(BattleCameraController cameraCtrl)
        {
            if (_hud == null)
            {
                var hudPrefab = Resources.Load<GameObject>("Prefabs/Battle/BattleHud");
                if (hudPrefab == null)
                {
                    AbortBattleStartup("战斗 HUD 资源未找到");
                    return false;
                }
                var hudGo = Instantiate(hudPrefab, transform, false);
                hudGo.name = "BattleHud";
                _hud = hudGo.GetComponent<BattleHud>();
            }
            // 复审②：相机守卫补全——原 null 时静默传 HUD.Bind，板面点击/拖动跟随全链静默死
            if (cameraCtrl == null || _hud == null)
            {
                AbortBattleStartup("战斗场景缺少相机或 HUD 组件");
                return false;
            }
            _hud.Bind(_session, _board, cameraCtrl, ShowExitDialog);
            // N0 浏览暂停：战斗内「设置/退出」确认弹窗由本屏持有（每次 Show 新实例、
            // 关闭即自毁），开态经回调供 HUD 聚合——关闭路径多（确认/取消/ESC/点外）由 IsOpen 统一判定
            _hud.RegisterExternalBrowseSource(() => _exitDialog != null && _exitDialog.IsOpen);
            return true;
        }

        // ==================== 出生区分配 ====================

        /// <summary>
        /// 名册→出生区中心格解析：指定出生点（Zone1..N）按区落位；Random 自动分配「离已占区最远」
        /// 的空区（对角开局惯例）。同区冲突由房间开局门校验拦截。地图无出生区时
        /// 回落对角双角（调试直开兜底）。
        /// </summary>
        private static Dictionary<string, BattleCell> ResolveSpawnCells(BattleMapConfig config,
            List<BattlePlayerSetup> playerSetups)
        {
            var result = new Dictionary<string, BattleCell>();
            int zoneCount = config.spawnZones != null ? config.spawnZones.Count : 0;

            if (zoneCount == 0)
            {
                // 无出生区地图（不应出现——开局门容量校验拦）：对角双角按序兜底
                for (int i = 0; i < playerSetups.Count; i++)
                    result[playerSetups[i].PlayerId] = i % 2 == 0 ? new BattleCell(2, 2) : new BattleCell(12, 12);
                return result;
            }

            // 先收全部指定占位（Random 不占）；再逐名册序为 Random 分配「离已占区最远」的空区
            // （RTS 惯例对角开局：两人=对角、四人=四角；同距取小序号）
            var used = new HashSet<int>();
            var usedCells = new List<BattleCell>();
            foreach (var s in playerSetups)
            {
                int z = (int)s.SpawnPosition;
                if (z > 0 && z <= zoneCount)
                {
                    used.Add(z);
                    usedCells.Add(config.spawnZones[z - 1].center);
                }
            }
            foreach (var setup in playerSetups)
            {
                int zone = (int)setup.SpawnPosition;
                if (zone <= 0 || zone > zoneCount)
                {
                    zone = PickFarthestFreeZone(config, used, usedCells);
                    used.Add(zone);
                    usedCells.Add(config.spawnZones[zone - 1].center);
                }
                result[setup.PlayerId] = config.spawnZones[zone - 1].center;
            }
            return result;
        }

        /// <summary>「离已占出生区最远」的空区（切比雪夫距离取最小值最大化；无参照=1 号区；
        /// 全占回落 1——容量门应拦此态）</summary>
        private static int PickFarthestFreeZone(BattleMapConfig config, HashSet<int> used, List<BattleCell> usedCells)
        {
            int zoneCount = config.spawnZones.Count;
            int best = 1; int bestDist = -1;
            for (int z = 1; z <= zoneCount; z++)
            {
                if (used.Contains(z)) continue;
                if (usedCells.Count == 0) return z; // 空场=首空区（1 号）
                int minDist = int.MaxValue;
                foreach (var c in usedCells)
                {
                    int d = Mathf.Max(Mathf.Abs(config.spawnZones[z - 1].center.x - c.x),
                                      Mathf.Abs(config.spawnZones[z - 1].center.y - c.y));
                    if (d < minDist) minDist = d;
                }
                if (minDist > bestDist) { bestDist = minDist; best = z; }
            }
            if (bestDist < 0) return 1; // 全占兜底
            return best;
        }

        // ==================== 卡组来源 ====================

        /// <summary>AI 使用默认卡组，远端使用本局已上报的有序卡组。</summary>
        private IReadOnlyList<HandCard> BuildDeckForPlayer(BattlePlayerSetup setup, bool remoteHuman)
        {
            if (setup.IsAI) return BattleDeckBuilder.BuildAIDefaultDeck();
            return remoteHuman ? BattleDeckBuilder.SanitizeUploadedDeck(_roomManager.GetUploadedDeck(setup.PlayerId))
                : BattleDeckBuilder.BuildCurrentDeck(_saveManager, _cardManager);
        }

        // ==================== 战斗地图音乐（环境曲 ↔ 战斗曲，激斗值驱动） ====================

        // 探索曲轮换间隔取大厅位置曲同款节奏（PositionManager.MUSIC_INTERVAL=10s；战斗侧独立常量，
        // 不与大厅耦合）
        private const float BattleMusicIntervalSeconds = 10f;

        // 音乐系统生死标志：轮换链的 onComplete 闭包与协程都跑在 AudioManager 上，退出战斗后须防续播
        private bool _battleMusicActive;
        private Action<BattlePhase, int> _onPhaseChangedForMusic;

        // 当前在播/待播探索曲的选池时段（跨界判定用：与 BattleTimePeriod 不符且在播→立即淡切）。
        // 间隔冷却中不插手——下一次选曲自然换池（≤10s）
        private TimePeriod? _currentExploreTrackPeriod;

        // 是否已切到当前地图的战斗曲（激斗值达到阈值进入，脱战宽限超时或退出时回落探索曲）
        private bool _inBattleMusic;
        private BattleMapConfig _battleMapConfig;
        private BattleCombatHeat _combatHeat;
        private bool _battleMusicUnavailableWarned;

        private void RequestBattleMusicData(BattleMapConfig mapConfig)
        {
            var positionData = mapConfig != null ? _positionManager?.GetPositionData(mapConfig.position) : null;
            positionData?.dayAudios?.RequestLoadAudioData();
            positionData?.nightAudios?.RequestLoadAudioData();
            mapConfig?.battleAudios?.RequestLoadAudioData();
        }

        /// <summary>
        /// 启动战场音乐系统：平时按 BattleMapConfig.position → PositionConfig 昼夜曲池播环境曲
        /// （MusicType.Relaxed，选池用战斗独立时钟 RTSFlowController.BattleTimePeriod）；
        /// 激斗值达到阈值后过渡到当前地图的战斗曲（BattleMapConfig.battleAudios，MusicType.Battle）。
        /// 另订阅相位变化事件做自愈重试：链因池空静默死亡时，新秒拍相位事件且真静默则重新起链。
        /// 曲池为空仅警告不阻断。
        /// </summary>
        private void StartBattleMusic(BattleMapConfig mapConfig)
        {
            _battleMusicActive = true;
            _battleMapConfig = mapConfig;
            _inBattleMusic = false;
            _battleMusicUnavailableWarned = false;
            var localTeam = _session != null ? _session.GetTeamOf(_session.LocalPlayerId) : TeamType.A;
            _combatHeat = new BattleCombatHeat((int)localTeam, ProbeCombatHeatUnit);
            if (_player != null)
            {
                _player.DamageResolved += OnDamageResolved;
                _player.UnitFell += OnUnitFell;
            }
            if (_flow != null)
            {
                _onPhaseChangedForMusic = (phase, _) =>
                {
                    if (!_battleMusicActive || phase != BattlePhase.Selecting) return;
                    var audio = AudioManager.Instance;
                    if (audio == null) return;

                    if (_inBattleMusic)
                    {
                        // 战斗曲不随时段切换；链意外静默时重起战斗曲
                        if (!audio.IsMusicPlaying() && audio.GetCurrentMusicClip() == null) TryPlayBattleTrack();
                        return;
                    }

                    // 探索曲时段跨界立即淡切：独立时钟每秒 +1 分钟（RTSFlowController 战斗时钟），
                    // 跨界瞬间=秒拍相位事件——在播曲目若还是旧时段选的，淡出换新池曲（冷却中未在播则留给
                    // 下一次选曲自然换池）
                    var battlePeriod = _flow.BattleTimePeriod;
                    if (audio.IsMusicPlaying() && _currentExploreTrackPeriod.HasValue
                        && _currentExploreTrackPeriod.Value != battlePeriod)
                    {
                        GICLog.Info($"[BattleScreen] 战斗时段跨界: {_currentExploreTrackPeriod} → {battlePeriod}，淡切探索曲");
                        PlayNextExploreTrack(periodSwitch: true);
                        return;
                    }
                    // 真静默才重试：在播/间隔冷却中（clip 仍挂 source）链是活的，不插手
                    if (audio.IsMusicPlaying() || audio.GetCurrentMusicClip() != null) return;
                    PlayNextExploreTrack();
                };
                _flow.OnPhaseChanged += _onPhaseChangedForMusic;
            }
            PlayNextExploreTrack();
        }

        /// <summary>激斗值探针：读取单位队伍/存活态与贡献（协议核心 10，3~5★ 3，1~2★ 1）。</summary>
        private bool ProbeCombatHeatUnit(string unitId, out int heat, out int team, out bool alive)
        {
            heat = 0;
            team = 0;
            alive = false;
            if (_player == null
                || !_player.TryGetUnitCombatHeatProfile(unitId, out heat, out var ownerTeam, out alive))
                return false;
            team = (int)ownerTeam;
            return true;
        }

        /// <summary>伤害命令事件：把施伤/受击单位送入激斗值追踪（只计己方与交战方，同队/第三方由追踪器过滤）。</summary>
        private void OnDamageResolved(string attackerUnitId, string targetUnitId)
        {
            if (!_battleMusicActive || _combatHeat == null) return;
            _combatHeat.NotifyDamage(attackerUnitId, targetUnitId, Time.unscaledTime);
        }

        /// <summary>倒下命令事件：3 星及以上角色倒下 → 激斗值 +10 持续 5 秒（己方/交战方才生效）。</summary>
        private void OnUnitFell(string unitId)
        {
            if (!_battleMusicActive || _combatHeat == null || _player == null) return;
            if (!_player.TryGetUnitFallHeatInfo(unitId, out bool isHighStarCharacter, out var team)) return;
            _combatHeat.NotifyCharacterFell(unitId, (int)team, isHighStarCharacter, Time.unscaledTime);
        }

        /// <summary>每帧推进激斗值并处理环境曲 ↔ 战斗曲的状态切换。</summary>
        private void UpdateCombatMusic()
        {
            if (!_battleMusicActive || _combatHeat == null) return;
            _combatHeat.Update(Time.unscaledTime);
            bool wantBattle = _combatHeat.InBattleMusic;
            if (wantBattle)
            {
                if (_inBattleMusic)
                {
                    // 已在战斗音乐态：监测曲终前淡切下一首（战斗曲互切平滑过渡）
                    FadeToNextBattleTrackNearEnd();
                    return;
                }
                if (_battleMusicUnavailableWarned) return;
                var audio = AudioManager.Instance;
                if (audio != null && TryPlayBattleTrack(audio.PeriodSwitchFadeOutSeconds))
                {
                    _inBattleMusic = true;
                    return;
                }
                _battleMusicUnavailableWarned = true;
                GICLog.Warn($"[BattleScreen] 战斗地图 {_battleMapConfig?.mapName} 未配置战斗音乐（battleAudios），保持环境曲");
            }
            else if (_inBattleMusic)
            {
                _inBattleMusic = false;
                ResumeExploreMusic();
            }
        }

        /// <summary>
        /// 战斗曲曲终前平滑过渡：当前曲剩余时长 ≤ 淡出时长时，提前发起 SwitchMusicWithFade
        /// 淡出当前曲并淡入池中下一首（避免曲终硬切/静默断点）。
        /// 仅曲池 ≥2 首且未在淡变中时触发；单曲池无曲可换，由曲终 onComplete 续播兜底。
        /// </summary>
        private void FadeToNextBattleTrackNearEnd()
        {
            var audio = AudioManager.Instance;
            if (audio == null || audio.IsMusicFading) return;
            var pool = _battleMapConfig?.battleAudios;
            if (pool == null || pool.Count <= 1) return;
            float fadeOut = audio.PeriodSwitchFadeOutSeconds;
            if (fadeOut <= 0f) return;
            float remaining = audio.GetMusicRemainingSeconds();
            if (remaining < 0f || remaining > fadeOut) return;
            TryPlayBattleTrack(fadeOut);
        }

        /// <summary>
        /// 播放/接续战斗曲：从当前地图的 battleAudios 池随机取下一首（池内不连续重复）。
        /// fadeOutTime≥0=淡出当前曲后淡入新曲（进入战斗态/曲终前平滑过渡/曲终兜底续播）；
        /// &lt;0=直接起播（曲链此前静默时的自愈重起）。
        /// </summary>
        private bool TryPlayBattleTrack(float fadeOutTime = -1f)
        {
            var audio = AudioManager.Instance;
            if (audio == null || _battleMapConfig == null) return false;
            var clip = _battleMapConfig.battleAudios?.GetRandomClip();
            if (clip == null) return false;

            var onComplete = new Action(() =>
            {
                if (!_battleMusicActive || !_inBattleMusic) return;
                // 曲终兜底续播（正常已由曲终前淡切接管；帧卡顿错过淡切窗口时至少带淡入起播）
                var current = AudioManager.Instance;
                TryPlayBattleTrack(current != null ? current.PeriodSwitchFadeOutSeconds : 0f);
            });

            if (fadeOutTime >= 0f)
            {
                audio.SwitchMusicWithFade(
                    new AudioManager.MusicTrack(clip, MusicType.Battle,
                        intervalAfter: 0f, loop: false,
                        fadeInTime: audio.PeriodSwitchFadeInSeconds,
                        onComplete: onComplete),
                    fadeOutTime);
            }
            else
            {
                audio.PlayMusicWithInterval(
                    clip, MusicType.Battle,
                    intervalAfter: 0f,
                    loop: false,
                    fadeInTime: audio.PeriodSwitchFadeInSeconds,
                    onComplete: onComplete);
            }
            return true;
        }

        /// <summary>
        /// 播放下一首探索（环境）曲：按 BattleMapConfig.position → PositionConfig 昼夜曲池取曲，
        /// 选池用**战斗独立时钟时段**（RTSFlowController.BattleTimePeriod，全局 TimeUtility 仅
        /// 未就绪兜底）。链式 PlayMusicWithInterval：播完 → 间隔 10s → 按当前战斗时段重选池 →
        /// 随机下一首（时段随战斗独立时钟推进自然切换，不打断在播曲目）。
        /// </summary>
        /// <param name="periodSwitch">true=昼夜跨界立即淡切（旧曲淡出→新池曲淡入）；
        /// 默认 false=常规选曲（硬切起播，链式轮换语义不变）</param>
        private void PlayNextExploreTrack(bool periodSwitch = false)
        {
            var mapConfig = _battleMapConfig;
            if (mapConfig == null) return;
            var positionData = _positionManager?.GetPositionData(mapConfig.position);
            if (positionData == null)
            {
                GICLog.Warn($"[BattleScreen] 战斗地图 {mapConfig.mapName} 绑定位置 {mapConfig.position} 未配置 PositionData，战斗无音乐");
                return;
            }

            var period = _flow != null ? _flow.BattleTimePeriod : TimeUtility.GetCurrentTimePeriod();
            var clip = (period == TimePeriod.Daytime ? positionData.dayAudios : positionData.nightAudios)
                ?.GetRandomClip();
            if (clip == null)
            {
                GICLog.Warn($"[BattleScreen] 战斗地图 {mapConfig.mapName} 绑定位置 {mapConfig.position} 无 {period} 时段音乐，等待下一秒拍自愈重试");
                return;
            }

            _currentExploreTrackPeriod = period;
            var onComplete = new Action(() =>
            {
                if (!_battleMusicActive || _inBattleMusic) return; // 退出已停链/已进战斗曲：不续播探索曲
                PlayNextExploreTrack();
            });

            var audio = AudioManager.Instance;
            if (audio == null) return;
            if (periodSwitch)
            {
                audio.SwitchMusicWithFade(
                    new AudioManager.MusicTrack(clip, MusicType.Relaxed,
                        intervalAfter: BattleMusicIntervalSeconds, loop: false,
                        fadeInTime: audio.PeriodSwitchFadeInSeconds,
                        onComplete: onComplete),
                    audio.PeriodSwitchFadeOutSeconds);
            }
            else
            {
                audio.PlayMusicWithInterval(
                    clip, MusicType.Relaxed,
                    intervalAfter: BattleMusicIntervalSeconds,
                    loop: false,
                    onComplete: onComplete);
            }
        }

        /// <summary>
        /// 脱战宽限期满：从战斗曲淡切回当前位置/时段的探索曲，并接续探索轮换链。
        /// 战斗曲(Battle) → 探索曲(Relaxed) 是降级切换，显式 ignorePriority 走同一淡出→起播流程。
        /// </summary>
        private void ResumeExploreMusic()
        {
            var audio = AudioManager.Instance;
            if (audio == null) return;
            var mapConfig = _battleMapConfig;
            var positionData = mapConfig != null ? _positionManager?.GetPositionData(mapConfig.position) : null;
            var period = _flow != null ? _flow.BattleTimePeriod : TimeUtility.GetCurrentTimePeriod();
            var clip = (period == TimePeriod.Daytime ? positionData?.dayAudios : positionData?.nightAudios)
                ?.GetRandomClip();
            if (clip == null)
            {
                audio.StopMusic(audio.PeriodSwitchFadeOutSeconds);
                return;
            }

            _currentExploreTrackPeriod = period;
            var onComplete = new Action(() =>
            {
                if (!_battleMusicActive || _inBattleMusic) return;
                PlayNextExploreTrack();
            });
            audio.SwitchMusicWithFade(
                new AudioManager.MusicTrack(clip, MusicType.Relaxed,
                    intervalAfter: BattleMusicIntervalSeconds, loop: false,
                    fadeInTime: audio.PeriodSwitchFadeInSeconds,
                    onComplete: onComplete),
                audio.PeriodSwitchFadeOutSeconds,
                ignorePriority: true);
        }

        /// <summary>
        /// 停止音乐系统（退出战斗全路径 + OnDestroy 兜底）。
        /// 硬切不淡出：战斗退出无加载页遮盖；且 FadeOutMusicCoroutine 不可重入——若淡出中途
        /// 新曲起播（回大厅复活链 fadeIn=0），残留淡出协程会在结束时 Stop+清 clip 误杀新曲。
        /// 回大厅后位置曲由 PositionManager 的 MainHall 激活钩子复活。
        /// </summary>
        private void StopBattleMusic()
        {
            _battleMusicActive = false;
            _inBattleMusic = false;
            _currentExploreTrackPeriod = null;
            _battleMapConfig = null;
            _battleMusicUnavailableWarned = false;
            _combatHeat?.Reset();
            _combatHeat = null;
            if (_player != null)
            {
                _player.DamageResolved -= OnDamageResolved;
                _player.UnitFell -= OnUnitFell;
            }
            if (_flow != null && _onPhaseChangedForMusic != null)
            {
                _flow.OnPhaseChanged -= _onPhaseChangedForMusic;
                _onPhaseChangedForMusic = null;
            }
            if (AudioManager.Instance == null) return; // 拆除期 AudioManager 可能已亡（docs/14 §29）
            AudioManager.Instance.StopMusic();
        }

        protected override void OnDestroy()
        {
            if (_battleMusicActive) StopBattleMusic();
            DisposeBattleSession();
            base.OnDestroy();
        }

        private void DisposeBattleSession()
        {
            _session?.Dispose();
            if (_session?.IsHostSide == true) BattleRecorder.EndSession();
        }

        /// <summary>
        /// 从玩家存档当前卡组构建初始手牌获得清单（逻辑抽入 BattleDeckBuilder
        /// 单源——CoopScreen 的 LAN 客户端卡组上报同链；本方法保留为 host 侧便捷入口）
        /// </summary>

        /// <summary>
        /// 关闭快捷键先取消键盘技能瞄准；右键落在手牌卡上=快速炼金；否则进入退出确认。
        /// 弹窗挂 IClosable 位于栈顶：弹窗期间再按 ESC/右键 = 取消弹窗。
        /// </summary>
        public override void Close()
        {
            if (_hud != null && _hud.CancelKeyboardSkillPress()) return;
            if (_hud != null && _hud.TryQuickAlchemyFromRightClick()) return;
            ShowExitDialog();
        }

        private void ShowExitDialog()
        {
            if (isClosing) return;
            if (_exitDialog != null && _exitDialog.IsOpen) return; // 已在确认中（防御）
            _exitDialog = BattleExitConfirmDialog.Show(transform, DoClose); // 文案=弹窗内部本地化键（转正）
        }

        private bool CanContinueBattleStartup(BattleLaunchConfig config)
        {
            if (isClosing) return false;
            if (!_networkBattle) return true;
            if (_isLanClient)
            {
                if (Mirror.NetworkClient.isConnected) return true;
                CloseDisconnectedBattle();
            }
            else
            {
                if (_roomManager?.CanContinueBattleExchange(config.MatchId) == true) return true;
                AbortBattleStartup(BattleExchangeFailure(config.MatchId, "开局期间房间已关闭或有玩家掉线"));
            }
            return false;
        }

        private string BattleExchangeFailure(string matchId, string fallback)
            => _roomManager?.HasBattleRulesMismatch(matchId) == true ? BattleStartMessage.RulesMismatchMessage : fallback;

        private void AbortBattleStartup(string reason)
        {
            GICLog.Error($"[BattleScreen] 开局中止：{reason}");
            DoClose();
            PopupManager.Instance?.ShowToast(reason);
        }

        private void CloseDisconnectedBattle()
        {
            GICLog.Warn("[BattleScreen] 与房主失联，退回大厅");
            DoClose();
            PopupManager.Instance?.ShowToast(new LocalizedString(TableName.PopupText.ToString(), "Coop_HostDisconnected"));
        }

        /// <summary>独立根场景无返回历史，统一收尾后直接回大厅。</summary>
        private void DoClose()
        {
            if (isClosing) return;
            isClosing = true;
            InputLocks.Push(this, InputLockReason.Closing);
            SceneFadeOverlay.Reveal(0.2f); // 地图配置失败直退路径：揭幕加载页（正常退出无黑场=no-op）
            StopBattleMusic(); // 轮换链停播（回大厅后位置曲由 MainHall 激活钩子复活）
            DisposeBattleSession();
            if (_networkBattle && Mirror.NetworkManager.singleton is MyNetworkManager network)
                network.LeaveBattleRoom();
            StartCoroutine(CloseToMainHall());
        }

        private IEnumerator CloseToMainHall()
        {
            PopMusicSafe();
            yield return null;
            while (InputLocks.HasLock(InputLockReason.SceneTransition)) yield return null;
            InputLocks.Pop(this, InputLockReason.Closing);
            // 战斗为根场景，无 GoBack 历史 → 直接回大厅
            SceneType.MainHall.Load();
        }
    }
}
