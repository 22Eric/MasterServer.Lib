using McpXLib.Enums;
using System;

namespace MasterServer.Lib.Plc.Mc
{
    internal static class McAddressParser
    {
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