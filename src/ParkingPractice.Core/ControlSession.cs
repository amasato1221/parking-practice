namespace ParkingPractice.Core;

/// <summary>端末との接続の状態。</summary>
public enum ControlState
{
    /// <summary>端末の接続を待っている。</summary>
    Waiting,

    /// <summary>操作を受け付けている。</summary>
    Active,

    /// <summary>操作が途切れたため一時停止している。</summary>
    Paused,
}

/// <summary>ある時点の操作の状態。</summary>
/// <param name="State">接続の状態。</param>
/// <param name="WheelDegrees">ハンドルの角度(右が正)。</param>
/// <param name="TiltDegrees">中央からの端末の傾き。</param>
/// <param name="IsTiltReliable">端末が十分に立っているか。</param>
/// <param name="CanResume">操作が再び届いていて、再開できるか。</param>
/// <param name="InputCount">受け取った操作の数。</param>
/// <param name="LastInputAt">最後に操作が届いた時刻(ミリ秒)。</param>
/// <param name="NetworkLatency">最後の操作が端末からPCへ届くまでの推定時間(ミリ秒)。</param>
public readonly record struct ControlSnapshot(
    ControlState State,
    double WheelDegrees,
    double TiltDegrees,
    bool IsTiltReliable,
    bool CanResume,
    long InputCount,
    double LastInputAt,
    double? NetworkLatency);

/// <summary>
/// 端末から届く操作をまとめ、ハンドルの角度と接続の状態を管理する。
/// 通信側と画面側の別々のスレッドから呼ばれるため、すべての操作を排他する。
/// </summary>
/// <param name="clock">現在時刻(ミリ秒)を返す関数。</param>
public sealed class ControlSession(Func<double> clock)
{
    /// <summary>この時間だけ操作が届かなければ、切断とみなして止める(要件 C-05)。</summary>
    public const double TimeoutMilliseconds = 500;

    private readonly Lock _lock = new();
    private readonly SteeringConverter _steering = new();
    private readonly OneEuroFilter _filter = new();
    private readonly ClockSynchronizer _clockSync = new();
    private readonly Dictionary<long, double> _pings = [];
    private ControlState _state = ControlState.Waiting;
    private double _wheel;
    private bool _reliable;
    private long _inputCount;
    private double _lastInputAt = double.NegativeInfinity;
    private double? _latency;
    private long _nextPingId;

    /// <summary>いっぱいまで切るのに必要な傾き(感度)。</summary>
    public double FullLockTiltDegrees
    {
        get
        {
            lock (_lock)
            {
                return _steering.FullLockTiltDegrees;
            }
        }

        set
        {
            lock (_lock)
            {
                _steering.FullLockTiltDegrees = value;
            }
        }
    }

    /// <summary>端末がつながったときに呼ぶ。時計のずれは測り直す。</summary>
    public void OnConnected()
    {
        lock (_lock)
        {
            _clockSync.Clear();
            _pings.Clear();
            _latency = null;
        }
    }

    /// <summary>合言葉を作り直したときに呼び、最初の状態へ戻す。</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _state = ControlState.Waiting;
            _steering.Reset();
            _filter.Reset();
            _wheel = 0;
            _reliable = false;
            _lastInputAt = double.NegativeInfinity;
            _latency = null;
        }
    }

    /// <summary>時刻合わせの要求を作り、その番号を返す。</summary>
    public long CreatePing()
    {
        lock (_lock)
        {
            // 応答のない要求が溜まり続けないようにする。
            if (_pings.Count >= 16)
            {
                _pings.Clear();
            }

            _pings[++_nextPingId] = clock();
            return _nextPingId;
        }
    }

    /// <summary>端末から届いたメッセージを反映する。</summary>
    public void Handle(ClientMessage message)
    {
        lock (_lock)
        {
            var now = clock();
            UpdateState(now);
            switch (message)
            {
                case ClientMessage.Input input:
                    HandleInput(input, now);
                    break;
                case ClientMessage.Center:
                    _steering.Center();
                    _filter.Reset();
                    _wheel = 0;
                    break;
                case ClientMessage.Resume when CanResume(now):
                    _state = ControlState.Active;
                    break;
                case ClientMessage.Pong pong when _pings.Remove(pong.Id, out var sentAt):
                    _clockSync.Add(sentAt, now, pong.DeviceTime);
                    break;
            }
        }
    }

    /// <summary>現在の状態を返す。操作が途切れていれば一時停止にする。</summary>
    public ControlSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            var now = clock();
            UpdateState(now);
            return new ControlSnapshot(
                _state,
                _wheel,
                _steering.TiltDegrees,
                _reliable,
                CanResume(now),
                _inputCount,
                _lastInputAt,
                _latency);
        }
    }

    private void HandleInput(ClientMessage.Input input, double now)
    {
        _inputCount++;
        _lastInputAt = now;
        _latency = _clockSync.OffsetMilliseconds is { } offset ? now - (input.DeviceTime + offset) : null;
        if (_state == ControlState.Waiting)
        {
            _state = ControlState.Active;
        }

        var tilt = TiltCalculator.Calculate(input.Beta, input.Gamma);
        _reliable = tilt.IsReliable;
        if (!tilt.IsReliable)
        {
            return;
        }

        _steering.Update(tilt.AngleDegrees);

        // 一時停止中は傾きだけを追い続け、ハンドルは動かさない。
        if (_state == ControlState.Active)
        {
            _wheel = _steering.ToWheelDegrees(_filter.Filter(_steering.TiltDegrees, now));
        }
    }

    private void UpdateState(double now)
    {
        if (_state == ControlState.Active && !IsFresh(now))
        {
            _state = ControlState.Paused;
        }
    }

    private bool CanResume(double now) => _state == ControlState.Paused && IsFresh(now);

    private bool IsFresh(double now) => now - _lastInputAt < TimeoutMilliseconds;
}
