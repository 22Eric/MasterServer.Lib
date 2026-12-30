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
        object ReadbackAddress { get; }
        void Bind(BasePlcConfig config, string propertyName);
        void Validate(BasePlcConfig config, PlcValidation checks, string path);
        Task StopPollingAsync();
    }

    /// <summary>PLC 配置基类。派生类使用公开属性声明单点和数组，XML 文件可用 PlcConfig.LoadFile 加载。</summary>
    public abstract class BasePlcConfig
    {
        /// <summary>可选的设备连接列表，多连接时每个 Id 必须非空且唯一。</summary>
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

        /// <summary>【推荐】离线检查连接、驱动参数、地址及数组结构，不绑定点位或访问设备。</summary>
        /// <returns>带属性路径和原因的错误列表，检查通过时为空。</returns>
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

        /// <summary>绑定代码创建的单点和数组，绑定错误会抛异常。可先调用 Validate 汇总问题。PlcConfig 加载时已自动绑定。</summary>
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

        /// <summary>【推荐】等待配置中的轮询停止并断开各连接。在采样回调外等待此方法。</summary>
        /// <returns>所有点位停止、连接关闭后完成的任务。</returns>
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
