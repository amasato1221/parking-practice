namespace ParkingPractice.Core;

/// <summary>端末とPCの時計のずれを推定する。往復時間が最も短い測定を信頼する。</summary>
public sealed class ClockSynchronizer
{
    private const int Capacity = 16;
    private readonly Queue<(double RoundTrip, double Offset)> _samples = new();

    /// <summary>端末の時刻に足すとPCの時刻になる値。未測定なら null。</summary>
    public double? OffsetMilliseconds => _samples.Count == 0 ? null : _samples.MinBy(s => s.RoundTrip).Offset;

    /// <summary>往復の測定結果を加える。</summary>
    public void Add(double sentAt, double receivedAt, double deviceTime)
    {
        if (receivedAt < sentAt)
        {
            return;
        }

        _samples.Enqueue((receivedAt - sentAt, ((sentAt + receivedAt) / 2) - deviceTime));
        if (_samples.Count > Capacity)
        {
            _samples.Dequeue();
        }
    }

    /// <summary>測定結果をすべて捨てる。</summary>
    public void Clear() => _samples.Clear();
}
