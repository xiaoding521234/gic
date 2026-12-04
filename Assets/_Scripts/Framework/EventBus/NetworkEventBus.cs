using System;
using System.Collections.Generic;
using Mirror;
using GIC.Data;
namespace GIC.Framework
{


    public class NetworkEventBus : NetworkBehaviour
    {
        // 懒注入（与 GameScene 的 Awake 顺序无保证，首次使用时注入）
        [Autowired] private PlayerManager _playerManager;
        private PlayerManager PlayerManagerRef
        {
            get
            {
                if (_playerManager == null)
                    Wargame.Instance?.Context?.Inject(this);
                return _playerManager;
            }
        }

        public string SelfConnectionId
        {
            get
            {
                var pm = PlayerManagerRef;
                if (pm != null)
                {
                    string id = pm.SelfPlayerID;
                    if (id != PlayerID.Offline && !string.IsNullOrEmpty(id)) return id;
                }
                // 服务端在 HandleServerConnect 之前 SelfPlayerID 仍为 Offline，此时自身即房主
                return isServer ? PlayerID.Host : PlayerID.Offline;
            }
        }

        private void Awake()
        {
            NetworkEventRegistry.Initialize();
        }

        public override void OnStartServer()
        {
            NetworkServer.ReplaceHandler<NetworkEventMessage>(OnServerReceive);
        }

        public override void OnStartClient()
        {
            // client handler 统一在 MyNetworkManager.OnClientConnect 中注册
            // 此处不再重复注册，避免三重注册竞争

            // 2026-10-14 LAN 终案：Mirror 构建期将场景 NetworkIdentity 物体失活（NetworkScenePostProcess），
            // 纯客户端经 Ready→服务端 spawn 消息激活后才走到本回调——这是 netIdentity 就绪的最早点，
            // 客户端的名字上报等首发网络事件须从这里触发（OnClientConnect 时点物体仍失活、必 NRE）
            if (Mirror.NetworkManager.singleton is MyNetworkManager mnm)
                mnm.OnNetworkSceneObjectsReady();
        }

        /// <summary>
        /// 客户端收到消息
        /// </summary>
        private void OnClientReceive(NetworkEventMessage msg)
        {
            var eventData = NetworkEventRegistry.Unpack(msg);
            if (eventData != null)
                EventBusHub.Instance?.ReceiveNetworkEvent(eventData);
        }

        /// <summary>
        /// 服务器收到客户端消息，根据 EventType 路由
        /// </summary>
        private void OnServerReceive(NetworkConnection conn, NetworkEventMessage msg)
        {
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

        public void SendToAll(BaseEvent eventData)
        {
            if (eventData == null || !eventData.Active) return;
            var msg = NetworkEventRegistry.Pack(eventData, SelfConnectionId);

            if (isServer)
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
            if (eventData == null || !eventData.Active) return;
            var msg = NetworkEventRegistry.Pack(eventData, SelfConnectionId);

            if (isServer)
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
            if (eventData == null || !eventData.Active) return;
            var msg = NetworkEventRegistry.Pack(eventData, SelfConnectionId, targetPlayerID: targetPlayerID);

            if (isServer)
            {
                foreach (var conn in NetworkServer.connections.Values)
                {
                    if (conn.connectionId.ToString() == targetPlayerID)
                    { conn.Send(msg); return; }
                }
            }
            else
            {
                NetworkClient.Send(msg);
            }
        }

        public void SendToPlayers(List<string> targetPlayerIDs, BaseEvent eventData)
        {
            if (eventData == null || !eventData.Active) return;
            var msg = NetworkEventRegistry.Pack(eventData, SelfConnectionId);

            if (isServer)
            {
                foreach (var conn in NetworkServer.connections.Values)
                {
                    if (targetPlayerIDs.Contains(conn.connectionId.ToString()))
                        conn.Send(msg);
                }
            }
            else
            {
                NetworkClient.Send(msg);
            }
        }

        #endregion
    }
}


