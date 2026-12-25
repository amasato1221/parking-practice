using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>採点と記録のテスト。</summary>
public sealed class ScoringTests : IDisposable
{
    private static readonly ParkingResult Perfect = new(0, 0, 0, 0, 40, 0);

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    private string FilePath => Path.Combine(_folder, "records.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void 満点は100点()
    {
        Assert.Equal(100, Scoring.Total(Perfect));
        Assert.Equal(100, Scoring.Evaluate(Perfect).Sum(item => item.MaxPoints));
        Assert.Equal(0, Scoring.Total(new ParkingResult(9, 9, 90, 99, 999, 99)));
    }

    // 項目ごとに、満点の端、途中、0点の端を確かめる。左右と前後は、向きによらず同じ点になる。
    [Theory]
    [InlineData(0, 0.1, 20)]
    [InlineData(0, 0.25, 10)]
    [InlineData(0, -0.25, 10)]
    [InlineData(0, 0.4, 0)]
    [InlineData(1, 0.2, 10)]
    [InlineData(1, -0.5, 5)]
    [InlineData(1, 0.8, 0)]
    [InlineData(2, 1, 20)]
    [InlineData(2, -4.5, 10)]
    [InlineData(2, 8, 0)]
    [InlineData(3, 1, 13)]
    [InlineData(3, 6, 0)]
    [InlineData(4, 60, 10)]
    [InlineData(4, 120, 5)]
    [InlineData(4, 180, 0)]
    [InlineData(5, 1, 13)]
    [InlineData(5, 2, 0)]
    public void 項目ごとに採点する(int index, double value, int points)
    {
        var result = index switch
        {
            0 => Perfect with { Lateral = value },
            1 => Perfect with { Longitudinal = value },
            2 => Perfect with { AngleDegrees = value },
            3 => Perfect with { ExtraTurns = (int)value },
            4 => Perfect with { Seconds = value },
            _ => Perfect with { Contacts = (int)value },
        };
        Assert.Equal(points, Scoring.Evaluate(result)[index].Points);
    }

    [Fact]
    public void ずれの向きを言葉で示す()
    {
        var right = Scoring.Evaluate(new ParkingResult(0.12, 0.3, 2.5, 1, 65, 0));
        Assert.Equal(
            ["右へ 12 cm", "前へ 30 cm", "右へ 2.5 度", "1 回", "65 秒", "0 回"], right.Select(item => item.Detail));
        var left = Scoring.Evaluate(new ParkingResult(-0.12, -0.3, -2.5, 0, 65, 0));
        Assert.Equal(["左へ 12 cm", "後ろへ 30 cm", "左へ 2.5 度"], left.Take(3).Select(item => item.Detail));
        Assert.Equal("0 cm", Scoring.Evaluate(Perfect)[0].Detail);
    }

    [Fact]
    public void 切り返しは最初の後退より後だけを数える()
    {
        var practice = new Practice(VehicleSpec.LoadStandard(), ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, VehicleSpec.LoadStandard()));
        void Go(Gear gear, double seconds)
        {
            Advance(practice, 1, 1);
            practice.Shift(gear, 1);
            Advance(practice, 0, seconds);
        }

        Go(Gear.D, 3);
        Go(Gear.R, 2);
        Assert.Equal(0, practice.Result.ExtraTurns);
        Go(Gear.D, 0.3); // わずかな動きは数えない
        Assert.Equal(0, practice.Result.ExtraTurns);
        Go(Gear.R, 1);
        Assert.Equal(0, practice.Result.ExtraTurns);
        Go(Gear.D, 2);
        Assert.Equal(1, practice.Result.ExtraTurns);
        Go(Gear.R, 2);
        Assert.Equal(2, practice.Result.ExtraTurns);
        Assert.Null(practice.Score);
        practice.Restart();
        Assert.Equal(0, practice.Result.ExtraTurns);
        Go(Gear.R, 1); // 最初から下がっても、切り返しではない
        Assert.Equal(0, practice.Result.ExtraTurns);
    }

    [Fact]
    public void 前向き駐車では後退するたびに切り返しと数える()
    {
        var spec = VehicleSpec.LoadStandard();
        var practice = new Practice(spec, ParkingLot.Create(ParkingTask.Forward, Difficulty.Normal, spec));
        int[] expected = [0, 1, 2];
        foreach (var (gear, count) in new[] { Gear.D, Gear.R, Gear.D }.Zip(expected))
        {
            Advance(practice, 1, 1);
            practice.Shift(gear, 1);
            Advance(practice, 0, 2);
            Assert.Equal(count, practice.Result.ExtraTurns);
        }
    }

    [Fact]
    public void 難しさのない前の版の記録はふつうとして読む()
    {
        var old = """
            [{"at":"2026-12-25T16:00:00+09:00","task":"バック駐車","vehicle":"普通車","guided":true,"score":80,
              "result":{"lateral":0,"longitudinal":0,"angleDegrees":0,"extraTurns":0,"seconds":40,"contacts":0}}]
            """;
        File.WriteAllText(FilePath, old);
        var store = new RecordStore(FilePath);
        Assert.Null(store.BrokenFile);
        Assert.Equal([Record(80)], store.Records);
    }

    [Fact]
    public void 車種を変えると最初からやり直す()
    {
        var kei = VehicleSpec.LoadKei();
        Assert.Equal(
            new VehicleSpec("軽自動車", 3.4, 1.48, 1.65, 2.5, 0.35, 1.3, 4.5), kei);
        var practice = new Practice(VehicleSpec.LoadStandard(), ParkingLot.Create(ParkingTask.Reverse, Difficulty.Normal, VehicleSpec.LoadStandard()));
        var stop = practice.Guide.StopPose;
        practice.Shift(Gear.D, 1);
        Advance(practice, 0, 2);
        practice.Configure(kei, practice.Lot);
        Assert.Equal((kei, practice.Lot.Start, 0.0), (practice.Spec, practice.Vehicle.Pose, practice.ElapsedSeconds));
        Assert.Equal(3.4, practice.Vehicle.Body.Length);
        Assert.True(practice.Guide.StopPose.RearAxle.X < stop.RearAxle.X); // 小回りが利く分、手前で止まる
    }

    [Fact]
    public void 記録は開き直しても残る()
    {
        var store = new RecordStore(FilePath);
        Assert.Empty(store.Records);
        var first = Record(80);
        var second = Record(90);
        store.Add(first);
        store.Add(second);
        var reopened = new RecordStore(FilePath);
        Assert.Equal([first, second], reopened.Records);
        Assert.Null(reopened.BrokenFile);
        Assert.Single(Directory.GetFiles(_folder)); // 途中のファイルを残さない
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("""[{"vehicle":"普通車","result":{}}]""")]
    [InlineData("""[{"task":"バック駐車","result":{}}]""")]
    [InlineData("""[{"task":"バック駐車","vehicle":"普通車"}]""")]
    [InlineData("""[{"task":"バック駐車","vehicle":"普通車","result":{},"difficulty":null}]""")]
    public void 壊れた記録は消さずに残して新しく始める(string content)
    {
        File.WriteAllText(FilePath, content);
        var store = new RecordStore(FilePath);
        Assert.Empty(store.Records);
        Assert.Equal(content, File.ReadAllText(store.BrokenFile!));
        store.Add(Record(70));
        Assert.Single(new RecordStore(FilePath).Records);
    }

    [Fact]
    public void 保存できなくても一覧には残る()
    {
        var store = new RecordStore(Path.Combine(_folder, "ない", "records.json"));
        Assert.ThrowsAny<IOException>(() => store.Add(Record(70)));
        Assert.Single(store.Records);
    }

    private static PracticeRecord Record(int score) => new(
        new DateTimeOffset(2026, 12, 25, 16, 0, 0, TimeSpan.FromHours(9)), "バック駐車", "普通車", true, score, Perfect);

    private static void Advance(Practice practice, double brake, double seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 60); i++)
        {
            practice.Advance(new DriveInput(0, 0, brake), 1.0 / 60);
        }
    }
}
