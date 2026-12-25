using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>【推荐】注册协议模块、反序列化 XML 并绑定点位，加载时不访问设备。</summary>
    public static class PlcConfig
    {
        /// <summary>【推荐】从文件加载 XML，先离线校验再绑定。配置错误见 PlcConfigException.Errors。</summary>
        /// <typeparam name="T">具有公开无参构造函数的配置类型。</typeparam>
        /// <param name="path">配置文件路径。</param>
        /// <param name="modules">需注册的模块名，如 S7Net、Mc、Modbus 或 ModbusRtu。已注册时可省略。</param>
        /// <returns>已完成绑定的配置，使用完毕后调用 StopAsync。</returns>
        /// <exception cref="PlcConfigException">启用完整校验时发现配置错误。</exception>
        /// <exception cref="InvalidOperationException">XML 无法反序列化或点位绑定失败。</exception>
        public static T LoadFile<T>(string path, params string[] modules) where T : BasePlcConfig =>
            LoadFile<T>(path, true, modules);

        /// <summary>从文件加载并绑定 XML，允许在运行时显式提供连接的应用关闭完整校验。</summary>
        /// <typeparam name="T">具有公开无参构造函数的配置类型。</typeparam>
        /// <param name="path">配置文件路径。</param>
        /// <param name="validate">设为 false 时跳过完整校验，仍执行原有绑定检查。</param>
        /// <param name="modules">需注册的模块名，如 S7Net、Mc、Modbus 或 ModbusRtu。已注册时可省略。</param>
        /// <returns>已完成绑定的配置。</returns>
        /// <exception cref="PlcConfigException">启用完整校验时发现配置错误。</exception>
        /// <exception cref="InvalidOperationException">XML 无法反序列化或点位绑定失败。</exception>
        public static T LoadFile<T>(string path, bool validate, params string[] modules) where T : BasePlcConfig
        {
            using (var file = File.OpenRead(path)) return Load<T>(file, validate, modules);
        }

        /// <summary>【推荐】从流的当前位置读取 XML，校验并绑定。流由调用方关闭。</summary>
        /// <typeparam name="T">具有公开无参构造函数的配置类型。</typeparam>
        /// <param name="input">可读取的 XML 输入流，由调用方负责关闭。</param>
        /// <param name="modules">需注册的模块名，如 S7Net、Mc、Modbus 或 ModbusRtu。已注册时可省略。</param>
        /// <returns>已完成绑定的配置，使用完毕后调用 StopAsync。</returns>
        /// <exception cref="PlcConfigException">启用完整校验时发现配置错误。</exception>
        /// <exception cref="InvalidOperationException">XML 无法反序列化或点位绑定失败。</exception>
        public static T Load<T>(Stream input, params string[] modules) where T : BasePlcConfig =>
            Load<T>(input, true, modules);

        /// <summary>从流加载并绑定 XML，可选择是否完整校验。流由调用方关闭。</summary>
        /// <typeparam name="T">具有公开无参构造函数的配置类型。</typeparam>
        /// <param name="input">可读取的 XML 输入流，由调用方负责关闭。</param>
        /// <param name="validate">设为 false 时跳过完整校验，仍执行原有绑定检查。</param>
        /// <param name="modules">需注册的模块名，如 S7Net、Mc、Modbus 或 ModbusRtu。已注册时可省略。</param>
        /// <returns>已完成绑定的配置。</returns>
        /// <exception cref="PlcConfigException">启用完整校验时发现配置错误。</exception>
        /// <exception cref="InvalidOperationException">XML 无法反序列化或点位绑定失败。</exception>
        public static T Load<T>(Stream input, bool validate, params string[] modules) where T : BasePlcConfig
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (modules == null) throw new ArgumentNullException(nameof(modules));
            var serializer = Serializer<T>.Get(modules);
            T config;
            using (var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false
            }))
                config = serializer.Deserialize(reader) as T
                    ?? throw new InvalidDataException("PLC 配置根节点不能为空。");

            if (validate)
            {
                var errors = config.Validate();
                if (errors.Count != 0) throw new PlcConfigException(errors);
            }
            config.InitializeArrayNodes();
            return config;
        }

        // XmlSerializer(Type, Type[]) generates a new assembly on each construction.
        // Reuse it until another driver (or a manually registered type) changes the type set.
        private static class Serializer<T>
        {
            private static Type[] _types;
            private static XmlSerializer _serializer;

            internal static XmlSerializer Get(string[] modules)
            {
                lock (Installer.RegistrationLock)
                {
                    foreach (var module in modules.Distinct())
                    {
                        if (string.IsNullOrWhiteSpace(module))
                            throw new ArgumentException("驱动模块名称不能为空。", nameof(modules));
                        Installer.Install(module);
                    }
                    var types = Installer.ExtraXmlTypes.Distinct().ToArray();
                    if (_serializer == null || !_types.SequenceEqual(types))
                    {
                        _serializer = new XmlSerializer(typeof(T), types);
                        _types = types;
                    }
                    return _serializer;
                }
            }
        }
    }
}
