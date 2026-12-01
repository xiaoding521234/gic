// ==================== CoopScreen.RoomFlow.cs（房间状态机 + 建房/离房流程 + 网络回调） ====================
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;
using Mirror;
using GIC.Framework;
using GIC.Battle;
using GIC.Data;
using GIC.Tool;
namespace GIC.UI
{


    public partial class CoopScreen
    {
        internal enum RoomState { DisconnectedClient, Host, ConnectedClient }
        internal RoomState _currentState = RoomState.DisconnectedClient;

        // 建房中标志（防重复点击+锁退出；唯一写点=SetCreatingUI，池化复位在 OnShow）
        private bool _startingHost;

        // 加入中标志（2026-10-13 联机修复批）：中央「正在加入」反馈+失败自动重试——
        // 此前加入点击零反馈且 kcp 握手丢失时静默失败，用户只见「秒退」而无从判断
        internal bool _joining;
        private int _joinRetries;
        private const int MAX_JOIN_RETRIES = 2;
        private string _joinIp;
        private int _joinPort;

        #region connManage

        private void StopCurrentConnection() => _netMgr?.LeaveBattleRoom();

        private void SetRoomState(RoomState newState)
        {
            var oldState = _currentState;

            // 同态重复刷新：切换动画进行中直接吞掉——运行中动画的 applyState 会在正确时序收口本次
            // 刷新（离房路径"网络回调+直调"双触达 ReturnToDiscovery 实证：直刷会中途 SetActive+
            // 复位半途动画=房间页退场被腰斩+列表页整屏闪现再重扫=抖动）；无动画进行时同态照常即时刷新
            if (oldState == newState && _switchRoutine != null) return;

            _currentState = newState;

            // 视图切换（列表↔房间）走过渡动画；同态刷新/关闭中/开局转场中（isClosing）即时刷新
            bool panelSwitch = (oldState == RoomState.DisconnectedClient)
                             != (newState == RoomState.DisconnectedClient);
            if (panelSwitch && !isClosing && isActiveAndEnabled)
            {
                if (_switchRoutine != null) StopCoroutine(_switchRoutine); // 快速连续切换：中断旧过渡重启
                var from = oldState == RoomState.DisconnectedClient ? serverListPanel : roomPanel;
                var to = newState == RoomState.DisconnectedClient ? serverListPanel : roomPanel;
                _switchRoutine = StartCoroutine(SwitchPanelRoutine(from, to, RefreshUI));
            }
            else
            {
                RefreshUI();
            }
        }

        private void RefreshUI()
        {
            bool isDisconnected = _currentState == RoomState.DisconnectedClient;
            bool isHost = _currentState == RoomState.Host;

            serverListPanel.SetActive(isDisconnected);
            roomPanel.SetActive(!isDisconnected);

            // 两面板+返回钮每次状态刷新即归零动画残留（切换动画被连续状态变化打断后停在半途，
            // 重新激活时靠此恢复完成态；切换过渡内在新面板设起始态前执行，顺序无冲突）
            SnapAllPanelsToRest();

            if (startButton) startButton.gameObject.SetActive(isHost);
            if (addAIPlayerButton) addAIPlayerButton.gameObject.SetActive(isHost); // 增AI仅房主（2026-10-11 联机批）
            if (leaveRoomButton && _leaveRoomText != null)
            {
                if (isDisconnected)
                    _leaveRoomText.SetSingleEntry(new LocalizedString("UIText", "Back"));
                else
                    _leaveRoomText.SetSingleEntry(new LocalizedString("UIText", "LeaveRoom"));
            }
            if (createRoomButton) createRoomButton.gameObject.SetActive(isDisconnected);

            // 地图下拉权威化（2026-10-11 联机批）：仅 host 可选图；下拉选中同步权威名
            if (boardDropdown) boardDropdown.interactable = isHost;

            if (_roomTitle != null)
            {
                _roomTitle.SetSingleEntry(isHost
                    ? new LocalizedString("UIText", "MyRoom")
                    : new LocalizedString("UIText", "OpponentRoom"));
            }

            if (!isDisconnected)
            {
                SyncBoardDropdownToAuthority();
                UpdateRoomPanel();
                RefreshRoomVisuals();
            }
        }

        #endregion

        #region 按钮事件

        void OnCreateRoomClick()
        {
            if (_currentState == RoomState.Host || _startingHost || _joining) return;
            StartCoroutine(CreateRoomWithFeedback());
        }

        #region joinFlow

        /// <summary>
        /// 加入流程入口（2026-10-13 联机修复批）：列表页转等待态（隐藏列表+中央「正在加入房间…」+
        /// 禁建房；返回钮保留可点=取消加入）→ JoinRoom。失败（kcp 握手超时/丢失）经
        /// OnClientDisconnected 自动重试 MAX_JOIN_RETRIES 次，仍败回列表+Coop_JoinFailed 提示。
        /// 注意 _joining 在 JoinRoom 同步段之后再置位——JoinRoom 内 StopHost 的清场断连回调
        /// 会同步触发 OnClientDisconnected，提前置位会被误判为加入失败。
        /// </summary>
        internal void StartJoinFlow(string ip, int port)
        {
            if (_startingHost || _joining || isClosing) return;
            if (_currentState != RoomState.DisconnectedClient) return;

            _joinIp = ip;
            _joinPort = port;
            StartCoroutine(JoinRoomWithFeedback());
        }

        private IEnumerator JoinRoomWithFeedback()
        {
            SetJoiningUI(true);
            yield return null; // 先让反馈渲染一帧，再吃连接尖峰

            _joining = true;
            GIC.Framework.LanDebugFileLog.WriteLine($"[JoinFlow] 加入开始 → {_joinIp}:{_joinPort}（第 {_joinRetries + 1} 次尝试）");
            _network.JoinRoom(_joinIp, _joinPort);

            // 超时保险（2026-10-14 LAN 批：TCP 连接僵死/断开事件丢失时「正在加入」会永久卡死——
            // OnClientDisconnected 驱动的重试链只在断开事件到达时才转，事件丢失=无出口）。
            // 正常 TCP 连接 <1s、15s 仍未连接完成=本次尝试判失败走重试/失败路径
            float deadline = Time.unscaledTime + JOIN_TIMEOUT_SECONDS;
            while (_joining && !isClosing)
            {
                if (NetworkClient.isConnected) yield break; // 已连接：后续交给 OnClientConnected 流程
                if (Time.unscaledTime >= deadline)
                {
                    GIC.Framework.LanDebugFileLog.WriteLine($"[JoinFlow] 超时（{JOIN_TIMEOUT_SECONDS}s）未连接：isConnected={NetworkClient.isConnected}——走失败路径");
                    OnClientDisconnected(); // 复用断开失败路径（重试/toast），驱动一致性
                    yield break;
                }
                yield return null;
            }
        }

        private const float JOIN_TIMEOUT_SECONDS = 15f;

        /// <summary>加入等待态 UI（镜像 SetCreatingUI 框架；返回钮保持可点——点击=取消加入，
        /// 最坏等待≈(1+重试次数)×握手超时，不可无出口）。提示键归 _joining 专用 Coop_JoiningRoom，
        /// 勿动 SetCreatingUI 的 _startingHost 语义</summary>
        private void SetJoiningUI(bool joining)
        {
            var scroll = ServerListScrollView;
            if (scroll != null) scroll.SetActive(!joining);
            if (createRoomButton != null) createRoomButton.interactable = !joining;
            if (leaveRoomButton != null) leaveRoomButton.interactable = true; // 加入中可点=取消

            if (emptyRoomHintObj == null || _emptyRoomHint == null) return;
            emptyRoomHintObj.gameObject.SetActive(true);
            _emptyRoomHint.SetSingleEntry(new LocalizedString("UIText",
                joining ? "Coop_JoiningRoom" : "SearchingServers"));
        }

        private void CancelJoin()
        {
            _joining = false;
            CancelInvoke(nameof(RetryJoin));
            // 用 LeaveRoom 全量拆线而非 DisconnectClient：后者只断「已连接」态，
            // 未认证在途的握手（kcp 客户端）会在后台继续——成功后误把已取消的用户拉进房间
            _network.LeaveRoom();
            SetJoiningUI(false);
            RefreshServers();
        }

        private void RetryJoin()
        {
            if (_startingHost || _joining || isClosing) return;
            if (_currentState != RoomState.DisconnectedClient) return;
            StartCoroutine(JoinRoomWithFeedback());
        }

        #endregion

        /// <summary>
        /// 建房流程（带中央反馈）：列表页转等待态（隐藏房间列表+中央显示「正在创建房间…」+锁退出）→
        /// 先让反馈渲染一帧 → 再吃 StartHost 的同步尖峰（端口探测循环）→ 0.5s 轮询等主机就绪 →
        /// 成功即切换动画进房间页；超时复位列表页并弹 Coop_HostStartTimeout。
        /// </summary>
        private IEnumerator CreateRoomWithFeedback()
        {
            SetCreatingUI(true);
            yield return null;

            _network.StartHost();
            _hostStartRetries = 0;
            Invoke(nameof(WaitForHostStart), 0.5f);
        }

        /// <summary>
        /// 建房等待态 UI（2026-09-13 用户拍板：反馈文字上列表页中央、不上按钮；建房中不可退出界面）：
        /// 隐藏房间列表 + 中央文字（EmptyRoomHint）切 CreatingRoom ↔ SearchingServers +
        /// 返回/创建按钮禁点。OnLeaveRoomClick 以 _startingHost 拦截（覆盖 ESC/返回全路径），
        /// 本方法同时是 _startingHost 的唯一写点。
        /// </summary>
        private void SetCreatingUI(bool creating)
        {
            _startingHost = creating;
            var scroll = ServerListScrollView;
            if (scroll != null) scroll.SetActive(!creating);
            if (leaveRoomButton != null) leaveRoomButton.interactable = !creating;
            if (createRoomButton != null) createRoomButton.interactable = !creating;

            if (emptyRoomHintObj == null || _emptyRoomHint == null) return;
            emptyRoomHintObj.gameObject.SetActive(true);
            _emptyRoomHint.SetSingleEntry(new LocalizedString("UIText",
                creating ? "CreatingRoom" : "SearchingServers"));
        }

        /// <summary>房间列表滚动视图（ServerListScroll）：从 serverListContent 向上解析所属 ScrollRect——
        /// CoopScreen 未对其建序列化字段（prefab 结构自明的内部层级，勿为它加 prefab 接线）</summary>
        private GameObject ServerListScrollView
        {
            get
            {
                if (_serverListScroll != null) return _serverListScroll;
                if (serverListContent != null)
                    _serverListScroll = serverListContent.GetComponentInParent<ScrollRect>()?.gameObject;
                return _serverListScroll;
            }
        }
        private GameObject _serverListScroll;

        private int _hostStartRetries;
        private const int MAX_HOST_START_RETRIES = 10;

        void WaitForHostStart()
        {
            if (NetworkServer.active)
            {
                SetCreatingUI(false); // 复位列表页（随后被切换动画送走）
                SetRoomState(RoomState.Host); // → 列表↔房间切换动画
                _network.StartBroadcast();

                // 预热开局加载页：建房等待期吃掉首次实例化+TMP 字体初始化的 ~0.5s 同步开销，
                // 开局转场 Cover 帧不再尖峰（2026-09-13 帧实测拍板"加载不阻塞"）
                SceneFadeOverlay.PreWarm();
            }
            else if (_hostStartRetries < MAX_HOST_START_RETRIES)
            {
                _hostStartRetries++;
                Invoke(nameof(WaitForHostStart), 0.5f);
            }
            else
            {
                SetCreatingUI(false);
                GICLog.Error("[CoopScreen] 主机启动超时，请检查端口是否被占用");
                PopupManager.Instance.ShowToast(new LocalizedString(TableName.PopupText.ToString(), "Coop_HostStartTimeout"));
            }
        }

        void OnStartClick()
        {
            if (_currentState != RoomState.Host || !NetworkServer.active) return;
            if (isClosing) return; // 已在开局转场/关闭中

            if (!ValidateStartConditions()) return; // 未通过：轻提示已弹原因

            var config = BattleLaunchConfig.BuildFromRoster(GetSelectedMapConfigName(), _playerManager.GetAllPlayers());
            var remotePlayers = config.RemotePlayers().ToList();
            config.IsNetworked = remotePlayers.Count != 0;
            config.LocalPlayerId = PlayerID.Host;

            if (config.IsNetworked)
            {
                config.MatchId = System.Guid.NewGuid().ToString("N");
                if (_roomManager?.TryBeginBattleExchange(config.MatchId, remotePlayers) != true)
                {
                    ShowStartBlockedToast("Coop_NotAllReady");
                    return;
                }
                EventBusHub.Instance.SendToPlayers(remotePlayers, new StartBattleEvent
                {
                    MatchId = config.MatchId,
                    RulesVersion = BattleStartMessage.CurrentRulesVersion,
                    MapConfigName = config.MapConfigName,
                    Seed = config.Seed,
                    FogMode = (int)config.FogMode,
                    Players = config.Players,
                });
            }
            StartCoroutine(StartGameTransition(config));
        }

        /// <summary>
        /// 开战广播只供远端消费；房主直接使用冻结的配置转场，不依赖事件回环。
        /// 名册（队伍/颜色/出生点/AI 标记）随配置进局内真实生效（2026-10-11 联机批拍板）。
        /// </summary>
        private void OnStartBattleReceived(StartBattleEvent evt)
        {
            if (isClosing || _currentState != RoomState.ConnectedClient || NetworkServer.active
                || !NetworkClient.isConnected || evt.SourcePlayerID != PlayerID.Host)
                return;
            if (evt.RulesVersion != BattleStartMessage.CurrentRulesVersion)
            {
                OnLeaveRoomClick();
                PopupManager.Instance?.ShowToast(BattleStartMessage.RulesMismatchMessage);
                return;
            }
            if (string.IsNullOrEmpty(evt.MatchId) || evt.Players == null || evt.Players.Count < 2
                || evt.Players.Any(p => p == null || string.IsNullOrEmpty(p.PlayerId) || p.MoraIncomePercent <= 0))
            {
                GICLog.Warn("[CoopScreen] 开局配置不完整；联机请使用同一版本");
                return;
            }

            string localPlayerId = _playerManager.SelfPlayerID;
            if (!evt.Players.Any(p => !p.IsAI && p.PlayerId == localPlayerId))
            {
                GICLog.Warn("[CoopScreen] 开局名册没有本机座位");
                return;
            }

            var config = new BattleLaunchConfig
            {
                MapConfigName = evt.MapConfigName,
                Seed = evt.Seed,
                IsNetworked = true,
                MatchId = evt.MatchId,
                LocalPlayerId = localPlayerId,
                FogMode = (BattleFogMode)evt.FogMode,
                Players = evt.Players,
            };

            // 客户端先回卡组（本机存档当前卡组——与 BattleScreen 手牌构建同源），再转场
            var saveManager = Wargame.Instance?.Context?.Get<GIC.Framework.SaveManager>();
            var cardManager = Wargame.Instance?.Context?.Get<GIC.Framework.CardManager>();
            EventBusHub.Instance.Send(new ClientDeckEvent
            {
                MatchId = config.MatchId,
                RulesVersion = BattleStartMessage.CurrentRulesVersion,
                Entries = BattleDeckBuilder.BuildCurrentDeck(saveManager, cardManager),
                OwnedUnitIds = saveManager?.CurrentSave?.EnumerateOwnedUnitIds().ToList() ?? new List<int>(),
            });

            StartCoroutine(StartGameTransition(config));
        }

        /// <summary>
        /// 开局就绪校验（2026-10-11 联机批重写；B7 LAN 全员就绪门扩展，2026-09-13 用户拍板加轻提示）：
        /// 人数超地图出生区上限 / 出生点冲突（Random 不参与，运行期落位不算冲突） / 颜色冲突 /
        /// **至少两名不同队伍的玩家**（1 人不能开局；队伍下拉仅 A/B，>2 队防御性拦） /
        /// 有真人未准备（AI 恒就绪）——任一未过弹 PopupText 轻提示说明原因。
        /// 校验序=结构性问题（容量→出生点→颜色→队伍）先于状态问题（准备）。
        /// </summary>
        private bool ValidateStartConditions()
        {
            var players = new List<PlayerInfo>(_playerManager.GetAllPlayers());

            var map = GetSelectedMapConfig();
            if (map != null && players.Count > map.spawnZones.Count)
            {
                ShowStartBlockedToast("Coop_PlayerLimitExceeded");
                return false;
            }

            if (players.Where(p => p.SpawnPosition != SpawnPositionType.Random)
                       .GroupBy(p => p.SpawnPosition).Any(g => g.Count() > 1))
            {
                ShowStartBlockedToast("Coop_SpawnConflict");
                return false;
            }

            if (players.GroupBy(p => p.Color).Any(g => g.Count() > 1))
            {
                ShowStartBlockedToast("Coop_ColorConflict");
                return false;
            }

            // 至少两个不在一队的玩家（2026-10-11 用户拍板「1个人的时候不能开局，需要至少两个
            // 不在一队的玩家」——单人开局先加 AI）；>2 队防御拦（队伍下拉仅 A/B，正常不可达）
            var teams = players.Select(p => p.Team).Distinct().ToList();
            if (teams.Count < 2)
            {
                ShowStartBlockedToast("Coop_NeedTwoTeams");
                return false;
            }
            if (teams.Count > 2)
            {
                ShowStartBlockedToast("Coop_TeamLimit");
                return false;
            }

            if (players.Any(p => !p.IsReady))
            {
                ShowStartBlockedToast("Coop_NotAllReady");
                return false;
            }

            return true;
        }

        private void ShowStartBlockedToast(string key)
            => PopupManager.Instance.ShowToast(new LocalizedString(TableName.PopupText.ToString(), key));

        /// <summary>
        /// 开局转场（本机局拆线，联机保留连接）：
        /// 加载页盖住 StopHost 拆除尖峰（0.2s 淡入，按所选地图换势力徽标+随机词条）→
        /// **Additive 根切换**（GameScene.SwitchRootScene：新根 Additive 加载+旧根 UnloadAsync 分帧
        /// 卸载，2026-09-13 用户拍板"Additive 卸载拆分"——激活帧卸载风暴根治，加载页动画全程流畅）→
        /// BattleScreen.Start 装配协程完毕 Reveal 揭幕。
        /// LAN 对局连接贯穿战斗——房间→局内的 Mirror 通道（BattleNetMessage）
        /// 与卡组/就绪交换全靠它；开局失败或战后退出均拆线（房间解散，不做重连续局）。
        /// isClosing 同时拦下 StopHost 断连回调触发的切换动画（转场无需面板动画）。
        /// 锁与标志随根切换清栈入池的 OnDisable PopAll / 下次 RaiseShow 自清；
        /// 本面板在切换成功时禁用；失败时留在原大厅，由本面板收尾。
        /// </summary>
        private IEnumerator StartGameTransition(BattleLaunchConfig config)
        {
            isClosing = true;
            InputLocks.Push(this, InputLockReason.Closing);
            // 开局即淡出当前音乐（2026-09-14 用户拍板）：转场加载页只留进度旋律，位置曲链随停；
            // 回大厅由 PositionManager 的 MainHall 激活钩子复活位置曲。StopMusic 不动音量/状态栈
            // ——本屏 PushMusicVolume 的配对 pop 随根切换 OnDisable 自洽
            AudioManager.Instance.StopMusic(0.5f);
            SceneFadeOverlay.Cover(GetSelectedMapConfig(), 0.2f);
            yield return new WaitForSecondsRealtime(0.2f);

            if (config.IsNetworked && (config.LocalPlayerId == PlayerID.Host
                    ? _roomManager?.CanContinueBattleExchange(config.MatchId) != true
                    : !NetworkClient.isConnected))
            {
                CancelBattleTransition(_roomManager?.HasBattleRulesMismatch(config.MatchId) == true
                    ? BattleStartMessage.RulesMismatchMessage : "开局期间有玩家掉线");
                yield break;
            }

            var scene = GameScene.Instance;
            if (scene == null)
            {
                CancelBattleTransition("无法切换到战斗场景");
                yield break;
            }

            if (!config.IsNetworked)
                StopCurrentConnection();
            // 只写开局配置（不触发加载）；BattleScreen.Start 激活后 Take() 消费
            BattleLaunchConfig.Prepare(config);

            // 主动释放 Closing 防 OnDisable 保险丝走"泄漏锁警告"噪音路径；
            // SwitchRootScene 首行同步压入 SceneTransition 锁（本行同帧执行）→ 无缝接管。
            // 协程宿主必须是 GameScene：SwitchRootScene 中途 PoolAllForRootSwitch 会 SetActive(false)
            // 本面板——挂本面板的协程（含 StartCoroutine 嵌套）会被腰斩，旧根卸载+放锁永不执行
            InputLocks.Pop(this, InputLockReason.Closing);
            yield return scene.StartCoroutine(scene.SwitchRootScene(SceneType.BattleScreen));
            // 成功时本面板已入池；若仍未交付配置，撤销它，避免污染下一次直开。
            if (BattleLaunchConfig.CancelPending(config))
                CancelBattleTransition("无法切换到战斗场景");
        }

        private void CancelBattleTransition(string reason)
        {
            GICLog.Warn($"[CoopScreen] 开局中止：{reason}");
            StopCurrentConnection(); // isClosing 期间压住同步断线回调，由此处一次性退出房间。
            InputLocks.Pop(this, InputLockReason.Closing);
            isClosing = false;
            ReturnToDiscovery();
            Wargame.Instance?.Context?.Get<PositionManager>()?.PlayCurrentPositionMusic();
            SceneFadeOverlay.Reveal(0.2f);
            PopupManager.Instance?.ShowToast(reason);
        }

        void OnLeaveRoomClick()
        {
            if (isClosing) return;
            if (_startingHost) return; // 建房中不可退出界面（2026-09-13 用户拍板；ESC/返回全经此路径）

            switch (_currentState)
            {
                case RoomState.DisconnectedClient:
                    if (_joining) { CancelJoin(); break; } // 加入中返回=取消加入，不关界面
                    CloseScreen(PlayExitAnimation);
                    break;
                case RoomState.Host:
                    _network.LeaveRoom();
                    ReturnToDiscovery();
                    break;
                case RoomState.ConnectedClient:
                    _network.DisconnectClient();
                    ReturnToDiscovery();
                    break;
            }
        }

        #endregion

        #region networkCallback

        void OnClientConnected()
        {
            if (_joining)
            {
                _joining = false;
                _joinRetries = 0;
                CancelInvoke(nameof(RetryJoin));
                SetJoiningUI(false);
            }

            if (!NetworkServer.active)
            {
                SetRoomState(RoomState.ConnectedClient);
                _network.StopDiscovery();
            }
        }

        void OnClientDisconnected()
        {
            if (isClosing) return; // 开局转场负责撤销；手动关面板也无需再播列表动画。

            // 加入期断开（kcp 握手超时/丢失，实测手机端典型为 10s 握手超时静默断开）：
            // 自动重试兜间歇性握手丢失（重启两端后一次成功的先例），仍败回列表+失败提示
            if (_joining)
            {
                _joining = false;
                if (_joinRetries < MAX_JOIN_RETRIES)
                {
                    _joinRetries++;
                    GICLog.Warn($"[CoopScreen] 加入房间失败，1s 后自动重试（第 {_joinRetries}/{MAX_JOIN_RETRIES} 次）");
                    SetJoiningUI(false);
                    Invoke(nameof(RetryJoin), 1f);
                    return;
                }

                GICLog.Error("[CoopScreen] 加入房间失败（重试耗尽），已返回房间列表");
                SetJoiningUI(false);
                RefreshServers();
                PopupManager.Instance.ShowToast(new LocalizedString(
                    GIC.Data.TableName.PopupText.ToString(), "Coop_JoinFailed"));
                return;
            }

            if (_currentState != RoomState.DisconnectedClient)
                ReturnToDiscovery();
        }

        void OnKickedFromRoom()
        {
            _network.LeaveRoom();
            ReturnToDiscovery();
        }

        private void ReturnToDiscovery()
        {
            bool wasAlreadyDisconnected = _currentState == RoomState.DisconnectedClient;
            SetRoomState(RoomState.DisconnectedClient);
            ClearPlayerList();
            // 防止重复调用（StopHost 内部回调与 OnLeaveRoomClick 都会触发）
            if (!wasAlreadyDisconnected)
                Invoke(nameof(InitializeDiscovery), 0.5f);
        }

        #endregion
    }
}
