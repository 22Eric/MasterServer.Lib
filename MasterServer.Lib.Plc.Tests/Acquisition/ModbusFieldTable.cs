using System.Diagnostics;
using System.Reactive.Disposables;
using MasterServer.Lib.Plc.Modbus;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

// 人工点表。服务端按高字在前独立生成寄存器，不用被测驱动的转换器计算期望值。
internal sealed class ModbusFieldTable : IDisposable
{
    private sealed class Line : BasePlcConfig { }
    private readonly Line line;
    private readonly ModbusFieldDevice device;
    private readonly CompositeDisposable resources = new();
    private readonly List<Action> starts = [];
    private readonly List<Func<Task>> stops = [];
    private readonly bool timed;
    private readonly bool fragmented;
    private string? error;
    private int stopped;
    private int ready;
    private int recovered;
    private int failed;
    private volatile int finalOutages;

    internal readonly Milliseconds[] Periods = [new(), new(), new()];
    internal readonly long[] Good = new long[3];
    internal readonly long[] Bad = new long[3];
    internal readonly long[] Changes = new long[3];
    internal int Points => starts.Count;
    internal int Ready => Volatile.Read(ref ready);
    internal int Recovered => Volatile.Read(ref recovered);
    internal int Failed => Volatile.Read(ref failed);
    internal int Stopped => Volatile.Read(ref stopped);
    internal string? Error => Volatile.Read(ref error);
    internal void Drain(int outages) => finalOutages = outages;

    internal ModbusFieldTable(ModbusFieldDevice device, bool timed, bool fragmented)
    {
        this.device = device;
        this.timed = timed;
        this.fragmented = fragmented;
        line = new Line { Connection = [device.Connection] };

        // 快速联锁与状态、中速工艺量、慢速累计量。同一区域各段之间保留不可读地址。
        Map<bool>(0, 0, 32); Map<bool>(0, 64, 16); Map<short>(0, 100, 20);
        Map<ushort>(0, 150, 16); Map<float>(0, 200, 16);

        Map<bool>(1, 150, 40); Map<short>(1, 300, 24); Map<short>(1, 354, 12);
        Map<ushort>(1, 420, 24); Map<int>(1, 500, 20); Map<float>(1, 580, 24); Map<double>(1, 660, 16);

        Map<bool>(2, 256, 48); Map<bool>(2, 360, 24); Map<short>(2, 800, 32); Map<ushort>(2, 860, 24);
        Map<ushort>(2, 920, 16); Map<int>(2, 1000, 24); Map<float>(2, 1100, 24);
        Map<float>(2, 1180, 16); Map<double>(2, 1280, 16); Map<double>(2, 1380, 16);
    }

    internal void Start()
    {
        // 固定首轮成员，避免机器调度时机改变帧边界。启动后不持锁。
        lock (device.Connection.Groups)
            foreach (var start in starts) start();
    }

    internal async Task StopAsync()
    {
        await Task.WhenAll(stops.Select(stop => stop())).WaitAsync(TimeSpan.FromSeconds(15));
        await line.StopAsync();
    }

    public void Dispose() => resources.Dispose();

    private void Map<T>(int tier, ushort start, int count) where T : struct
    {
        bool coil = typeof(T) == typeof(bool);
        int width = typeof(T) == typeof(double) ? 4 : typeof(T) == typeof(float) || typeof(T) == typeof(int) ? 2 : 1;
        // 高度分散的对照表保留数据类型、点数和周期，每连续 6 点再留出 2 个空地址。
        if (fragmented && count > 6)
        {
            for (int i = 0; i < count; i += 6)
                Map<T>(tier, checked((ushort)(start + i * width + i / 6 * 2)), Math.Min(6, count - i));
            return;
        }
        // 人工点表按完整元素分段，模拟从站只接受预期的准确地址和长度。
        int perRequest = device.RegisterLimit / width;
        if (perRequest == 0) throw new InvalidOperationException("模拟从站限长不足以读取一个完整元素。");
        if (count > perRequest)
        {
            for (int i = 0; i < count; i += perRequest)
                Map<T>(tier, checked((ushort)(start + i * width)), Math.Min(perRequest, count - i));
            return;
        }
        int interval = timed ? new[] { 100, 300, 1000 }[tier] : new[] { 5, 13, 29 }[tier];
        T[] expected = new T[count];
        int round = 0;
        int final = 0;
        device.Map(coil, start, count * width, () =>
        {
            final = finalOutages;
            var words = new ushort[count * width];
            for (int i = 0; i < count; i++)
            {
                // 每 1 到 5 轮改变一次，包含同值、正负值、零、跨字的整数和小数。
                int value = (start + i * width + round / (1 + i % 5)) % 2000;
                object sample;
                long bits;
                if (coil) { sample = (value & 1) != 0; bits = 0; }
                else if (typeof(T) == typeof(short)) { sample = (short)(value - 1000); bits = (short)sample; }
                else if (typeof(T) == typeof(ushort)) { sample = (ushort)(value + 40000); bits = (ushort)sample; }
                else if (typeof(T) == typeof(int)) { sample = (value - 1000) * 131073; bits = (int)sample; }
                else if (typeof(T) == typeof(float)) { sample = (value - 1000) / 8f; bits = BitConverter.SingleToInt32Bits((float)sample); }
                else { sample = value + 0.0625; bits = BitConverter.DoubleToInt64Bits((double)sample); }
                expected[i] = (T)sample;
                for (int word = 0; word < width; word++)
                    words[(i + 1) * width - word - 1] = unchecked((ushort)(bits >> (word * 16)));
            }
            round++;
            if (coil) device.Store.CoilDiscretes.WritePoints(start, (bool[])(object)expected);
            else device.Store.HoldingRegisters.WritePoints(start, words);
        });

        for (int i = 0; i < count; i++)
        {
            int index = i;
            var point = new ModbusItem<T> { Addr = (start + index * width).ToString(), ParentConfig = line };
            resources.Add(point);
            starts.Add(() => point.StartPolling(TimeSpan.FromMilliseconds(interval)));
            stops.Add(point.StopPollingAsync);
            T last = default;
            bool pendingChange = false;
            bool? quality = null;
            bool? previous = null;
            DateTimeOffset? lastPoll = null, lastRead = null;
            int recoveries = 0;
            long stamp = 0;
            void Fail(string cause) => Interlocked.CompareExchange(ref error, $"{typeof(T).Name}/{point.Addr} {cause}", null);
            resources.Add(point.PollingQualityChanged.Subscribe(good =>
            {
                if (quality == good) Fail("重复质量通知");
                quality = good;
            }));
            resources.Add(point.Samples.Subscribe(sample =>
            {
                if (quality != sample.IsGood) Fail("质量与样本不一致");
                // Samples 在本轮提交前发出，核对上轮状态，包括同值恢复和连续失败。
                var state = point.GetState();
                if (!state.Data.Equals(last) || pendingChange) Fail("旧缓存或变化次数不符");
                if (state.LastPollSucceeded != previous || state.LastPollAt != lastPoll)
                    Fail("轮询质量或完成时间不符");
                if (state.LastReadAt != lastRead || !state.LastReadValue.Equals(last))
                    Fail("最近成功读数或时间不符");
                if (lastRead.HasValue && previous == false &&
                    state.GetFreshness(TimeSpan.FromSeconds(1), lastRead.Value.AddSeconds(1)) != PlcFreshness.Expired)
                    Fail("断线后到期读数仍有效");
                lastPoll = sample.ReadCompletedAt;
                if (final > 0 && sample.IsGood)
                {
                    if (recoveries != final) Fail("断线恢复次数不符");
                    // 按完整段结束，各点最后一个样本主动取消，只检查此前已提交的缓存与通知。
                    point.StopPolling();
                    Interlocked.Increment(ref stopped);
                    return;
                }
                if (!sample.IsGood)
                {
                    if (previous == true) Interlocked.Increment(ref failed);
                    previous = false;
                    stamp = 0;
                    Bad[tier]++;
                    return;
                }
                if (previous == null) Interlocked.Increment(ref ready);
                if (previous == false)
                {
                    recoveries++;
                    Interlocked.Increment(ref recovered);
                }
                previous = true;
                lastRead = sample.ReadCompletedAt;
                long now = Stopwatch.GetTimestamp();
                if (stamp != 0) Periods[tier].Add(stamp, now);
                stamp = now;
                Good[tier]++;
                if (!sample.Value.Equals(expected[index])) Fail("本轮数据与从站不符");
                pendingChange = !last.Equals(sample.Value);
                last = sample.Value;
            }));
            resources.Add(point.DataChanged.Subscribe(value =>
            {
                if (!pendingChange || !value.Equals(last) || !value.Equals(point.Data)) Fail("通知或缓存错误");
                pendingChange = false;
                Changes[tier]++;
            }));
        }
    }
}
