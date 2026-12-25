namespace ParkingPractice.Core;

/// <summary>手順の案内の種類。</summary>
public enum AdviceKind
{
    /// <summary>案内はない。</summary>
    None,

    /// <summary>「D」に入れて前へ進む準備をする。</summary>
    ShiftToDrive,

    /// <summary>止まって「R」に入れる。</summary>
    ShiftToReverse,

    /// <summary>止める位置まで前へ進む。</summary>
    GoToStopLine,

    /// <summary>止まったまま、ハンドルを目標の角度に合わせる。</summary>
    Steer,

    /// <summary>ハンドルを切ったまま下がる。</summary>
    ReverseTurning,

    /// <summary>ほぼまっすぐ下がる。</summary>
    ReverseStraight,

    /// <summary>位置を直すために前へ出る。</summary>
    PullForward,

    /// <summary>止まって「P」に入れる。</summary>
    Park,
}

/// <summary>次にすべきこと。</summary>
/// <param name="Kind">種類。</param>
/// <param name="WheelDegrees">目標のハンドルの角度(右が正)。</param>
/// <param name="Distance">止まるまでの距離(メートル)。決まらなければ null。</param>
public readonly record struct Advice(AdviceKind Kind, double WheelDegrees = 0, double? Distance = null);

/// <summary>車の位置から、バック駐車の次の手順を求める(要件 F-03)。</summary>
public sealed class ParkingGuide
{
    private const double Degree = Math.PI / 180;

    /// <summary>これより目標から外れたら、ハンドルを合わせるよう案内する角度。</summary>
    private const double SteerTolerance = 40;

    /// <summary>位置を合わせるときに目指す、枠の中心線上の点までの距離。</summary>
    private const double LookAhead = 2.5;

    private readonly VehicleSpec _spec;
    private readonly ParkingLot _lot;

    /// <summary>ハンドルをいっぱいまで切ったときに、後輪の軸の中央が描く円の半径。</summary>
    private readonly double _radius;

    /// <summary>車と駐車場に合わせた案内を作る。</summary>
    public ParkingGuide(VehicleSpec spec, ParkingLot lot)
    {
        _spec = spec;
        _lot = lot;
        _radius = spec.Wheelbase / Math.Tan(spec.MaxSteerAngle);

        // ここから右へいっぱいに切って下がると、ちょうど枠の中心線の上でまっすぐになる。
        var side = (lot.Start.RearAxle - lot.Slot.Center).Dot(lot.Slot.Forward);
        StopPose = new Pose(
            lot.Slot.Center + (lot.Slot.Right * _radius) + (lot.Slot.Forward * side), lot.Start.Heading);
    }

    /// <summary>後退を始める前に止まる位置。</summary>
    public Pose StopPose { get; }

    /// <summary>次にすべきことを求める。</summary>
    /// <param name="vehicle">車。</param>
    /// <param name="wheelDegrees">今のハンドルの角度。</param>
    public Advice GetAdvice(Vehicle vehicle, double wheelDegrees)
    {
        var slot = _lot.Slot;
        var offset = vehicle.Pose.RearAxle - slot.Center;
        var lateral = offset.Dot(slot.Right);
        var depth = offset.Dot(slot.Forward);
        var heading = Math.IEEERemainder(vehicle.Pose.Heading - slot.Heading, 2 * Math.PI);
        var center = (vehicle.Body.Center - slot.Center).Dot(slot.Forward);

        // 前後が逆に近い向きからの手順は用意していない。
        if (Math.Abs(heading) > 120 * Degree)
        {
            return default;
        }

        if (slot.Contains(vehicle.Body) && center < 0.2)
        {
            return new Advice(AdviceKind.Park);
        }

        // 通路に沿って進んでいて、まだ止まる位置に届いていない。
        var remaining = _radius - lateral;
        var isInAisle = Math.Abs(heading - (Math.PI / 2)) < 35 * Degree && depth > slot.Length / 2;
        if (isInAisle && vehicle.Gear != Gear.R && remaining > (vehicle.Gear == Gear.D ? 0.1 : 0.4))
        {
            return vehicle.Gear == Gear.D
                ? WithWheel(new Advice(AdviceKind.GoToStopLine, FollowAisle(depth, heading), remaining), wheelDegrees)
                : new Advice(AdviceKind.ShiftToDrive);
        }

        if (!isInAisle && vehicle.Gear == Gear.D)
        {
            return PullForward(lateral, heading, vehicle, wheelDegrees);
        }

        if (PlanReverse(lateral, heading, center, wheelDegrees) is not { } wheel)
        {
            return new Advice(AdviceKind.ShiftToDrive);
        }

        if (vehicle.Gear != Gear.R)
        {
            return new Advice(AdviceKind.ShiftToReverse);
        }

        return WithWheel(
            Math.Abs(wheel) > SteerTolerance
                ? new Advice(AdviceKind.ReverseTurning, wheel)
                : new Advice(AdviceKind.ReverseStraight, wheel, heading < 10 * Degree ? Math.Max(0, center) : null),
            wheelDegrees);
    }

    private static Advice WithWheel(Advice advice, double wheelDegrees) =>
        Math.Abs(advice.WheelDegrees - wheelDegrees) > SteerTolerance
            ? new Advice(AdviceKind.Steer, advice.WheelDegrees)
            : advice;

    /// <summary>通路の壁や駐車車両に近づかないよう、止まる位置まで通路と平行に進む。</summary>
    private double FollowAisle(double depth, double heading)
    {
        var drift = depth - (StopPose.RearAxle - _lot.Slot.Center).Dot(_lot.Slot.Forward);
        return ToWheel(2 * Math.Sin((Math.PI / 2) - heading + Math.Atan(drift / LookAhead)) / LookAhead);
    }

    /// <summary>後退するときのハンドルの角度を求める。前へ出て直す必要があれば null を返す。</summary>
    private double? PlanReverse(double lateral, double heading, double center, double wheelDegrees)
    {
        if (heading > 30 * Degree)
        {
            // いっぱいに切って下がった場合に、中心線から右へずれる量。切っている間は変わらない。
            var error = lateral - (_radius * (1 - Math.Cos(heading)));
            if (error < -0.35)
            {
                return null;
            }

            // 切るか戻すかの案内が細かく入れ替わらないよう、切っている間は判断を緩める。
            var tolerance = wheelDegrees > SteeringConverter.MaxWheelDegrees / 2 ? 0.35 : 0.1;
            return error <= tolerance ? SteeringConverter.MaxWheelDegrees : 0;
        }

        // 枠の奥まで来ても収まっていないか、最大に切っても間に合わなければ、前へ出て直す。
        var curvature = 2 * Math.Sin(heading - Math.Atan(lateral / LookAhead)) / LookAhead;
        return center < 0.2 || Math.Abs(curvature) > 1.3 / _radius ? null : ToWheel(curvature);
    }

    /// <summary>前へ出ながら、枠の中心線の上でまっすぐになるようにする。</summary>
    private Advice PullForward(double lateral, double heading, Vehicle vehicle, double wheelDegrees)
    {
        var front = (vehicle.Body.Center - _lot.Slot.Center).Dot(_lot.Slot.Forward) + (_spec.Length / 2);
        var limit = (_lot.Slot.Length / 2) + ParkingLot.AisleWidth - 0.8;
        var isAligned = Math.Abs(lateral) < 0.1 && Math.Abs(heading) < 3 * Degree;
        if (isAligned || front > limit)
        {
            return new Advice(AdviceKind.ShiftToReverse);
        }

        var curvature = 2 * Math.Sin(-heading - Math.Atan(lateral / LookAhead)) / LookAhead;
        return WithWheel(new Advice(AdviceKind.PullForward, ToWheel(curvature)), wheelDegrees);
    }

    /// <summary>曲がりの強さから、ハンドルの角度を求める。わずかなら、まっすぐとみなす。</summary>
    private double ToWheel(double curvature)
    {
        var wheel = Math.Atan(curvature * _spec.Wheelbase) / _spec.MaxSteerAngle * SteeringConverter.MaxWheelDegrees;
        return Math.Abs(wheel) < 30
            ? 0
            : Math.Clamp(wheel, -SteeringConverter.MaxWheelDegrees, SteeringConverter.MaxWheelDegrees);
    }
}
