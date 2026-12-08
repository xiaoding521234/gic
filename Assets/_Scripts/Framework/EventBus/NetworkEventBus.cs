using System.Collections.Generic;
using Mirror;
using GIC.Data;
namespace GIC.Framework
{


    public class NetworkEventBus : NetworkBehaviour
    {
        // 懒注入（与 GameScene 的 Awake 顺序无保证，首次使用时注入）
        [Autowired] private PlayerManager _playerManager;

        internal enum SendRoute { Unavailable, Server, Client }

        private bool _serverStarted;
        private bool _clientStarted;

        private SendRoute CurrentSendRoute => ResolveSendRoute(isActiveAndEnabled, NetworkServer.active,
            _serverStarted, _clientStarted, NetworkClient.isConnected, NetworkClient.ready);

        // 连接成功不等于场景总线可用。关闭或未生成时不得访问 NetworkBehaviour.isServer（依赖 netIdentity）。
        internal static SendRoute ResolveSendRoute(bool enabled, bool serverActive, bool serverStarted,
            bool clientStarted, bool clientConnected, bool clientReady)
        {
            if (!enabled) return SendRoute.Unavailable;
            if (serverActive) return serverStarted ? SendRoute.Server : SendRoute.Unavailable;
            return clientStarted && clientConnected && clientReady ? SendRoute.Client : SendRoute.Unavailable;
        }

        // 客户端校验消息的发送者为 Host。开房首包也不能依赖尚未更新的本地玩家 ID。
        internal static string ResolveSelfConnectionId(bool server, string assignedId)
            => server ? PlayerID.Host : string.IsNullOrEmpty(assignedId) ? PlayerID.Offline : assignedId;

        private void Awake()
        {
            NetworkEventRegistry.Initialize();
        }

        public override void OnStartServer()
        {
            NetworkServer.ReplaceHandler<NetworkEventMessage>(OnServerReceive);
            _serverStarted = true;
        }

        public override void OnStopServer()
        {
            _serverStarted = false;
        }

        public override void OnStartClient()
        {
            // 接收由 MyNetworkManager 提前注册；生成完成后才开放发送，并上报昵称与资料。
            _clientStarted = true;
            if (Mirror.NetworkManager.singleton is MyNetworkManager mnm)
                mnm.OnNetworkSceneObjectsReady();
        }

        public override void OnStopClient()
        {
            _clientStarted = false;
        }

        /// <summary>
        /// 服务器收到客户端消息，根据 EventType 路由
        /// </summary>
        private void OnServerReceive(NetworkConnection conn, NetworkEventMessage msg)
        {
            if (CurrentSendRoute != SendRoute.Server) return;
            var eventData = NetworkEventRegistry.Unpack(msg);
            if (!IsClientRequest(eventData)) return;

            // 用 connectionId 修正发送者
            if (conn is NetworkConnectionToClient clientConn)
                eventData.SourcePlayerID = clientConn.connectionId.ToString();
            else
                eventData.SourcePlayerID = PlayerID.Unknown;

            // 路由与发送者均由服务器决定；忽略 JSON 中可伪造的 Type/Immediate/TargetID。
            eventData.Type = EventType.OnlyHost;
            eventData.Immediate = true;
            EventBusHub.Instance?.ReceiveNetworkEvent(eventData);
        }

        internal static bool IsClientRequest(BaseEvent e)
            => e is SetTeamRequestEvent || e is SetColorRequestEvent || e is SetSpawnRequestEvent
                || e is ToggleReadyRequestEvent || e is KickPlayerRequestEvent || e is SetPlayerNameRequestEvent
                || e is SetPlayerProfileRequestEvent || e is AddAIPlayerRequestEvent || e is SetAIConfigRequestEvent
                || e is SetMapRequestEvent || e is ClientDeckEvent || e is ClientBattleReadyEvent;

        #region Send

        private bool TryPack(BaseEvent eventData, out NetworkEventMessage msg, out SendRoute route,
            bool serverOnly = false, string targetPlayerID = null)
        {
            msg = default;
            route = SendRoute.Unavailable;
            if (eventData == null || !eventData.Active) return false;
            route = CurrentSendRoute;
            if (route == SendRoute.Unavailable || (serverOnly && route != SendRoute.Server))
            {
                GICLog.Warn($"[NetworkEventBus] 未发送 {eventData.GetType().Name}：网络路由未就绪或不可用");
                return false;
            }

            bool server = route == SendRoute.Server;
            if (!server && _playerManager == null)
                Wargame.Instance?.Context?.Inject(this);
            string sender = ResolveSelfConnectionId(server, _playerManager?.SelfPlayerID);
            if (string.IsNullOrEmpty(eventData.SourcePlayerID) || eventData.SourcePlayerID == PlayerID.Unknown)
                eventData.SourcePlayerID = sender == PlayerID.Offline ? PlayerID.Unknown : sender;
            msg = NetworkEventRegistry.Pack(eventData, sender, targetPlayerID);
            return true;
        }

        public void SendToAll(BaseEvent eventData)
        {
            if (!TryPack(eventData, out var msg, out var route)) return;

            if (route == SendRoute.Server)
            {
                var localEvent = NetworkEventRegistry.Unpack(msg);
                if (localEvent != null) EventBusHub.Instance?.ReceiveNetworkEvent(localEvent);
                foreach (var conn in NetworkServer.connections.Values)
                    conn.Send(msg);
            }
            else
            {
                NetworkClient.Send(msg);
            }
        }

        public void SendToHost(BaseEvent eventData)
        {
            if (!TryPack(eventData, out var msg, out var route)) return;

            if (route == SendRoute.Server)
            {
                var localEvent = NetworkEventRegistry.Unpack(msg);
                if (localEvent != null) EventBusHub.Instance?.ReceiveNetworkEvent(localEvent);
            }
            else
            {
                NetworkClient.Send(msg);
            }
        }

        public void SendToPlayer(string targetPlayerID, BaseEvent eventData)
        {
            if (string.IsNullOrEmpty(targetPlayerID)
                || !TryPack(eventData, out var msg, out _, serverOnly: true, targetPlayerID: targetPlayerID)) return;
            foreach (var conn in NetworkServer.connections.Values)
                if (conn.connectionId.ToString() == targetPlayerID)
                { conn.Send(msg); return; }
        }

        public void SendToPlayers(List<string> targetPlayerIDs, BaseEvent eventData)
        {
            if (targetPlayerIDs == null || targetPlayerIDs.Count == 0
                || !TryPack(eventData, out var msg, out _, serverOnly: true)) return;
            foreach (var conn in NetworkServer.connections.Values)
                if (targetPlayerIDs.Contains(conn.connectionId.ToString()))
                    conn.Send(msg);
        }

        #endregion
    }
}


