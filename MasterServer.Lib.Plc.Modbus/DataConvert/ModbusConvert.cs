using System;
using System.Collections.Generic;
using System.Text;

namespace MasterServer.Lib.Plc.Modbus.DataConvert
{
    /// <summary>【高级】在本地寄存器缓冲区和 .NET 值之间转换，操作不会访问设备。</summary>
    public class ModbusConvert
    {
        /// <summary>向寄存器缓冲区写入 UTF-8 字符串。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        public static void SetString(ushort[] src, int start, string value, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (value == null)
                value = string.Empty;

            // 将字符串转换为UTF8字节数组
            byte[] bytes = Encoding.UTF8.GetBytes(value);

            // 将字节数组转换为ushort数组
            ushort[] ushorts = Bytes2Ushorts(bytes, reverse);

            // 检查目标数组是否有足够空间
            if (start + ushorts.Length > src.Length)
                throw new ArgumentException("目标数组空间不足");

            // 将ushort数组复制到目标数组
            ushorts.CopyTo(src, start);
        }

        /// <summary>从寄存器缓冲区读取 UTF-8 字符串。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="len">要解码的寄存器数量。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        /// <returns>读取的 UTF-8 字符串。</returns>
        public static string GetString(ushort[] src, int start, int len, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (len < 0)
                throw new ArgumentException("长度不能为负数", nameof(len));
            if (start + len > src.Length)
                throw new ArgumentException("读取范围超出源数组边界");

            ushort[] temp = new ushort[len];
            for (int i = 0; i < len; i++)
            {
                temp[i] = src[i + start];
            }
            byte[] bytesTemp = Ushorts2Bytes(temp, reverse);
            string res = Encoding.UTF8.GetString(bytesTemp).Trim(new char[] { '\0' });
            return res;
        }

        /// <summary>向寄存器缓冲区写入单精度浮点数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        public static void SetReal(ushort[] src, int start, float value, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (start + 2 > src.Length)
                throw new ArgumentException("目标数组空间不足");

            byte[] bytes = BitConverter.GetBytes(value);

            // 按字节顺序转换为ushort数组（不翻转字节序）
            ushort[] dest = Bytes2Ushorts(bytes, false);

            if (reverse)
            {
                // 按16位为单位翻转：交换两个ushort的位置
                src[start] = dest[1];     // 高16位放在低位置
                src[start + 1] = dest[0]; // 低16位放在高位置
            }
            else
            {
                // 正常顺序
                dest.CopyTo(src, start);
            }
        }

        /// <summary>从寄存器缓冲区读取单精度浮点数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        /// <returns>读取的单精度浮点数。</returns>
        public static float GetReal(ushort[] src, int start, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (start + 2 > src.Length)
                throw new ArgumentException("读取范围超出源数组边界");

            ushort[] temp = new ushort[2];

            if (reverse)
            {
                // 按16位为单位翻转：交换两个ushort的位置
                temp[0] = src[start + 1]; // 高位置的数据放在低位置
                temp[1] = src[start];     // 低位置的数据放在高位置
            }
            else
            {
                // 正常顺序
                temp[0] = src[start];
                temp[1] = src[start + 1];
            }

            // 转换为字节数组时不翻转字节序
            byte[] bytesTemp = Ushorts2Bytes(temp, false);
            float res = BitConverter.ToSingle(bytesTemp, 0);
            return res;
        }

        /// <summary>向寄存器缓冲区写入有符号 16 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        public static void SetShort(ushort[] src, int start, short value, bool reverse = false)
        {
            byte[] bytes = BitConverter.GetBytes(value);

            ushort[] dest = Bytes2Ushorts(bytes, reverse);
            dest.CopyTo(src, start);
        }

        /// <summary>向寄存器缓冲区写入有符号 32 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        public static void SetInt(ushort[] src, int start, int value, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (start + 2 > src.Length)
                throw new ArgumentException("目标数组空间不足");

            byte[] bytes = BitConverter.GetBytes(value);

            // 按字节顺序转换为ushort数组（不翻转字节序）
            ushort[] dest = Bytes2Ushorts(bytes, false);

            if (reverse)
            {
                // 按16位为单位翻转：交换两个ushort的位置
                src[start] = dest[1];     // 高16位放在低位置
                src[start + 1] = dest[0]; // 低16位放在高位置
            }
            else
            {
                // 正常顺序
                dest.CopyTo(src, start);
            }
        }

        /// <summary>从寄存器缓冲区读取双精度浮点数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        /// <returns>读取的双精度浮点数。</returns>
        public static double GetDouble(ushort[] src, int start, bool reverse = false)
        {
            ushort[] temp = new ushort[4];
            for (int i = 0; i < 4; i++)
            {
                temp[i] = src[i + start];
            }
            if (reverse) Array.Reverse(temp);
            byte[] bytesTemp = Ushorts2Bytes(temp, false);
            double res = BitConverter.ToDouble(bytesTemp, 0);
            return res;
        }

        /// <summary>向寄存器缓冲区写入双精度浮点数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        public static void SetDouble(ushort[] src, int start, double value, bool reverse = false)
        {
            byte[] bytes = BitConverter.GetBytes(value);

            ushort[] dest = Bytes2Ushorts(bytes, false);
            if (reverse) Array.Reverse(dest);
            dest.CopyTo(src, start);
        }

        /// <summary>从寄存器缓冲区读取有符号 16 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        /// <returns>读取的有符号 16 位整数。</returns>
        public static short GetShort(ushort[] src, int start, bool reverse = false)
        {
            ushort[] temp = new ushort[1];
            temp[0] = src[start];
            byte[] bytesTemp = Ushorts2Bytes(temp, reverse); short res = BitConverter.ToInt16(bytesTemp, 0);
            return res;
        }

        /// <summary>从寄存器缓冲区读取有符号 32 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="reverse">是否反转 16 位寄存器的排列顺序，默认 false。</param>
        /// <returns>读取的有符号 32 位整数。</returns>
        public static int GetInt(ushort[] src, int start, bool reverse = false)
        {
            // 参数验证
            if (src == null)
                throw new ArgumentNullException(nameof(src));
            if (start < 0)
                throw new ArgumentException("起始位置不能为负数", nameof(start));
            if (start + 2 > src.Length)
                throw new ArgumentException("读取范围超出源数组边界");

            ushort[] temp = new ushort[2];

            if (reverse)
            {
                // 按16位为单位翻转：交换两个ushort的位置
                temp[0] = src[start + 1]; // 高位置的数据放在低位置
                temp[1] = src[start];     // 低位置的数据放在高位置
            }
            else
            {
                // 正常顺序
                temp[0] = src[start];
                temp[1] = src[start + 1];
            }

            // 转换为字节数组时不翻转字节序
            byte[] bytesTemp = Ushorts2Bytes(temp, false);
            int res = BitConverter.ToInt32(bytesTemp, 0);
            return res;
        }

        /// <summary>向寄存器缓冲区写入无符号 16 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        public static void SetUShort(ushort[] src, int start, ushort value, bool reverse = false)
        {
            byte[] bytes = BitConverter.GetBytes(value);

            ushort[] dest = Bytes2Ushorts(bytes, reverse); dest.CopyTo(src, start);
        }

        /// <summary>从寄存器缓冲区读取无符号 16 位整数。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        /// <returns>读取的无符号 16 位整数。</returns>
        public static ushort GetUShort(ushort[] src, int start, bool reverse = false)
        {
            ushort[] temp = new ushort[1];
            temp[0] = src[start];
            byte[] bytesTemp = Ushorts2Bytes(temp, reverse); ushort res = BitConverter.ToUInt16(bytesTemp, 0);
            return res;
        }

        /// <summary>按指定寄存器数量读取并展开布尔值。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="num">要展开的寄存器数量，每个寄存器包含 16 位。</param>
        /// <param name="reverse">是否交换每个寄存器内的两个字节，默认 false。</param>
        /// <returns>从所选寄存器展开的位数组。</returns>
        public static bool[] GetBools(ushort[] src, int start, int num, bool reverse = false)
        {
            ushort[] temp = new ushort[num];
            Array.Copy(src, start, temp, 0, num);
            byte[] bytes = Ushorts2Bytes(temp, reverse);

            bool[] res = Bytes2Bools(bytes);

            return res;
        }

        /// <summary>在指定寄存器位置写入布尔值，会替换整个寄存器。</summary>
        /// <param name="src">读写使用的寄存器缓冲区。</param>
        /// <param name="start">首个寄存器的零基索引。</param>
        /// <param name="value">要写入的值。</param>
        public static void SetBool(ushort[] src, int start, bool value)
        {
            byte[] bytes = BitConverter.GetBytes(value);

            ushort[] dest = Bytes2Ushorts(bytes);

            dest.CopyTo(src, start);
        }

        private static bool[] Bytes2Bools(byte[] b)
        {
            bool[] array = new bool[8 * b.Length];

            for (int i = 0; i < b.Length; i++)
            {
                for (int j = 0; j < 8; j++)
                {
                    array[i * 8 + j] = (b[i] & 1) == 1;//判定byte的最后一位是否为1，若为1，则是true；否则是false
                    b[i] = (byte)(b[i] >> 1);//将byte右移一位
                }
            }
            return array;
        }

        private static byte Bools2Byte(bool[] array)
        {
            if (array != null && array.Length > 0)
            {
                byte b = 0;
                for (int i = 0; i < 8; i++)
                {
                    if (array[i])
                    {
                        byte nn = (byte)(1 << i);//左移一位，相当于×2
                        b += nn;
                    }
                }
                return b;
            }
            return 0;
        }

        private static ushort[] Bytes2Ushorts(byte[] src, bool reverse = false)
        {
            int len = src.Length;

            byte[] srcPlus = new byte[len + 1];
            src.CopyTo(srcPlus, 0);
            int count = len >> 1;

            if (len % 2 != 0)
            {
                count += 1;
            }

            ushort[] dest = new ushort[count];
            if (reverse)
            {
                for (int i = 0; i < count; i++)
                {
                    dest[i] = (ushort)(srcPlus[i * 2] << 8 | srcPlus[2 * i + 1] & 0xff);
                }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    dest[i] = (ushort)(srcPlus[i * 2] & 0xff | srcPlus[2 * i + 1] << 8);
                }
            }

            return dest;
        }

        private static byte[] Ushorts2Bytes(ushort[] src, bool reverse = false)
        {
            int count = src.Length;
            byte[] dest = new byte[count << 1];
            if (reverse)
            {
                for (int i = 0; i < count; i++)
                {
                    dest[i * 2] = (byte)(src[i] >> 8);
                    dest[i * 2 + 1] = (byte)(src[i] >> 0);
                }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    dest[i * 2] = (byte)(src[i] >> 0);
                    dest[i * 2 + 1] = (byte)(src[i] >> 8);
                }
            }
            return dest;
        }

        /// <summary>在内存中验证字符串的写入和读回。</summary>
        /// <param name="testValue">用于内存往返测试的值。</param>
        /// <returns>测试结果文本。</returns>
        public static string TestSetString(string testValue = "Hello")
        {
            try
            {
                // 创建固定大小的缓冲区
                ushort[] buffer = new ushort[10]; // 固定10个ushort的缓冲区

                // 显示缓冲区初始状态
                string beforeState = $"Before: [{string.Join(", ", buffer)}]";

                // 调用SetString
                SetString(buffer, 0, testValue, false);

                // 显示缓冲区设置后状态
                string afterState = $"After: [{string.Join(", ", buffer)}]";

                // 验证读取
                string readBack = GetString(buffer, 0, buffer.Length, false);

                // 计算所需长度
                byte[] bytes = Encoding.UTF8.GetBytes(testValue);
                int requiredUshorts = (bytes.Length + 1) / 2;

                return $"测试字符串: '{testValue}'\n" +
                       $"字节长度: {bytes.Length}\n" +
                       $"所需ushort数: {requiredUshorts}\n" +
                       $"{beforeState}\n" +
                       $"{afterState}\n" +
                       $"读取结果: '{readBack}'\n" +
                       $"测试结果: {(readBack.Equals(testValue) ? "成功" : "失败")}";
            }
            catch (Exception ex)
            {
                return $"测试失败: {ex.Message}";
            }
        }

        /// <summary>在内存中验证单精度数反序写入与读回。</summary>
        /// <param name="testValue">用于内存往返测试的值。</param>
        /// <returns>测试结果文本。</returns>
        public static string TestSetRealReverse(float testValue = 3.14159f)
        {
            try
            {
                // 创建缓冲区
                ushort[] buffer = new ushort[4];
                ushort[] bufferReverse = new ushort[4];

                // 正常模式写入
                SetReal(buffer, 0, testValue, false);

                // 翻转模式写入
                SetReal(bufferReverse, 0, testValue, true);

                // 正常模式读取
                float readNormal = GetReal(buffer, 0, false);

                // 翻转模式读取
                float readReverse = GetReal(bufferReverse, 0, true);

                // 交叉验证：从翻转缓冲区用正常模式读取（应该不匹配）
                float readCross = GetReal(bufferReverse, 0, false);

                return $"测试浮点数: {testValue}\n" +
                       $"正常模式缓冲区: [{buffer[0]:X4}, {buffer[1]:X4}]\n" +
                       $"翻转模式缓冲区: [{bufferReverse[0]:X4}, {bufferReverse[1]:X4}]\n" +
                       $"正常模式读取: {readNormal}\n" +
                       $"翻转模式读取: {readReverse}\n" +
                       $"交叉读取: {readCross}\n" +
                       $"正常模式测试: {(Math.Abs(readNormal - testValue) < 1e-6 ? "成功" : "失败")}\n" +
                       $"翻转模式测试: {(Math.Abs(readReverse - testValue) < 1e-6 ? "成功" : "失败")}\n" +
                       $"字序是否翻转: {(buffer[0] == bufferReverse[1] && buffer[1] == bufferReverse[0] ? "是" : "否")}";
            }
            catch (Exception ex)
            {
                return $"测试失败: {ex.Message}";
            }
        }

        // ...existing code...
    }
}