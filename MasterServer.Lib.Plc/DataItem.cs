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
    /// <summary>PLC 单点基类。独立读写请创建具体驱动类型，读取推荐使用 ReadResult。</summary>
    /// <typeparam name="T">点位数据的类型。</typeparam>
    public class DataItem<T> : IDisposable, IPlcNode
    {
        // Reactive相关字段
        private readonly Subject<T> _dataChangedSubject = new Subject<T>();

        private readonly Polling<T> _polling;
        private T _lastData;
        private readonly object _cacheGate = new object();
        private PlcPointState<T> _state;
        private long _cacheOrder, _readOrder, _pollOrder, _writeOrder;
        private (ConnectInfo Connection, IPlcNode Node, object Endpoint, object Address, int Index) _pending;
        private static readonly ILogger Logger = LogProvider.CreateLogger<DataItem<T>>();

        /// <summary>创建未绑定的点位，配置后可由父配置统一绑定。</summary>
        public DataItem()
        {
            _polling = new Polling<T>(CommitPollFailure);
            // 初始化默认值
            _lastData = GetDefaultValue();
        }

        /// <summary>由配置绑定的父对象，供无参读写解析连接。</summary>
        [XmlIgnore]
        public BasePlcConfig ParentConfig { get; set; }

        /// <summary>所用连接的 Id，多连接时须明确指定且大小写一致。数组子项继承父数组的连接。</summary>
        [XmlAttribute]
        public string ConnectionId { get; set; }

        internal string ArrayConnectionId { get; set; }
        private string EffectiveConnectionId => string.IsNullOrWhiteSpace(ConnectionId) ? ArrayConnectionId : ConnectionId;

        /// <summary>点位名称。同一数组内用于按名称查找。</summary>
        [XmlAttribute]
        public string Name { get; set; }

        /// <summary>驱动地址。S7 填数字字节偏移并单独指定 DB，MC 填软元件地址，Modbus 填起始编号。</summary>
        [XmlAttribute]
        public string Addr { get; set; } = string.Empty;

        /// <summary>字符串读取长度，默认 1。S7 为最大字符数，MC 为字数，Modbus 为寄存器数。</summary>
        [XmlAttribute]
        public ushort Length { get; set; } = 1;


        /// <summary>所属数组中的零基索引，由 InitializeDataItems 分配。</summary>
        [XmlIgnore]
        public int Index { get; set; }

        /// <summary>本地缓存，赋值不会写入设备。读取失败时保留旧值，最新采样状态请查看 Samples。</summary>
        [XmlIgnore]
        public T Data
        {
            get { lock (_cacheGate) return _state.Data; }
            set { lock (_cacheGate) SetCache(value, CacheOrder.Next(), PlcDataSource.Local); }
        }

        /// <summary>【推荐】取得缓存、成功读写、读回和轮询质量的快照，不访问设备。Samples 回调先于本轮提交。</summary>
        /// <returns>同一时刻的点位状态。按业务有效期调用 GetFreshness 判断最近成功读数是否过期。</returns>
        public PlcPointState<T> GetState()
        {
            lock (_cacheGate) return _state;
        }

        private void SetCache(T value, long order, PlcDataSource source)
        {
            if (order < _cacheOrder) return;
            _state.Data = value;
            _state.Source = source;
            _cacheOrder = order;
        }

        internal void CommitLocal(T value, long order)
        {
            lock (_cacheGate) SetCache(value, order, PlcDataSource.Local);
        }

        private void SetQuality(CacheUpdate update, bool good)
        {
            if (update.Order <= _pollOrder) return;
            _pollOrder = update.Order;
            _state.LastPollAt = update.Completed;
            _state.LastPollSucceeded = good;
        }

        internal void CommitPollFailure(CacheUpdate update)
        {
            lock (_cacheGate) SetQuality(update, false);
        }

        object IPlcNode.ReadbackAddress => ReadbackAddress;
        internal virtual object ReadbackAddress => (Addr, Length);

        internal void CommitRead(T value, CacheUpdate update, IPlcNode node)
        {
            lock (_cacheGate)
            {
                if (update.IsPoll) SetQuality(update, true);
                if (update.Order > _readOrder)
                {
                    _readOrder = update.Order;
                    _state.LastReadAt = update.Completed;
                    _state.LastReadValue = value;
                    SetCache(value, update.Order, PlcDataSource.Read);
                }

                // 较新的子项单读或其他连接读数可占用缓存，但不能取代本次写入的首次有效读回。
                if (_state.WriteReadback != PlcWriteReadback.Pending || update.Order <= _writeOrder ||
                    !ReferenceEquals(_pending.Connection, update.Connection) || !ReferenceEquals(_pending.Node, node) ||
                    _pending.Index != Index || !Equals(_pending.Address, node.ReadbackAddress) ||
                    !Equals(_pending.Endpoint, update.Connection.ReadbackEndpoint)) return;
                _state.ReadbackAt = update.Completed;
                _state.ReadbackValue = value;
                _state.WriteReadback = EqualityComparer<T>.Default.Equals(value, _state.LastWriteValue)
                    ? PlcWriteReadback.Matched : PlcWriteReadback.Mismatched;
                _pending = default;
            }
        }

        internal void CommitWrite(T value, CacheUpdate update, IPlcNode node, bool updateCache)
        {
            lock (_cacheGate)
            {
                if (update.Order <= _writeOrder) return;
                _writeOrder = update.Order;
                _pending = (update.Connection, node, update.Connection.ReadbackEndpoint, node.ReadbackAddress, Index);
                _state.LastWriteAt = update.Completed;
                _state.LastWriteValue = value;
                _state.WriteReadback = PlcWriteReadback.Pending;
                _state.ReadbackAt = null;
                _state.ReadbackValue = default;
                if (updateCache) SetCache(value, update.Order, PlcDataSource.Write);
            }
        }

        /// <summary>供业务使用的扩展文本。</summary>
        [XmlAttribute]
        public string Ext { get; set; }

        /// <summary>第二个业务扩展文本字段。</summary>
        [XmlAttribute]
        public string Ext2 { get; set; }

        /// <summary>点位的显示扩展参数。</summary>
        [XmlElement("ExtParams")]
        public ExtParams ExtParams { get; set; }

        /// <summary>默认值文本，GetDefaultValue 会尝试将其转换为点位类型。</summary>
        [XmlAttribute]
        public string Default { get; set; }

        /// <summary>轮询发现值变化时通知。作为数组子项时可直接订阅，无需另启单点轮询。回调应尽快返回。</summary>
        [XmlIgnore]
        public IObservable<T> DataChanged => _dataChangedSubject.AsObservable();

        /// <summary>当前是否处于轮询状态。</summary>
        [XmlIgnore]
        public bool IsPolling => _polling.IsRunning;

        /// <summary>通知首次采样结果和后续质量变化。成功为 true，失败为 false。</summary>
        [XmlIgnore]
        public IObservable<bool> PollingQualityChanged => _polling.QualityChanged;

        /// <summary>【推荐】对此点位启动轮询后每轮通知，包括共享读取。先检查 IsGood，再读取 Value 或 Error。只轮询父数组时，请订阅数组的 Samples。</summary>
        [XmlIgnore]
        public IObservable<PollingSample<T>> Samples => _polling.Samples;

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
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

        /// <summary>根据父配置和连接标识解析设备，未绑定或协议不匹配时抛出异常。</summary>
        /// <returns>匹配的设备连接。</returns>
        protected virtual ConnectInfo ResolveConnection()
        {
            if (ParentConfig == null) throw new InvalidOperationException("未设置点位 ParentConfig。");
            return ParentConfig.ResolveConnection(EffectiveConnectionId, ConnectionType, Name);
        }

        /// <summary>【兼容】同步读取单点，通信失败时可能返回类型默认值。推荐使用 <see cref="DataItem{T}.ReadResult()"/> 区分成功与失败。</summary>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public virtual T Read()
        {
            var connection = ResolveConnection();
            return Read(connection);
        }

        /// <summary>【兼容】同步读取单点，通信失败时可能返回类型默认值。推荐使用 <see cref="DataItem{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public virtual T Read(ConnectInfo conn)
        {
            throw new NotSupportedException($"点位 {Name} 未实现协议读取，请检查 xsi:type。");
        }

        /// <summary>将指定值写入设备。绑定或通信错误可能抛出异常。</summary>
        /// <param name="conn">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">要写入的值。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public virtual bool Write(ConnectInfo conn, T value)
        {
            return false;
        }

        /// <summary>将指定值写入设备。绑定或通信错误可能抛出异常。</summary>
        /// <param name="value">要写入的值。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public virtual bool Write(T value)
        {
            var connection = ResolveConnection();
            return Write(connection, value);
        }

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected virtual T ReadChecked(ConnectInfo connection) => Read(connection);

        /// <summary>【推荐】使用指定连接读取，只需判断成功与否时使用。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">成功时接收读数，失败时为类型默认值。</param>
        /// <returns>读取成功时返回 true，失败时忽略输出值。</returns>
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

        /// <summary>【推荐】使用已绑定连接读取。解析连接失败仍会抛出异常。只需判断成功与否时使用。</summary>
        /// <param name="value">成功时接收读数，失败时为类型默认值。</param>
        /// <returns>读取成功时返回 true，失败时忽略输出值。</returns>
        public bool TryRead(out T value) => TryRead(ResolveConnection(), out value);

        /// <summary>【推荐】使用已绑定的连接读取一次，区分有效值、绑定错误、配置错误、超时和其他通信故障。</summary>
        /// <returns>先检查 IsSuccess，成功时取 Value，失败时查看 Failure 和 Error。</returns>
        public PlcReadResult<T> ReadResult() =>
            PlcReadResult<T>.Read(ResolveConnection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>【推荐】使用显式连接读取一次，区分有效值、绑定错误、配置错误、超时和其他通信故障。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>先检查 IsSuccess，成功时取 Value，失败时查看 Failure 和 Error。</returns>
        public PlcReadResult<T> ReadResult(ConnectInfo connection) =>
            PlcReadResult<T>.Read(() => connection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>
        /// 轮询此点位，每轮读取和通知完成后再等待指定间隔。启用 <see cref="ConnectInfo.AutoGroupPolling"/> 时兼容点位可共享读取。
        /// 实际刷新周期还包括排队、通信和回调耗时，可通过 <see cref="Samples"/> 观察每轮结果。
        /// </summary>
        /// <param name="interval">每轮结束后的等待时间，至少一毫秒且总毫秒数不超过 Int32 上限。</param>
        public virtual void StartPolling(TimeSpan interval)
        {
            _polling.Start(interval, ReadAsync, OnDataReceived, ex =>
                PlcLog.Failure(Logger, ex, "点位采集", EffectiveConnectionId, Name, Addr, ParentConfig),
                CreatePollRange, (values, offset, count) => ((T[])values)[offset]);
        }

        internal virtual PollRange CreatePollRange() => null;

        /// <summary>请求停止轮询。若需等待在途操作完成，请使用 StopPollingAsync。</summary>
        public virtual void StopPolling() => _ = _polling.StopAsync();

        /// <summary>【推荐】停止轮询并等待在途读写和通知结束，请在采样回调外等待。</summary>
        /// <returns>轮询停止后完成的任务。</returns>
        public Task StopPollingAsync() => _polling.StopAsync();

        /// <summary>异步读取一次，读取失败时等待任务会抛出异常。</summary>
        /// <returns>成功时提供本次读数的任务。</returns>
        public virtual Task<T> ReadAsync()
        {
            if (_polling.IsSampling) return Task.FromResult(ReadChecked(ResolveConnection()));
            return Task.Run(() => ReadChecked(ResolveConnection()));
        }

        /// <summary>【高级】驱动成功读取后提交缓存。轮询期间由采集流程确认样本有效后提交。</summary>
        /// <param name="value">本次读取的数据。</param>
        /// <returns>原样返回传入的读数。</returns>
        protected internal T CacheRead(T value) => CacheRead(value, null);

        internal T CacheRead(T value, ConnectInfo connection)
        {
            var update = _polling.CaptureRead(connection);
            if (update.Order != 0) CommitRead(value, update, this);
            return value;
        }

        /// <summary>【高级】处理成功的轮询读数，更新缓存并按变化情况通知订阅者。</summary>
        /// <param name="newData">本轮成功读取的数据。</param>
        protected virtual void OnDataReceived(T newData)
        {
            var update = _polling.Publication;
            CommitRead(newData, update.Order == 0 ? new CacheUpdate(null) : update, this);
            NotifyIfChanged(newData);
        }

        internal void NotifyIfChanged(T value)
        {
            if (EqualityComparer<T>.Default.Equals(_lastData, value)) return;
            _lastData = value;
            _dataChangedSubject.OnNext(value);
        }

        /// <summary>尝试把 Default 转换为点位类型。</summary>
        /// <returns>转换结果，未填写或转换失败时返回类型默认值。</returns>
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

        /// <summary>停止采集并释放通知资源。共享连接由父配置或连接的所有者关闭。</summary>
        public virtual void Dispose()
        {
            StopPolling();
            _polling.Dispose(_dataChangedSubject.Dispose);
        }
    }

    // 新增扩展参数类型
    /// <summary>布尔点位的界面显示参数。</summary>
    public class ExtParams
    {
        /// <summary>值为 true 时的显示颜色。</summary>
        public string TrueColor { get; set; }
        /// <summary>值为 false 时的显示颜色。</summary>
        public string FalseColor { get; set; } = "Gray";
    }
}
