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
        var practice = Follow(spec, ParkingTask.Reverse, Difficulty.Normal, x, y, heading);
        Assert.InRange(practice.Score!.Value, x == 0 ? 85 : 60, 100);
    }

    /// <summary>3種類の駐車、3段階の難しさ、2車種のすべての組み合わせで、案内だけで駐車できることを確かめる。</summary>
    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void すべての組み合わせで案内のとおりに駐車できる(ParkingTask task, Difficulty difficulty, bool isKei)
    {
        var practice = Follow(isKei ? VehicleSpec.LoadKei() : Standard, task, difficulty, 0, 0, 90);
        Assert.InRange(practice.Score!.Value, 70, 100);
    }

    public static TheoryData<ParkingTask, Difficulty, bool> AllCombinations()
    {
        var data = new TheoryData<ParkingTask, Difficulty, bool>();
        foreach (var task in Enum.GetValues<ParkingTask>())
        {
            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                data.Add(task, difficulty, false);
                data.Add(task, difficulty, true);
            }
        }

        return data;
    }

    /// <summary>位置や向きがずれても、案内だけで直して駐車できることを確かめる。</summary>
    [Theory]
    [InlineData(ParkingTask.Forward, 0, -0.6, 90)]
    [InlineData(ParkingTask.Forward, 0, 0, 94)]
    [InlineData(ParkingTask.Forward, 9.5, 0, 90)] // 切り始める位置を行き過ぎた
    [InlineData(ParkingTask.Forward, 9.5, -1.5, 130)] // 切るのが遅れた
    [InlineData(ParkingTask.Forward, 11.8, -2.5, 180)] // 右へ寄りすぎた
    [InlineData(ParkingTask.Parallel, 0, -0.5, 90)]
    [InlineData(ParkingTask.Parallel, 0, 0.2, 87)]
    [InlineData(ParkingTask.Parallel, 19, 0, 90)] // 止まる位置を行き過ぎた
    [InlineData(ParkingTask.Parallel, 15, 0, 90)] // 止まる位置の手前
    [InlineData(ParkingTask.Parallel, 13.5, 0.8, 120)] // 早く下がりすぎた
    [InlineData(ParkingTask.Parallel, 11, 2.6, 90)] // 枠の中で、後ろに寄りすぎた
    [InlineData(ParkingTask.Parallel, 13, 2, 90)] // まっすぐだが、枠から道路にはみ出した
    public void ずれても案内のとおりに直して駐車できる(ParkingTask task, double x, double y, double heading)
    {
        foreach (var spec in new[] { Standard, VehicleSpec.LoadKei() })
        {
            Follow(spec, task, Difficulty.Normal, x, y, heading);
        }
    }

    /// <summary>開始位置をずらし、駐車が終わるまで案内のとおりに操作する。</summary>
    private static Practice Follow(
        VehicleSpec spec, ParkingTask task, Difficulty difficulty, double x, double y, double heading)
    {
        var lot = ParkingLot.Create(task, difficulty, Standard);
        var practice = new Practice(spec, lot);
        practice.Vehicle.MoveTo(new Pose(lot.Start.RearAxle + new Point(x, y), heading * Degree));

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
        return practice;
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
    [InlineData(3.75, -0.5, 90, Gear.D, -540, AdviceKind.ShiftToReverse)] // 向きは通路と同じでも、通路の外。隣の車で前へ進めない
    [InlineData(0, -1.2, 180, Gear.D, 0, AdviceKind.None)] // 前後が逆
    public void 位置に応じて次の手順を案内する(
        double x, double y, double heading, Gear gear, double wheel, AdviceKind expected)
    {
        var lot = ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, Standard);
        var vehicle = new Vehicle(Standard, new Pose(new Point(x, y), heading * Degree));
        vehicle.TryShift(gear, 1);
        Assert.Equal(expected, new ParkingGuide(Standard, lot).GetAdvice(vehicle, wheel).Kind);
    }

    // 縦列駐車。目標の枠の中央は(0, 7.25)、止まる位置は x = 4.18。
    [Theory]
    [InlineData(4.18, 4.65, 90, Gear.D, 0, AdviceKind.ShiftToReverse)]
    [InlineData(5.5, 4.65, 90, Gear.R, 0, AdviceKind.ReverseStraight)] // 行き過ぎたら、切る前にまっすぐ下がる
    [InlineData(5.5, 4.65, 90, Gear.R, -540, AdviceKind.ReverseTurning)] // 切り始めた後は続ける
    [InlineData(4.2, 4.65, 90, Gear.R, 0, AdviceKind.Steer)]
    [InlineData(3, 4.65, 90, Gear.R, 0, AdviceKind.ShiftToDrive)] // 下がりすぎた
    [InlineData(4, 4.65, 80, Gear.R, 0, AdviceKind.ShiftToDrive)] // 左を向いている
    [InlineData(-1.5, 7.25, 90, Gear.R, 0, AdviceKind.Park)]
    [InlineData(-0.9, 7.25, 90, Gear.R, 0, AdviceKind.ReverseStraight)]
    [InlineData(-2.1, 7.25, 90, Gear.R, 0, AdviceKind.ShiftToDrive)]
    [InlineData(-2.1, 7.25, 90, Gear.D, 0, AdviceKind.ForwardStraight)]
    [InlineData(-0.9, 7.25, 90, Gear.D, 0, AdviceKind.ShiftToReverse)]
    [InlineData(-0.9, 6.8, 90, Gear.D, 540, AdviceKind.PullForward)] // 道路へ出て入れ直す
    [InlineData(-0.9, 7.25, 100, Gear.D, 0, AdviceKind.Steer)]
    public void 縦列駐車で次の手順を案内する(
        double x, double y, double heading, Gear gear, double wheel, AdviceKind expected) =>
        Assert.Equal(expected, GetAdvice(ParkingTask.Parallel, x, y, heading, gear, wheel));

    // 前向き駐車。枠は南向きで、止まる位置は x = -4.05、y = 4.8。
    [Theory]
    [InlineData(-8, 4.8, 90, Gear.D, 0, AdviceKind.GoToStopLine)]
    [InlineData(-4.05, 4.8, 90, Gear.D, 540, AdviceKind.ForwardTurning)]
    [InlineData(-3, 4.8, 90, Gear.D, 0, AdviceKind.ShiftToReverse)] // 行き過ぎた
    [InlineData(-3, 4.8, 90, Gear.R, 0, AdviceKind.BackOut)]
    [InlineData(-4.3, 4.8, 90, Gear.R, 0, AdviceKind.ShiftToDrive)]
    [InlineData(-4, 4, 110, Gear.D, 0, AdviceKind.ForwardStraight)] // 切るのが早い
    [InlineData(0, 1, 180, Gear.D, 0, AdviceKind.ForwardStraight)]
    [InlineData(0.6, 1, 180, Gear.D, 540, AdviceKind.Steer)]
    [InlineData(0, -1.2, 180, Gear.D, 0, AdviceKind.Park)]
    [InlineData(0.6, -1.2, 180, Gear.D, 0, AdviceKind.ShiftToReverse)] // 奥まで来たが収まっていない
    [InlineData(0, 1, 180, Gear.R, 0, AdviceKind.ShiftToDrive)] // すでに真ん中でまっすぐ
    public void 前向き駐車で次の手順を案内する(
        double x, double y, double heading, Gear gear, double wheel, AdviceKind expected) =>
        Assert.Equal(expected, GetAdvice(ParkingTask.Forward, x, y, heading, gear, wheel));

    [Fact]
    public void 動いている間は案内が細かく入れ替わらない()
    {
        var lot = ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, Standard);
        var guide = new ParkingGuide(Standard, lot);
        var vehicle = new Vehicle(Standard, lot.Start);
        vehicle.TryShift(Gear.D, 1);
        Assert.Equal(AdviceKind.Steer, guide.GetAdvice(vehicle, 90).Kind);
        vehicle.MoveTo(vehicle.Plan(new DriveInput(0, 1, 0), 0.1));
        Assert.NotEqual(0, vehicle.Speed);
        Assert.Equal(AdviceKind.GoToStopLine, guide.GetAdvice(vehicle, 90).Kind);
        Assert.Equal(AdviceKind.Steer, guide.GetAdvice(vehicle, 110).Kind);
    }

    private static AdviceKind GetAdvice(
        ParkingTask task, double x, double y, double heading, Gear gear, double wheel)
    {
        var lot = ParkingLot.Create(task, Difficulty.Normal, Standard);
        var vehicle = new Vehicle(Standard, new Pose(new Point(x, y), heading * Degree));
        vehicle.TryShift(gear, 1);
        return new ParkingGuide(Standard, lot).GetAdvice(vehicle, wheel).Kind;
    }

    [Fact]
    public void 止まる位置までの距離を伝える()
    {
        var lot = ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, Standard);
        var guide = new ParkingGuide(Standard, lot);
        var vehicle = new Vehicle(Standard, lot.Start);
        vehicle.TryShift(Gear.D, 1);
        Assert.Equal(3.753, guide.StopPose.RearAxle.X, 3);
        Assert.Equal(11.753, guide.GetAdvice(vehicle, 0).Distance!.Value, 3);
    }
}
