using Microsoft.Extensions.Logging;
using MasterServer.Lib.Logging;
using S7.Net;
using System;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// S7数据项
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class S7Item<T> : DataItem<T>
    {
        private readonly ILogger _logger = LogProvider.CreateLogger<S7Item<T>>();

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
        /// 位地址（对于bool类型）
        /// </summary>
        [XmlAttribute]
        public int BitAdr { get; set; }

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
                PlcLog.Failure(_logger, ex, "S7 点位读取", connection?.Id, Name, Addr);
                return default(T);
            }
        }

        internal override void ValidateAddress(PlcValidation checks, string path)
        {
            S7TypeHelper.ValidateRange<T>(checks, path, Addr, DB, typeof(T) == typeof(string) ? Length : 1);
            if (!Enum.IsDefined(typeof(DataType), DataType)) checks.Add(path + ".DataType", "未知 S7 数据区。");
            if (typeof(T) == typeof(bool) && (BitAdr < 0 || BitAdr > 7))
                checks.Add(path + ".BitAdr", "位偏移应为 0 至 7。");
        }

        protected override Type ConnectionType => typeof(S7ConnectInfo);

        private bool ValidAddress(out int start)
        {
            int count = typeof(T) == typeof(string) ? Length : 1;
            return S7TypeHelper.IsValidRange<T>(Addr, DB, count, out start) &&
                (typeof(T) != typeof(bool) || (BitAdr >= 0 && BitAdr < 8));
        }

        protected override T ReadChecked(ConnectInfo connection)
        {
            if (!ValidAddress(out int start)) throw new ArgumentOutOfRangeException(nameof(Addr));
            var result = S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                plc.Read(DataType, DB, start, S7TypeHelper.GetVarType<T>(),
                    typeof(T) == typeof(string) ? Length : 1, typeof(T) == typeof(bool) ? (byte)BitAdr : (byte)0));
            if (result == null) throw new InvalidOperationException("S7 未返回数据");
            return CacheRead((T)Convert.ChangeType(result, typeof(T)));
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
                if (!ValidAddress(out int start)) return false;
                if (typeof(T) == typeof(string) && (value == null || value.ToString().Length > Length))
                    return false;
                return S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
                {
                    if (typeof(T) == typeof(bool))
                        plc.WriteBit(DataType, DB, start, BitAdr, Convert.ToBoolean(value));
                    else if (typeof(T) == typeof(string))
                        plc.WriteBytes(DataType, DB, start, S7.Net.Types.S7String.ToByteArray(Convert.ToString(value), Length));
                    else
                        plc.Write(DataType, DB, start, value);
                    Data = value;
                    return true;
                });
            }
            catch (Exception ex)
            {
                PlcLog.Failure(_logger, ex, "S7 点位写入", connection?.Id, Name, Addr);
                return false;
            }
        }
    }
}