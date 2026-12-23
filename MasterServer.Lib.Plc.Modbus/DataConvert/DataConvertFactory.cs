using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    public class DataConvertFactory
    {
        private static readonly Lazy<DataConvertFactory> _instance = new Lazy<DataConvertFactory>(() => new DataConvertFactory());

        /// <summary>
        /// 获取单例实例
        /// </summary>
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

        /// <summary>
        /// 注册
        /// </summary>
        /// <param name="converter"></param>
        public void Register(string name, IDataConverter converter)
        {
            converters.Add(name, converter);
        }
    }
}