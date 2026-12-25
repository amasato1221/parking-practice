namespace ParkingPractice.Core;

/// <summary>オートマ車のシフトの位置。</summary>
public enum Gear
{
    /// <summary>駐車。</summary>
    P,

    /// <summary>後退。</summary>
    R,

    /// <summary>中立。</summary>
    N,

    /// <summary>前進。</summary>
    D,
}

/// <summary>車の位置と向き。基準は後輪の軸の中央。</summary>
public readonly record struct Pose(Point RearAxle, double Heading);

/// <summary>運転の操作。</summary>
/// <param name="WheelDegrees">ハンドルの角度(右が正)。</param>
/// <param name="Throttle">アクセルの深さ(0〜1)。</param>
/// <param name="Brake">ブレーキの深さ(0〜1)。</param>
public readonly record struct DriveInput(double WheelDegrees, double Throttle, double Brake);

/// <summary>
/// 低速で走るオートマ車の動き。
/// 後輪が横滑りしない前提で計算するため、内輪差と車体前部の振り出しが寸法どおりに現れる。
/// </summary>
public sealed class Vehicle(VehicleSpec spec, Pose start)
{
    /// <summary>シフトを切り替えられるブレーキの深さの下限。</summary>
    public const double ShiftBrake = 0.1;

    /// <summary>シフトを切り替えられる速さの上限(メートル毎秒)。</summary>
    public const double ShiftSpeed = 0.3;

    private const double ThrottleAcceleration = 2.5;
    private const double BrakeDeceleration = 6;
    private const double CreepAcceleration = 0.8;
    private const double CreepSpeed = 1.6;
    private const double RollingResistance = 0.1;
    private const double SpeedResistance = 0.15;
    private const double MaxForwardSpeed = 20 / 3.6;
    private const double MaxReverseSpeed = 10 / 3.6;

    /// <summary>位置と向き。</summary>
    public Pose Pose { get; private set; } = start;

    /// <summary>速さ(メートル毎秒)。前進が正。</summary>
    public double Speed { get; private set; }

    /// <summary>シフトの位置。</summary>
    public Gear Gear { get; private set; } = Gear.P;

    /// <summary>前輪の切れ角(ラジアン)。右が正。</summary>
    public double SteerAngle { get; private set; }

    /// <summary>車体の範囲。</summary>
    public Box Body => GetBody(Pose);

    /// <summary>シフトを切り替える。ブレーキを踏み、ほぼ止まっているときだけ成功する。</summary>
    public bool TryShift(Gear gear, double brake)
    {
        if (gear == Gear)
        {
            return true;
        }

        if (brake < ShiftBrake || Math.Abs(Speed) > ShiftSpeed)
        {
            return false;
        }

        Gear = gear;
        return true;
    }

    /// <summary>操作に従って速さと前輪を更新し、一定時間後の位置を返す。車はまだ動かさない。</summary>
    public Pose Plan(DriveInput input, double seconds)
    {
        SteerAngle = ToSteerAngle(input.WheelDegrees);
        UpdateSpeed(input, seconds);
        return Predict(seconds);
    }

    /// <summary>今の速さと前輪のまま進んだ、一定時間後の位置を求める。</summary>
    public Pose Predict(double seconds) => Move(SteerAngle, Speed * seconds);

    /// <summary>ハンドルをある角度に保って動いた後の位置を求める。</summary>
    /// <param name="wheelDegrees">ハンドルの角度(右が正)。</param>
    /// <param name="distance">動く距離(メートル)。前進が正。</param>
    public Pose PredictMove(double wheelDegrees, double distance) => Move(ToSteerAngle(wheelDegrees), distance);

    /// <summary>計算した位置へ動かす。</summary>
    public void MoveTo(Pose pose) => Pose = pose;

    /// <summary>その場で止める。</summary>
    public void Stop() => Speed = 0;

    /// <summary>ある位置での車体の範囲を求める。</summary>
    public Box GetBody(Pose pose) => new(
        pose.RearAxle + (Point.Direction(pose.Heading) * ((spec.Length / 2) - spec.RearOverhang)),
        spec.Length,
        spec.Width,
        pose.Heading);

    private double ToSteerAngle(double wheelDegrees) =>
        Math.Clamp(wheelDegrees / SteeringConverter.MaxWheelDegrees, -1, 1) * spec.MaxSteerAngle;

    private Pose Move(double steerAngle, double distance)
    {
        var turn = distance * Math.Tan(steerAngle) / spec.Wheelbase;
        var direction = Point.Direction(Pose.Heading + (turn / 2));
        return new Pose(Pose.RearAxle + (direction * distance), Pose.Heading + turn);
    }

    private void UpdateSpeed(DriveInput input, double seconds)
    {
        if (Gear == Gear.P)
        {
            Speed = 0;
            return;
        }

        var direction = Gear switch
        {
            Gear.D => 1,
            Gear.R => -1,
            _ => 0,
        };

        // ブレーキを離すとゆっくり動き出し、速くなるほどその力が弱まる(クリープ現象)。
        var creep = CreepAcceleration * Math.Max(0, 1 - (Speed * direction / CreepSpeed));
        var speed = Speed + (direction * ((input.Throttle * ThrottleAcceleration) + creep) * seconds);
        var resistance = (input.Brake * BrakeDeceleration) + RollingResistance + (SpeedResistance * Math.Abs(speed));
        speed = Math.Sign(speed) * Math.Max(0, Math.Abs(speed) - (resistance * seconds));
        Speed = Math.Clamp(speed, -MaxReverseSpeed, MaxForwardSpeed);
    }
}
