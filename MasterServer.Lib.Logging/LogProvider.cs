using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace MasterServer.Lib.Logging
{
    /// <summary>为应用提供可切换的日志工厂，工厂由创建者释放。</summary>
    public static class LogProvider
    {
        private static FactoryState _state = new FactoryState(NullLoggerFactory.Instance);

        /// <summary>当前工厂。未安装工厂时使用不输出日志的空工厂。</summary>
        public static ILoggerFactory Factory => Volatile.Read(ref _state).Factory;

        /// <summary>切换当前工厂，已创建的转发日志器也随之切换。不会释放原工厂。</summary>
        /// <param name="factory">由调用方管理的工厂，传入 null 时停用输出。</param>
        public static void SetLoggerFactory(ILoggerFactory factory) =>
            Interlocked.Exchange(ref _state, new FactoryState(factory ?? NullLoggerFactory.Instance));

        /// <summary>【推荐】仅当当前工厂仍为指定实例时解除绑定，防止旧宿主清除新宿主的配置。</summary>
        /// <param name="expected">期望解除绑定的工厂实例。</param>
        /// <returns>成功解除绑定时返回 true。</returns>
        public static bool TryResetLoggerFactory(ILoggerFactory expected)
        {
            var state = Volatile.Read(ref _state);
            if (!ReferenceEquals(state.Factory, expected)) return false;
            return ReferenceEquals(Interlocked.CompareExchange(
                ref _state, new FactoryState(NullLoggerFactory.Instance), state), state);
        }

        /// <summary>【推荐】用类型作为类别创建随宿主工厂切换的日志器。</summary>
        /// <typeparam name="T">用作日志类别的类型。</typeparam>
        /// <returns>指定类别的日志器。</returns>
        public static ILogger<T> CreateLogger<T>() => new ForwardingLogger<T>(typeof(T));
        /// <summary>使用运行时类型创建随宿主工厂切换的日志器。</summary>
        /// <param name="type">用作日志类别的类型。</param>
        /// <returns>指定类别的日志器。</returns>
        public static ILogger CreateLogger(Type type) =>
            new ForwardingLogger<object>(type ?? throw new ArgumentNullException(nameof(type)));
        /// <summary>按类别名创建随宿主工厂切换的日志器。</summary>
        /// <param name="categoryName">日志类别名称。</param>
        /// <returns>指定类别的日志器。</returns>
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
