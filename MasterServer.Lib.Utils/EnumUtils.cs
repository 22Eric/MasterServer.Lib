using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace MasterServer.Lib.Utils
{
    /// <summary>将枚举转换为可供界面绑定的选项。</summary>
    public class EnumUtils
    {
        /// <summary>读取枚举常量，优先使用 Description 特性作为显示文本。</summary>
        /// <typeparam name="T">要枚举的枚举类型。</typeparam>
        /// <returns>数值和显示文本列表。枚举值须可转换为 Int32。</returns>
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
