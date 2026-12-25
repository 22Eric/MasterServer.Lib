using S7.Net;
using System;
using System.Collections.Generic;

namespace MasterServer.Lib.Plc.S7Net
{
    /// <summary>【高级】检查 S7 可读类型及其与底层变量类型的对应关系。</summary>
    public static class S7TypeHelper
    {
        // 类型到VarType的映射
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
        internal static void ValidateRange<T>(PlcValidation checks, string path, string address, int db, int count)
        {
            if (!IsTypeSupported<T>())
            {
                checks.Add(path, $"不支持的 S7 数据类型 {typeof(T).Name}。");
                return;
            }
            if (db < 0 || db > ushort.MaxValue) checks.Add(path + ".DB", "DB 应为 0 至 65535。");
            if (typeof(T) == typeof(string) && (count < 1 || count > 254))
                checks.Add(path + ".Length", "S7 字符串长度应为 1 至 254。");
            else if (!IsValidRange<T>(address, 0, count, out _))
                checks.Add(path + ".Addr", "请分别配置 DB 号和数字字节偏移，例如 DB=1、Addr=2，并检查完整范围。");
        }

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

        /// <summary>将 .NET 类型映射为 S7 变量类型。</summary>
        /// <param name="type">待检查的数据类型。</param>
        /// <returns>对应的 S7 变量类型。</returns>
        /// <exception cref="NotSupportedException">类型没有对应的 S7 映射。</exception>
        public static VarType GetVarType(Type type)
        {
            if (TypeToVarTypeMap.TryGetValue(type, out VarType varType))
            {
                return varType;
            }
            throw new NotSupportedException($"不支持的数据类型: {type.Name}");
        }

        /// <summary>获取泛型参数对应的 S7 变量类型。</summary>
        /// <typeparam name="T">需要映射的 .NET 数据类型。</typeparam>
        /// <returns>对应的 S7 变量类型。</returns>
        /// <exception cref="NotSupportedException">类型没有对应的 S7 映射。</exception>
        public static VarType GetVarType<T>()
        {
            return GetVarType(typeof(T));
        }

        /// <summary>判断驱动能否转换给定类型。</summary>
        /// <param name="type">待检查的数据类型。</param>
        /// <returns>有对应的 S7 类型映射时为 true。</returns>
        public static bool IsTypeSupported(Type type)
        {
            return TypeToVarTypeMap.ContainsKey(type);
        }

        /// <summary>检查泛型参数是否有对应的 S7 变量类型。</summary>
        /// <typeparam name="T">需要映射的 .NET 数据类型。</typeparam>
        /// <returns>有对应映射时为 true。</returns>
        public static bool IsTypeSupported<T>()
        {
            return IsTypeSupported(typeof(T));
        }
    }
}
