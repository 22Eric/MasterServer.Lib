using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc
{
    /// <summary>一项配置错误，包含出错位置和原因。</summary>
    public sealed class PlcConfigError
    {
        internal PlcConfigError(string path, string message)
        {
            Path = path;
            Message = message;
        }

        /// <summary>配置属性路径，列表下标从零开始，例如 Counts.DataItems[1].Name。</summary>
        public string Path { get; }
        /// <summary>错误原因与修正提示。</summary>
        public string Message { get; }
        /// <summary>合并配置路径与错误原因。</summary>
        /// <returns>便于显示的诊断文本。</returns>
        public override string ToString() => $"{Path}: {Message}";
    }

    /// <summary>XML 已解析但完整校验失败。请遍历 Errors 查看各项问题。</summary>
    public sealed class PlcConfigException : InvalidOperationException
    {
        internal PlcConfigException(IReadOnlyList<PlcConfigError> errors)
            : base(string.Join(Environment.NewLine, errors)) => Errors = errors;

        /// <summary>本次离线校验发现的配置问题。</summary>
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
