using MasterServer.Lib.Plc.S7Net;
using S7.Net;
using Variable = S7.Net.Types.DataItem;

namespace MasterServer.Lib.Plc.Tests.Acquisition;

/// <summary>仅供对照的 DB1 INT 读取组。沿用数组的轮询、发布顺序和缓存。禁止跨空洞读取。</summary>
internal sealed class SdkGroup : S7Array<short>
{
    private readonly List<Variable> variables;
    private readonly bool bytes;

    internal SdkGroup(int[] offsets, bool bytes, bool merge)
    {
        this.bytes = bytes;
        variables = (merge ? Runs(offsets) : offsets.Select(p => new[] { p }))
            .Select(run => new Variable
            {
                DB = 1, DataType = DataType.DataBlock, VarType = VarType.Int,
                StartByteAdr = run[0], Count = run.Length
            }).ToList();
        if (bytes && variables.Count != 1)
            throw new ArgumentException("字节读取只允许一个连续段。", nameof(offsets));
        Addr = offsets[0].ToString();
        DataItems = offsets.Select(_ => new DataItem<short>()).ToList();
        InitializeDataItems();
    }

    // 输入为同设备、同周期、同 DB 的升序 INT 偏移，保留子项顺序。
    internal static IEnumerable<int[]> Runs(int[] offsets)
    {
        int start = 0;
        for (int i = 1; i <= offsets.Length; i++)
        {
            if (i < offsets.Length && offsets[i] == offsets[i - 1] + 2) continue;
            yield return offsets[start..i];
            start = i;
        }
    }

    public override short[] Read(ConnectInfo connection)
    {
        // Execute 是同步会话锁。必须在返回前等整次 SDK 操作结束，不能让 Task 逃出锁。
        var values = S7Connector.Instance.Execute((S7ConnectInfo)connection, plc =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            if (bytes)
            {
                var buffer = plc.ReadBytesAsync(DataType.DataBlock, 1, variables[0].StartByteAdr,
                    Length * 2, timeout.Token).GetAwaiter().GetResult();
                return S7.Net.Types.Int.ToArray(buffer);
            }

            plc.ReadMultipleVarsAsync(variables, timeout.Token).GetAwaiter().GetResult();
            // 异常时 SDK 可能已修改部分 Value。整次成功后才生成可发布快照。
            var result = new short[Length];
            int index = 0;
            foreach (var variable in variables)
            {
                var part = Decode(variable.Value!, variable.Count);
                part.CopyTo(result, index);
                index += part.Length;
            }
            return result;
        });
        return CacheRead(values);
    }

    public override bool Write(ConnectInfo connection, short[] data) =>
        throw new NotSupportedException("实验读取组不提供写入。");
}
