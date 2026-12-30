using System.Net.Sockets;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

internal static class LoopbackListener
{
    internal static async ValueTask<TcpClient> AcceptAsync(TcpListener listener, CancellationToken token)
    {
        try { return await listener.AcceptTcpClientAsync(token); }
        catch (SocketException ex) when (token.IsCancellationRequested &&
            ex.SocketErrorCode == SocketError.OperationAborted)
        {
            // Windows 取消挂起的 Accept 时可能直接返回套接字错误。只转换本次取消，不影响报文收发。
            throw new OperationCanceledException("模拟服务器停止等待连接。", ex, token);
        }
    }
}
