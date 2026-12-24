namespace ParkingPractice.Core;

/// <summary>
/// 端末の操作が画面に出るまでの時間を推定する(要件 N-01)。
/// センサー内部とモニター自体の遅れは、ソフトから測れないため含まない。
/// </summary>
public sealed class LatencyMeter
{
    private readonly SampleWindow _samples = new(300);
    private long _lastInputCount;

    /// <summary>集まった測定値の数。</summary>
    public int Count => _samples.Count;

    /// <summary>中央値(ミリ秒)。</summary>
    public double? Median => _samples.Percentile(50);

    /// <summary>95%の操作がこの時間以内に収まる値(ミリ秒)。</summary>
    public double? Percentile95 => _samples.Percentile(95);

    /// <summary>1コマ描くたびに呼び、新しい操作があれば測定値を加える。</summary>
    /// <param name="snapshot">このコマに使った状態。</param>
    /// <param name="now">現在時刻(ミリ秒)。</param>
    /// <param name="frameMilliseconds">1コマの長さ。描き終えて表示されるまでの時間とみなす。</param>
    public void OnFrame(ControlSnapshot snapshot, double now, double frameMilliseconds)
    {
        if (snapshot.InputCount == _lastInputCount)
        {
            return;
        }

        _lastInputCount = snapshot.InputCount;
        if (snapshot.NetworkLatency is { } network)
        {
            _samples.Add(network + (now - snapshot.LastInputAt) + frameMilliseconds);
        }
    }

    /// <summary>測定をやり直す。</summary>
    public void Clear() => _samples.Clear();
}
