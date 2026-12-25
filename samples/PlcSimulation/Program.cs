using MasterServer.Lib.Plc;

var line = new Line
{
    Connection = new() { new DemoConnection { Id = "local" } },
    Count = new Counter { Name = "Count", ConnectionId = "local" }
};
line.InitializeArrayNodes();
using var count = line.Count;
bool timedOut = false;
var recovered = new TaskCompletionSource<bool>(
    TaskCreationOptions.RunContinuationsAsynchronously);

try
{
    var first = count.ReadResult();
    if (!first.IsSuccess) throw new InvalidOperationException(first.Failure.ToString(), first.Error);
    if (first.Value != 1) throw new InvalidOperationException();
    Console.WriteLine($"手动读取 {first.Value}");

    using var samples = count.Samples.Subscribe(sample =>
    {
        if (!sample.IsGood)
        {
            timedOut = count.Data == 1;
            Console.WriteLine($"{sample.Error?.Message}，缓存仍为 {count.Data}");
            return;
        }
        Console.WriteLine($"{sample.Timestamp:O} 采样值 {sample.Value}");
        recovered.TrySetResult(timedOut && sample.Value == 3);
    });
    count.StartPolling(TimeSpan.FromMilliseconds(200));
    if (!await recovered.Task.WaitAsync(TimeSpan.FromSeconds(5)))
        throw new InvalidOperationException("未观察到预期的超时和恢复。");
}
finally
{
    await line.StopAsync();
}

public sealed class Line : BasePlcConfig
{
    public DataItem<int> Count { get; set; } = null!;
}

public sealed class DemoConnection : ConnectInfo
{
    public override bool IsConnected() => true;
}

public sealed class Counter : DataItem<int>
{
    private int value;
    public override int Read(ConnectInfo conn)
    {
        if (++value == 2) throw new TimeoutException("模拟超时");
        return CacheRead(value);
    }
}
