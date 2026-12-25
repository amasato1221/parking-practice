namespace ParkingPractice.Core;

/// <summary>走行の記録の1点。</summary>
public readonly record struct TrackPoint(double Seconds, Pose Pose, double WheelDegrees, Gear Gear);

/// <summary>走行の記録を再生する(要件 F-06)。</summary>
public sealed class Replay(IReadOnlyList<TrackPoint> track)
{
    /// <summary>走行の記録。</summary>
    public IReadOnlyList<TrackPoint> Track => track;

    /// <summary>全体の長さ(秒)。</summary>
    public double Duration => track.Count == 0 ? 0 : track[^1].Seconds;

    /// <summary>再生している位置(秒)。</summary>
    public double Position { get; private set; }

    /// <summary>再生中か。</summary>
    public bool IsPlaying { get; private set; } = true;

    /// <summary>今の位置の車の状態。前後の記録の間を補う。</summary>
    public TrackPoint Current
    {
        get
        {
            var next = 0;
            while (next < track.Count && track[next].Seconds < Position)
            {
                next++;
            }

            if (next == 0 || next == track.Count)
            {
                return track.Count == 0 ? default : track[Math.Min(next, track.Count - 1)];
            }

            var (from, to) = (track[next - 1], track[next]);
            var ratio = (Position - from.Seconds) / (to.Seconds - from.Seconds);
            return new TrackPoint(
                Position,
                new Pose(
                    from.Pose.RearAxle + ((to.Pose.RearAxle - from.Pose.RearAxle) * ratio),
                    double.Lerp(from.Pose.Heading, to.Pose.Heading, ratio)),
                double.Lerp(from.WheelDegrees, to.WheelDegrees, ratio),
                to.Gear);
        }
    }

    /// <summary>再生と一時停止を切り替える。最後まで見た後は、初めから再生する。</summary>
    public void TogglePlay()
    {
        if (!IsPlaying && Position >= Duration)
        {
            Position = 0;
        }

        IsPlaying = !IsPlaying;
    }

    /// <summary>再生する位置を変える。</summary>
    public void Seek(double seconds) => Position = Math.Clamp(seconds, 0, Duration);

    /// <summary>時間を進める。最後まで進むと止まる。</summary>
    public void Advance(double seconds)
    {
        if (!IsPlaying)
        {
            return;
        }

        Seek(Position + seconds);
        IsPlaying = Position < Duration;
    }
}
