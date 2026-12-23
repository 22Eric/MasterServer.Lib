using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace MasterServer.Lib.Logging
{
    /// <summary>提供当前宿主的日志工厂。工厂由创建它的宿主负责释放。</summary>
    public static class LogProvider
    {
        private static FactoryState _state = new FactoryState(NullLoggerFactory.Instance);

        public static ILoggerFactory Factory => Volatile.Read(ref _state).Factory;

        public static void SetLoggerFactory(ILoggerFactory factory) =>
            Interlocked.Exchange(ref _state, new FactoryState(factory ?? NullLoggerFactory.Instance));

        /// <summary>仅当指定工厂仍为当前工厂时清除引用，避免旧宿主关闭时覆盖新宿主。</summary>
        public static bool TryResetLoggerFactory(ILoggerFactory expected)
        {
            var state = Volatile.Read(ref _state);
            if (!ReferenceEquals(state.Factory, expected)) return false;
            return ReferenceEquals(Interlocked.CompareExchange(
                ref _state, new FactoryState(NullLoggerFactory.Instance), state), state);
        }

        public static ILogger<T> CreateLogger<T>() => new ForwardingLogger<T>(typeof(T));
        public static ILogger CreateLogger(Type type) =>
            new ForwardingLogger<object>(type ?? throw new ArgumentNullException(nameof(type)));
        public static ILogger CreateLogger(string categoryName) =>
            new ForwardingLogger<object>(categoryName ?? throw new ArgumentNullException(nameof(categoryName)));

        // Keep cached loggers with their factory so long-lived PLC points never pin an old factory.
        private sealed class FactoryState
        {
            private readonly ConcurrentDictionary<object, ILogger> _loggers = new ConcurrentDictionary<object, ILogger>();
            private readonly Func<object, ILogger> _create;

            public FactoryState(ILoggerFactory factory)
            {
                Factory = factory;
                _create = key => key is Type type ? factory.CreateLogger(type) : factory.CreateLogger((string)key);
            }

            public ILoggerFactory Factory { get; }
            public ILogger Get(object category) => _loggers.GetOrAdd(category, _create);
        }

        private sealed class ForwardingLogger<T> : ILogger<T>
        {
            private readonly object _category;
            public ForwardingLogger(object category) => _category = category;
            private ILogger Current => Volatile.Read(ref _state).Get(_category);

            public IDisposable BeginScope<TState>(TState state) => Current.BeginScope(state);
            public bool IsEnabled(LogLevel logLevel) => Current.IsEnabled(logLevel);
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
                Func<TState, Exception, string> formatter) =>
                Current.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}
