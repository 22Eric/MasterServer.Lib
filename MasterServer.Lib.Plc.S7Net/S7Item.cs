using Microsoft.Extensions.Logging;
using MasterServer.Lib.Logging;
using S7.Net;
using System;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// 西门子 S7 单点。同步读取推荐使用 ReadResult。
    /// 多个同类型数值连续存放且刷新周期相同时，可用 <see cref="S7Array{T}"/> 批量读取。
    /// </summary>
    /// <typeparam name="T">点位数据的类型。</typeparam>
    public class S7Item<T> : DataItem<T>
    {
        private readonly ILogger _logger = LogProvider.CreateLogger<S7Item<T>>();

        /// <summary>点位存储区域，默认数据块。</summary>
        [XmlAttribute]
        public DataType DataType { get; set; } = DataType.DataBlock;

        /// <summary>数据块编号。例如 DB1.DBW2 应设置 DB 为 1、Addr 为字符串 2。</summary>
        [XmlAttribute]
        public int DB { get; set; } = 1;

        /// <summary>布尔点在字节中的位偏移，范围 0 至 7。</summary>
        [XmlAttribute]
        public int BitAdr { get; set; }

        /// <summary>【兼容】同步读取单点，通信失败时可能返回类型默认值。推荐使用 <see cref="DataItem{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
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

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
        protected override Type ConnectionType => typeof(S7ConnectInfo);

        internal override object ReadbackAddress => (DataType, DB, Addr, BitAdr, Length);

        internal override PollRange CreatePollRange() => GetType() == typeof(S7Item<T>)
            ? S7TypeHelper.CreateRange<T>((S7ConnectInfo)ResolveConnection(), DataType, DB, Addr, 1, BitAdr) : null;

        private bool ValidAddress(out int start)
        {
            int count = typeof(T) == typeof(string) ? Length : 1;
            return S7TypeHelper.IsValidRange<T>(Addr, DB, count, out start) &&
                (typeof(T) != typeof(bool) || (BitAdr >= 0 && BitAdr < 8));
        }

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected override T ReadChecked(ConnectInfo connection)
        {
            if (!ValidAddress(out int start)) throw new ArgumentOutOfRangeException(nameof(Addr));
            return S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
            {
                var result = plc.Read(DataType, DB, start, S7TypeHelper.GetVarType<T>(),
                    typeof(T) == typeof(string) ? Length : 1, typeof(T) == typeof(bool) ? (byte)BitAdr : (byte)0);
                if (result == null) throw new InvalidOperationException("S7 未返回数据");
                return CacheRead((T)Convert.ChangeType(result, typeof(T)), connection);
            });
        }

        /// <summary>将指定值写入设备。写入后如需确认，请重新读取。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">要写入的值。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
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
                    CommitWrite(value, new CacheUpdate(connection), this, updateCache: true);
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
