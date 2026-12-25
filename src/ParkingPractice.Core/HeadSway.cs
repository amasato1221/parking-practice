namespace ParkingPractice.Core;

/// <summary>加速と減速で頭が前後に揺れる様子を、画面の上下の角度で表す。</summary>
public sealed class HeadSway
{
    private const double MaxDegrees = 2.5;
    private const double Smoothing = 0.12;
    private double _speed;
    private double _pitch;

    /// <summary>時間を進め、上向きの角度(度)を返す。ブレーキでは下を向くため、負になる。</summary>
    /// <param name="speed">車の速さ(メートル毎秒)。後退は負。</param>
    /// <param name="seconds">経過した時間。</param>
    /// <param name="amount">揺れの大きさ(%)。</param>
    public double Update(double speed, double seconds, double amount)
    {
        if (seconds > 0)
        {
            var target = Math.Clamp((speed - _speed) / seconds, -MaxDegrees, MaxDegrees);
            _pitch += (target - _pitch) * (1 - Math.Exp(-seconds / Smoothing));
            _speed = speed;
        }

        return _pitch * amount / 100;
    }
}
