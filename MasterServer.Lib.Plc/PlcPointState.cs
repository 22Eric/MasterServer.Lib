using System;

namespace MasterServer.Lib.Plc
{
    /// <summary>当前点位缓存的来源，独立于最近成功读取和写入记录。</summary>
    public enum PlcDataSource
    {
        /// <summary>尚未设置缓存。</summary>
        None,
        /// <summary>直接对 Data 赋值或驱动在读写流程外更新数组缓存。</summary>
        Local,
        /// <summary>成功读取设备，包含手动读取和轮询。</summary>
        Read,
        /// <summary>驱动写入成功后更新缓存，仍需读回核对。</summary>
        Write
    }

    /// <summary>最近成功读数在指定时刻的新鲜程度。</summary>
    public enum PlcFreshness
    {
        /// <summary>尚无成功读数。</summary>
        Unread,
        /// <summary>成功读数仍在有效期内。</summary>
        Fresh,
        /// <summary>成功读数已到期，或主机时钟回退到读取之前。</summary>
        Expired
    }

    /// <summary>最近一次驱动报告成功的写入，与随后首次有效读回的比较结果。</summary>
    public enum PlcWriteReadback
    {
        /// <summary>尚无成功写入记录。</summary>
        None,
        /// <summary>等待同一连接实例、同一节点的后续成功读取。</summary>
        Pending,
        /// <summary>首次读回与写入值相等，无法由此判断设备是否已执行相关动作。</summary>
        Matched,
        /// <summary>首次读回与写入值不相等。</summary>
        Mismatched
    }

    /// <summary>单点或数组子项的状态快照。时间均为主机 UTC 时间。引用类型的值按引用复制。</summary>
    /// <typeparam name="T">点位或数组元素的类型。</typeparam>
    public struct PlcPointState<T>
    {
        /// <summary>获取快照时的本地缓存，来源见 Source。</summary>
        public T Data { get; internal set; }
        /// <summary>当前缓存的来源。</summary>
        public PlcDataSource Source { get; internal set; }
        /// <summary>最近成功读取的值，仅在 LastReadAt 有值时有效。</summary>
        public T LastReadValue { get; internal set; }
        /// <summary>最近成功读取的完成时间，尚未成功时为空。</summary>
        public DateTimeOffset? LastReadAt { get; internal set; }
        /// <summary>最近提交的轮询尝试结束时间，包括失败和父数组轮询。尚无轮询时为空。</summary>
        public DateTimeOffset? LastPollAt { get; internal set; }
        /// <summary>最近提交的轮询是否成功。尚无轮询时为空，手动读写不改变该结果。</summary>
        public bool? LastPollSucceeded { get; internal set; }
        /// <summary>最近成功写入的请求值，仅在 LastWriteAt 有值时有效。</summary>
        public T LastWriteValue { get; internal set; }
        /// <summary>最近一次驱动报告写入成功的时间，尚未成功时为空。</summary>
        public DateTimeOffset? LastWriteAt { get; internal set; }
        /// <summary>最近成功写入的首次读回结果。使用类型默认相等比较，不触发额外读写。</summary>
        public PlcWriteReadback WriteReadback { get; internal set; }
        /// <summary>首次读回值，仅在 ReadbackAt 有值时有效。</summary>
        public T ReadbackValue { get; internal set; }
        /// <summary>最近成功写入后首次有效读回的完成时间，等待读回时为空。</summary>
        public DateTimeOffset? ReadbackAt { get; internal set; }

        /// <summary>【推荐】按最近成功读数判断新鲜度。失败、写入和本地赋值不会延长有效期。</summary>
        /// <param name="maxAge">业务允许的有效时长，必须大于零。达到该时长即过期。</param>
        /// <param name="now">判断时刻，省略时使用主机当前 UTC 时间。</param>
        /// <returns>未读取、有效或已过期。此结果不代表当前通信质量。</returns>
        public PlcFreshness GetFreshness(TimeSpan maxAge, DateTimeOffset? now = null)
        {
            if (maxAge <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maxAge));
            if (!LastReadAt.HasValue) return PlcFreshness.Unread;
            var age = (now ?? DateTimeOffset.UtcNow) - LastReadAt.Value;
            return age >= TimeSpan.Zero && age < maxAge ? PlcFreshness.Fresh : PlcFreshness.Expired;
        }
    }

    // 一次数组操作的全部子项共用顺序和时间。轮询顺序在读取前分配，避免迟到的结果确认新写入。
    internal readonly struct CacheUpdate
    {
        internal readonly long Order;
        internal readonly DateTimeOffset Completed;
        internal readonly ConnectInfo Connection;
        internal readonly bool IsPoll;

        internal CacheUpdate(ConnectInfo connection, long order, DateTimeOffset completed)
        {
            Connection = connection;
            Order = order;
            Completed = completed;
            IsPoll = true;
        }

        internal CacheUpdate(ConnectInfo connection)
        {
            Connection = connection;
            Order = CacheOrder.Next();
            Completed = DateTimeOffset.UtcNow;
            IsPoll = false;
        }
    }
}
