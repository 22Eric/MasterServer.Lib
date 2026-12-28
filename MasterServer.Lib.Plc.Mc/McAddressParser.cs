using McpXLib.Enums;
using System;
using System.Globalization;

namespace MasterServer.Lib.Plc.Mc
{
    internal static class McAddressParser
    {
        internal static void Validate<T>(PlcValidation checks, string path, string address, int count)
        {
            if (Width<T>() == 0)
                checks.Add(path, $"不支持的 MC 数据类型 {typeof(T).Name}。");
            try
            {
                ParseRange<T>(address, count);
            }
            catch (ArgumentOutOfRangeException error)
            {
                checks.Add(path + ".Length", error.Message);
            }
            catch (Exception error) when (error is FormatException || error is NotSupportedException)
            {
                checks.Add(path + ".Addr", error.Message);
            }
        }

        internal static int Width<T>()
        {
            var type = typeof(T);
            if (type == typeof(double)) return 4;
            if (type == typeof(int) || type == typeof(uint) || type == typeof(float)) return 2;
            if (type == typeof(bool) || type == typeof(short) || type == typeof(ushort) ||
                type == typeof(string)) return 1;
            return 0;
        }

        // 字符串的 count 为配置字数，数值数组为元素数。先检查再进入会话，使用同一份地址发帧。
        internal static (Prefix Prefix, string Address) ParseRange<T>(string address, int count)
        {
            if (count < 1 || count > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(count), "MC 读取长度应为 1 至 65535。");
            var device = Parse(address);
            if (device.Prefix == Prefix.D || device.Prefix == Prefix.M)
            {
                if (!uint.TryParse(device.Address, NumberStyles.None, CultureInfo.InvariantCulture, out uint start))
                    throw new FormatException("软元件编号格式错误。");
                long units = (long)count * Width<T>();
                if (device.Prefix == Prefix.M && typeof(T) != typeof(bool)) units *= 16;
                if (start + units > 0x1000000L)
                    throw new FormatException("MC D/M 起始及末尾地址均须在 0 至 16777215 之间。");
            }
            else if (!uint.TryParse(device.Address, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
                throw new FormatException("软元件编号格式错误。");
            return device;
        }

        private static (Prefix Prefix, string Address) Parse(string deviceAddress)
        {
            if (string.IsNullOrWhiteSpace(deviceAddress))
            {
                throw new ArgumentException("PLC 地址不能为空。", nameof(deviceAddress));
            }

            var trimmedAddress = deviceAddress.Trim();
            var prefixLength = 0;

            while (prefixLength < trimmedAddress.Length && char.IsLetter(trimmedAddress[prefixLength]))
            {
                prefixLength++;
            }

            if (prefixLength == 0 || prefixLength >= trimmedAddress.Length)
            {
                throw new FormatException($"无法解析 MC 地址: {deviceAddress}");
            }

            var prefixText = trimmedAddress.Substring(0, prefixLength).ToUpperInvariant();
            var addressText = trimmedAddress.Substring(prefixLength);

            if (!Enum.TryParse(prefixText, true, out Prefix prefix))
            {
                throw new NotSupportedException($"McpX 不支持地址前缀: {prefixText}");
            }

            return (prefix, addressText);
        }
    }
}