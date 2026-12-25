using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace MasterServer.Lib.Utils
{
    /// <summary>提供 XML 和 JSON 文本与对象之间的转换。</summary>
    public class Serializer
    {
        /// <summary>将对象序列化为 XML，可传入预先配置的序列化器。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <param name="ser">可复用的 XML 序列化器，省略时按类型创建。</param>
        /// <returns>XML 文本，输入对象为空时返回 null。</returns>
        public static string ToXml(object obj, XmlSerializer ser = null)
        {
            if (obj == null)
            {
                return null;
            }
            string xml;

            using (var stream = new MemoryStream())
            {
                if (ser == null)
                {
                    ser = new XmlSerializer(obj.GetType());
                }

                ser.Serialize(stream, obj);

                var len = (int)stream.Position;

                var bufuer = stream.GetBuffer();

                xml = Encoding.UTF8.GetString(bufuer, 0, len);
            }

            return xml;
        }

        /// <summary>从 XML 文本还原指定类型，涉及派生类型时请提供相应的序列化器。</summary>
        /// <typeparam name="T">反序列化的目标类型。</typeparam>
        /// <param name="xmlStr">要解析的 XML 文本。</param>
        /// <param name="ser">可复用的 XML 序列化器，省略时按类型创建。</param>
        /// <returns>反序列化得到的对象。</returns>
        public static T FromXml<T>(string xmlStr, XmlSerializer ser = null)
        {
            Type type = typeof(T);
            if (ser == null)
            {
                ser = new XmlSerializer(type);
            }
            return (T)ser.Deserialize(new StringReader(xmlStr));
        }

        /// <summary>使用 Newtonsoft.Json 将对象转换为 JSON。</summary>
        /// <param name="obj">待转换的对象。</param>
        /// <returns>序列化后的 JSON 文本。</returns>
        public static string ToJson(object obj)
        {
            var settings = new JsonSerializerSettings
            {
                ReferenceLoopHandling = ReferenceLoopHandling.Ignore
            };
            var json = JsonConvert.SerializeObject(obj, settings);
            return json;
            //JavaScriptSerializer serializer = new JavaScriptSerializer();
            //return serializer.Serialize(obj);
        }

        /// <summary>从 JSON 文本还原指定类型。</summary>
        /// <typeparam name="T">反序列化的目标类型。</typeparam>
        /// <param name="jsonStr">要解析的 JSON 文本。</param>
        /// <returns>反序列化结果，可为 null。</returns>
        public static T FromJson<T>(string jsonStr)
        {
            return JsonConvert.DeserializeObject<T>(jsonStr);
            //JavaScriptSerializer serializer = new JavaScriptSerializer();
            //return serializer.Deserialize<T>(jsonStr);
        }
    }
}