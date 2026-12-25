namespace ParkingPractice.Core;

/// <summary>次の手順に変わったことを、音で知らせる時機を決める。</summary>
public sealed class AdviceChime
{
    /// <summary>音が続けて鳴らないよう、これだけ間を空ける(秒)。</summary>
    private const double Interval = 1;

    private AdviceKind _announced;
    private double _elapsed = Interval;

    /// <summary>時間を進め、今、音を鳴らすべきかを返す。</summary>
    public bool Update(AdviceKind advice, double seconds)
    {
        _elapsed += seconds;
        if (advice == AdviceKind.None)
        {
            _announced = advice; // 案内が再び出たときは、同じ手順でも知らせる
            return false;
        }

        if (advice == _announced || _elapsed < Interval)
        {
            return false;
        }

        _announced = advice;
        _elapsed = 0;
        return true;
    }
}
