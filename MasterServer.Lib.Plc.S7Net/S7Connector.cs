using System;
using System.Threading;
using S7Client = S7.Net.Plc;

namespace MasterServer.Lib.Plc.S7Net
{
    public class S7Connector
    {
        public static S7Connector Instance { get; } = new S7Connector();
        private S7Connector() { }

        private readonly ConnectionManager<S7ConnectInfo, S7Client> _connections =
            new ConnectionManager<S7ConnectInfo, S7Client>(
                c => (c.CpuType, c.Port, c.Rack, c.Slot), Open);

        private static ConnectionHandle<S7Client> Open(S7ConnectInfo info)
        {
            var plc = new S7Client(info.CpuType, info.Address, info.Port, info.Rack, info.Slot);
            try
            {
                plc.ReadTimeout = plc.WriteTimeout = info.TimeoutMilliseconds;
                using (var timeout = new CancellationTokenSource(info.TimeoutMilliseconds))
                    ConnectionSession.OpenSynchronously(() => plc.OpenAsync(timeout.Token));
                return new ConnectionHandle<S7Client>(plc, () => plc.IsConnected, plc.Close);
            }
            catch
            {
                plc.Close();
                throw;
            }
        }

        public bool Connected(S7ConnectInfo conn) => _connections.Connected(conn);
        public S7Client Connect(S7ConnectInfo conn) => _connections.Connect(conn);
        internal T Execute<T>(S7ConnectInfo conn, Func<S7Client, T> operation) =>
            _connections.Execute(conn, operation);
        public void Disconnect(S7ConnectInfo conn) => conn.Disconnect();
        public void DisconnectAll() => _connections.DisconnectAll();
    }
}
