using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace MasterServer.Lib.Utils
{
    /// <summary>
    /// 枚举帮助类
    /// </summary>
    public class EnumUtils
    {
        /// <summary>
        /// 解析枚举
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public static List<KeyValuePair<int, string>> Parse<T>() where T : Enum
        {
            List<KeyValuePair<int, string>> list = new List<KeyValuePair<int, string>>();

            FieldInfo[] fields = typeof(T).GetFields();
            foreach (FieldInfo field in fields)
            {
                if (!field.IsStatic)
                {
                    continue;
                }
                int key = Convert.ToInt32(field.GetValue(null));

                string value = field.Name;
                DescriptionAttribute attr = field.GetCustomAttribute<DescriptionAttribute>();
                if (attr != null)
                {
                    value = attr.Description;
                }

                list.Add(new KeyValuePair<int, string>(key, value));
            }

            return list;
        }
    }
}
