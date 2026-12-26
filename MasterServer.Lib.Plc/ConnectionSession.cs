using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace MasterServer.Lib.Plc
{
    // The configuration object owns the session. IDs need only be unique within that configuration.
    internal sealed class ConnectionSession
    {
        private readonly object _gate = new object();
        private readonly LinkedList<object> _turns = new LinkedList<object>();
        internal bool QueueOperations { get; set; }
        internal int PendingOperations { get { lock (_turns) return _turns.Count; } }
        private object _endpoint;
        private object _client;
        private Func<bool> _alive;
        private Action _close;
        private ExceptionDispatchInfo _failure;
        private long _failedAt;

        // The public Connect API is synchronous. Do not let an SDK continuation wait on a blocked UI thread.
        internal static void OpenSynchronously(Func<Task> open)
        {
            var task = SynchronizationContext.Current == null && TaskScheduler.Current == TaskScheduler.Default
                ? open() : Task.Run(open);
            task.GetAwaiter().GetResult();
        }

        public bool Connected(object endpoint)
        {
            lock (_gate)
            {
                if (!Equals(_endpoint, endpoint) || _client == null) return false;
                try { return _alive(); }
                catch (Exception ex)
                {
                    Fail(ex);
                    return false;
                }
            }
        }

        public T Connect<T>(object endpoint, double retrySeconds, Func<ConnectionHandle<T>> open)
            where T : class
        {
            lock (_gate)
            {
                if (!Equals(_endpoint, endpoint))
                {
                    Reset();
                    _endpoint = endpoint;
                }

                if (_failure != null && (Stopwatch.GetTimestamp() - _failedAt) / (double)Stopwatch.Frequency < retrySeconds)
                    _failure.Throw();

                try
                {
                    if (_client != null && _alive()) return (T)_client;
                    Reset();
                    var handle = open();
                    _client = handle.Client;
                    _close = handle.Close;
                    _alive = handle.Alive;
                    if (_client == null || !_alive()) throw new IOException("PLC 未建立连接。");
                    return handle.Client;
                }
                catch (Exception error)
                {
                    Fail(error);
                    throw;
                }
            }
        }

        // Hold the same gate for the whole operation, including all blocks of a write.
        public TResult Execute<TResult>(Func<TResult> operation)
        {
            // 连续读段可能在刚释放会话时反复抢先。分组连接按入队次序轮转，
            // 同一线程在一次操作内的嵌套读写仍可重入，避免等待自身。
            if (!QueueOperations || Monitor.IsEntered(_gate)) return ExecuteLocked(operation);

            LinkedListNode<object> turn;
            lock (_turns) turn = _turns.AddLast(operation);
            try
            {
                lock (_turns)
                    while (_turns.First != turn) Monitor.Wait(_turns);

                return ExecuteLocked(operation);
            }
            finally
            {
                // SDK 失败或等待被中断时也移除本次请求。排队锁不覆盖 I/O。
                lock (_turns)
                {
                    _turns.Remove(turn);
                    if (_turns.Count != 0) Monitor.PulseAll(_turns);
                }
            }
        }

        private TResult ExecuteLocked<TResult>(Func<TResult> operation)
        {
            lock (_gate)
            {
                try { return operation(); }
                catch (Exception error) when (_client != null && !(error is ArgumentException) &&
                    !(error is FormatException) && !(error is NotSupportedException))
                {
                    Fail(error);
                    throw;
                }
            }
        }

        private void Fail(Exception error)
        {
            try { Reset(); }
            catch (Exception cleanup) { Trace.TraceError(cleanup.ToString()); }
            _failure = ExceptionDispatchInfo.Capture(error);
            _failedAt = Stopwatch.GetTimestamp();
        }

        private void Reset()
        {
            var close = _close;
            _client = null;
            _close = null;
            _alive = null;
            _failure = null;
            close?.Invoke();
        }

        public void Disconnect()
        {
            lock (_gate) Reset();
        }
    }

    internal sealed class ConnectionHandle<T> where T : class
    {
        public T Client { get; }
        public Func<bool> Alive { get; }
        public Action Close { get; }

        public ConnectionHandle(T client, Func<bool> alive, Action close)
        {
            Client = client;
            Alive = alive;
            Close = close;
        }
    }

    internal sealed class ConnectionManager<TInfo, TClient> where TInfo : ConnectInfo where TClient : class
    {
        private readonly Func<TInfo, object> _identity;
        private readonly Func<TInfo, ConnectionHandle<TClient>> _open;
        private readonly ConcurrentDictionary<ConnectionSession, byte> _active =
            new ConcurrentDictionary<ConnectionSession, byte>();

        public ConnectionManager(Func<TInfo, object> identity, Func<TInfo, ConnectionHandle<TClient>> open)
        {
            _identity = identity;
            _open = open;
        }

        private object Endpoint(TInfo info) => (info.Id, info.Address, info.TimeOut, _identity(info));

        public bool Connected(TInfo info) => info.Session.Connected(Endpoint(info));

        public TClient Connect(TInfo info)
        {
            var session = info.Session;
            return session.Connect(Endpoint(info), info.ReConnectSeconds, () =>
            {
                _active.TryAdd(session, 0);
                ConnectionHandle<TClient> handle;
                try { handle = _open(info); }
                catch
                {
                    _active.TryRemove(session, out _);
                    throw;
                }
                return new ConnectionHandle<TClient>(handle.Client, handle.Alive, () =>
                {
                    _active.TryRemove(session, out _);
                    handle.Close();
                });
            });
        }

        public TResult Execute<TResult>(TInfo info, Func<TClient, TResult> operation) =>
            info.Session.Execute(() => operation(Connect(info)));

        public void DisconnectAll()
        {
            foreach (var session in _active.Keys)
            {
                try { session.Disconnect(); }
                catch (Exception error) { Trace.TraceError(error.ToString()); }
            }
        }
    }
}
