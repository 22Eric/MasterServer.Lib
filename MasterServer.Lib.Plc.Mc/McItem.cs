using MasterServer.Lib.Logging;
using McpXLib;
using Microsoft.Extensions.Logging;
using System;
using System.Text;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>
    /// MC协议数据项
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class McItem<T> : DataItem<T>
    {
        private static readonly ILogger logger = LogProvider.CreateLogger(typeof(McItem<T>));

        /// <summary>
        /// 读取数据
        /// </summary>
        /// <param name="connection"></param>
        /// <returns></returns>
        public override T Read(ConnectInfo connection)
        {
            try { return ReadChecked(connection); }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "MC 点位读取", connection?.Id, Name, Addr);
                return default(T);
            }
        }

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            McAddressParser.Validate<T>(checks, path, Addr, typeof(T) == typeof(string) ? Length : 1);
        }

        protected override Type ConnectionType => typeof(McConnectInfo);

        protected override T ReadChecked(ConnectInfo connection)
        {
            var result = McConnector.Instance.Execute(connection, ReadValueFromClient);
            if (result == null) throw new InvalidOperationException("MC 未返回数据");
            return CacheRead(result);
        }

        /// <summary>
        /// 写入数据
        /// </summary>
        /// <param name="connection"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        public override bool Write(ConnectInfo connection, T value)
        {
            try
            {
                if (typeof(T) == typeof(string) && !FitsString(value as string, Length))
                    return false;

                var result = McConnector.Instance.Execute(connection, client => WriteValueToClient(client, value));
                if (result) Data = value;
                return result;
            }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "MC 点位写入", connection?.Id, Name, Addr);
                return false;
            }
        }

        // McpX 的 ReadString 长度按设备点数（字）计算，WriteString 使用 Shift_JIS。
        internal static bool FitsString(string value, ushort words)
        {
            if (value == null || words == 0) return false;
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(932,
                EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try { return encoding.GetByteCount(value) <= words * 2; }
            catch (EncoderFallbackException) { return false; }
        }

        /// <summary>
        /// 从客户端读取数据
        /// </summary>
        /// <param name="client"></param>
        /// <returns></returns>
        private T ReadValueFromClient(McpX client)
        {
            var type = typeof(T);
            var address = McAddressParser.Parse(Addr);

            if (type == typeof(bool))
            {
                return (T)(object)client.ReadBool(address.Prefix, address.Address);
            }
            else if (type == typeof(short))
            {
                return (T)(object)client.ReadInt16(address.Prefix, address.Address);
            }
            else if (type == typeof(ushort))
            {
                return (T)(object)client.ReadUInt16(address.Prefix, address.Address);
            }
            else if (type == typeof(int))
            {
                return (T)(object)client.ReadInt32(address.Prefix, address.Address);
            }
            else if (type == typeof(uint))
            {
                return (T)(object)client.ReadUInt32(address.Prefix, address.Address);
            }
            else if (type == typeof(float))
            {
                return (T)(object)client.ReadSingle(address.Prefix, address.Address);
            }
            else if (type == typeof(double))
            {
                return (T)(object)client.ReadDouble(address.Prefix, address.Address);
            }
            else if (type == typeof(string))
            {
               
                return (T)(object)client.ReadString(address.Prefix, address.Address, Length);
            }

            throw new NotSupportedException($"McpX 不支持读取类型 {type.FullName}");
        }

        /// <summary>
        /// 向客户端写入数据
        /// </summary>
        /// <param name="client"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        private bool WriteValueToClient(McpX client, T value)
        {
            var type = typeof(T);
            var address = McAddressParser.Parse(Addr);

            if (type == typeof(bool))
            {
                client.WriteBool(address.Prefix, address.Address, (bool)(object)value);
                return true;
            }
            else if (type == typeof(short))
            {
                client.WriteInt16(address.Prefix, address.Address, (short)(object)value);
                return true;
            }
            else if (type == typeof(ushort))
            {
                client.WriteUInt16(address.Prefix, address.Address, (ushort)(object)value);
                return true;
            }
            else if (type == typeof(int))
            {
                client.WriteInt32(address.Prefix, address.Address, (int)(object)value);
                return true;
            }
            else if (type == typeof(uint))
            {
                client.WriteUInt32(address.Prefix, address.Address, (uint)(object)value);
                return true;
            }
            else if (type == typeof(float))
            {
                client.WriteSingle(address.Prefix, address.Address, (float)(object)value);
                return true;
            }
            else if (type == typeof(double))
            {
                client.WriteDouble(address.Prefix, address.Address, (double)(object)value);
                return true;
            }
            else if (type == typeof(string))
            {
                client.WriteString(address.Prefix, address.Address, (string)(object)value);
                return true;
            }

            throw new NotSupportedException($"McpX 不支持写入类型 {type.FullName}");
        }
    }
}
