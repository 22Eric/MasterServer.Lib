using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MasterServer.Lib.Plc
{
    // 驱动给出一个完整点位或数组。Start、Width 使用同一地址单位，Count、Limit 使用元素数。
    internal sealed class PollRange
    {
        internal readonly ConnectInfo Connection;
        internal readonly object Key;
        internal readonly int Start, Width, Count, Limit;
        internal readonly Func<int, Array> Read;
        internal Action<Array, int, long, Exception, DateTimeOffset> Publish;
        internal bool InFlight;
        internal readonly TaskCompletionSource<bool> Stopped =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        internal PollRange(ConnectInfo connection, object key, int start, int width, int count, int limit,
            Func<int, Array> read)
        {
            Connection = connection;
            Key = key;
            Start = start;
            Width = width;
            Count = count;
            Limit = limit;
            Read = read;
        }
    }

    // 同一连接、同一间隔共用一轮。成员锁只保护计划和停止状态，不能覆盖会话 I/O 或用户回调。
    internal sealed class PollingGroup
    {
        private readonly Dictionary<TimeSpan, PollingGroup> _groups;
        private readonly TimeSpan _interval;
        private readonly CancellationTokenSource _empty = new CancellationTokenSource();
        private readonly HashSet<PollRange> _members = new HashSet<PollRange>();
        private PollRange[][] _plan;

        private PollingGroup(Dictionary<TimeSpan, PollingGroup> groups, TimeSpan interval)
        {
            _groups = groups;
            _interval = interval;
        }

        internal static async Task JoinAsync(PollRange range, TimeSpan interval, CancellationToken token)
        {
            var groups = range.Connection.Groups;
            PollingGroup group;
            lock (groups)
            {
                if (!groups.TryGetValue(interval, out group))
                {
                    group = new PollingGroup(groups, interval);
                    groups.Add(interval, group);
                    // 共享任务不继承首个点位的日志作用域。各成员在发布时恢复自己的上下文。
                    if (ExecutionContext.IsFlowSuppressed()) _ = group.RunAsync();
                    else
                    {
                        using (ExecutionContext.SuppressFlow()) _ = group.RunAsync();
                    }
                }
                group._members.Add(range);
                group._plan = null;
            }

            using (token.Register(() => group.Remove(range)))
                await range.Stopped.Task.ConfigureAwait(false);
        }

        private void Remove(PollRange range)
        {
            lock (_groups)
            {
                if (!_members.Remove(range)) return;
                _plan = null;
                if (!range.InFlight) range.Stopped.TrySetResult(true);
                if (_members.Count == 0)
                {
                    _groups.Remove(_interval);
                    _empty.Cancel();
                }
            }
        }

        private async Task RunAsync()
        {
            var token = _empty.Token;
            try
            {
                // 仅首轮短暂等待连续的 StartPolling 调用，后续按完整轮次计时。
                await Task.Delay(10, token).ConfigureAwait(false);
                while (!token.IsCancellationRequested)
                {
                    ReadRound();
                    await Task.Delay(_interval, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally { _empty.Dispose(); }
        }

        private void ReadRound()
        {
            PollRange[][] plan;
            lock (_groups)
            {
                if (_plan == null)
                    _plan = _members.GroupBy(m => m.Key)
                        .Select(g => g.OrderBy(m => m.Start).ToArray()).ToArray();
                plan = _plan;
            }
            foreach (var area in plan)
                ReadArea(area);
        }

        // 调用方持有成员锁。正在等待读取的点位只等本段 I/O，不等其他点位的慢回调。
        private void Finish(PollRange item)
        {
            item.InFlight = false;
            if (!_members.Contains(item)) item.Stopped.TrySetResult(true);
        }

        private void ReadArea(PollRange[] area)
        {
            int next = 0;
            while (next < area.Length)
            {
                int begin = next++;
                var first = area[begin];
                int count = first.Count;
                lock (_groups)
                {
                    if (!_members.Contains(first)) continue;
                    first.InFlight = true;
                    while (next < area.Length)
                    {
                        var item = area[next];
                        if (item.Start != first.Start + count * first.Width ||
                            count + item.Count > first.Limit || !_members.Contains(item)) break;
                        item.InFlight = true;
                        count += item.Count;
                        next++;
                    }
                }

                // 每段单独进入驱动会话。后续段与写操作可在段间获得会话，回调可重入手动读取。
                long order = CacheOrder.Next();
                Array values = null;
                Exception error = null;
                try { values = first.Read(count); }
                catch (Exception ex) { error = ex; }
                var completed = DateTimeOffset.UtcNow;

                lock (_groups)
                {
                    for (int i = begin; i < next; i++) Finish(area[i]);
                }
                int offset = 0;
                for (int i = begin; i < next; i++)
                {
                    var item = area[i];
                    int index = offset;
                    offset += item.Count;
                    lock (_groups)
                    {
                        if (!_members.Contains(item)) continue;
                        item.InFlight = true;
                    }
                    try { item.Publish(values, index, order, error, completed); }
                    catch (Exception ex)
                    {
                        // 即使错误处理器自身抛错，也只结束当前点位。
                        item.Stopped.TrySetException(ex);
                        Remove(item);
                    }
                    finally { lock (_groups) Finish(item); }
                }
            }
        }
    }
}
