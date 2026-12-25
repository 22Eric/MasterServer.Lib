using MasterServer.Lib.Logging;
using McpXLib;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>三菱 MC 连续数组，长度取自 DataItems 的元素数。</summary>
    /// <typeparam name="T">数组元素的类型。</typeparam>
    public class McArray<T> : ArrayNode<T> where T : struct
    {
        private static readonly ILogger logger = LogProvider.CreateLogger(typeof(McArray<T>));

        /// <summary>【兼容】同步读取数组，通信失败时可能返回空数组。推荐使用 <see cref="ArrayNode{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public override T[] Read(ConnectInfo connection)
        {
            try { return ReadChecked(connection); }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "MC 数组读取", connection?.Id, Name, Addr);
                return Array.Empty<T>();
            }
        }

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            McAddressParser.Validate<T>(checks, path, Addr, Length);
        }

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(McConnectInfo);

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected override T[] ReadChecked(ConnectInfo connection)
        {
            if (Length == 0 || Length > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(Length));
            var result = McConnector.Instance.Execute(connection, ReadArrayFromClient);
            if (result == null || result.Length != Length)
                throw new InvalidOperationException("MC 数组返回长度与配置不符。");
            return CacheRead(result);
        }

        /// <summary>将从起始位置开始的连续数据写入设备。写入后如需确认，请重新读取。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public override bool Write(ConnectInfo connection, T[] data)
        {
            if (!CanWrite(data) || data.Length > ushort.MaxValue) return false;
            try
            {
                return McConnector.Instance.Execute(connection, client => WriteArrayToClient(client, data));
            }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "MC 数组写入", connection?.Id, Name, Addr);
                return false;
            }
        }

        // 从客户端读取数组数据
        private T[] ReadArrayFromClient(McpX client)
        {
            var type = typeof(T);
            var address = McAddressParser.Parse(Addr);

            if (type == typeof(bool))
            {
                return client.BatchReadBool(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(short))
            {
                return client.BatchReadInt16(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(ushort))
            {
                return client.BatchReadUInt16(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(int))
            {
                return client.BatchReadInt32(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(uint))
            {
                return client.BatchReadUInt32(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(float))
            {
                return client.BatchReadSingle(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }
            else if (type == typeof(double))
            {
                return client.BatchReadDouble(address.Prefix, address.Address, (ushort)Length).Cast<T>().ToArray();
            }

            throw new NotSupportedException($"McpX 不支持数组读取类型 {type.FullName}");
        }

        // 向客户端写入数组数据
        private bool WriteArrayToClient(McpX client, T[] data)
        {
            var type = typeof(T);
            var address = McAddressParser.Parse(Addr);

            if (type == typeof(bool))
            {
                client.BatchWriteBool(address.Prefix, address.Address, data.Cast<bool>().ToArray());
                return true;
            }
            else if (type == typeof(short))
            {
                client.BatchWriteInt16(address.Prefix, address.Address, data.Cast<short>().ToArray());
                return true;
            }
            else if (type == typeof(ushort))
            {
                client.BatchWriteUInt16(address.Prefix, address.Address, data.Cast<ushort>().ToArray());
                return true;
            }
            else if (type == typeof(int))
            {
                client.BatchWriteInt32(address.Prefix, address.Address, data.Cast<int>().ToArray());
                return true;
            }
            else if (type == typeof(uint))
            {
                client.BatchWriteUInt32(address.Prefix, address.Address, data.Cast<uint>().ToArray());
                return true;
            }
            else if (type == typeof(float))
            {
                client.BatchWriteSingle(address.Prefix, address.Address, data.Cast<float>().ToArray());
                return true;
            }
            else if (type == typeof(double))
            {
                client.BatchWriteDouble(address.Prefix, address.Address, data.Cast<double>().ToArray());
                return true;
            }

            throw new NotSupportedException($"McpX 不支持数组写入类型 {type.FullName}");
        }
    }
}
