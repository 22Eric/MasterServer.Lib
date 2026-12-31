using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using MasterServer.Lib.Logging;
using Microsoft.Extensions.Logging;

namespace MasterServer.Lib.Plc
{
    /// <summary>连续点位数组的基类。读取推荐使用 ReadResult，变化通知请订阅 DataChanged。</summary>
    /// <typeparam name="T">数组元素的类型。</typeparam>
    public abstract class ArrayNode<T> : IDisposable, IPlcNode where T : struct
    {
        // Reactive相关字段
        private readonly Subject<ArrayChangeInfo<T>> _arrayChangeInfoSubject = new Subject<ArrayChangeInfo<T>>();

        private readonly Polling<T[]> _polling;
        private static readonly ILogger Logger = LogProvider.CreateLogger<ArrayNode<T>>();
        private T[] _lastData = new T[0];
        // 保留同步虚方法 UpdateDataItems 的签名。嵌套读写退出时恢复外层操作。
        [ThreadStatic]
        private static (ArrayNode<T> Owner, CacheUpdate Update, bool Write) _currentUpdate;

        /// <summary>创建未绑定的数组节点。</summary>
        protected ArrayNode()
        {
            _polling = new Polling<T[]>(update =>
            {
                if (DataItems == null) return;
                foreach (var item in DataItems) item?.CommitPollFailure(update);
            });
        }

        /// <summary>【推荐】按 DataItems 顺序取得各子项状态，不访问设备。各项分别取快照，无法保证整表同时采集。</summary>
        /// <returns>各子项的状态，未配置子项时返回空数组。</returns>
        public PlcPointState<T>[] GetStates() =>
            DataItems?.Select(item => item.GetState()).ToArray() ?? Array.Empty<PlcPointState<T>>();

        /// <summary>按名称精确匹配第一个子项，未找到时返回 null。重复名称可用 Validate 检查。</summary>
        /// <param name="name">子项名称，区分大小写。</param>
        public DataItem<T> this[string name]
        {
            get
            {
                return DataItems.FirstOrDefault(x => x.Name == name);
            }
        }

        /// <summary>数组类型，即元素类型对应的一维数组。</summary>
        [XmlIgnore]
        public Type ArrayDataType
        { get { return typeof(T[]); } }

        /// <summary>由配置绑定的父对象，供无参读写解析连接。</summary>
        [XmlIgnore]
        public BasePlcConfig ParentConfig { get; set; }

        /// <summary>所用连接的 Id，多连接时须明确指定且大小写一致。数组子项继承父数组的连接。</summary>
        [XmlAttribute]
        public string ConnectionId { get; set; }

        /// <summary>数组用途说明。</summary>
        [XmlAttribute]
        public string Desc { get; set; }

        /// <summary>供宿主读取的订阅标记。实际采集需调用 StartPolling。</summary>
        [XmlAttribute]
        public bool IsSubscribe { get; set; } = false;

        /// <summary>供界面使用的可见性标记。</summary>
        [XmlAttribute]
        public bool IsVisible { get; set; } = false;

        /// <summary>数组名称，用于业务识别与诊断。</summary>
        [XmlAttribute]
        public string Name { get; set; }

        /// <summary>连续读取的起始地址，格式由驱动决定。</summary>
        [XmlAttribute]
        public string Addr { get; set; }

        /// <summary>供宿主读取的间隔配置，默认 300 毫秒。使用时需将毫秒数转为 TimeSpan 再传给 <see cref="StartPolling(TimeSpan)"/>。</summary>
        [XmlAttribute]
        public int PollInterval { get; set; } = 300;

        /// <summary>按设备顺序排列的子项，至少填写一项。仅展示数组元素时可省略子项地址。</summary>
        [XmlElement("DataItem")]
        public List<DataItem<T>> DataItems { get; set; }

        /// <summary>数组元素数量，由 DataItems 的项数决定。</summary>
        [XmlIgnore]
        public int Length
        { get { return DataItems.Count; } }

        /// <summary>数组值变化时发布变化位置和完整数组。需要每轮采样时请订阅 Samples。</summary>
        [XmlIgnore]
        public IObservable<ArrayChangeInfo<T>> DataChanged => _arrayChangeInfoSubject.AsObservable();

        /// <summary>当前是否处于轮询状态。</summary>
        [XmlIgnore]
        public bool IsPolling => _polling.IsRunning;

        /// <summary>通知首次采样结果和后续质量变化。成功为 true，失败为 false。</summary>
        [XmlIgnore]
        public IObservable<bool> PollingQualityChanged => _polling.QualityChanged;

        /// <summary>【推荐】每轮数组采样都通知。先检查 IsGood，成功时按子项索引取 Value 中的值，失败时查看 Error。子项的 Samples 不转发此通知。</summary>
        [XmlIgnore]
        public IObservable<PollingSample<T[]>> Samples => _polling.Samples;

        /// <summary>【高级】驱动要求的连接类型。基类默认不限制类型。</summary>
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

        /// <summary>【高级】判断驱动是否已获得读取所需的起始地址。</summary>
        protected virtual bool HasAddress => !string.IsNullOrWhiteSpace(Addr);

        /// <summary>【高级】检查写入元素数量是否在配置范围内。</summary>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>至少写入一项且未超过子项总数时返回 true。</returns>
        protected bool CanWrite(T[] data) => data != null && data.Length > 0 &&
            DataItems != null && data.Length <= DataItems.Count;

        /// <summary>为子项分配索引和连接归属。独立创建数组时请在读写前调用，绑定配置时自动执行。</summary>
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

        /// <summary>【兼容】同步读取数组，通信失败时可能抛异常或返回空数组。推荐使用 <see cref="ArrayNode{T}.ReadResult(ConnectInfo)"/> 区分成功与失败。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public abstract T[] Read(ConnectInfo connection);

        /// <summary>【兼容】同步读取数组，通信失败时可能抛异常或返回空数组。推荐使用 <see cref="ArrayNode{T}.ReadResult()"/> 区分成功与失败。</summary>
        /// <returns>读取值，请勿仅凭返回值判断通信状态。</returns>
        public virtual T[] Read()
        {
            var conn = ResolveConnection();
            return Read(conn);
        }

        /// <summary>将从起始位置开始的连续数据写入设备。绑定或通信错误可能抛出异常。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public abstract bool Write(ConnectInfo connection, T[] data);

        /// <summary>将从起始位置开始的连续数据写入设备。绑定或通信错误可能抛出异常。</summary>
        /// <param name="data">从起始位置连续写入的数据，数量应在 1 到数组长度之间。</param>
        /// <returns>驱动报告写入成功时返回 true。</returns>
        public bool Write(IEnumerable<T> data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var arr = data as T[] ?? data.ToArray();
            var conn = ResolveConnection();
            return Write(conn, arr);
        }

        /// <summary>根据父配置和连接标识解析设备，未绑定或协议不匹配时抛出异常。</summary>
        /// <returns>匹配的设备连接。</returns>
        protected virtual ConnectInfo ResolveConnection()
        {
            if (ParentConfig == null) throw new InvalidOperationException("未设置点位 ParentConfig。");
            return ParentConfig.ResolveConnection(ConnectionId, ConnectionType, Name);
        }

        /// <summary>【高级】执行一次读取。驱动失败时应抛出异常，供 ReadResult、TryRead 和轮询识别。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>本次成功读取的值。</returns>
        protected virtual T[] ReadChecked(ConnectInfo connection) => Read(connection);

        /// <summary>【推荐】使用指定连接读取，只需判断成功与否时使用。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <param name="value">成功时接收读数，失败时为类型默认值。</param>
        /// <returns>读取成功时返回 true，失败时忽略输出值。</returns>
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

        /// <summary>【推荐】使用已绑定连接读取。解析连接失败仍会抛出异常。只需判断成功与否时使用。</summary>
        /// <param name="value">成功时接收读数，失败时为类型默认值。</param>
        /// <returns>读取成功时返回 true，失败时忽略输出值。</returns>
        public bool TryRead(out T[] value) => TryRead(ResolveConnection(), out value);

        /// <summary>【推荐】使用已绑定的连接读取一次，区分有效值、绑定错误、配置错误、超时和其他通信故障。</summary>
        /// <returns>先检查 IsSuccess，成功时取 Value，失败时查看 Failure 和 Error。</returns>
        public PlcReadResult<T[]> ReadResult() =>
            PlcReadResult<T[]>.Read(ResolveConnection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>【推荐】使用显式连接读取一次，区分有效值、绑定错误、配置错误、超时和其他通信故障。</summary>
        /// <param name="connection">显式指定的匹配协议的设备连接。</param>
        /// <returns>先检查 IsSuccess，成功时取 Value，失败时查看 Failure 和 Error。</returns>
        public PlcReadResult<T[]> ReadResult(ConnectInfo connection) =>
            PlcReadResult<T[]>.Read(() => connection, ConnectionType, ValidateRead, ReadChecked);

        /// <summary>
        /// 按数组轮询，每轮读取和通知完成后再等待指定间隔。实际刷新周期还包括排队、通信和回调耗时。
        /// 启用 <see cref="ConnectInfo.AutoGroupPolling"/> 后可与相邻同类型点位或数组共享读取。
        /// 请订阅数组的 <see cref="Samples"/> 判断本轮质量，无需为各子项另启轮询。
        /// </summary>
        /// <param name="interval">每轮结束后的等待时间，至少一毫秒且总毫秒数不超过 Int32 上限。</param>
        public virtual void StartPolling(TimeSpan interval)
        {
            _polling.Start(interval, ReadAsync, OnDataReceived, ReportPollingError, CreatePollRange, Slice);
        }

        internal virtual PollRange CreatePollRange() => null;

        object IPlcNode.ReadbackAddress => ReadbackAddress;
        internal virtual object ReadbackAddress => Addr;

        private static T[] Slice(Array values, int offset, int count)
        {
            if (values.Length == count) return (T[])values;
            var copy = new T[count];
            Array.Copy(values, offset, copy, 0, count);
            return copy;
        }

        /// <summary>请求停止轮询。若需等待在途操作完成，请使用 StopPollingAsync。</summary>
        public virtual void StopPolling() => _ = _polling.StopAsync();

        /// <summary>【推荐】停止轮询并等待在途读写和通知结束，请在采样回调外等待。</summary>
        /// <returns>轮询停止后完成的任务。</returns>
        public Task StopPollingAsync() => _polling.StopAsync();

        Task IPlcNode.StopPollingAsync() => Task.WhenAll(
            (DataItems ?? Enumerable.Empty<DataItem<T>>()).Select(item => item.StopPollingAsync())
                .Append(StopPollingAsync()));

        /// <summary>异步读取一次，读取失败时等待任务会抛出异常。</summary>
        /// <returns>成功时提供本次读数的任务。</returns>
        public virtual Task<T[]> ReadAsync()
        {
            if (_polling.IsSampling) return Task.FromResult(ReadChecked(ResolveConnection()));
            return Task.Run(() => ReadChecked(ResolveConnection()));
        }

        /// <summary>【高级】驱动成功读取后提交缓存。轮询期间由采集流程确认样本有效后提交。</summary>
        /// <param name="value">本次读取的数据。</param>
        /// <returns>原样返回传入的读数。</returns>
        protected internal T[] CacheRead(T[] value) => CacheRead(value, CaptureRead(null));

        internal CacheUpdate CaptureRead(ConnectInfo connection) => _polling.CaptureRead(connection);

        internal T[] CacheRead(T[] value, CacheUpdate update)
        {
            if (update.Order != 0) ApplyUpdate(value, update, false);
            return value;
        }

        internal void CommitWrite(T[] data, ConnectInfo connection, bool updateCache)
        {
            var update = new CacheUpdate(connection);
            if (updateCache) ApplyUpdate(data, update, true);
            else
                foreach (var item in DataItems)
                    if (item.Index >= 0 && item.Index < data.Length)
                        item.CommitWrite(data[item.Index], update, this, false);
        }

        private void ApplyUpdate(T[] data, CacheUpdate update, bool write)
        {
            var previous = _currentUpdate;
            _currentUpdate = (this, update, write);
            try { UpdateDataItems(data); }
            finally { _currentUpdate = previous; }
        }

        /// <summary>【高级】处理成功的轮询读数，更新缓存并按变化情况通知订阅者。</summary>
        /// <param name="newData">本轮成功读取的数据。</param>
        protected virtual void OnDataReceived(T[] newData)
        {
            // Notifications describe the sample, even if a newer read owns a child cache.
            var update = _polling.Publication;
            ApplyUpdate(newData, update.Order == 0 ? new CacheUpdate(null) : update, false);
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

        /// <summary>【高级】处理读取异常的扩展点，默认不作处理。</summary>
        /// <param name="error">驱动或采集过程报告的异常。</param>
        protected virtual void OnReadError(Exception error)
        {
        }

        private void ReportPollingError(Exception error)
        {
            PlcLog.Failure(Logger, error, "数组采集", ConnectionId, Name, Addr, ParentConfig);
            OnReadError(error);
        }

        /// <summary>【高级】按子项索引更新缓存，忽略超出本次数据范围的子项。驱动直接调用只更新本地缓存，成功读取请使用 CacheRead。</summary>
        /// <param name="data">本次读取的数据。</param>
        protected virtual void UpdateDataItems(T[] data)
        {
            if (DataItems == null || data == null) return;
            bool scoped = ReferenceEquals(_currentUpdate.Owner, this);
            var update = scoped ? _currentUpdate.Update : new CacheUpdate(null);
            foreach (var item in DataItems)
            {
                if (item.Index < 0 || item.Index >= data.Length) continue;
                if (!scoped) item.CommitLocal(data[item.Index], update.Order);
                else if (_currentUpdate.Write) item.CommitWrite(data[item.Index], update, this, true);
                else item.CommitRead(data[item.Index], update, this);
            }
        }

        /// <summary>【高级】按位置比较数组元素。</summary>
        /// <param name="array1">参与比较的第一个数组。</param>
        /// <param name="array2">参与比较的第二个数组。</param>
        /// <returns>两个数组内容相同时返回 true。</returns>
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

        /// <summary>【高级】逐项比较两次数组读数并记录变化。</summary>
        /// <param name="oldArray">上次采样的数据。</param>
        /// <param name="newArray">本次采样的数据。</param>
        /// <returns>包含变化位置、旧值和新值的变化信息。</returns>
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

        /// <summary>停止采集并释放通知资源。共享连接由父配置或连接的所有者关闭。</summary>
        public virtual void Dispose()
        {
            StopPolling();
            _polling.Dispose(_arrayChangeInfoSubject.Dispose);
        }
    }
}
