using Microsoft.Extensions.Logging;
using MasterServer.Lib.Logging;
using S7.Net;
using System;
using System.Collections;
using System.IO;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// S7数组
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class S7Array<T> : ArrayNode<T> where T : struct
    {
        private readonly ILogger _logger = LogProvider.CreateLogger<S7Array<T>>();

        /// <summary>
        /// 数据块类型（DB/M/I/Q等）
        /// </summary>
        [XmlAttribute]
        public DataType DataType { get; set; } = DataType.DataBlock;

        /// <summary>
        /// 数据块编号（对于DB类型）
        /// </summary>
        [XmlAttribute]
        public int DB { get; set; } = 1;


        /// <summary>
        /// 读取数组数据
        /// </summary>
        /// <param name="connection"></param>
        /// <returns></returns>
        public override T[] Read(ConnectInfo connection)
        {
            if (!S7TypeHelper.IsValidRange<T>(Addr, DB, Length, out int start))
                throw new ArgumentOutOfRangeException(nameof(Addr));

            var result = S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                plc.Read(DataType, DB, start, S7TypeHelper.GetVarType<T>(), Length));
            return CacheRead(Decode(result, Length));
        }

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            S7TypeHelper.ValidateRange<T>(checks, path, Addr, DB, Length);
            if (!Enum.IsDefined(typeof(DataType), DataType)) checks.Add(path + ".DataType", "未知 S7 数据区。");
        }

        protected override Type ConnectionType => typeof(S7ConnectInfo);

        internal static T[] Decode(object result, int length)
        {
            // S7netplus 对 count=1 返回标量，对多个位返回 BitArray。
            if (length == 1 && result is T scalar) return new[] { scalar };
            if (result is T[] values && values.Length == length) return values;
            if (typeof(T) == typeof(bool) && result is BitArray bits && bits.Length == length)
            {
                var flags = new bool[length];
                bits.CopyTo(flags, 0);
                return (T[])(object)flags;
            }
            throw new System.IO.InvalidDataException($"S7 返回类型或数量不符，预期 {typeof(T).Name}[{length}]。");
        }

        internal static void WriteBits(int start, bool[] data, Action<int, int, bool> write)
        {
            // 逐位写入，保留末字节中未配置的其他位。
            for (int i = 0; i < data.Length; i++)
                write(checked(start + i / 8), i % 8, data[i]);
        }

        /// <summary>
        /// 写入数组数据
        /// </summary>
        /// <param name="connection"></param>
        /// <param name="data"></param>
        /// <returns></returns>
        public override bool Write(ConnectInfo connection, T[] data)
        {
            if (!CanWrite(data) || !S7TypeHelper.IsValidRange<T>(Addr, DB, data.Length, out int start))
                return false;
            try
            {
                return S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                {
                    if (typeof(T) == typeof(bool))
                        WriteBits(start, (bool[])(object)data,
                            (offset, bit, value) => plc.WriteBit(DataType, DB, offset, bit, value));
                    else
                        plc.Write(DataType, DB, start, data);
                    UpdateDataItems(data);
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
