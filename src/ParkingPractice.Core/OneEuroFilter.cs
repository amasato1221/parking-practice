namespace ParkingPractice.Core;

/// <summary>
/// 手ぶれを抑える One Euro フィルター。
/// ゆっくり動くときは強くならし、速く動くときは遅れが出ないよう弱くならす。
/// </summary>
public sealed class OneEuroFilter(double minCutoff = 2.0, double beta = 0.15, double derivativeCutoff = 1.0)
{
    private double _value;
    private double _derivative;
    private double? _lastTime;

    /// <summary>次の値を、ならさずにそのまま採用する。</summary>
    public void Reset() => _lastTime = null;

    /// <summary>値を1つ入力し、ならした値を返す。</summary>
    /// <param name="value">入力値。</param>
    /// <param name="timeMilliseconds">入力の時刻(ミリ秒)。</param>
    public double Filter(double value, double timeMilliseconds)
    {
        if (_lastTime is not { } last)
        {
            _lastTime = timeMilliseconds;
            _derivative = 0;
            return _value = value;
        }

        var seconds = (timeMilliseconds - last) / 1000;
        if (seconds <= 0)
        {
            // 同時刻に届いた値では速度を計算できないため、前回の値を保つ。
            return _value;
        }

        _lastTime = timeMilliseconds;
        _derivative += Alpha(derivativeCutoff, seconds) * (((value - _value) / seconds) - _derivative);
        var cutoff = minCutoff + (beta * Math.Abs(_derivative));
        return _value += Alpha(cutoff, seconds) * (value - _value);
    }

    private static double Alpha(double cutoff, double seconds)
    {
        var tau = 1 / (2 * Math.PI * cutoff);
        return 1 / (1 + (tau / seconds));
    }
}
