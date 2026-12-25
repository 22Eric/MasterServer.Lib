using MasterServer.Lib.Logging;
using McpXLib;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>
    /// MC协议数组
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class McArray<T> : ArrayNode<T> where T : struct
    {
        private static readonly ILogger logger = LogProvider.CreateLogger(typeof(McArray<T>));

        /// <summary>
        /// 读取数组数据
        /// </summary>
        /// <param name="connection"></param>
        /// <returns></returns>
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

        protected override Type ConnectionType => typeof(McConnectInfo);

        protected override T[] ReadChecked(ConnectInfo connection)
        {
            if (Length == 0 || Length > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(Length));
            var result = McConnector.Instance.Execute(connection, ReadArrayFromClient);
            if (result == null || result.Length != Length)
                throw new InvalidOperationException("MC 数组返回长度与配置不符。");
            return CacheRead(result);
        }

        /// <summary>
        /// 写入数组数据
        /// </summary>
        /// <param name="connection"></param>
        /// <param name="data"></param>
        /// <returns></returns>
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

        /// <summary>
        /// 从客户端读取数组数据
        /// </summary>
        /// <param name="client"></param>
        /// <returns></returns>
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

        /// <summary>
        /// 向客户端写入数组数据
        /// </summary>
        /// <param name="client"></param>
        /// <param name="data"></param>
        /// <returns></returns>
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
