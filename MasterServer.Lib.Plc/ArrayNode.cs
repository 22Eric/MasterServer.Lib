using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using MasterServer.Lib.Logging;
using Microsoft.Extensions.Logging;

namespace MasterServer.Lib.Plc
{
    public abstract class ArrayNode<T> : IDisposable, IPlcNode where T : struct
    {
        // Reactive相关字段
        private readonly Subject<ArrayChangeInfo<T>> _arrayChangeInfoSubject = new Subject<ArrayChangeInfo<T>>();

        private readonly Polling<T[]> _polling = new Polling<T[]>();
        private static readonly ILogger Logger = LogProvider.CreateLogger<ArrayNode<T>>();
        private T[] _lastData = new T[0];
        private volatile Thread _pollUpdateThread;

        public DataItem<T> this[string name]
        {
            get
            {
                return DataItems.FirstOrDefault(x => x.Name == name);
            }
        }

        /// <summary>
        /// 数组数据类型
        /// </summary>
        [XmlIgnore]
        public Type ArrayDataType
        { get { return typeof(T[]); } }

        /// <summary>
        /// 父配置引用，用于自动解析连接
        /// </summary>
        [XmlIgnore]
        public BasePlcConfig ParentConfig { get; set; }

        /// <summary>所选连接的 Id。只有一个连接时可以省略。</summary>
        [XmlAttribute]
        public string ConnectionId { get; set; }

        /// <summary>
        /// 描述
        /// </summary>
        [XmlAttribute]
        public string Desc { get; set; }

        /// <summary>
        /// 是否订阅
        /// </summary>
        [XmlAttribute]
        public bool IsSubscribe { get; set; } = false;

        /// <summary>
        /// 可见性。用于界面
        /// </summary>
        [XmlAttribute]
        public bool IsVisible { get; set; } = false;

        /// <summary>
        /// 名称
        /// </summary>
        [XmlAttribute]
        public string Name { get; set; }

        /// <summary>
        /// 起始地址
        /// </summary>
        [XmlAttribute]
        public string Addr { get; set; }

        /// <summary>
        /// 采集间隔ms
        /// </summary>
        [XmlAttribute]
        public int PollInterval { get; set; } = 300;

        /// <summary>
        /// 数据
        /// </summary>
        [XmlElement("DataItem")]
        public List<DataItem<T>> DataItems { get; set; }

        /// <summary>
        /// 数据长度
        /// </summary>
        [XmlIgnore]
        public int Length
        { get { return DataItems.Count; } }

        /// <summary>
        /// 数组变化详细信息流 - 包含哪些元素发生了变化
        /// </summary>
        [XmlIgnore]
        public IObservable<ArrayChangeInfo<T>> DataChanged => _arrayChangeInfoSubject.AsObservable();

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
        public IObservable<PollingSample<T[]>> Samples => _polling.Samples;

        /// <summary>驱动所需的连接类型。自定义点位默认不限制。</summary>
        protected virtual Type ConnectionType => null;

        internal virtual void ValidateAddress(PlcValidation checks, string path) { }

        void IPlcNode.Validate(BasePlcConfig config, PlcValidation checks, string path)
        {
            var connection = checks.FindConnection(config, ConnectionId, ConnectionType, path);
            ValidateArray(checks, path, false);
            if (DataItems == null) return;
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < DataItems.Count; i++)
            {
                var item = DataItems[i];
                if (item == null) continue;
                var child = $"{path}.DataItems[{i}]";
                item.ValidateChild(connection, checks, child);
                if (string.IsNullOrWhiteSpace(item.Name)) continue;
                if (names.TryGetValue(item.Name, out int first))
                    checks.Add(child + ".Name", $"名称 {item.Name} 与 {path}.DataItems[{first}].Name 重复。");
                else names.Add(item.Name, i);
            }
        }

        private void ValidateRead(PlcValidation checks, string path) => ValidateArray(checks, path, true);

        private void ValidateArray(PlcValidation checks, string path, bool checkIndexes)
        {
            if (DataItems == null || DataItems.Count == 0)
                checks.Add(path + ".DataItems", "数组至少需要一个子项。");
            else
            {
                for (int i = 0; i < DataItems.Count; i++)
                {
                    if (DataItems[i] == null) checks.Add($"{path}.DataItems[{i}]", "子项不能为空。");
                    else if (checkIndexes && DataItems[i].Index != i)
                        checks.Add($"{path}.DataItems[{i}].Index", "请先调用 InitializeDataItems() 初始化子项索引。");
                }
            }
            if (ConnectionType != null && !HasAddress)
                checks.Add(path + ".Addr", "需要数组地址。");
            else if (DataItems != null && DataItems.Count != 0)
                ValidateAddress(checks, path);
        }

        void IPlcNode.Bind(BasePlcConfig config, string propertyName)
        {
            if (DataItems == null || DataItems.Count == 0)
                throw new InvalidOperationException($"数组 {propertyName}.DataItems 至少需要一个 DataItem。");
            int missing = DataItems.FindIndex(item => item == null);
            if (missing >= 0)
                throw new InvalidOperationException($"数组 {propertyName}.DataItems[{missing}] 不能为空。");
            if (ConnectionType != null && !HasAddress)
                throw new InvalidOperationException($"数组 {propertyName} 缺少地址 Addr。");
            if (config.Connection?.Count > 0 || !string.IsNullOrWhiteSpace(ConnectionId))
                config.ResolveConnection(ConnectionId, ConnectionType, propertyName);
            ParentConfig = config;
            InitializeDataItems();
        }

        /// <summary>部分协议也允许给每个子项分别配置地址。</summary>
        protected virtual bool HasAddress => !string.IsNullOrWhiteSpace(Addr);

        /// <summary>连续写入允许写前缀，但不能超过配置的点位数量。</summary>
        protected bool CanWrite(T[] data) => data != null && data.Length > 0 &&
            DataItems != null && data.Length <= DataItems.Count;

        public void InitializeDataItems()
        {
            if (DataItems != null)
            {
                for (int i = 0; i < DataItems.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(DataItems[i].ConnectionId) &&
                        DataItems[i].ConnectionId != ConnectionId &&
                        (ParentConfig == null || ParentConfig.ResolveConnection(ConnectionId, ConnectionType, Name).Id != DataItems[i].ConnectionId))
                        throw new InvalidOperationException($"数组 {Name} 子项不能绑定其他连接。");
                    DataItems[i].ArrayConnectionId = ConnectionId;
                    DataItems[i].Index = i;
                    DataItems[i].ParentConfig = this.ParentConfig;
                }
            }
        }

        /// <summary>
        /// 读取值
        /// </summary>
        /// <returns></returns>
        public abstract T[] Read(ConnectInfo connection);

        /// <summary>
        /// 读取值（无参数，自动解析连接）
        /// </summary>
        /// <returns></returns>
        public virtual T[] Read()
        {
            var conn = ResolveConnection();
            return Read(conn);
        }

        /// <summary>
        /// 写入
        /// </summary>
        /// <param name="data"></param>
        public abstract bool Write(ConnectInfo connection, T[] data);

        /// <summary>
        /// 写入
        /// </summary>
        public bool Write(IEnumerable<T> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var arr = data as T[] ?? data.ToArray();
            var conn = ResolveConnection();
            return Write(conn, arr);
        }

        /// <summary>
        /// 解析连接信息
        /// </summary>
        /// <returns></returns>
        protected virtual ConnectInfo ResolveConnection()
        {
            if (ParentConfig == null) throw new InvalidOperationException("未设置点位 ParentConfig。");
            return ParentConfig.ResolveConnection(ConnectionId, ConnectionType, Name);
        }

        /// <summary>读取失败时抛出异常，供 TryRead 和异步采集区分故障与有效的默认值。</summary>
        protected virtual T[] ReadChecked(ConnectInfo connection) => Read(connection);

        /// <summary>读取指定连接。返回 false 时请忽略输出值，最后一次有效数据保持不变。</summary>
        public bool TryRead(ConnectInfo connection, out T[] value)
        {
            try
            {
                value = ReadChecked(connection);
                return true;
            }
            catch (Exception ex)
            {
                PlcLog.Failure(Logger, ex, "数组读取", connection?.Id, Name, Addr);
                OnReadError(ex);
                value = default(T[]);
                return false;
            }
        }

        /// <summary>使用配置的默认连接读取。配置错误由 ResolveConnection 抛出。</summary>
        public bool TryRead(out T[] value) => TryRead(ResolveConnection(), out value);

        /// <summary>解析绑定并读取一次，通过结果区分有效默认值、绑定、配置和通信错误。</summary>
        public PlcReadResult<T[]> ReadResult() =>
            PlcReadResult<T[]>.Read(ResolveConnection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>显式使用指定的连接，无需绑定父配置。</summary>
        public PlcReadResult<T[]> ReadResult(ConnectInfo connection) =>
            PlcReadResult<T[]>.Read(() => connection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>开始周期性采集，仅发布有效数据。</summary>
        public virtual void StartPolling(TimeSpan interval)
        {
            _polling.Start(interval, ReadAsync, OnDataReceived, ReportPollingError);
        }

        /// <summary>停止采集，丢弃尚未完成的轮询结果。</summary>
        public virtual void StopPolling() => _ = _polling.StopAsync();

        /// <summary>请求停止并等待在途读取和通知完成。</summary>
        public Task StopPollingAsync() => _polling.StopAsync();

        Task IPlcNode.StopPollingAsync() => Task.WhenAll(
            (DataItems ?? Enumerable.Empty<DataItem<T>>()).Select(item => item.StopPollingAsync())
                .Append(StopPollingAsync()));

        /// <summary>异步读取。通信失败时任务以异常结束。</summary>
        public virtual Task<T[]> ReadAsync()
        {
            if (_polling.IsSampling) return Task.FromResult(ReadChecked(ResolveConnection()));
            return Task.Run(() => ReadChecked(ResolveConnection()));
        }

        /// <summary>驱动返回完整数组。直接读取立即更新子项，轮询将在确认本轮仍有效后提交。</summary>
        protected internal T[] CacheRead(T[] value)
        {
            if (!_polling.IsSampling) UpdateDataItems(value);
            return value;
        }

        /// <summary>
        /// 处理接收到的数据
        /// </summary>
        /// <param name="newData"></param>
        protected virtual void OnDataReceived(T[] newData)
        {
            // Notifications describe the sample, even if a newer read owns a child cache.
            // Preserve the virtual hook. Only this call uses the poll's order, not
            // concurrent reads or reads from the child/parent notification callbacks.
            _pollUpdateThread = Thread.CurrentThread;
            try { UpdateDataItems(newData); }
            finally { _pollUpdateThread = null; }
            if (ArraysEqual(_lastData, newData)) return;
            var change = CreateArrayChangeInfo(_lastData, newData);
            _lastData = change.NewArray.ToArray();
            if (DataItems != null)
            {
                foreach (var item in DataItems)
                {
                    if (item.Index < 0 || item.Index >= _lastData.Length) continue;
                    try { item.NotifyIfChanged(_lastData[item.Index]); }
                    catch (Exception ex) { ReportPollingError(ex); }
                }
            }
            if (change.HasChanges) _arrayChangeInfoSubject.OnNext(change);
        }

        /// <summary>
        /// 处理读取错误
        /// </summary>
        /// <param name="error"></param>
        protected virtual void OnReadError(Exception error)
        {
        }

        private void ReportPollingError(Exception error)
        {
            PlcLog.Failure(Logger, error, "数组采集", ConnectionId, Name, Addr, ParentConfig);
            OnReadError(error);
        }

        /// <summary>
        /// 更新DataItems的数据
        /// </summary>
        /// <param name="data"></param>
        protected virtual void UpdateDataItems(T[] data)
        {
            if (DataItems == null || data == null) return;
            long order = _pollUpdateThread == Thread.CurrentThread ? _polling.PublicationOrder : 0;
            if (order == 0) order = CacheOrder.Next();
            foreach (var item in DataItems)
                if (item.Index >= 0 && item.Index < data.Length)
                    item.CommitData(data[item.Index], order);
        }

        /// <summary>
        /// 比较两个数组是否相等
        /// </summary>
        /// <param name="array1"></param>
        /// <param name="array2"></param>
        /// <returns></returns>
        protected virtual bool ArraysEqual(T[] array1, T[] array2)
        {
            if (array1 == null && array2 == null) return true;
            if (array1 == null || array2 == null) return false;
            if (array1.Length != array2.Length) return false;

            for (int i = 0; i < array1.Length; i++)
            {
                if (!EqualityComparer<T>.Default.Equals(array1[i], array2[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 创建数组变化信息
        /// </summary>
        /// <param name="oldArray">旧数组</param>
        /// <param name="newArray">新数组</param>
        /// <returns>变化信息</returns>
        protected virtual ArrayChangeInfo<T> CreateArrayChangeInfo(T[] oldArray, T[] newArray)
        {
            var changeInfo = new ArrayChangeInfo<T>
            {
                NewArray = newArray?.ToArray() ?? new T[0],
                Timestamp = DateTime.Now
            };

            if (oldArray == null) oldArray = new T[0];
            if (newArray == null) newArray = new T[0];

            // 检查长度变化
            int maxLength = Math.Max(oldArray.Length, newArray.Length);

            for (int i = 0; i < maxLength; i++)
            {
                T oldValue = i < oldArray.Length ? oldArray[i] : default(T);
                T newValue = i < newArray.Length ? newArray[i] : default(T);

                if (!EqualityComparer<T>.Default.Equals(oldValue, newValue))
                {
                    changeInfo.ChangedIndexes.Add(i);
                    changeInfo.ChangedValues.Add(newValue);
                    changeInfo.OldValues.Add(oldValue);
                }
            }

            return changeInfo;
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public virtual void Dispose()
        {
            StopPolling();
            _polling.Dispose(_arrayChangeInfoSubject.Dispose);
        }
    }
}
