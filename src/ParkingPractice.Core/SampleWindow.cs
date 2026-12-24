namespace ParkingPractice.Core;

/// <summary>直近の測定値を保持し、中央値などを求める。</summary>
public sealed class SampleWindow(int capacity)
{
    private readonly Queue<double> _samples = new();

    /// <summary>保持している測定値の数。</summary>
    public int Count => _samples.Count;

    /// <summary>測定値を加える。上限を超えたら古いものから捨てる。</summary>
    public void Add(double value)
    {
        _samples.Enqueue(value);
        if (_samples.Count > capacity)
        {
            _samples.Dequeue();
        }
    }

    /// <summary>すべて捨てる。</summary>
    public void Clear() => _samples.Clear();

    /// <summary>百分位数を返す。測定値がなければ null。</summary>
    public double? Percentile(double percent)
    {
        if (_samples.Count == 0)
        {
            return null;
        }

        var sorted = _samples.Order().ToArray();
        var index = (int)Math.Ceiling(percent / 100 * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }
}
