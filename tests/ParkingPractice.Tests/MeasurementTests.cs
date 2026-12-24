using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>時刻合わせと遅れの測定のテスト。</summary>
public class MeasurementTests
{
    [Fact]
    public void 百分位数を求め古い値を捨てる()
    {
        var window = new SampleWindow(4);
        Assert.Null(window.Percentile(50));
        foreach (var value in new double[] { 1000, 4, 1, 3, 2 })
        {
            window.Add(value);
        }

        Assert.Equal(4, window.Count);
        Assert.Equal(1, window.Percentile(0));
        Assert.Equal(2, window.Percentile(50));
        Assert.Equal(4, window.Percentile(95));
        window.Clear();
        Assert.Null(window.Percentile(50));
    }

    [Fact]
    public void 往復が最も短い測定から時計のずれを求める()
    {
        var sync = new ClockSynchronizer();
        Assert.Null(sync.OffsetMilliseconds);
        sync.Add(1000, 1100, 500); // 往復100
        sync.Add(2000, 2010, 1505); // 往復10
        sync.Add(3010, 3000, 0); // 受信が送信より前: 捨てる
        Assert.Equal(500, sync.OffsetMilliseconds);
        for (var i = 0; i < 16; i++)
        {
            sync.Add(4000, 4050, 3425);
        }

        Assert.Equal(600, sync.OffsetMilliseconds); // 古い測定は捨てられる
        sync.Clear();
        Assert.Null(sync.OffsetMilliseconds);
    }

    [Fact]
    public void 新しい操作があり通信の遅れが分かるときだけ測定する()
    {
        var meter = new LatencyMeter();
        meter.OnFrame(Snapshot(0, null), 0, 16); // 操作なし
        meter.OnFrame(Snapshot(1, null), 100, 16); // 時刻合わせの前
        Assert.Equal(0, meter.Count);
        Assert.Null(meter.Median);
        meter.OnFrame(Snapshot(2, 10), 105, 16);
        meter.OnFrame(Snapshot(2, 10), 121, 16); // 同じ操作は数えない
        Assert.Equal(1, meter.Count);
        Assert.Equal(31, meter.Median);
        Assert.Equal(31, meter.Percentile95);
        meter.Clear();
        Assert.Equal(0, meter.Count);
    }

    private static ControlSnapshot Snapshot(long count, double? latency) =>
        new(ControlState.Active, 0, 0, true, false, count, 100, latency, 0, 0, ViewDirection.Front);
}
