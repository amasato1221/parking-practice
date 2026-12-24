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

/// <summary>バック駐車の1回の練習。車を動かし、接触と終了を判定する。</summary>
public sealed class Practice(VehicleSpec spec, ParkingLot lot)
{
    /// <summary>計算の刻み。描画の速さが変わっても、車の動きが変わらないようにする。</summary>
    public const double StepSeconds = 1.0 / 120;

    /// <summary>当たった後、これだけ離れるまでは同じ接触とみなす。</summary>
    public const double ContactClearance = 0.05;

    private const double NoticeSeconds = 2;

    // 長く止まった後に、まとめて計算して車が飛ぶのを防ぐ。
    private const double MaxAdvance = 0.1;

    private double _remainder;
    private double _refusedFor;

    /// <summary>車。</summary>
    public Vehicle Vehicle { get; private set; } = new(spec, lot.Start);

    /// <summary>画面に描く位置。計算の刻みに満たない時間の分も進め、動きを滑らかに見せる。</summary>
    public Pose DisplayPose => Vehicle.Predict(_remainder);

    /// <summary>駐車場。</summary>
    public ParkingLot Lot => lot;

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

            return lot.Slot.Contains(Vehicle.Body) ? Notice.WrongDirection : Notice.OutsideSlot;
        }
    }

    /// <summary>最初の位置からやり直す。</summary>
    public void Restart()
    {
        Vehicle = new Vehicle(spec, lot.Start);
        ContactCount = 0;
        IsInContact = false;
        IsCompleted = false;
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
        if (gear == Gear.P && lot.Slot.Contains(body) && body.Forward.Dot(lot.Slot.Forward) > 0)
        {
            Vehicle.Stop();
            IsCompleted = true;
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
        IsInContact = IsInContact && Hits(Vehicle.Body.Expand(ContactClearance));
    }

    private bool Hits(Box body) => lot.Obstacles.Any(o => o.Box.Intersects(body));
}
