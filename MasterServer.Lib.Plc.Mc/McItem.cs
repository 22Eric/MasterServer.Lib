using MasterServer.Lib.Logging;
using McpXLib;
using McpXLib.Enums;
using Microsoft.Extensions.Logging;
using System;
using System.Text;

namespace MasterServer.Lib.Plc.Mc
{
    /// <summary>三菱 MC 单点。同步读取推荐使用 ReadResult。</summary>
    /// <typeparam name="T">点位数据的类型。</typeparam>
    public class McItem<T> : DataItem<T>
    {
        private static readonly ILogger logger = LogProvider.CreateLogger(typeof(McItem<T>));

        /// <summary>【兼容】同步读取单点，通信失败时可能返回类型默认值。推荐使用 <see cref="DataItem{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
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

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(McConnectInfo);

        internal override PollRange CreatePollRange() => GetType() == typeof(McItem<T>)
            ? McBatch.CreateRange<T>((McConnectInfo)ResolveConnection(), Addr, 1) : null;

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected override T ReadChecked(ConnectInfo connection)
        {
            var length = Length;
            var address = McAddressParser.ParseRange<T>(Addr, typeof(T) == typeof(string) ? length : 1);
            return McConnector.Instance.Execute(connection, client =>
            {
                var result = ReadValueFromClient(client, address, length);
                if (result == null) throw new InvalidOperationException("MC 未返回数据");
                return CacheRead(result, connection);
            });
        }

        /// <summary>将指定值写入设备。字符串按 Length 字写满，短串补零，拒绝内嵌空字符。写入后如需确认，请重新读取。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">要写入的值。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public override bool Write(ConnectInfo connection, T value)
        {
            try
            {
                var length = Length;
                var address = McAddressParser.ParseRange<T>(Addr, typeof(T) == typeof(string) ? length : 1);
                ushort[] words = null;
                if (typeof(T) == typeof(string))
                {
                    var text = value as string;
                    if (!FitsString(text, length)) return false;
                    // WriteString 会在满容量时追加零字。固定字数写入并清空旧字符串尾部。
                    var bytes = StringEncoding.GetBytes(text);
                    words = new ushort[length];
                    for (int i = 0; i < bytes.Length; i++)
                        words[i / 2] |= (ushort)(bytes[i] << (8 * (i % 2)));
                }
                return McConnector.Instance.Execute(connection, client =>
                {
                    if (words != null) client.BatchWriteUInt16(address.Prefix, address.Address, words);
                    else if (!WriteValueToClient(client, address, value)) return false;
                    CommitWrite(value, new CacheUpdate(connection), this, updateCache: true);
                    return true;
                });
            }
            catch (Exception ex)
            {
                PlcLog.Failure(logger, ex, "MC 点位写入", connection?.Id, Name, Addr);
                return false;
            }
        }

        private static readonly Encoding StringEncoding = CodePagesEncodingProvider.Instance.GetEncoding(932,
            EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

        internal static bool FitsString(string value, ushort words)
        {
            if (value == null || words == 0 || value.IndexOf('\0') >= 0) return false;
            try { return StringEncoding.GetByteCount(value) <= words * 2; }
            catch (EncoderFallbackException) { return false; }
        }

        // 从客户端读取数据
        private static T ReadValueFromClient(McpX client, (Prefix Prefix, string Address) address, ushort length)
        {
            var type = typeof(T);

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
                return (T)(object)client.ReadString(address.Prefix, address.Address, length);
            }

            throw new NotSupportedException($"McpX 不支持读取类型 {type.FullName}");
        }

        // 向客户端写入数据
        private static bool WriteValueToClient(McpX client, (Prefix Prefix, string Address) address, T value)
        {
            var type = typeof(T);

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

            throw new NotSupportedException($"McpX 不支持写入类型 {type.FullName}");
        }
    }
}
