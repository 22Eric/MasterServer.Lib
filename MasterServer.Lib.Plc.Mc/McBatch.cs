using McpXLib;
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
            int width;
            if (type == typeof(short) || type == typeof(ushort) || type == typeof(bool)) width = 1;
            else if (type == typeof(int) || type == typeof(uint) || type == typeof(float)) width = 2;
            else if (type == typeof(double)) width = 4;
            else return null;
            var prefix = type == typeof(bool) ? "M" : "D";
            int limit = connection.GroupLength(500) / width;
            var text = address.Trim();
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(text.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int start) ||
                count > limit || start > 0x1000000 - count * width) return null;
            return new PollRange(connection, (type, prefix), start, width, count, limit,
                length => Read<T>(connection, address, length));
        }

        internal static T[] Read<T>(ConnectInfo connection, string address, int length)
        {
            var result = McConnector.Instance.Execute(connection,
                client => ReadArrayFromClient<T>(client, address, checked((ushort)length)));
            if (result == null || result.Length != length)
                throw new InvalidOperationException("MC 数组返回长度与配置不符。");
            return result;
        }

        // 从客户端读取数组数据
        private static T[] ReadArrayFromClient<T>(McpX client, string addr, ushort length)
        {
            var type = typeof(T);
            var address = McAddressParser.Parse(addr);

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
