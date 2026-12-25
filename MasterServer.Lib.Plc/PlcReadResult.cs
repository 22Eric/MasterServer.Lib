using System;
using System.Net.Sockets;

namespace MasterServer.Lib.Plc
{
    /// <summary>按失败阶段分类。Communication 包含驱动、传输和响应解码错误。</summary>
    public enum PlcReadFailure
    {
        None,
        Binding,
        Configuration,
        Timeout,
        Communication
    }

    /// <summary>一次显式读取的结果。只有 IsSuccess 为 true 时才能使用 Value，包括有效的 0 或 false。</summary>
    public sealed class PlcReadResult<T>
    {
        private PlcReadResult(T value, PlcReadFailure failure, Exception error)
        {
            Value = value;
            Failure = failure;
            Error = error;
        }

        public bool IsSuccess => Failure == PlcReadFailure.None;
        public T Value { get; }
        public PlcReadFailure Failure { get; }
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
