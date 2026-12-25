using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    internal interface IPlcNode
    {
        void Bind(BasePlcConfig config, string propertyName);
        void Validate(BasePlcConfig config, PlcValidation checks, string path);
        Task StopPollingAsync();
    }

    /// <summary>PLC 配置基类。</summary>
    public abstract class BasePlcConfig
    {
        [XmlElement("Connection")]
        public List<ConnectInfo> Connection { get; set; }

        private IEnumerable<(string Name, IPlcNode Node)> Nodes()
        {
            foreach (var property in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.CanRead && property.GetIndexParameters().Length == 0 &&
                    typeof(IPlcNode).IsAssignableFrom(property.PropertyType) &&
                    property.GetValue(this) is IPlcNode node)
                    yield return (property.Name, node);
            }
        }

        /// <summary>离线检查完整配置，收集所有已知问题。不会绑定点位、打开连接或更改缓存。</summary>
        public IReadOnlyList<PlcConfigError> Validate()
        {
            var checks = new PlcValidation();
            var ids = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < (Connection?.Count ?? 0); i++)
            {
                var path = $"Connection[{i}]";
                var connection = Connection[i];
                if (connection == null)
                {
                    checks.Add(path, "连接不能为空。");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(connection.Id))
                {
                    if (Connection.Count > 1) checks.Add(path + ".Id", "多连接配置需要 Id。");
                }
                else if (ids.TryGetValue(connection.Id, out int previous))
                    checks.Add(path + ".Id", $"与 Connection[{previous}].Id 重复。");
                else ids.Add(connection.Id, i);

                checks.CheckConnection(connection, path);
            }
            foreach (var entry in Nodes()) entry.Node.Validate(this, checks, entry.Name);
            return checks.Errors;
        }

        /// <summary>校验顶层点位并绑定父配置。未配置的可选点位和数组内的展示项可省略。</summary>
        public virtual void InitializeArrayNodes()
        {
            if (Connection != null)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var connection in Connection)
                {
                    if (connection == null || (Connection.Count > 1 && string.IsNullOrWhiteSpace(connection.Id)))
                        throw new InvalidOperationException("多连接配置要求每个连接都有 Id。");
                    if (!ids.Add(connection.Id))
                        throw new InvalidOperationException($"连接 Id 重复: {connection.Id}。");
                }
            }
            foreach (var entry in Nodes()) entry.Node.Bind(this, entry.Name);
        }

        internal ConnectInfo ResolveConnection(string id, Type expected, string name)
        {
            if (Connection == null || Connection.Count == 0)
                throw new InvalidOperationException($"点位 {name} 没有配置连接。");

            ConnectInfo selected;
            if (string.IsNullOrWhiteSpace(id))
            {
                if (Connection.Count != 1)
                    throw new InvalidOperationException($"点位 {name} 必须指定 ConnectionId。");
                selected = Connection[0];
            }
            else
            {
                selected = Connection.SingleOrDefault(c => c != null && c.Id == id);
            }
            if (selected == null || (expected != null && !expected.IsInstanceOfType(selected)))
                throw new InvalidOperationException($"点位 {name} 没有匹配的连接 {id} ({expected?.Name})。");
            return selected;
        }

        /// <summary>等待配置中所有点位结束轮询，再断开此配置持有的连接。允许稍后重新启动。</summary>
        public async Task StopAsync()
        {
            try { await Task.WhenAll(Nodes().Select(entry => entry.Node.StopPollingAsync())).ConfigureAwait(false); }
            finally
            {
                if (Connection != null)
                {
                    var errors = new List<Exception>();
                    foreach (var connection in Connection)
                    {
                        try { connection?.Disconnect(); }
                        catch (Exception ex) { errors.Add(ex); }
                    }
                    if (errors.Count != 0) throw new AggregateException(errors);
                }
            }
        }
    }
}
