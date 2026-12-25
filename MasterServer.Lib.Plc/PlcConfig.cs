using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace MasterServer.Lib.Plc
{
    /// <summary>注册驱动、反序列化 XML 并绑定点位。模块名由应用指定，加载过程不读写设备。</summary>
    public static class PlcConfig
    {
        /// <summary>读取文件，校验全部配置后绑定。模块示例：Modbus、ModbusRtu、Mc、S7Net。</summary>
        public static T LoadFile<T>(string path, params string[] modules) where T : BasePlcConfig =>
            LoadFile<T>(path, true, modules);

        /// <summary>读取并绑定 XML 文件。validate 为 false 时只执行原有绑定校验。</summary>
        public static T LoadFile<T>(string path, bool validate, params string[] modules) where T : BasePlcConfig
        {
            using (var file = File.OpenRead(path)) return Load<T>(file, validate, modules);
        }

        /// <summary>读取 XML 并执行完整校验。输入流由调用方关闭。</summary>
        public static T Load<T>(Stream input, params string[] modules) where T : BasePlcConfig =>
            Load<T>(input, true, modules);

        /// <summary>validate 为 false 时仅执行原有绑定校验，适用于运行时显式传入连接的配置。</summary>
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
