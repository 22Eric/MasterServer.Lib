using Microsoft.Extensions.Logging;
using System;

namespace MasterServer.Lib.Plc
{
    internal static class PlcLog
    {
        public static void Failure(ILogger logger, Exception error, string operation, string connectionId,
            string name, string address, BasePlcConfig config = null)
        {
            if (string.IsNullOrWhiteSpace(connectionId) && config?.Connection?.Count == 1)
                connectionId = config.Connection[0]?.Id;
            logger.LogError(error, "PLC {Operation}失败，连接 {ConnectionId}，点位 {PointName}，地址 {Address}",
                operation, connectionId, name, address);
        }
    }
}
