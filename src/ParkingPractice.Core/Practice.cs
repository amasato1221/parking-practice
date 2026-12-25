namespace ParkingPractice.Core;

/// <summary>運転者への知らせ。</summary>
public enum Notice
{
    /// <summary>知らせはない。</summary>
    None,

    /// <summary>何かに当たっている。</summary>
    Contact,

    /// <summary>シフトの切り替えにブレーキが必要。</summary>
    BrakeToShift,

    /// <summary>「P」に入れたが、枠に収まっていない。</summary>
    OutsideSlot,

    /// <summary>枠に収まったが、前後の向きが逆。</summary>
    WrongDirection,

    /// <summary>駐車が終わった。</summary>
    Completed,
}

/// <summary>1回の練習。車を動かし、接触と終了を判定する。</summary>
public sealed class Practice(VehicleSpec spec, ParkingLot lot)
{
    /// <summary>計算の刻み。描画の速さが変わっても、車の動きが変わらないようにする。</summary>
    public const double StepSeconds = 1.0 / 120;

    /// <summary>当たった後、これだけ離れるまでは同じ接触とみなす。</summary>
    public const double ContactClearance = 0.05;

    /// <summary>前進と後退が切り替わったとみなす移動量。わずかな動きは数えない。</summary>
    private const double TurnDistance = 0.1;

    /// <summary>走行を記録する間隔(秒)。</summary>
    private const double TrackInterval = 0.1;

    private const double NoticeSeconds = 2;

    // 長く止まった後に、まとめて計算して車が飛ぶのを防ぐ。
    private const double MaxAdvance = 0.1;

    private double _remainder;
    private double _refusedFor;
    private double _moved;
    private double _wheel;
    private int _direction;
    private int _directionChanges;
    private readonly List<TrackPoint> _track = [];

    /// <summary>車の寸法。</summary>
    public VehicleSpec Spec { get; private set; } = spec;

    /// <summary>駐車場。</summary>
    public ParkingLot Lot { get; private set; } = lot;

    /// <summary>走行の記録。</summary>
    public IReadOnlyList<TrackPoint> Track => _track;

    /// <summary>手順の案内。</summary>
    public ParkingGuide Guide { get; private set; } = new(spec, lot);

    /// <summary>車。</summary>
    public Vehicle Vehicle { get; private set; } = new(spec, lot.Start);

    /// <summary>画面に描く位置。計算の刻みに満たない時間の分も進め、動きを滑らかに見せる。</summary>
    public Pose DisplayPose => Vehicle.Predict(_remainder);

    /// <summary>後退を始めたか。</summary>
    public bool HasReversed { get; private set; }

    /// <summary>当たった回数。</summary>
    public int ContactCount { get; private set; }

    /// <summary>当たっているか。</summary>
    public bool IsInContact { get; private set; }

    /// <summary>終了したか。</summary>
    public bool IsCompleted { get; private set; }

    /// <summary>運転を始めてからの時間(秒)。</summary>
    public double ElapsedSeconds { get; private set; }

    /// <summary>今、表示すべき知らせ。</summary>
    public Notice Notice
    {
        get
        {
            if (IsCompleted)
            {
                return Notice.Completed;
            }

            if (IsInContact)
            {
                return Notice.Contact;
            }

            if (_refusedFor > 0)
            {
                return Notice.BrakeToShift;
            }

            // 始める前の「P」では、まだ何も知らせない。
            if (Vehicle.Gear != Gear.P || ElapsedSeconds == 0)
            {
                return Notice.None;
            }

            return Lot.Slot.Contains(Vehicle.Body) ? Notice.WrongDirection : Notice.OutsideSlot;
        }
    }

    /// <summary>今の位置で採点するための結果。</summary>
    public ParkingResult Result
    {
        get
        {
            var body = Vehicle.Body;
            var offset = body.Center - Lot.Slot.Center;
            var angle = Math.IEEERemainder(body.Heading - Lot.Slot.Heading, 2 * Math.PI) * 180 / Math.PI;
            return new ParkingResult(
                offset.Dot(Lot.Slot.Right),
                offset.Dot(Lot.Slot.Forward),
                angle,
                _directionChanges,
                ElapsedSeconds,
                ContactCount);
        }
    }

    /// <summary>終了したときの合計点。終わっていなければ null。</summary>
    public int? Score { get; private set; }

    /// <summary>車種や駐車場を変えて、最初の位置からやり直す。</summary>
    public void Configure(VehicleSpec vehicle, ParkingLot parkingLot)
    {
        Spec = vehicle;
        Lot = parkingLot;
        Guide = new ParkingGuide(vehicle, parkingLot);
        Restart();
    }

    /// <summary>最初の位置からやり直す。</summary>
    public void Restart()
    {
        Vehicle = new Vehicle(Spec, Lot.Start);
        _track.Clear();
        _moved = 0;
        _direction = 0;
        _directionChanges = 0;
        HasReversed = false;
        ContactCount = 0;
        IsInContact = false;
        IsCompleted = false;
        Score = null;
        ElapsedSeconds = 0;
        _remainder = 0;
        _refusedFor = 0;
    }

    /// <summary>シフトの切り替えを試みる。</summary>
    public void Shift(Gear gear, double brake)
    {
        if (IsCompleted)
        {
            return;
        }

        if (!Vehicle.TryShift(gear, brake))
        {
            _refusedFor = NoticeSeconds;
            return;
        }

        _refusedFor = 0;
        var body = Vehicle.Body;
        if (gear == Gear.P && Lot.Slot.Contains(body) && body.Forward.Dot(Lot.Slot.Forward) > 0)
        {
            Vehicle.Stop();
            IsCompleted = true;
            Score = Scoring.Total(Result);
            AddTrackPoint(_wheel);
        }
    }

    /// <summary>時間を進める。</summary>
    public void Advance(DriveInput input, double seconds)
    {
        _remainder += Math.Min(seconds, MaxAdvance);
        while (_remainder >= StepSeconds)
        {
            _remainder -= StepSeconds;
            Step(input);
        }
    }

    private void Step(DriveInput input)
    {
        _refusedFor -= StepSeconds;
        if (IsCompleted)
        {
            return;
        }

        // 始める前の「P」の間は、時間を数えない。
        if (Vehicle.Gear != Gear.P || ElapsedSeconds > 0)
        {
            ElapsedSeconds += StepSeconds;
            Record(input.WheelDegrees);
        }

        var next = Vehicle.Plan(input, StepSeconds);
        if (Hits(Vehicle.GetBody(next)))
        {
            Vehicle.Stop();
            ContactCount += IsInContact ? 0 : 1;
            IsInContact = true;
            return;
        }

        Vehicle.MoveTo(next);
        CountTurns(Vehicle.Speed * StepSeconds);
        IsInContact = IsInContact && Hits(Vehicle.Body.Expand(ContactClearance));
    }

    /// <summary>一定の間隔で、走行を記録する。</summary>
    private void Record(double wheelDegrees)
    {
        _wheel = wheelDegrees;
        if (_track.Count == 0 || ElapsedSeconds - _track[^1].Seconds >= TrackInterval)
        {
            AddTrackPoint(wheelDegrees);
        }
    }

    private void AddTrackPoint(double wheelDegrees) =>
        _track.Add(new TrackPoint(ElapsedSeconds, Vehicle.Pose, wheelDegrees, Vehicle.Gear));

    /// <summary>前進と後退の切り替わりを数える。後ろ向きに入れる課題では、最初の後退までは手順のうちなので数えない。</summary>
    private void CountTurns(double distance)
    {
        // 今の向きと逆へ動いた分だけをためる。
        _moved = Math.Sign(distance) == _direction ? 0 : _moved + distance;
        if (Math.Abs(_moved) < TurnDistance)
        {
            return;
        }

        var isExtra = Lot.Task == ParkingTask.Forward ? _direction != 0 : HasReversed;
        _directionChanges += isExtra ? 1 : 0;
        _direction = Math.Sign(_moved);
        HasReversed |= _direction < 0;
        _moved = 0;
    }

    private bool Hits(Box body) => Lot.Obstacles.Any(o => o.Box.Intersects(body));
}
