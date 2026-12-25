using MasterServer.Lib.Logging;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>
    /// 数据条目
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public class DataItem<T> : IDisposable, IPlcNode
    {
        // Reactive相关字段
        private readonly Subject<T> _dataChangedSubject = new Subject<T>();

        private readonly Polling<T> _polling = new Polling<T>();
        private T _lastData;
        private readonly object _cacheGate = new object();
        private T _data;
        private long _cacheOrder;
        private static readonly ILogger Logger = LogProvider.CreateLogger<DataItem<T>>();

        public DataItem()
        {
            // 初始化默认值
            _lastData = GetDefaultValue();
        }

        /// <summary>
        /// 父配置引用（用于自动连接解析）
        /// </summary>
        [XmlIgnore]
        public BasePlcConfig ParentConfig { get; set; }

        /// <summary>所选连接的 Id。只有一个连接时可以省略。</summary>
        [XmlAttribute]
        public string ConnectionId { get; set; }

        internal string ArrayConnectionId { get; set; }
        private string EffectiveConnectionId => string.IsNullOrWhiteSpace(ConnectionId) ? ArrayConnectionId : ConnectionId;

        /// <summary>
        /// 数据名称
        /// </summary>
        [XmlAttribute]
        public string Name { get; set; }

        /// <summary>
        /// 地址
        /// </summary>
        [XmlAttribute]
        public string Addr { get; set; } = string.Empty;

        /// <summary>
        /// 字符串长度（对于string类型）
        /// </summary>
        [XmlAttribute]
        public ushort Length { get; set; } = 1;


        /// <summary>
        /// 在数组中的索引
        /// </summary>
        [XmlIgnore]
        public int Index { get; set; }

        /// <summary>
        /// 数据内容
        /// </summary>
        [XmlIgnore]
        public T Data
        {
            get { lock (_cacheGate) return _data; }
            set => CommitData(value, CacheOrder.Next());
        }

        internal void CommitData(T value, long order)
        {
            lock (_cacheGate)
            {
                if (order < _cacheOrder) return;
                _data = value;
                _cacheOrder = order;
            }
        }

        /// <summary>
        /// 扩展信息
        /// </summary>
        [XmlAttribute]
        public string Ext { get; set; }

        /// <summary>
        /// 扩展信息2
        /// </summary>
        [XmlAttribute]
        public string Ext2 { get; set; }

        [XmlElement("ExtParams")]
        public ExtParams ExtParams { get; set; }

        /// <summary>
        /// 默认值
        /// </summary>
        [XmlAttribute]
        public string Default { get; set; }

        /// <summary>
        /// 数据变化流 - 只在数据改变时触发
        /// </summary>
        [XmlIgnore]
        public IObservable<T> DataChanged => _dataChangedSubject.AsObservable();

        /// <summary>
        /// 是否正在轮询
        /// </summary>
        [XmlIgnore]
        public bool IsPolling => _polling.IsRunning;

        /// <summary>轮询首次结果及质量变化。true 表示成功，false 表示失败。</summary>
        [XmlIgnore]
        public IObservable<bool> PollingQualityChanged => _polling.QualityChanged;

        /// <summary>每次采样的值、质量、时间和错误。仅成功采样更新缓存。</summary>
        [XmlIgnore]
        public IObservable<PollingSample<T>> Samples => _polling.Samples;

        /// <summary>驱动所需的连接类型。自定义点位默认不限制。</summary>
        protected virtual Type ConnectionType => null;

        internal virtual void ValidateAddress(PlcValidation checks, string path) { }

        void IPlcNode.Validate(BasePlcConfig config, PlcValidation checks, string path)
        {
            checks.FindConnection(config, ConnectionId, ConnectionType, path);
            ValidateRead(checks, path);
        }

        internal void ValidateChild(ConnectInfo connection, PlcValidation checks, string path)
        {
            // Display-only children inherit the array position and need no address.
            if (!string.IsNullOrWhiteSpace(Addr)) ValidateAddress(checks, path);
            if (connection == null) return;
            if (!string.IsNullOrWhiteSpace(ConnectionId) && ConnectionId != connection.Id)
                checks.Add(path + ".ConnectionId", "子项必须与数组使用同一连接。");
            if (ConnectionType != null && !ConnectionType.IsInstanceOfType(connection))
                checks.Add(path, "子项的协议与数组连接不匹配。");
        }

        private void ValidateRead(PlcValidation checks, string path)
        {
            if (GetType() == typeof(DataItem<T>))
                checks.Add(path, "缺少具体点位类型，请检查 xsi:type。");
            if (ConnectionType != null && string.IsNullOrWhiteSpace(Addr))
                checks.Add(path + ".Addr", "需要点位地址。");
            else ValidateAddress(checks, path);
        }

        void IPlcNode.Bind(BasePlcConfig config, string propertyName)
        {
            if (GetType() == typeof(DataItem<T>))
                throw new InvalidOperationException($"点位 {propertyName} 缺少协议类型，请检查 xsi:type。");
            if (ConnectionType != null && string.IsNullOrWhiteSpace(Addr))
                throw new InvalidOperationException($"点位 {propertyName} 缺少地址 Addr。");
            if (config.Connection?.Count > 0 || !string.IsNullOrWhiteSpace(ConnectionId))
                config.ResolveConnection(ConnectionId, ConnectionType, propertyName);
            ParentConfig = config;
        }

        /// <summary>
        /// 解析连接信息
        /// </summary>
        /// <returns></returns>
        protected virtual ConnectInfo ResolveConnection()
        {
            if (ParentConfig == null) throw new InvalidOperationException("未设置点位 ParentConfig。");
            return ParentConfig.ResolveConnection(EffectiveConnectionId, ConnectionType, Name);
        }

        /// <summary>
        /// 读取值（自动解析连接）
        /// </summary>
        /// <returns></returns>
        public virtual T Read()
        {
            var connection = ResolveConnection();
            return Read(connection);
        }

        /// <summary>
        /// 读取值
        /// </summary>
        /// <param name="conn"></param>
        /// <returns></returns>
        public virtual T Read(ConnectInfo conn)
        {
            throw new NotSupportedException($"点位 {Name} 未实现协议读取，请检查 xsi:type。");
        }

        /// <summary>
        /// 写入值
        /// </summary>
        /// <param name="conn"></param>
        /// <returns></returns>
        public virtual bool Write(ConnectInfo conn, T value)
        {
            return false;
        }

        /// <summary>
        /// 写入值（自动解析连接）
        /// </summary>
        /// <param name="value"></param>
        /// <returns></returns>
        public virtual bool Write(T value)
        {
            var connection = ResolveConnection();
            return Write(connection, value);
        }

        /// <summary>读取失败时抛出异常，供 TryRead 和异步采集区分故障与有效的默认值。</summary>
        protected virtual T ReadChecked(ConnectInfo connection) => Read(connection);

        /// <summary>读取指定连接。返回 false 时请忽略输出值，最后一次有效数据保持不变。</summary>
        public bool TryRead(ConnectInfo connection, out T value)
        {
            try
            {
                value = ReadChecked(connection);
                return true;
            }
            catch (Exception ex)
            {
                PlcLog.Failure(Logger, ex, "点位读取", connection?.Id, Name, Addr);
                value = default(T);
                return false;
            }
        }

        /// <summary>使用配置的默认连接读取。配置错误由 ResolveConnection 抛出。</summary>
        public bool TryRead(out T value) => TryRead(ResolveConnection(), out value);

        /// <summary>解析绑定并读取一次，通过结果区分有效默认值、绑定、配置和通信错误。</summary>
        public PlcReadResult<T> ReadResult() =>
            PlcReadResult<T>.Read(ResolveConnection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>显式使用指定的连接，无需绑定父配置。</summary>
        public PlcReadResult<T> ReadResult(ConnectInfo connection) =>
            PlcReadResult<T>.Read(() => connection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>开始周期性采集，仅发布有效数据。</summary>
        public virtual void StartPolling(TimeSpan interval)
        {
            _polling.Start(interval, ReadAsync, OnDataReceived, ex =>
                PlcLog.Failure(Logger, ex, "点位采集", EffectiveConnectionId, Name, Addr, ParentConfig));
        }

        /// <summary>停止采集，丢弃尚未完成的轮询结果。</summary>
        public virtual void StopPolling() => _ = _polling.StopAsync();

        /// <summary>请求停止并等待在途读取和通知完成。</summary>
        public Task StopPollingAsync() => _polling.StopAsync();

        /// <summary>异步读取。通信失败时任务以异常结束。</summary>
        public virtual Task<T> ReadAsync()
        {
            if (_polling.IsSampling) return Task.FromResult(ReadChecked(ResolveConnection()));
            return Task.Run(() => ReadChecked(ResolveConnection()));
        }

        /// <summary>驱动返回有效值。直接读取立即更新缓存，轮询将在确认本轮仍有效后提交。</summary>
        protected internal T CacheRead(T value)
        {
            if (!_polling.IsSampling) Data = value;
            return value;
        }

        /// <summary>
        /// 处理接收到的数据
        /// </summary>
        /// <param name="newData"></param>
        protected virtual void OnDataReceived(T newData)
        {
            long order = _polling.PublicationOrder;
            CommitData(newData, order == 0 ? CacheOrder.Next() : order);
            NotifyIfChanged(newData);
        }

        internal void NotifyIfChanged(T value)
        {
            if (EqualityComparer<T>.Default.Equals(_lastData, value)) return;
            _lastData = value;
            _dataChangedSubject.OnNext(value);
        }

        /// <summary>
        /// 获取默认值
        /// </summary>
        /// <returns></returns>
        protected virtual T GetDefaultValue()
        {
            if (!string.IsNullOrEmpty(Default))
            {
                try
                {
                    return (T)Convert.ChangeType(Default, typeof(T));
                }
                catch
                {
                    // 转换失败时使用类型默认值
                }
            }
            return default(T);
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public virtual void Dispose()
        {
            StopPolling();
            _polling.Dispose(_dataChangedSubject.Dispose);
        }
    }

    // 新增扩展参数类型
    public class ExtParams
    {
        public string TrueColor { get; set; }
        public string FalseColor { get; set; } = "Gray";
    }
}
