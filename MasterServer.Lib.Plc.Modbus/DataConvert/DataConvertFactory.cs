using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>【高级】按点位类型或名称选择 Modbus 寄存器转换器。</summary>
    public class DataConvertFactory
    {
        private static readonly Lazy<DataConvertFactory> _instance = new Lazy<DataConvertFactory>(() => new DataConvertFactory());

        /// <summary>进程共享的转换器注册表。</summary>
        public static DataConvertFactory Instance => _instance.Value;

        private IDictionary<string, IDataConverter> converters = new Dictionary<string, IDataConverter>();

        private DataConvertFactory()
        {
            this.Register("Bool", new BoolConvert());
            this.Register("Double", new DoubleConvert());
            this.Register("Float", new FloatConvert());
            this.Register("Int", new IntConvert());
            this.Register("Short", new ShortConvert());
            this.Register("String", new StringConvert());
            this.Register("UShort", new UShortConvert());
        }

        /// <summary>按数据类型查找首个匹配的转换器。</summary>
        /// <param name="t">需要匹配的 .NET 类型。</param>
        /// <returns>匹配的转换器，未找到时返回 null。</returns>
        public IDataConverter GetDataConverter(Type t)
        {
            foreach (var convert in converters.Values)
            {
                if (convert.TypeMatch(t))
                {
                    return convert;
                }
            }
            return null;
        }

        /// <summary>按注册名称查找转换器，忽略大小写。</summary>
        /// <param name="type">注册时使用的转换器名称。</param>
        /// <returns>匹配的转换器，未找到时返回 null。</returns>
        public IDataConverter GetDataConverter(string type)
        {
            foreach (string name in converters.Keys)
            {
                if (name.Equals(type, StringComparison.OrdinalIgnoreCase))
                {
                    return converters[name];
                }
            }
            return null;
        }

        /// <summary>使用唯一名称注册转换器。请在启动时注册，避免在读写期间修改注册表。</summary>
        /// <param name="name">唯一的转换器名称。</param>
        /// <param name="converter">待注册的转换器实例。</param>
        public void Register(string name, IDataConverter converter)
        {
            converters.Add(name, converter);
        }
    }
}