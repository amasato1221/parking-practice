using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>走行の記録と振り返りのテスト。</summary>
public class ReplayTests
{
    private static readonly TrackPoint[] Track =
    [
        new(0, new Pose(new Point(0, 0), 0), 0, Gear.D),
        new(1, new Pose(new Point(2, 0), 1), 100, Gear.D),
        new(3, new Pose(new Point(2, 4), 1), 100, Gear.R),
    ];

    [Fact]
    public void 記録の間を補って再生する()
    {
        var replay = new Replay(Track);
        Assert.Equal((3.0, 0.0, true), (replay.Duration, replay.Position, replay.IsPlaying));
        Assert.Equal(Track[0], replay.Current);
        replay.Advance(0.5);
        Assert.Equal(new TrackPoint(0.5, new Pose(new Point(1, 0), 0.5), 50, Gear.D), replay.Current);
        replay.Advance(1.5);
        Assert.Equal(new TrackPoint(2, new Pose(new Point(2, 2), 1), 100, Gear.R), replay.Current);
        replay.Advance(9);
        Assert.Equal((3.0, false), (replay.Position, replay.IsPlaying)); // 最後で止まる
        Assert.Equal(Track[2], replay.Current);
    }

    // (再生中, 最後まで見た) の全4通り。再生中に最後にいるのは、位置を最後へ動かした直後だけ。
    [Theory]
    [CombinatorialBooleans]
    public void 再生と一時停止を切り替える(bool playing, bool atEnd)
    {
        var replay = new Replay(Track);
        if (!playing)
        {
            replay.TogglePlay();
        }

        replay.Seek(atEnd ? 99 : 1);
        replay.TogglePlay();
        Assert.Equal(!playing, replay.IsPlaying);
        Assert.Equal((playing, atEnd) switch { (false, true) => 0, (_, true) => 3, _ => 1 }, replay.Position);
    }

    [Fact]
    public void 一時停止中は進まず位置は範囲に収まる()
    {
        var replay = new Replay(Track);
        replay.TogglePlay();
        replay.Advance(1);
        Assert.Equal(0, replay.Position);
        replay.Seek(-1);
        Assert.Equal(0, replay.Position);
        replay.Seek(2);
        Assert.Equal(2, replay.Position);
        Assert.Same(Track, replay.Track);
    }

    [Fact]
    public void 記録がなくても壊れない()
    {
        var replay = new Replay([]);
        replay.Advance(1);
        Assert.Equal((0.0, false, default(TrackPoint)), (replay.Duration, replay.IsPlaying, replay.Current));
    }

    [Fact]
    public void 走行を一定の間隔で記録しやり直すと消える()
    {
        var spec = VehicleSpec.LoadStandard();
        var lot = ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, spec);

        // 初めから枠の中にいることにして、少し動いてから終える。
        var center = new Pose(lot.Slot.Center - new Point(0, (spec.Length / 2) - spec.RearOverhang), 0);
        var practice = new Practice(spec, lot with { Start = center });
        Run(new DriveInput(0, 0, 1));
        Assert.Empty(practice.Track); // 始める前は記録しない
        practice.Shift(Gear.D, 1);
        Run(new DriveInput(30, 0, 0.5));
        Assert.InRange(practice.Track.Count, 9, 11);
        practice.Shift(Gear.P, 1);

        // 最後の位置まで残る。
        var last = practice.Track[^1];
        Assert.Equal((practice.ElapsedSeconds, practice.Vehicle.Pose, 30.0, Gear.P), (last.Seconds, last.Pose, last.WheelDegrees, last.Gear));
        practice.Restart();
        Assert.Empty(practice.Track);

        void Run(DriveInput input)
        {
            for (var i = 0; i < 60; i++)
            {
                practice.Advance(input, 1.0 / 60);
            }
        }
    }
}
