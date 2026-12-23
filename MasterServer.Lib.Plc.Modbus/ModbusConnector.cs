using MasterServer.Lib.Plc.Modbus.Api;
using NModbus;
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace MasterServer.Lib.Plc.Modbus
{
    public class ModbusConnector : IModbusConnector
    {
        public static ModbusConnector Instance { get; } = new ModbusConnector();
        private ModbusConnector() { }

        private readonly ConnectionManager<ModbusConnectInfo, IModbusMaster> _connections =
            new ConnectionManager<ModbusConnectInfo, IModbusMaster>(c => c.Port, Open);

        public bool Connected(BaseModbusConnectInfo conn) =>
            conn is ModbusConnectInfo tcp && _connections.Connected(tcp);
        public IModbusMaster Connect(BaseModbusConnectInfo bconn) => _connections.Connect((ModbusConnectInfo)bconn);
        public void Disconnect(BaseModbusConnectInfo conn) => ((ModbusConnectInfo)conn).Disconnect();
        public void DisconnectAll() => _connections.DisconnectAll();

        private static ConnectionHandle<IModbusMaster> Open(ModbusConnectInfo info)
        {
            var address = IPAddress.Parse(info.Address);
            int timeout = info.TimeoutMilliseconds;
            var tcp = new TcpClient(address.AddressFamily);
            IModbusMaster master = null;
            void Close()
            {
                try { master?.Dispose(); }
                finally { tcp.Dispose(); }
            }
            try
            {
                tcp.SendTimeout = tcp.ReceiveTimeout = timeout;
                var connect = tcp.ConnectAsync(address, info.Port);
                if (!connect.IsCompleted && Task.WhenAny(connect, Task.Delay(timeout)).GetAwaiter().GetResult() != connect)
                {
                    _ = connect.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException("Modbus TCP 连接超时。");
                }
                connect.GetAwaiter().GetResult();
                master = new ModbusFactory().CreateMaster(tcp);
                master.Transport.ReadTimeout = master.Transport.WriteTimeout = timeout;
                master.Transport.Retries = 0;
                return new ConnectionHandle<IModbusMaster>(master, () => tcp.Connected &&
                    !(tcp.Client.Poll(0, SelectMode.SelectRead) && tcp.Available == 0), Close);
            }
            catch
            {
                Close();
                throw;
            }
        }
    }
}
