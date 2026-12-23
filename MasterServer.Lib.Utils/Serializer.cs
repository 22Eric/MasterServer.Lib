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
    /// <summary>
    /// 序列化工具
    /// </summary>
    public class Serializer
    {
        /// <summary>
        /// 将对象序列化为XML字符串
        /// </summary>
        /// <param name="obj">对象</param>
        /// <returns>对象的xml字符串</returns>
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

        /// <summary>
        /// 从XML字符串反序列化类
        /// </summary>
        /// <typeparam name="T">目标类型</typeparam>
        /// <param name="xmlStr">对象的xml字符串</param>
        /// <returns>类型对象</returns>
        public static T FromXml<T>(string xmlStr, XmlSerializer ser = null)
        {
            Type type = typeof(T);
            if (ser == null)
            {
                ser = new XmlSerializer(type);
            }
            return (T)ser.Deserialize(new StringReader(xmlStr));
        }

        /// <summary>
        /// 序列化为json
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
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

        /// <summary>
        /// 从json字符串反序列化
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="jsonStr"></param>
        /// <returns></returns>
        public static T FromJson<T>(string jsonStr)
        {
            return JsonConvert.DeserializeObject<T>(jsonStr);
            //JavaScriptSerializer serializer = new JavaScriptSerializer();
            //return serializer.Deserialize<T>(jsonStr);
        }
    }
}