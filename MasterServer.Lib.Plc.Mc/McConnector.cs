using McpXLib;
using System;

namespace MasterServer.Lib.Plc.Mc
{
    public class McConnector
    {
        public static McConnector Instance { get; } = new McConnector();
        private McConnector() { }

        private readonly ConnectionManager<McConnectInfo, McpX> _connections =
            new ConnectionManager<McConnectInfo, McpX>(
                c => (c.Port, c.Password, c.IsAscii, c.IsUdp, c.RequestFrame), Open);

        private static ConnectionHandle<McpX> Open(McConnectInfo info)
        {
            var client = new McpX(info.Address, info.Port, info.Password, info.IsAscii, info.IsUdp,
                info.ResolveRequestFrame(), info.ResolveTimeoutMilliseconds());
            // McpX has no live transport probe. An I/O failure invalidates the handle.
            return new ConnectionHandle<McpX>(client, () => true, client.Dispose);
        }

        private static McConnectInfo Require(ConnectInfo info) => info as McConnectInfo
            ?? throw new InvalidOperationException("连接信息必须是 McConnectInfo 类型");

        public bool Connected(ConnectInfo conn) => conn is McConnectInfo mc && _connections.Connected(mc);
        public McpX Connect(ConnectInfo conn) => _connections.Connect(Require(conn));
        internal T Execute<T>(ConnectInfo conn, Func<McpX, T> operation) =>
            _connections.Execute(Require(conn), operation);
        public void Disconnect(ConnectInfo conn) => Require(conn).Disconnect();
        public void DisconnectAll() => _connections.DisconnectAll();
    }
}
