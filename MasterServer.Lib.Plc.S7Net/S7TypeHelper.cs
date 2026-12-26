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
            var type = GetVarType<T>();
            switch (type)
            {
                case VarType.Bit: bytes = (count + 7L) / 8; break;
                case VarType.S7String:
                    if (count > 254) return false;
                    bytes = count + 2L;
                    break;
                default: bytes = (long)count * ByteWidth(type); break;
            }
            return start + bytes <= 0x200000;
        }

        private static int ByteWidth(VarType type)
        {
            switch (type)
            {
                case VarType.Byte: return 1;
                case VarType.Int:
                case VarType.Word: return 2;
                case VarType.LReal: return 8;
                default: return 4;
            }
        }

        internal static PollRange CreateRange<T>(S7ConnectInfo connection, DataType area, int db,
            string address, int count, int bit = 0)
        {
            if (!connection.AutoGroupPolling || !IsTypeSupported<T>() || typeof(T) == typeof(string) ||
                (area != DataType.DataBlock && area != DataType.Input && area != DataType.Output && area != DataType.Memory) ||
                !IsValidRange<T>(address, db, count, out int start)) return null;

            // 保守采用基线协商的 240 字节 PDU。更小的协商上限仍由 S7netplus 分片。
            int bytes = connection.GroupLength(222);
            var key = (typeof(T), area, db);
            var type = GetVarType<T>();
            if (type == VarType.Bit)
            {
                if (bit < 0 || bit > 7 || count > bytes * 8 - bit) return null;
                return new PollRange(connection, key, start * 8 + bit, 1, count, bytes * 8 - bit, length =>
                {
                    var data = S7Connector.Instance.Execute(connection, plc =>
                        plc.ReadBytes(area, db, start, (bit + length + 7) / 8));
                    var flags = new bool[length];
                    for (int i = 0; i < length; i++)
                        flags[i] = (data[(bit + i) / 8] & (1 << ((bit + i) % 8))) != 0;
                    return flags;
                });
            }
            int width = ByteWidth(type);
            if (count > bytes / width) return null;
            return new PollRange(connection, key, start, width, count, bytes / width, length =>
            {
                var result = S7Connector.Instance.Execute(connection, plc => plc.Read(area, db, start, type, length));
                return Decode<T>(result, length);
            });
        }

        internal static T[] Decode<T>(object result, int length)
        {
            // S7netplus 对 count=1 返回标量，对多个位返回 BitArray。
            if (length == 1 && result is T scalar) return new[] { scalar };
            if (result is T[] values && values.Length == length) return values;
            if (typeof(T) == typeof(bool) && result is System.Collections.BitArray bits && bits.Length == length)
            {
                var flags = new bool[length];
                bits.CopyTo(flags, 0);
                return (T[])(object)flags;
            }
            throw new System.IO.InvalidDataException($"S7 返回类型或数量不符，预期 {typeof(T).Name}[{length}]。");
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
