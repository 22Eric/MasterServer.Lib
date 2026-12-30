using System;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;

namespace MasterServer.Lib.Plc
{
    /// <summary>一次轮询样本，包含采样时间、读取值和错误。</summary>
    /// <typeparam name="T">采样值类型。</typeparam>
    public sealed class PollingSample<T>
    {
        internal PollingSample(T value, Exception error, DateTimeOffset completed)
        {
            Value = value;
            Error = error;
            ReadCompletedAt = completed;
            Timestamp = DateTimeOffset.UtcNow;
        }

        /// <summary>本轮读数。仅在 IsGood 为 true 时使用。</summary>
        public T Value { get; }
        /// <summary>本轮失败时的异常，成功时为空。</summary>
        public Exception Error { get; }
        /// <summary>本轮读取是否成功，与数值是否发生变化无关。</summary>
        public bool IsGood => Error == null;
        /// <summary>主机完成本轮读取尝试的 UTC 时间。同一共享段的样本一致。判断最近成功读取时间时仅使用 IsGood 为 true 的样本。</summary>
        public DateTimeOffset ReadCompletedAt { get; }
        /// <summary>创建本样本时的 UTC 时间，可能因前序同步回调晚于 ReadCompletedAt。</summary>
        public DateTimeOffset Timestamp { get; }
    }

    // An array and its individual children share the same ordering domain.
    internal static class CacheOrder
    {
        private static long _next;
        internal static long Next() => Interlocked.Increment(ref _next);
    }

    internal sealed class Polling<T>
    {
        private readonly Subject<bool> _quality = new Subject<bool>();
        private readonly Subject<PollingSample<T>> _samples = new Subject<PollingSample<T>>();
        private readonly object _gate = new object();
        private CancellationTokenSource _current;
        private Task _tail = Task.CompletedTask;
        private bool _disposed;

        // The protected notification hooks run synchronously, once per completed read.
        internal CacheUpdate Publication { get; private set; }
        private readonly Action<CacheUpdate> _failed;
        private ConnectInfo _samplingConnection;

        internal Polling(Action<CacheUpdate> failed) => _failed = failed;

        internal CacheUpdate CaptureRead(ConnectInfo connection)
        {
            if (!IsSampling) return new CacheUpdate(connection);
            _samplingConnection = connection;
            return default;
        }

        // Keep the virtual ReadAsync entry point, but stage built-in reads until cancellation is checked.
        private static readonly AsyncLocal<Polling<T>> Reader = new AsyncLocal<Polling<T>>();
        public bool IsSampling => Reader.Value == this;
        public IObservable<bool> QualityChanged => _quality.DistinctUntilChanged();
        public IObservable<PollingSample<T>> Samples => _samples.AsObservable();
        public bool IsRunning { get { lock (_gate) return _current != null; } }

        public void Start(TimeSpan interval, Func<Task<T>> read, Action<T> publish, Action<Exception> report,
            Func<PollRange> createRange, Func<Array, int, int, T> slice)
        {
            if (interval.TotalMilliseconds < 1 || interval.TotalMilliseconds > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(interval));

            lock (_gate)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(Polling<T>));
                _current?.Cancel();
                var source = _current = new CancellationTokenSource();
                _tail = RunAsync(_tail, source, interval, read, publish, report, createRange, slice);
            }
        }

        private async Task RunAsync(Task previous, CancellationTokenSource source, TimeSpan interval,
            Func<Task<T>> read, Action<T> publish, Action<Exception> report,
            Func<PollRange> createRange, Func<Array, int, int, T> slice)
        {
            var token = source.Token;
            try
            {
                try { await previous.ConfigureAwait(false); }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
                if (token.IsCancellationRequested) return;

                PollRange range = null;
                try { range = createRange(); }
                catch (InvalidOperationException) { /* 未绑定时沿用逐轮报告错误的读取路径。 */ }
                if (range != null)
                {
                    var context = ExecutionContext.Capture();
                    range.Publish = (values, offset, order, error, completed) =>
                    {
                        // 禁止流动时使用共享任务的空上下文。每轮独立运行，回调修改不会传给其他成员。
                        var current = context?.CreateCopy() ?? ExecutionContext.Capture();
                        ExecutionContext.Run(current, _ =>
                            Deliver(token, new CacheUpdate(range.Connection, order, completed),
                                error == null ? slice(values, offset, range.Count) : default(T),
                                error, publish, report), null);
                    };
                    await PollingGroup.JoinAsync(range, interval, token).ConfigureAwait(false);
                    return;
                }

                await Task.Run(async () =>
                {
                    while (!token.IsCancellationRequested)
                    {
                        T value = default(T);
                        Exception error = null;
                        long order = CacheOrder.Next();
                        Reader.Value = this;
                        try { value = await read().ConfigureAwait(false); }
                        catch (Exception ex) { error = ex; }
                        finally { Reader.Value = null; }
                        var update = new CacheUpdate(_samplingConnection, order, DateTimeOffset.UtcNow);
                        _samplingConnection = null;
                        Deliver(token, update, value, error, publish, report);
                        await Task.Delay(interval, token).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                lock (_gate)
                {
                    if (_current == source) _current = null;
                    source.Dispose();
                }
            }
        }

        private void Deliver(CancellationToken token, CacheUpdate update, T value, Exception error,
            Action<T> publish, Action<Exception> report)
        {
            if (token.IsCancellationRequested) return;
            try { _quality.OnNext(error == null); }
            catch (Exception ex) { report(ex); }
            if (token.IsCancellationRequested) return;
            try
            {
                if (_samples.HasObservers)
                {
                    var snapshot = value is Array array ? (T)(object)array.Clone() : value;
                    _samples.OnNext(new PollingSample<T>(snapshot, error, update.Completed));
                }
            }
            catch (Exception ex) { report(ex); }
            if (token.IsCancellationRequested) return;
            if (error != null)
            {
                _failed(update);
                report(error);
            }
            else
            {
                Publication = update;
                try { publish(value); }
                catch (Exception ex) { report(ex); }
                finally { Publication = default; }
            }
        }

        public Task StopAsync()
        {
            lock (_gate)
            {
                _current?.Cancel();
                _current = null;
                return _tail;
            }
        }

        public void Dispose(Action release)
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _tail = ReleaseAsync(StopAsync(), release);
            }
        }

        private async Task ReleaseAsync(Task stopped, Action release)
        {
            try { await stopped.ConfigureAwait(false); }
            finally
            {
                _quality.Dispose();
                _samples.Dispose();
                release();
            }
        }
    }
}
