using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>車の動き、図形、接触と終了の判定のテスト。</summary>
public class DrivingTests
{
    private const double Right = Math.PI / 2;

    private const string Json = """
        {"name":"普通車","length":4.4,"width":1.7,"height":1.5,"wheelbase":2.6,
         "rearOverhang":0.9,"track":1.5,"minTurningRadius":5.2}
        """;

    private static readonly VehicleSpec Spec = VehicleSpec.LoadStandard();

    private static readonly Pose Origin = new(new Point(0, 0), 0);

    [Fact]
    public void 図形の重なりを角度も含めて判定する()
    {
        var box = new Box(new Point(0, 0), 4, 2, 0);
        Assert.True(box.Intersects(new Box(new Point(1.9, 0), 4, 2, 0)));
        Assert.False(box.Intersects(new Box(new Point(2, 0), 4, 2, 0))); // 辺が触れるだけ
        Assert.False(box.Intersects(new Box(new Point(0, 4.1), 4, 2, 0)));
        Assert.True(box.Intersects(new Box(new Point(2.9, 0), 4, 2, Right)));
        Assert.True(box.Intersects(new Box(new Point(0, 0), 0.1, 0.1, 1))); // 内側

        // 外接する四角形は重なるが、斜めの辺の向きから見ると隙間がある。
        var diagonal = new Box(new Point(2.3, 3.3), 4, 1, Math.PI / 4 * 3);
        Assert.False(box.Intersects(diagonal));
        Assert.False(diagonal.Intersects(box));
    }

    // (前後にはみ出す, 左右にはみ出す) の全4通り。
    [Theory]
    [CombinatorialBooleans]
    public void 枠に収まる条件(bool overLength, bool overWidth)
    {
        var slot = new Box(new Point(5, 5), 5, 2.5, 0);
        var body = new Box(new Point(5 + (overWidth ? 0.5 : 0), 5 + (overLength ? 0.4 : 0)), 4.4, 1.7, 0);
        Assert.Equal(!overLength && !overWidth, slot.Contains(body));
    }

    [Fact]
    public void 斜めの車は角がはみ出せば収まらない()
    {
        var slot = new Box(new Point(0, 0), 5, 2.5, 0);
        Assert.True(slot.Contains(new Box(new Point(0, 0), 4.4, 1.7, 0.1)));
        Assert.False(slot.Contains(new Box(new Point(0, 0), 4.4, 1.7, 0.25)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{"length":"x"}""")]
    public void 読めない設定ファイルを断る(string json) =>
        Assert.Throws<FormatException>(() => VehicleSpec.Parse(json));

    [Fact]
    public void 付属の普通車は要件どおりの寸法() => Assert.Equal(("普通車", VehicleSpec.Parse(Json)), (Spec.Name, Spec));

    // 寸法の7つの条件を、1つずつ不正にする。
    [Theory]
    [InlineData("\"height\":1.5", "\"height\":0")]
    [InlineData("\"wheelbase\":2.6", "\"wheelbase\":0")]
    [InlineData("\"rearOverhang\":0.9", "\"rearOverhang\":-1")]
    [InlineData("\"length\":4.4", "\"length\":3")]
    [InlineData("\"track\":1.5", "\"track\":0")]
    [InlineData("\"width\":1.7", "\"width\":1.4")]
    [InlineData("\"minTurningRadius\":5.2", "\"minTurningRadius\":2.7")]
    public void 矛盾した寸法を断る(string valid, string invalid) =>
        Assert.Throws<FormatException>(() => VehicleSpec.Parse(Json.Replace(valid, invalid)));

    [Fact]
    public void いっぱいまで切ると外側の前輪が最小回転半径の円を描く()
    {
        var vehicle = Rolling(Gear.D);
        var input = new DriveInput(540, 0, 0);
        double minX = 0, maxX = 0;
        for (var i = 0; i < 120 * 60; i++)
        {
            vehicle.MoveTo(vehicle.Plan(input, 1.0 / 120));
            var forward = Point.Direction(vehicle.Pose.Heading);
            var side = Point.Direction(vehicle.Pose.Heading + Right);
            var outerFront = vehicle.Pose.RearAxle + (forward * 2.6) - (side * 0.75);
            minX = Math.Min(minX, outerFront.X);
            maxX = Math.Max(maxX, outerFront.X);
        }

        Assert.Equal(10.4, maxX - minX, 1);
    }

    [Theory]
    [InlineData(Gear.D, 90, 1)] // 前進で右に切ると、右を向く
    [InlineData(Gear.D, -90, -1)]
    [InlineData(Gear.R, 90, -1)] // 後退で右に切ると、車の後ろが右へ動き、前は左を向く
    [InlineData(Gear.R, -90, 1)]
    public void 切った向きに曲がる(Gear gear, double wheel, int sign)
    {
        var vehicle = Rolling(gear);
        Drive(vehicle, new DriveInput(wheel, 0, 0), 3);
        Assert.Equal(sign, Math.Sign(vehicle.Pose.Heading));
        Assert.Equal(Math.Sign(wheel), Math.Sign(vehicle.SteerAngle));
    }

    [Theory]
    [InlineData(Gear.D, 1)]
    [InlineData(Gear.R, -1)]
    [InlineData(Gear.N, 0)]
    [InlineData(Gear.P, 0)]
    public void ブレーキを離すとゆっくり動き出す(Gear gear, int direction)
    {
        var vehicle = Rolling(gear);
        Drive(vehicle, default, 10);
        Assert.Equal(direction, Math.Sign(vehicle.Speed));
        Assert.Equal(direction, Math.Sign(vehicle.Pose.RearAxle.Y));
        if (direction != 0)
        {
            Assert.InRange(Math.Abs(vehicle.Speed) * 3.6, 3, 6);
        }
    }

    [Fact]
    public void ブレーキで止まり止まり続ける()
    {
        var vehicle = Rolling(Gear.D);
        Drive(vehicle, new DriveInput(0, 0.5, 0), 3);
        Assert.True(vehicle.Speed > 1.5);
        Drive(vehicle, new DriveInput(0, 0, 0.5), 3);
        Assert.Equal(0, vehicle.Speed);
        var stopped = vehicle.Pose;
        Drive(vehicle, new DriveInput(0, 0, 0.2), 3); // 軽く踏むだけでも動き出さない
        Assert.Equal(stopped, vehicle.Pose);
    }

    [Theory]
    [InlineData(Gear.D, 20)]
    [InlineData(Gear.R, -10)]
    public void 速さに上限がある(Gear gear, double limit)
    {
        var vehicle = Rolling(gear);
        Drive(vehicle, new DriveInput(9999, 1, 0), 30);
        Assert.Equal(limit, vehicle.Speed * 3.6, 6);
        Assert.Equal(Spec.MaxSteerAngle, vehicle.SteerAngle, 9);
    }

    // (ブレーキを踏んでいる, ほぼ止まっている) の全4通り。
    [Theory]
    [CombinatorialBooleans]
    public void シフトを切り替えられる条件(bool brake, bool stopped)
    {
        var vehicle = Rolling(Gear.D);
        if (!stopped)
        {
            Drive(vehicle, default, 5);
        }

        Assert.Equal(brake && stopped, vehicle.TryShift(Gear.R, brake ? 0.1 : 0.09));
        Assert.True(vehicle.TryShift(vehicle.Gear, 0)); // 同じ位置なら、いつでも成功する
    }

    [Theory]
    [MemberData(nameof(GuideTests.AllCombinations), MemberType = typeof(GuideTests))]
    public void 開始位置では何にも当たらず枠の外にいる(ParkingTask task, Difficulty difficulty, bool isKei)
    {
        var lot = ParkingLot.Create(task, difficulty, Spec);
        var body = new Vehicle(isKei ? VehicleSpec.LoadKei() : Spec, lot.Start).Body;
        Assert.Equal((task, difficulty), (lot.Task, lot.Difficulty));
        Assert.DoesNotContain(lot.Obstacles, o => o.Box.Intersects(body));
        Assert.False(lot.Slot.Contains(body));
        Assert.DoesNotContain(lot.Obstacles, o => o.Box.Intersects(lot.Slot));
    }

    [Theory]
    [InlineData(ParkingTask.Reverse, Difficulty.Easy, 5, 2.8, 7, 0)]
    [InlineData(ParkingTask.Reverse, Difficulty.Normal, 5, 2.5, 6, 2)]
    [InlineData(ParkingTask.Reverse, Difficulty.Hard, 5, 2.3, 5.5, 2)]
    [InlineData(ParkingTask.Forward, Difficulty.Normal, 5, 2.5, 6, 2)]
    [InlineData(ParkingTask.Parallel, Difficulty.Easy, 7.5, 2.5, 7, 0)]
    [InlineData(ParkingTask.Parallel, Difficulty.Normal, 7, 2.5, 6, 2)]
    [InlineData(ParkingTask.Parallel, Difficulty.Hard, 6, 2.3, 5.5, 2)]
    public void 難しさで広さと隣の車が変わる(
        ParkingTask task, Difficulty difficulty, double length, double width, double aisle, int neighbors)
    {
        var lot = ParkingLot.Create(task, difficulty, Spec);
        Assert.Equal(task == ParkingTask.Parallel ? 3 : 11, lot.Slots.Count);
        Assert.Equal((length, width, aisle), (lot.Slot.Length, lot.Slot.Width, lot.AisleWidth));
        Assert.Equal(neighbors, lot.Obstacles.Count(o =>
            o.Kind == ObstacleKind.Car
            && (o.Box.Center - lot.Slot.Center).Dot(o.Box.Center - lot.Slot.Center) < 64
            && (task == ParkingTask.Parallel || Math.Abs(o.Box.Center.X) < 1.5 * width)));
        Assert.Equal(task == ParkingTask.Parallel, lot.Obstacles.Any(o => o.Kind == ObstacleKind.Curb));
    }

    [Fact]
    public void 課題と難しさの名前()
    {
        Assert.Equal(["バック駐車", "前向き駐車", "縦列駐車"], Enum.GetValues<ParkingTask>().Select(ParkingLot.NameOf));
        Assert.Equal(["やさしい", "ふつう", "むずかしい"], Enum.GetValues<Difficulty>().Select(ParkingLot.NameOf));
    }

    [Fact]
    public void 正しい手順なら一度も当たらずに駐車できる()
    {
        var practice = NewPractice();
        Assert.Equal(Notice.None, practice.Notice);
        practice.Advance(default, 1);
        Assert.Equal(0, practice.ElapsedSeconds); // 始める前は時間を数えない

        ParkCorrectly(practice);

        Assert.True(practice.IsCompleted);
        Assert.Equal(Notice.Completed, practice.Notice);
        Assert.Equal(0, practice.ContactCount);
        Assert.InRange(practice.ElapsedSeconds, 10, 60);

        var (pose, elapsed) = (practice.Vehicle.Pose, practice.ElapsedSeconds);
        practice.Shift(Gear.D, 1); // 終わった後は動かせない
        Run(practice, new DriveInput(0, 1, 0), 1);
        Assert.Equal((pose, elapsed, Gear.P), (practice.Vehicle.Pose, practice.ElapsedSeconds, practice.Vehicle.Gear));

        practice.Restart();
        Assert.False(practice.IsCompleted);
        Assert.Equal((practice.Lot.Start, 0.0), (practice.Vehicle.Pose, practice.ElapsedSeconds));
    }

    [Fact]
    public void 当たると止まり一度の接触は一回と数える()
    {
        var practice = NewPractice();
        practice.Shift(Gear.R, 1);
        Run(practice, new DriveInput(0, 0.3, 0), 10); // 後ろの壁に押し付け続ける
        Assert.True(practice.IsInContact);
        Assert.Equal(Notice.Contact, practice.Notice);
        Assert.Equal(1, practice.ContactCount);
        Assert.DoesNotContain(practice.Lot.Obstacles, o => o.Box.Intersects(practice.Vehicle.Body));

        practice.Shift(Gear.D, 1);
        Run(practice, default, 0.2); // 少し動いただけでは、まだ離れたとみなさない
        Assert.True(practice.IsInContact);
        Run(practice, default, 2);
        Assert.False(practice.IsInContact);
        Run(practice, new DriveInput(0, 0, 1), 1);
        practice.Shift(Gear.R, 1);
        Run(practice, default, 10);
        Assert.Equal(2, practice.ContactCount);
        practice.Restart();
        Assert.Equal((0, false), (practice.ContactCount, practice.IsInContact));
    }

    [Fact]
    public void ブレーキなしの切り替えを知らせ成功か時間で消える()
    {
        var practice = NewPractice();
        practice.Shift(Gear.D, 0);
        Assert.Equal(Notice.BrakeToShift, practice.Notice);
        practice.Shift(Gear.D, 1);
        Assert.Equal(Notice.None, practice.Notice);
        practice.Shift(Gear.R, 0);
        Run(practice, new DriveInput(0, 0, 1), 1.9);
        Assert.Equal(Notice.BrakeToShift, practice.Notice);
        Run(practice, new DriveInput(0, 0, 1), 0.2);
        Assert.Equal(Notice.None, practice.Notice);
    }

    // 終了の3条件(Pに入れた, 枠に収まった, 向きが正しい)の全8通り。
    [Theory]
    [CombinatorialBooleans]
    public void 駐車が終わる条件(bool park, bool inside, bool facing)
    {
        // 前後の余裕が同じになる位置に、後輪の軸を置く。
        var offset = ((Spec.Length / 2) - Spec.RearOverhang) * (facing ? 1 : -1);
        var lot = ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, Spec);
        var start = new Pose(lot.Slot.Center + new Point(inside ? 0 : 0.6, -offset), facing ? 0 : Math.PI);
        var practice = new Practice(Spec, lot with { Start = start, Obstacles = [] });
        practice.Shift(Gear.N, 1);
        Run(practice, new DriveInput(0, 0, 1), 0.1);
        practice.Shift(park ? Gear.P : Gear.D, 1);
        Assert.Equal(park && inside && facing, practice.IsCompleted);
        Assert.Equal(
            (park, inside, facing) switch
            {
                (false, _, _) => Notice.None,
                (_, false, _) => Notice.OutsideSlot,
                (_, _, false) => Notice.WrongDirection,
                _ => Notice.Completed,
            },
            practice.Notice);
    }

    [Theory]
    [InlineData(1.0 / 30)]
    [InlineData(1.0 / 144)]
    public void 描画の速さが違っても同じ動きになる(double frame)
    {
        var expected = NewPractice();
        var actual = NewPractice();
        foreach (var practice in new[] { expected, actual })
        {
            practice.Shift(Gear.D, 1);
        }

        Run(expected, new DriveInput(100, 0.2, 0), 2);
        for (var i = 0; i < Math.Round(2 / frame); i++)
        {
            actual.Advance(new DriveInput(100, 0.2, 0), frame);
        }

        Assert.Equal(expected.Vehicle.Pose.RearAxle.X, actual.Vehicle.Pose.RearAxle.X, 0.05);
        Assert.Equal(expected.Vehicle.Pose.Heading, actual.Vehicle.Pose.Heading, 0.02);
    }

    [Fact]
    public void 長く止まった後も車が飛ばない()
    {
        var practice = NewPractice();
        practice.Shift(Gear.D, 1);
        practice.Advance(new DriveInput(0, 1, 0), 60);
        Assert.InRange(practice.ElapsedSeconds, 0.05, 0.11);
    }

    [Fact]
    public void キーボードで運転できる()
    {
        var keyboard = new KeyboardDriver();
        DriveInput Hold(DriveKeys keys, double seconds)
        {
            DriveInput result = default;
            for (var i = 0; i < Math.Round(seconds * 100); i++)
            {
                result = keyboard.Update(keys, 0.01);
            }

            return result;
        }

        Assert.Equal(180, Hold(new(false, true, false, false, false), 0.5).WheelDegrees, 6);
        Assert.Equal(180, Hold(default, 1).WheelDegrees, 6); // 離しても保つ
        Assert.Equal(180, Hold(new(true, true, false, false, false), 1).WheelDegrees, 6); // 両方なら動かない
        Assert.Equal(-540, Hold(new(true, false, false, false, false), 9).WheelDegrees, 6);
        Assert.Equal(0, Hold(new(false, false, false, false, true), 2).WheelDegrees, 6);
        var pedals = Hold(new(false, false, true, true, false), 1);
        Assert.Equal((0.5, 1), (pedals.Throttle, pedals.Brake));
        var released = Hold(default, 1);
        Assert.Equal((0, 0), (released.Throttle, released.Brake));
        Hold(new(false, true, false, false, false), 1);
        keyboard.Reset();
        Assert.Equal(0, keyboard.Update(default, 0.01).WheelDegrees);
    }

    [Fact]
    public void 端末がつながるまではキーボードつながった後は端末で運転する()
    {
        var now = 1000.0;
        var session = new ControlSession(() => now);
        var practice = NewPractice();
        var desk = new DrivingDesk(session, practice);
        void Frames(DriveKeys keys, int count, ClientMessage? held = null)
        {
            for (var i = 0; i < count; i++, now += 10)
            {
                if (held is not null)
                {
                    session.Handle(held);
                }

                desk.Update(keys, 0.01);
            }
        }

        Frames(new(false, false, false, true, false), 50);
        desk.PressGear(Gear.D);
        desk.PressView(ViewDirection.Left);
        Frames(new(false, true, false, true, false), 50);
        Assert.Equal((true, Gear.D, ViewDirection.Left), (desk.UsesKeyboard, practice.Vehicle.Gear, desk.View));
        Assert.True(desk.Input.WheelDegrees > 100);
        Frames(new(false, false, true, false, false), 200);
        Assert.True(session.Feedback.SpeedKmh > 3);
        desk.PressRestart();
        Frames(default, 1);
        Assert.Equal((practice.Lot.Start, Gear.P), (practice.Vehicle.Pose, session.Feedback.Gear));

        // 端末がつながると、キーボードの操作は無視する。
        session.Handle(new ClientMessage.Input(0, 0, -90, 0, 1, ViewDirection.Back));
        session.Handle(new ClientMessage.Shift(Gear.R));
        desk.PressGear(Gear.N);
        Frames(new(true, false, true, false, false), 1);
        Assert.Equal((false, Gear.R, ViewDirection.Back), (desk.UsesKeyboard, practice.Vehicle.Gear, desk.View));
        Assert.Equal(new DriveInput(0, 0, 1), desk.Input);
        Frames(default, 100, new ClientMessage.Input(0, 0, -90, 0.2, 0, ViewDirection.Front));
        Assert.True(practice.Vehicle.Speed < -0.5);

        // やり直しだけは、キーボードからも受け付ける。
        desk.PressRestart();
        Frames(default, 1);
        Assert.Equal(practice.Lot.Start, practice.Vehicle.Pose);
        session.Handle(new ClientMessage.Input(0, 0, -90, 0, 1, ViewDirection.Front));
        session.Handle(new ClientMessage.Shift(Gear.R));
        Frames(default, 1);
        Frames(default, 100, new ClientMessage.Input(0, 0, -90, 0.2, 0, ViewDirection.Front));

        // 端末が途切れたら、自動で止まる。
        now += 600;
        Frames(default, 100);
        Assert.Equal(0, practice.Vehicle.Speed);

        // 接続をやめるとキーボードに戻り、押しておいた操作は残っていない。
        session.Reset();
        Frames(default, 1);
        Assert.Equal((true, Gear.R, ViewDirection.Front), (desk.UsesKeyboard, practice.Vehicle.Gear, desk.View));
    }

    [Fact]
    public void 描く位置は計算の刻みの間も進む()
    {
        var practice = NewPractice();
        practice.Shift(Gear.D, 1);
        Run(practice, default, 2);
        practice.Advance(default, Practice.StepSeconds / 2);
        Assert.True(practice.DisplayPose.RearAxle.X > practice.Vehicle.Pose.RearAxle.X);
    }

    /// <summary>枠の先まで進み、右へいっぱいに切って下がり、まっすぐに戻して入れる。</summary>
    private static void ParkCorrectly(Practice practice)
    {
        var stop = new DriveInput(0, 0, 1);
        var pose = () => practice.Vehicle.Pose;
        practice.Shift(Gear.D, 1);
        RunUntil(practice, default, () => pose().RearAxle.X > 3.7);
        Run(practice, stop, 1);
        practice.Shift(Gear.R, 1);
        RunUntil(practice, new DriveInput(540, 0, 0), () => pose().Heading < 0.01);
        Run(practice, stop, 1);
        RunUntil(practice, default, () => pose().RearAxle.Y < -3.9);
        Run(practice, stop, 1);
        practice.Shift(Gear.P, 1);
    }

    private static Practice NewPractice() => new(Spec, ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, Spec));

    private static Vehicle Rolling(Gear gear)
    {
        var vehicle = new Vehicle(Spec, Origin);
        Assert.True(vehicle.TryShift(gear, 1));
        return vehicle;
    }

    private static void Drive(Vehicle vehicle, DriveInput input, double seconds)
    {
        for (var i = 0; i < seconds * 120; i++)
        {
            vehicle.MoveTo(vehicle.Plan(input, 1.0 / 120));
        }
    }

    private static void Run(Practice practice, DriveInput input, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 60); i++)
        {
            practice.Advance(input, 1.0 / 60);
        }
    }

    private static void RunUntil(Practice practice, DriveInput input, Func<bool> condition)
    {
        for (var i = 0; i < 60 * 60 && !condition(); i++)
        {
            practice.Advance(input, 1.0 / 60);
        }

        Assert.True(condition());
    }
}
