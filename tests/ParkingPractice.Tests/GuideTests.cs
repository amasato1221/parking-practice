using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>手順の案内のテスト。</summary>
public class GuideTests
{
    private const double Degree = Math.PI / 180;

    private static readonly VehicleSpec Standard = VehicleSpec.LoadStandard();

    /// <summary>案内のとおりに操作すると駐車できることを、開始位置をずらしながら確かめる。</summary>
    [Theory]
    [InlineData(false, 0, 0, 90)]
    [InlineData(true, 0, 0, 90)]
    [InlineData(false, 0, -0.5, 90)]
    [InlineData(false, 0, 0.5, 86)]
    [InlineData(true, 0, -0.6, 94)]
    [InlineData(false, 12.5, 0, 90)] // 止まる位置を1 mほど行き過ぎた
    [InlineData(true, 13, 0, 90)]
    [InlineData(false, 10.4, -1.2, 45)] // 切り始めが早すぎて、前へ出て直す必要がある
    [InlineData(true, 9.5, -1.2, 45)]
    [InlineData(false, 8.3, -1.6, 15)]
    [InlineData(false, 7.4, -2, -15)]
    [InlineData(false, 8.5, -4.5, 0)] // 枠に入りかけたが、右へ寄りすぎた
    public void 案内のとおりに操作すると当たらずに駐車できる(bool isKei, double x, double y, double heading)
    {
        var spec = isKei ? VehicleSpec.LoadKei() : Standard;
        var lot = ParkingLot.CreateReverse(Standard);
        var start = new Pose(lot.Start.RearAxle + new Point(x, y), heading * Degree);
        var practice = new Practice(spec, lot);
        practice.Vehicle.MoveTo(start);

        // 人と同じように、ハンドルは示された角度まで回しきる。
        var (wheel, target) = (0.0, 0.0);
        for (var i = 0; i < 60 * 300 && !practice.IsCompleted; i++)
        {
            var advice = practice.Guide.GetAdvice(practice.Vehicle, wheel);
            var brake = 1.0;
            if (advice.Kind == AdviceKind.Steer)
            {
                target = advice.WheelDegrees;
            }

            wheel += Math.Clamp(target - wheel, -6, 6);
            switch (advice.Kind)
            {
                case AdviceKind.ShiftToDrive: practice.Shift(Gear.D, 1); break;
                case AdviceKind.ShiftToReverse: practice.Shift(Gear.R, 1); break;
                case AdviceKind.Park: practice.Shift(Gear.P, 1); break;
                case AdviceKind.Steer: break;
                default: brake = 0; break;
            }

            practice.Advance(new DriveInput(wheel, 0, brake), 1.0 / 60);
        }

        Assert.True(practice.IsCompleted, $"{practice.Vehicle.Pose} {practice.Guide.GetAdvice(practice.Vehicle, wheel)}");
        Assert.Equal(0, practice.ContactCount);
        Assert.InRange(practice.Score!.Value, x == 0 ? 85 : 60, 100);
    }

    [Theory]
    [InlineData(-8, 3.6, 90, Gear.P, 0, AdviceKind.ShiftToDrive)]
    [InlineData(-8, 3.6, 90, Gear.D, 0, AdviceKind.GoToStopLine)]
    [InlineData(-8, 3.6, 90, Gear.D, 100, AdviceKind.Steer)]
    [InlineData(3.75, 3.6, 90, Gear.D, 0, AdviceKind.ShiftToReverse)]
    [InlineData(3.5, 3.6, 90, Gear.R, 540, AdviceKind.ReverseTurning)] // 少し手前でも、そのまま続けられる
    [InlineData(3.75, 3.6, 90, Gear.R, 0, AdviceKind.Steer)]
    [InlineData(4.5, 3.6, 90, Gear.R, 0, AdviceKind.ReverseStraight)] // 行き過ぎたら、切る前にまっすぐ下がる
    [InlineData(4.05, 3.6, 90, Gear.R, 540, AdviceKind.ReverseTurning)] // 切り始めた後は判断を緩める
    [InlineData(4.05, 3.6, 90, Gear.R, 0, AdviceKind.ReverseStraight)]
    [InlineData(0, 2, 50, Gear.R, 540, AdviceKind.ShiftToDrive)]
    [InlineData(0, -2, 0, Gear.R, 0, AdviceKind.ReverseStraight)]
    [InlineData(0, -2, 0, Gear.N, 0, AdviceKind.ShiftToReverse)]
    [InlineData(1.5, -2, -20, Gear.R, 0, AdviceKind.ShiftToDrive)]
    [InlineData(0, -2, 0, Gear.D, 0, AdviceKind.ShiftToReverse)] // すでに真ん中でまっすぐ
    [InlineData(0.5, -2, 0, Gear.D, -340, AdviceKind.PullForward)]
    [InlineData(0.05, -2, 10, Gear.D, -340, AdviceKind.PullForward)]
    [InlineData(0.5, 1.8, 0, Gear.D, 0, AdviceKind.ShiftToReverse)] // 前の壁が近い
    [InlineData(0, -3.8, 0, Gear.R, 0, AdviceKind.Park)]
    [InlineData(0.6, -3.8, 0, Gear.R, 0, AdviceKind.ShiftToDrive)] // 奥まで来たが収まっていない
    [InlineData(0, -3.55, 0, Gear.R, 0, AdviceKind.ReverseStraight)] // 収まったが、まだ奥に余裕がある
    [InlineData(0.5, -2, 10, Gear.D, -540, AdviceKind.PullForward)] // 左右も傾きもずれている
    [InlineData(3.75, 3.6, 90, Gear.N, 0, AdviceKind.ShiftToReverse)]
    [InlineData(3.75, -0.5, 90, Gear.D, -540, AdviceKind.PullForward)] // 向きは通路と同じでも、通路の外
    [InlineData(0, -1.2, 180, Gear.D, 0, AdviceKind.None)] // 前後が逆
    public void 位置に応じて次の手順を案内する(
        double x, double y, double heading, Gear gear, double wheel, AdviceKind expected)
    {
        var lot = ParkingLot.CreateReverse(Standard);
        var vehicle = new Vehicle(Standard, new Pose(new Point(x, y), heading * Degree));
        vehicle.TryShift(gear, 1);
        Assert.Equal(expected, new ParkingGuide(Standard, lot).GetAdvice(vehicle, wheel).Kind);
    }

    [Fact]
    public void 止まる位置までの距離を伝える()
    {
        var lot = ParkingLot.CreateReverse(Standard);
        var guide = new ParkingGuide(Standard, lot);
        var vehicle = new Vehicle(Standard, lot.Start);
        vehicle.TryShift(Gear.D, 1);
        Assert.Equal(3.753, guide.StopPose.RearAxle.X, 3);
        Assert.Equal(11.753, guide.GetAdvice(vehicle, 0).Distance!.Value, 3);
    }
}
