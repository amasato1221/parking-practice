namespace ParkingPractice.Core;

/// <summary>手順の案内の種類。</summary>
public enum AdviceKind
{
    /// <summary>案内はない。</summary>
    None,

    /// <summary>止まって「D」に入れる。</summary>
    ShiftToDrive,

    /// <summary>止まって「R」に入れる。</summary>
    ShiftToReverse,

    /// <summary>ハンドルを切る前に止める位置まで、前へ進む。</summary>
    GoToStopLine,

    /// <summary>止まったまま、ハンドルを目標の角度に合わせる。</summary>
    Steer,

    /// <summary>ハンドルを切ったまま下がる。</summary>
    ReverseTurning,

    /// <summary>ほぼまっすぐ下がる。</summary>
    ReverseStraight,

    /// <summary>ハンドルを切ったまま進む。</summary>
    ForwardTurning,

    /// <summary>ほぼまっすぐ進む。</summary>
    ForwardStraight,

    /// <summary>位置を直すために前へ出る。</summary>
    PullForward,

    /// <summary>位置を直すために後ろへ下がる。</summary>
    BackOut,

    /// <summary>止まって「P」に入れる。</summary>
    Park,
}

/// <summary>次にすべきこと。</summary>
/// <param name="Kind">種類。</param>
/// <param name="WheelDegrees">目標のハンドルの角度(右が正)。</param>
/// <param name="Distance">止まるまでの距離(メートル)。決まらなければ null。</param>
public readonly record struct Advice(AdviceKind Kind, double WheelDegrees = 0, double? Distance = null);

/// <summary>車の位置から、駐車の次の手順を求める(要件 F-03)。</summary>
public sealed class ParkingGuide
{
    private const double Degree = Math.PI / 180;
    private const double Full = SteeringConverter.MaxWheelDegrees;

    /// <summary>これより目標から外れたら、ハンドルを合わせるよう案内する角度。</summary>
    private const double SteerTolerance = 40;

    /// <summary>動いている間は、案内が細かく入れ替わらないよう、大きく外れるまで続けさせる。</summary>
    private const double MovingSteerTolerance = 100;

    /// <summary>位置を合わせるときに目指す点までの距離。</summary>
    private const double LookAhead = 2.5;

    /// <summary>この距離だけ進んだ先で何かに当たるなら、別の手順に切り替える。</summary>
    private const double SafeDistance = 0.4;

    /// <summary>周りの物との間に空けたい隙間。</summary>
    private const double Clearance = 0.05;

    /// <summary>前向き駐車で、外側の前の角が隣の車に当たらないよう、早めに切り始める距離。</summary>
    private const double EarlyTurn = 0.3;

    /// <summary>縦列駐車で目指す前後の位置。前の角が前の車に当たらないよう、枠の中央より少し後ろにする。</summary>
    private const double ParallelCenter = -0.2;

    private readonly VehicleSpec _spec;
    private readonly ParkingLot _lot;

    /// <summary>ハンドルをいっぱいまで切ったときに、後輪の軸の中央が描く円の半径。</summary>
    private readonly double _radius;

    /// <summary>車が枠の中央にあるときの、後輪の軸の前後の位置。</summary>
    private readonly double _parkedDepth;

    private readonly State _stop;

    /// <summary>車と駐車場に合わせた案内を作る。</summary>
    public ParkingGuide(VehicleSpec spec, ParkingLot lot)
    {
        _spec = spec;
        _lot = lot;
        _radius = spec.Wheelbase / Math.Tan(spec.MaxSteerAngle);
        _parkedDepth = spec.RearOverhang - (spec.Length / 2);

        var start = Locate(lot.Start);
        _stop = lot.Task switch
        {
            // ここから右へいっぱいに切ると、ちょうど枠の中心線の上でまっすぐになる。
            ParkingTask.Reverse => start with { Lateral = _radius },
            ParkingTask.Forward => start with { Lateral = _radius + EarlyTurn },

            // ここから左、右の順にいっぱいに切って下がると、枠の中央でまっすぐになる。
            _ => start with { Depth = _parkedDepth + ParallelCenter + SwingLength(start) },
        };
        StopPose = new Pose(
            lot.Slot.Center + (lot.Slot.Right * _stop.Lateral) + (lot.Slot.Forward * _stop.Depth), lot.Start.Heading);
    }

    /// <summary>ハンドルを切り始める前に止まる位置。</summary>
    public Pose StopPose { get; }

    private Gear EntryGear => _lot.Task == ParkingTask.Forward ? Gear.D : Gear.R;

    /// <summary>次にすべきことを求める。</summary>
    /// <param name="vehicle">車。</param>
    /// <param name="wheelDegrees">今のハンドルの角度。</param>
    public Advice GetAdvice(Vehicle vehicle, double wheelDegrees)
    {
        var state = Locate(vehicle.Pose);

        // 前後が逆に近い向きからの手順は用意していない。
        if (Math.Abs(state.Heading) > 120 * Degree)
        {
            return default;
        }

        if (_lot.Slot.Contains(vehicle.Body) && IsDeepEnough(state))
        {
            return new Advice(AdviceKind.Park);
        }

        if (GetApproachDistance(state, vehicle.Gear) is { } distance)
        {
            return vehicle.Gear == Gear.D
                ? WithWheel(new Advice(AdviceKind.GoToStopLine, FollowAisle(state), distance), wheelDegrees, vehicle)
                : new Advice(AdviceKind.ShiftToDrive);
        }

        var isCorrecting = vehicle.Gear == (EntryGear == Gear.D ? Gear.R : Gear.D);
        var plan = isCorrecting ? PlanCorrection(state) : PlanEntry(state, wheelDegrees);
        if (plan is { } advice
            && !IsBlocked(vehicle.Pose, advice.WheelDegrees, isCorrecting == (EntryGear == Gear.D) ? -1 : 1))
        {
            return isCorrecting || vehicle.Gear == EntryGear ? WithWheel(advice, wheelDegrees, vehicle) : ShiftTo(EntryGear);
        }

        return ShiftTo(isCorrecting ? EntryGear : EntryGear == Gear.D ? Gear.R : Gear.D);
    }

    private static Advice ShiftTo(Gear gear) =>
        new(gear == Gear.D ? AdviceKind.ShiftToDrive : AdviceKind.ShiftToReverse);

    private static Advice WithWheel(Advice advice, double wheelDegrees, Vehicle vehicle) =>
        Math.Abs(advice.WheelDegrees - wheelDegrees) > (vehicle.Speed == 0 ? SteerTolerance : MovingSteerTolerance)
            ? new Advice(AdviceKind.Steer, advice.WheelDegrees)
            : advice;

    /// <summary>前へ進みながら、目標の線の上でまっすぐになるための曲がりの強さ(右が正)。</summary>
    private static double SteerForward(double lateral, double heading) =>
        2 * Math.Sin(-heading - Math.Atan(lateral / LookAhead)) / LookAhead;

    /// <summary>下がりながら、目標の線の上でまっすぐになるための曲がりの強さ(右が正)。</summary>
    private static double SteerBackward(double lateral, double heading) =>
        2 * Math.Sin(heading - Math.Atan(lateral / LookAhead)) / LookAhead;

    /// <summary>枠を基準とした、後輪の軸の位置と車の向きを求める。</summary>
    private State Locate(Pose pose)
    {
        var offset = pose.RearAxle - _lot.Slot.Center;
        var heading = Math.IEEERemainder(pose.Heading - _lot.Slot.Heading, 2 * Math.PI);
        var depth = offset.Dot(_lot.Slot.Forward);
        return new State(
            offset.Dot(_lot.Slot.Right), depth, heading, depth - (_parkedDepth * Math.Cos(heading)));
    }

    /// <summary>枠の中で、前後の位置が十分に奥か。縦列駐車では、中央に近いか。</summary>
    private bool IsDeepEnough(State state) => _lot.Task switch
    {
        ParkingTask.Reverse => state.Center < 0.2,
        ParkingTask.Forward => state.Center > -0.2,

        // まだ傾いていれば、目指す位置までは下がりながらまっすぐにする。
        _ => state.Center > ParallelCenter - 0.25
            && state.Center < ParallelCenter + (Math.Abs(state.Heading) < 3 * Degree ? 0.25 : 0),
    };

    /// <summary>通路を進んでいて、まだ止まる位置に届いていなければ、残りの距離を返す。</summary>
    private double? GetApproachDistance(State state, Gear gear)
    {
        var isParallel = _lot.Task == ParkingTask.Parallel;
        var isAlongAisle = Math.Abs(state.Heading - _stop.Heading) < 35 * Degree;
        var isInAisle = isParallel
            ? state.Lateral > _lot.Slot.Width / 2
            : Math.Abs(state.Depth) > _lot.Slot.Length / 2;
        if (!isAlongAisle || !isInAisle || gear == Gear.R)
        {
            return null;
        }

        // 右側の枠では横方向、左側の縦の枠では前後の方向が、通路に沿った距離になる。
        var remaining = isParallel ? _stop.Depth - state.Depth
            : _lot.Task == ParkingTask.Reverse ? _stop.Lateral - state.Lateral
            : state.Lateral - _stop.Lateral;
        return remaining > (gear == Gear.D ? 0.1 : 0.4) ? remaining : null;
    }

    /// <summary>通路の壁や駐車車両に近づかないよう、止まる位置まで通路と平行に進む。</summary>
    private double FollowAisle(State state)
    {
        // 通路の進行方向から見て、右へどれだけ外れているか。
        var drift = _lot.Task switch
        {
            ParkingTask.Reverse => _stop.Depth - state.Depth,
            ParkingTask.Forward => state.Depth - _stop.Depth,
            _ => state.Lateral - _stop.Lateral,
        };
        return ToWheel(SteerForward(drift, state.Heading - _stop.Heading));
    }

    /// <summary>枠に入れる動きを求める。前後に動いて直す必要があれば null を返す。</summary>
    private Advice? PlanEntry(State state, double wheelDegrees) => _lot.Task switch
    {
        ParkingTask.Reverse => PlanReverse(state, wheelDegrees),
        ParkingTask.Forward => PlanForward(state, wheelDegrees),
        _ => PlanParallel(state, wheelDegrees),
    };

    private Advice? PlanReverse(State state, double wheelDegrees)
    {
        if (state.Heading > 30 * Degree)
        {
            // いっぱいに切って下がった場合に、中心線から右へずれる量。切っている間は変わらない。
            var error = state.Lateral - ArcOffset(state.Heading);

            // 切るか戻すかの案内が細かく入れ替わらないよう、切っている間は判断を緩める。
            var tolerance = wheelDegrees > Full / 2 ? 0.35 : 0.1;
            return error < -0.35 ? null
                : error <= tolerance ? new Advice(AdviceKind.ReverseTurning, Full)
                : new Advice(AdviceKind.ReverseStraight);
        }

        // 枠の奥まで来ても収まっていないか、最大に切っても間に合わなければ、前へ出て直す。
        var curvature = SteerBackward(state.Lateral, state.Heading);
        return state.Center < 0.2 || (IsTooTight(curvature) && !IsAtLimit(state, 1.5)) ? null : MoveBack(curvature, state);
    }

    private Advice? PlanForward(State state, double wheelDegrees)
    {
        if (state.Heading < -20 * Degree)
        {
            var error = state.Lateral - ArcOffset(state.Heading);
            var tolerance = EarlyTurn + (wheelDegrees > Full / 2 ? 0.35 : 0.1);
            return error < -0.35 ? null
                : error <= tolerance ? new Advice(AdviceKind.ForwardTurning, Full)
                : new Advice(AdviceKind.ForwardStraight);
        }

        var curvature = SteerForward(state.Lateral, state.Heading);
        if (state.Center > -0.2 || (IsTooTight(curvature) && !IsAtLimit(state, 1.5)))
        {
            return null;
        }

        var wheel = ToWheel(curvature);
        return Math.Abs(wheel) > SteerTolerance
            ? new Advice(AdviceKind.ForwardTurning, wheel)
            : new Advice(AdviceKind.ForwardStraight, wheel, -state.Center);
    }

    private Advice? PlanParallel(State state, double wheelDegrees)
    {
        // 枠の中で、ほぼまっすぐになった。
        if (Math.Abs(state.Heading) < 8 * Degree && Math.Abs(state.Lateral) < 0.3)
        {
            return state.Center < ParallelCenter ? null : MoveBack(SteerBackward(state.Lateral, state.Heading), state);
        }

        // 今から右へいっぱいに切って、まっすぐになったときの左右のずれ。
        var error = state.Lateral - ArcOffset(state.Heading);
        if (state.Heading < -8 * Degree || error < -0.3)
        {
            return null;
        }

        if (error <= 0.03)
        {
            return new Advice(AdviceKind.ReverseTurning, Full);
        }

        // 左へ切り始める前なら、枠の中央に入る位置まで、まっすぐ下がる。
        var overshoot = state.Depth - SwingLength(state) - _parkedDepth - ParallelCenter;
        if (overshoot < -0.5)
        {
            return null;
        }

        return overshoot > 0.15 && state.Heading < 8 * Degree && wheelDegrees > -Full / 2
            ? new Advice(
                AdviceKind.ReverseStraight, ToWheel(SteerBackward(state.Lateral - _stop.Lateral, state.Heading)), overshoot)
            : new Advice(AdviceKind.ReverseTurning, -Full);
    }

    /// <summary>位置を直す動きを求める。直し終えたか、それ以上動けなければ null を返す。</summary>
    private Advice? PlanCorrection(State state)
    {
        if (_lot.Task == ParkingTask.Parallel)
        {
            // 枠の中でまっすぐなら、前後の位置だけを直す。そうでなければ、道路へ出て入れ直す。
            if (Math.Abs(state.Heading) < 8 * Degree && Math.Abs(state.Lateral) < 0.3)
            {
                return state.Center < ParallelCenter
                    ? new Advice(
                        AdviceKind.ForwardStraight, ToWheel(SteerForward(state.Lateral, state.Heading)), ParallelCenter - state.Center)
                    : null;
            }

            // 道路と平行になるまで進んでから入れ直す。
            var isParallelToRoad = Math.Abs(state.Heading) < 5 * Degree;
            return state.Depth > _stop.Depth + (isParallelToRoad ? -0.1 : 4)
                ? null
                : new Advice(
                    AdviceKind.PullForward, ToWheel(SteerForward(state.Lateral - _stop.Lateral, state.Heading)));
        }

        var isForward = _lot.Task == ParkingTask.Forward;
        if (isForward && state.Heading < -70 * Degree)
        {
            // 通路で行き過ぎただけなら、切り始める位置までまっすぐ戻る。
            return state.Lateral < _stop.Lateral ? new Advice(AdviceKind.BackOut) : null;
        }

        var isAligned = Math.Abs(state.Lateral) < 0.1 && Math.Abs(state.Heading) < 3 * Degree;
        if (isAligned || IsAtLimit(state, 0))
        {
            return null;
        }

        return isForward
            ? new Advice(AdviceKind.BackOut, ToWheel(SteerBackward(state.Lateral, state.Heading)))
            : new Advice(AdviceKind.PullForward, ToWheel(SteerForward(state.Lateral, state.Heading)));
    }

    /// <summary>中心線に合わせながら下がる動き。</summary>
    private Advice MoveBack(double curvature, State state)
    {
        var wheel = ToWheel(curvature);
        return Math.Abs(wheel) > SteerTolerance
            ? new Advice(AdviceKind.ReverseTurning, wheel)
            : new Advice(AdviceKind.ReverseStraight, wheel, Math.Max(0, state.Center));
    }

    /// <summary>いっぱいに切ってまっすぐになるまでに、横へ動く距離。</summary>
    private double ArcOffset(double heading) => _radius * (1 - Math.Cos(heading));

    /// <summary>縦列駐車で、左、右の順にいっぱいに切って下がり、まっすぐになるまでに後ろへ動く距離。</summary>
    private double SwingLength(State state)
    {
        var turn = Math.Acos(Math.Clamp((1 + Math.Cos(state.Heading) - (state.Lateral / _radius)) / 2, 0, 1));
        return _radius * ((2 * Math.Sin(turn)) - Math.Sin(state.Heading));
    }

    /// <summary>通路の反対側の壁まで、余裕がないか。</summary>
    /// <param name="state">車の位置。</param>
    /// <param name="margin">壁の手前に加える余裕。</param>
    private bool IsAtLimit(State state, double margin) =>
        Math.Abs(state.Center) + (_spec.Length / 2) > (_lot.Slot.Length / 2) + _lot.AisleWidth - 0.8 - margin;

    private bool IsTooTight(double curvature) => Math.Abs(curvature) > 1.3 / _radius;

    /// <summary>ハンドルを目標に合わせて少し動いた先で、何かに当たるか。</summary>
    private bool IsBlocked(Pose pose, double wheelDegrees, int direction)
    {
        var probe = new Vehicle(_spec, pose);
        var next = probe.PredictMove(wheelDegrees, direction * SafeDistance);

        // すでに隙間より近い物は、離れる動きまで止めないよう、隙間を空けずに調べる。
        return _lot.Obstacles.Any(o =>
        {
            var margin = o.Box.Intersects(probe.Body.Expand(Clearance)) ? 0 : Clearance;
            return o.Box.Intersects(probe.GetBody(next).Expand(margin));
        });
    }

    /// <summary>曲がりの強さから、ハンドルの角度を求める。わずかなら、まっすぐとみなす。</summary>
    private double ToWheel(double curvature)
    {
        var wheel = Math.Atan(curvature * _spec.Wheelbase) / _spec.MaxSteerAngle * Full;
        return Math.Abs(wheel) < 30 ? 0 : Math.Clamp(wheel, -Full, Full);
    }

    /// <summary>枠を基準とした車の位置。</summary>
    /// <param name="Lateral">後輪の軸の左右の位置。右が正。</param>
    /// <param name="Depth">後輪の軸の前後の位置。前が正。</param>
    /// <param name="Heading">向き。右が正。</param>
    /// <param name="Center">車体の中心の前後の位置。</param>
    private readonly record struct State(double Lateral, double Depth, double Heading, double Center);
}
