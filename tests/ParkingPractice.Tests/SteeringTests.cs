using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>傾きからハンドルの角度への変換のテスト。</summary>
public class SteeringTests
{
    [Theory]
    [InlineData(90, 0, 90, true)] // 縦に立てる: 端末の上端が上
    [InlineData(0, -90, 0, true)] // 右の縁が上
    [InlineData(0, 90, 180, true)] // 左の縁が上
    [InlineData(0, 0, 0, false)] // 水平に置く
    [InlineData(14, 0, 90, false)] // 下限より少し寝ている
    [InlineData(16, 0, 90, true)] // 下限より少し立っている
    public void 面内の上の角度と信頼できるかを求める(double beta, double gamma, double angle, bool reliable)
    {
        var reading = TiltCalculator.Calculate(beta, gamma);
        Assert.Equal(reliable, reading.IsReliable);
        if (reliable)
        {
            Assert.Equal(0, Math.IEEERemainder(reading.AngleDegrees - angle, 360), 6);
        }
    }

    [Fact]
    public void gammaが切り替わる姿勢の前後でも角度が連続する()
    {
        // 同じ姿勢の近くで、ブラウザは (beta, gamma) を (30, 89.9) から (150, -89.9) へ飛ばす。
        var before = TiltCalculator.Calculate(30, 89.9).AngleDegrees;
        var after = TiltCalculator.Calculate(150, -89.9).AngleDegrees;
        Assert.InRange(Math.Abs(Math.IEEERemainder(after - before, 360)), 0, 1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)] // 反応しない範囲の端
    [InlineData(-2, 0)]
    [InlineData(46, 270)] // (46-2)/(90-2) = 半分
    [InlineData(-46, -270)]
    [InlineData(90, 540)]
    [InlineData(-90, -540)]
    [InlineData(170, 540)] // 上限を超えない
    public void 傾きをハンドルの角度へ変換する(double tilt, double wheel) =>
        Assert.Equal(wheel, new SteeringConverter { FullLockTiltDegrees = 90 }.ToWheelDegrees(tilt), 6);

    [Fact]
    public void 反応しない範囲を出た直後に値が飛ばない() =>
        Assert.InRange(new SteeringConverter().ToWheelDegrees(2.01), 0, 0.1);

    [Theory]
    [InlineData(10, 45)]
    [InlineData(45, 45)]
    [InlineData(60, 60)]
    [InlineData(120, 120)]
    [InlineData(180, 180)]
    [InlineData(500, 180)]
    public void 感度を範囲内に丸める(double value, double expected)
    {
        var converter = new SteeringConverter { FullLockTiltDegrees = value };
        Assert.Equal(expected, converter.FullLockTiltDegrees);
        Assert.Equal(540, converter.ToWheelDegrees(expected), 6);
    }

    [Fact]
    public void 感度の標準は実機確認で選んだ120度() =>
        Assert.Equal(120, new SteeringConverter().FullLockTiltDegrees);

    [Fact]
    public void 百八十度をまたいでも反対側へ飛ばない()
    {
        var converter = new SteeringConverter();
        foreach (var angle in new double[] { 100, 170, -160, -100 })
        {
            converter.Update(angle);
        }

        Assert.Equal(160, converter.TiltDegrees, 6);
    }

    [Fact]
    public void 中央合わせとやり直し()
    {
        var converter = new SteeringConverter();
        converter.Update(10);
        converter.Update(40);
        Assert.Equal(30, converter.TiltDegrees, 6);
        converter.Center();
        converter.Update(45);
        Assert.Equal(5, converter.TiltDegrees, 6);
        converter.Reset();
        converter.Update(120);
        Assert.Equal(0, converter.TiltDegrees);
    }

    [Fact]
    public void フィルターは静止中の揺れを半分以下に抑える()
    {
        var filter = new OneEuroFilter();
        var max = 0.0;
        for (var i = 0; i < 240; i++)
        {
            var output = filter.Filter(i % 2 == 0 ? 0.5 : -0.5, i * 1000.0 / 60);
            max = i < 60 ? 0 : Math.Max(max, Math.Abs(output));
        }

        Assert.InRange(max, 0, 0.25);
    }

    [Fact]
    public void フィルターは速い動きに20ミリ秒以内で追いつく()
    {
        const double speed = 180; // 度/秒
        var filter = new OneEuroFilter();
        double value = 0, output = 0;
        for (var i = 0; i < 60; i++)
        {
            value = speed * i / 60;
            output = filter.Filter(value, i * 1000.0 / 60);
        }

        Assert.InRange((value - output) / speed * 1000, 0, 20);
    }

    [Fact]
    public void フィルターは同時刻の値を無視しやり直すと次の値を採用する()
    {
        var filter = new OneEuroFilter();
        Assert.Equal(1, filter.Filter(1, 0));
        Assert.Equal(1, filter.Filter(100, 0));
        Assert.Equal(1, filter.Filter(100, -5));
        filter.Reset();
        Assert.Equal(50, filter.Filter(50, 10));
    }
}
