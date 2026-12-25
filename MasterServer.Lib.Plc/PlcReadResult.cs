using System;
using System.Net.Sockets;

namespace MasterServer.Lib.Plc
{
    /// <summary>读取失败阶段。先检查结果的 IsSuccess，再按此分类处理失败。</summary>
    public enum PlcReadFailure
    {
        /// <summary>读取成功，可以使用返回值。</summary>
        None,
        /// <summary>找不到匹配的连接、点位未绑定或连接协议不符。</summary>
        Binding,
        /// <summary>连接参数、点位地址或数组结构未通过读取前检查。</summary>
        Configuration,
        /// <summary>读取时识别到超时异常或套接字超时。</summary>
        Timeout,
        /// <summary>其他驱动、传输或响应解码异常，详见结果的 Error。</summary>
        Communication
    }

    /// <summary>单次读取的结果。先判断 IsSuccess，再取 Value 或查看 Failure 和 Error。</summary>
    /// <typeparam name="T">单点或数组的读取结果类型。</typeparam>
    public sealed class PlcReadResult<T>
    {
        private PlcReadResult(T value, PlcReadFailure failure, Exception error)
        {
            Value = value;
            Failure = failure;
            Error = error;
        }

        /// <summary>是否读取成功。有效的零值或 false 也表示成功。</summary>
        public bool IsSuccess => Failure == PlcReadFailure.None;
        /// <summary>成功时的读取值。失败时为类型默认值，请忽略。</summary>
        public T Value { get; }
        /// <summary>失败阶段，成功时为 None。</summary>
        public PlcReadFailure Failure { get; }
        /// <summary>失败时捕获的异常，成功时为空。</summary>
        public Exception Error { get; }

        internal static PlcReadResult<T> Read(Func<ConnectInfo> resolve, Type expected,
            Action<PlcValidation, string> validate, Func<ConnectInfo, T> read)
        {
            var stage = PlcReadFailure.Binding;
            try
            {
                var connection = resolve();
                if (connection == null || (expected != null && !expected.IsInstanceOfType(connection)))
                    throw new InvalidOperationException("未提供匹配的连接。");

                stage = PlcReadFailure.Configuration;
                var checks = new PlcValidation();
                checks.CheckConnection(connection, "Connection");
                validate(checks, "Point");
                if (checks.HasErrors) throw new PlcConfigException(checks.Errors);

                stage = PlcReadFailure.Communication;
                return new PlcReadResult<T>(read(connection), PlcReadFailure.None, null);
            }
            catch (Exception error)
            {
                if (stage == PlcReadFailure.Communication && IsTimeout(error))
                    stage = PlcReadFailure.Timeout;
                return new PlcReadResult<T>(default(T), stage, error);
            }
        }

        private static bool IsTimeout(Exception error)
        {
            for (var cause = error; cause != null; cause = cause.InnerException)
            {
                if (cause is TimeoutException ||
                    (cause is SocketException socket && socket.SocketErrorCode == SocketError.TimedOut))
                    return true;
            }
            return false;
        }
    }
}
