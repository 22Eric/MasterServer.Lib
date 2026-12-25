using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc
{
    /// <summary>一个配置错误。Path 使用配置属性名及从零开始的索引。</summary>
    public sealed class PlcConfigError
    {
        internal PlcConfigError(string path, string message)
        {
            Path = path;
            Message = message;
        }

        public string Path { get; }
        public string Message { get; }
        public override string ToString() => $"{Path}: {Message}";
    }

    /// <summary>XML 已解析，但配置未通过完整校验。</summary>
    public sealed class PlcConfigException : InvalidOperationException
    {
        internal PlcConfigException(IReadOnlyList<PlcConfigError> errors)
            : base(string.Join(Environment.NewLine, errors)) => Errors = errors;

        public IReadOnlyList<PlcConfigError> Errors { get; }
    }

    internal sealed class PlcValidation
    {
        private readonly List<PlcConfigError> _errors = new List<PlcConfigError>();
        internal bool HasErrors => _errors.Count != 0;
        internal IReadOnlyList<PlcConfigError> Errors => _errors.AsReadOnly();

        internal void Add(string path, string reason) => _errors.Add(new PlcConfigError(path, reason));

        internal void CheckConnection(ConnectInfo connection, string path)
        {
            double retry = connection.ReConnectSeconds;
            if (retry < 0 || double.IsNaN(retry) || double.IsInfinity(retry))
                Add(path + ".ReConnectSeconds", "重试间隔应为非负有限数。");
            connection.ValidateSettings(this, path);
        }

        internal void CheckNetwork(ConnectInfo connection, int port, string path)
        {
            if (string.IsNullOrWhiteSpace(connection.Address))
                Add(path + ".Address", "需要设备地址。");
            if (port < 1 || port > 65535)
                Add(path + ".Port", "端口范围为 1 至 65535。");
        }

        internal ConnectInfo FindConnection(BasePlcConfig config, string id, Type expected, string path)
        {
            try { return config.ResolveConnection(id, expected, path); }
            catch (InvalidOperationException error)
            {
                Add(path + ".ConnectionId", error.Message);
                return null;
            }
        }
    }
}
