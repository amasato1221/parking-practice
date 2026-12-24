namespace ParkingPractice.Core;

/// <summary>端末の傾きを、ハンドルの角度(右が正)へ変換する。</summary>
public sealed class SteeringConverter
{
    /// <summary>ハンドルをいっぱいまで切ったときの角度(1回転半)。</summary>
    public const double MaxWheelDegrees = 540;

    /// <summary>いっぱいまで切るのに必要な傾きの下限。</summary>
    public const double MinFullLockTilt = 45;

    /// <summary>いっぱいまで切るのに必要な傾きの上限。</summary>
    public const double MaxFullLockTilt = 180;

    /// <summary>いっぱいまで切るのに必要な傾きの標準。実機確認で選ばれた値。</summary>
    public const double DefaultFullLockTilt = 120;

    /// <summary>中央付近で反応しない範囲。</summary>
    public const double DeadZoneDegrees = 2;

    private double _fullLockTilt = DefaultFullLockTilt;
    private double? _lastAngle;

    /// <summary>いっぱいまで切るのに必要な傾き(感度)。範囲外の値は範囲内に丸める。</summary>
    public double FullLockTiltDegrees
    {
        get => _fullLockTilt;
        set => _fullLockTilt = Math.Clamp(value, MinFullLockTilt, MaxFullLockTilt);
    }

    /// <summary>中央からの傾き。180度を越えても反対側へ飛ばないよう連続で積算する。</summary>
    public double TiltDegrees { get; private set; }

    /// <summary>現在の持ち方を中央にする。</summary>
    public void Center() => TiltDegrees = 0;

    /// <summary>接続し直したときに、次の角度を新しい中央とする。</summary>
    public void Reset()
    {
        _lastAngle = null;
        TiltDegrees = 0;
    }

    /// <summary>面内の角度を1つ受け取り、中央からの傾きを更新する。</summary>
    public void Update(double angleDegrees)
    {
        // 端末を時計回りに回すと、端末から見た「上」は反時計回り(正の方向)に動く。
        if (_lastAngle is { } last)
        {
            TiltDegrees += Math.IEEERemainder(angleDegrees - last, 360);
        }

        _lastAngle = angleDegrees;
    }

    /// <summary>傾きをハンドルの角度に変換する。</summary>
    public double ToWheelDegrees(double tiltDegrees)
    {
        var magnitude = Math.Abs(tiltDegrees);
        if (magnitude <= DeadZoneDegrees)
        {
            return 0;
        }

        // 反応しない範囲を出た直後に値が飛ばないよう、範囲の端を0として換算する。
        var ratio = (magnitude - DeadZoneDegrees) / (FullLockTiltDegrees - DeadZoneDegrees);
        return Math.Sign(tiltDegrees) * Math.Min(ratio, 1) * MaxWheelDegrees;
    }
}
