using Microsoft.Extensions.Logging;
using MasterServer.Lib.Logging;
using S7.Net;
using System;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// 西门子 S7 连续数组，从 Addr 开始按 DataItems 数量连续读取，不按子项地址跳过空洞。
    /// 请确认同一存储区内整段可读。超过协商的报文容量时，SDK 可能拆成多个请求。
    /// </summary>
    /// <typeparam name="T">数组元素的类型。</typeparam>
    public class S7Array<T> : ArrayNode<T> where T : struct
    {
        private readonly ILogger _logger = LogProvider.CreateLogger<S7Array<T>>();

        /// <summary>读取或写入的存储区域，默认数据块。</summary>
        [XmlAttribute]
        public DataType DataType { get; set; } = DataType.DataBlock;

        /// <summary>数据块编号。起始字节偏移请单独填入 Addr。</summary>
        [XmlAttribute]
        public int DB { get; set; } = 1;


        /// <summary>【兼容】同步读取数组，通信失败时会抛出异常。推荐使用 <see cref="ArrayNode{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public override T[] Read(ConnectInfo connection)
        {
            if (!S7TypeHelper.IsValidRange<T>(Addr, DB, Length, out int start))
                throw new ArgumentOutOfRangeException(nameof(Addr));

            var result = S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                (Values: plc.Read(DataType, DB, start, S7TypeHelper.GetVarType<T>(), Length),
                 Update: CaptureRead(connection)));
            return CacheRead(Decode(result.Values, Length), result.Update);
        }

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            S7TypeHelper.ValidateRange<T>(checks, path, Addr, DB, Length);
            if (!Enum.IsDefined(typeof(DataType), DataType)) checks.Add(path + ".DataType", "未知 S7 数据区。");
        }

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(S7ConnectInfo);

        internal override object ReadbackAddress => (DataType, DB, Addr);

        internal override PollRange CreatePollRange() => GetType() == typeof(S7Array<T>)
            ? S7TypeHelper.CreateRange<T>((S7ConnectInfo)ResolveConnection(), DataType, DB, Addr, DataItems?.Count ?? 0) : null;

        internal static T[] Decode(object result, int length) => S7TypeHelper.Decode<T>(result, length);

        internal static void WriteBits(int start, bool[] data, Action<int, int, bool> write)
        {
            // 逐位写入，保留末字节中未配置的其他位。
            for (int i = 0; i < data.Length; i++)
                write(checked(start + i / 8), i % 8, data[i]);
        }

        /// <summary>将从起始位置开始的连续数据写入设备。写入后如需确认，请重新读取。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public override bool Write(ConnectInfo connection, T[] data)
        {
            if (!CanWrite(data) || !S7TypeHelper.IsValidRange<T>(Addr, DB, data.Length, out int start))
                return false;
            data = (T[])data.Clone();
            try
            {
                return S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                {
                    if (typeof(T) == typeof(bool))
                        WriteBits(start, (bool[])(object)data,
                            (offset, bit, value) => plc.WriteBit(DataType, DB, offset, bit, value));
                    else
                        plc.Write(DataType, DB, start, data);
                    CommitWrite(data, connection, updateCache: true);
                    return true;
                });
            }
            catch (Exception ex)
            {
                PlcLog.Failure(_logger, ex, "S7 数组写入", connection?.Id, Name, Addr);
                return false;
            }
        }

        // 将 bool[] 打包成 byte[]
        /// <summary>从低位到高位打包布尔值，每八位合成一个字节。</summary>
        /// <param name="bits">按位索引排列的布尔值。</param>
        /// <returns>打包后的字节，未使用的高位补零。</returns>
        public static byte[] PackBoolsToBytes(bool[] bits)
        {
            if (bits == null || bits.Length == 0) return Array.Empty<byte>();
            int byteCount = (bits.Length + 7) / 8;
            byte[] bytes = new byte[byteCount];
            for (int i = 0; i < bits.Length; i++)
            {
                if (bits[i])
                {
                    int b = i / 8;
                    int bit = i % 8; // LSB first
                    bytes[b] |= (byte)(1 << bit);
                }
            }
            return bytes;
        }
    }
}
