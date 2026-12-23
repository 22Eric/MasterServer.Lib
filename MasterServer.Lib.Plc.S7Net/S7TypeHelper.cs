using S7.Net;
using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>
    /// S7类型帮助类
    /// </summary>
    public static class S7TypeHelper
    {
        /// <summary>
        /// 类型到VarType的映射
        /// </summary>
        private static readonly Dictionary<Type, VarType> TypeToVarTypeMap = new Dictionary<Type, VarType>
        {
            { typeof(bool), VarType.Bit },
            { typeof(byte), VarType.Byte },
            { typeof(short), VarType.Int },
            { typeof(ushort), VarType.Word },
            { typeof(int), VarType.DInt },
            { typeof(uint), VarType.DWord },
            { typeof(float), VarType.Real },
            { typeof(double), VarType.LReal },
            { typeof(string), VarType.S7String }
        };

        // 字节寻址区在请求中使用 24 位的位偏移，DB 编号占两个字节。
        internal static bool IsValidRange<T>(string address, int db, int count, out int start)
        {
            if (!int.TryParse(address, out start) || start < 0 || db < 0 || db > ushort.MaxValue || count < 1)
                return false;

            long bytes;
            switch (GetVarType<T>())
            {
                case VarType.Bit: bytes = (count + 7L) / 8; break;
                case VarType.Byte: bytes = count; break;
                case VarType.Int:
                case VarType.Word: bytes = count * 2L; break;
                case VarType.LReal: bytes = count * 8L; break;
                case VarType.S7String:
                    if (count > 254) return false;
                    bytes = count + 2L;
                    break;
                default: bytes = count * 4L; break;
            }
            return start + bytes <= 0x200000;
        }

        /// <summary>
        /// 根据.NET类型获取对应的S7 VarType
        /// </summary>
        /// <param name="type">.NET类型</param>
        /// <returns>S7 VarType</returns>
        /// <exception cref="NotSupportedException">不支持的类型时抛出异常</exception>
        public static VarType GetVarType(Type type)
        {
            if (TypeToVarTypeMap.TryGetValue(type, out VarType varType))
            {
                return varType;
            }
            throw new NotSupportedException($"不支持的数据类型: {type.Name}");
        }

        /// <summary>
        /// 根据泛型类型T获取对应的S7 VarType
        /// </summary>
        /// <typeparam name="T">泛型类型</typeparam>
        /// <returns>S7 VarType</returns>
        public static VarType GetVarType<T>()
        {
            return GetVarType(typeof(T));
        }

        /// <summary>
        /// 检查类型是否支持
        /// </summary>
        /// <param name="type">.NET类型</param>
        /// <returns>是否支持</returns>
        public static bool IsTypeSupported(Type type)
        {
            return TypeToVarTypeMap.ContainsKey(type);
        }

        /// <summary>
        /// 检查泛型类型是否支持
        /// </summary>
        /// <typeparam name="T">泛型类型</typeparam>
        /// <returns>是否支持</returns>
        public static bool IsTypeSupported<T>()
        {
            return IsTypeSupported(typeof(T));
        }
    }
}
