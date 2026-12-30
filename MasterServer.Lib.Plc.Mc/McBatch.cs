using McpXLib;
using McpXLib.Enums;
using System;
using System.Globalization;
using System.Linq;

namespace MasterServer.Lib.Plc.Mc
{
    internal static class McBatch
    {
        internal static PollRange CreateRange<T>(McConnectInfo connection, string address, int count)
        {
            if (!connection.AutoGroupPolling || connection.IsUdp || connection.IsAscii ||
                string.IsNullOrWhiteSpace(address) || count <= 0) return null;

            // 仅合并已确认十进制步长的 D 字和 M 位。其余地址由 SDK 按旧路径解释。
            var type = typeof(T);
            int width = McAddressParser.Width<T>();
            if (width == 0 || type == typeof(string)) return null;
            var prefix = type == typeof(bool) ? "M" : "D";
            int limit = connection.GroupLength(500) / width;
            var text = address.Trim();
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(text.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int start) ||
                count > limit || start > 0x1000000 - count * width) return null;
            return new PollRange(connection, (type, prefix), start, width, count, limit,
                length => Read<T>(connection, address, length, null).Values);
        }

        internal static (T[] Values, CacheUpdate Update) Read<T>(ConnectInfo connection, string address,
            int length, Func<ConnectInfo, CacheUpdate> capture)
        {
            var device = McAddressParser.ParseRange<T>(address, length);
            var result = McConnector.Instance.Execute(connection,
                client => (Values: ReadArrayFromClient<T>(client, device, checked((ushort)length)),
                    Update: capture?.Invoke(connection) ?? default));
            if (result.Values == null || result.Values.Length != length)
                throw new InvalidOperationException("MC 数组返回长度与配置不符。");
            return result;
        }

        // 从客户端读取数组数据
        private static T[] ReadArrayFromClient<T>(McpX client, (Prefix Prefix, string Address) address, ushort length)
        {
            var type = typeof(T);

            if (type == typeof(bool))
            {
                return client.BatchReadBool(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(short))
            {
                return client.BatchReadInt16(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(ushort))
            {
                return client.BatchReadUInt16(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(int))
            {
                return client.BatchReadInt32(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(uint))
            {
                return client.BatchReadUInt32(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(float))
            {
                return client.BatchReadSingle(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }
            else if (type == typeof(double))
            {
                return client.BatchReadDouble(address.Prefix, address.Address, length).Cast<T>().ToArray();
            }

            throw new NotSupportedException($"McpX 不支持数组读取类型 {type.FullName}");
        }
    }
}
