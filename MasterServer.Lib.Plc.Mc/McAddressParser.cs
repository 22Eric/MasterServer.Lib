using McpXLib.Enums;
using System;

namespace MasterServer.Lib.Plc.Mc
{
    internal static class McAddressParser
    {
        internal static void Validate<T>(PlcValidation checks, string path, string address, int count)
        {
            var type = typeof(T);
            if (type != typeof(bool) && type != typeof(short) && type != typeof(ushort) &&
                type != typeof(int) && type != typeof(uint) && type != typeof(float) &&
                type != typeof(double) && type != typeof(string))
                checks.Add(path, $"不支持的 MC 数据类型 {type.Name}。");
            if (count < 1 || count > ushort.MaxValue)
                checks.Add(path + ".Length", "MC 读取长度应为 1 至 65535。");
            try
            {
                var device = Parse(address);
                // D/M 使用十进制。其他软元件允许十六进制字符，具体进制和设备限制由 SDK 判断。
                var format = device.Prefix == Prefix.D || device.Prefix == Prefix.M
                    ? System.Globalization.NumberStyles.None
                    : System.Globalization.NumberStyles.AllowHexSpecifier;
                if (!uint.TryParse(device.Address, format, System.Globalization.CultureInfo.InvariantCulture, out _))
                    checks.Add(path + ".Addr", "软元件编号格式错误。");
            }
            catch (Exception error) when (error is FormatException || error is NotSupportedException)
            {
                checks.Add(path + ".Addr", error.Message);
            }
        }

        public static (Prefix Prefix, string Address) Parse(string deviceAddress)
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