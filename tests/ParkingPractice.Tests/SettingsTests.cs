using ParkingPractice.Core;
using Monitor = ParkingPractice.Core.Monitor;

namespace ParkingPractice.Tests;

/// <summary>設定の保存、モニターの割り当て、画面の揺れ、案内の音のテスト。</summary>
public sealed class SettingsTests : IDisposable
{
    // 要件定義書9章の環境。左から横4K、横4K(メイン)、縦フルHD。
    private static readonly Monitor Left = new(-3840, 0, 3840, 2160, false);
    private static readonly Monitor Center = new(0, 0, 3840, 2160, true);
    private static readonly Monitor Right = new(3840, 0, 1080, 1920, false);

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    private string FilePath => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void 設定は開き直しても残る()
    {
        Assert.Null(Settings.OpenFile(FilePath).Load());
        var settings = new Settings
        {
            HasReadNotice = true,
            Task = ParkingTask.Parallel,
            Difficulty = Difficulty.Hard,
            Vehicle = "軽自動車",
            ShowsGuide = false,
            FullLockTilt = 90,
            Volume = 30,
            IsMuted = true,
            FieldOfView = 70,
            Sway = 0,
            RenderScale = 75,
            MirrorQuality = MirrorQuality.Low,
            Monitors = [new MonitorSetting(Left.Key, MonitorView.Left, 60, 5)],
        };
        Settings.OpenFile(FilePath).Save(settings);
        var file = Settings.OpenFile(FilePath);
        var loaded = file.Load()!;
        Assert.Equal(settings.Monitors, loaded.Monitors);
        Assert.Equal(settings, loaded with { Monitors = settings.Monitors });
        Assert.Null(file.BrokenFile);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"vehicle":null}""")]
    [InlineData("""{"monitors":null}""")]
    [InlineData("""{"monitors":[null]}""")]
    [InlineData("""{"monitors":[{"view":"Left"}]}""")]
    [InlineData("""{"task":"斜め駐車"}""")]
    [InlineData("""{"difficulty":9}""")]
    public void 壊れた設定は残して標準に戻す(string content)
    {
        File.WriteAllText(FilePath, content);
        var file = Settings.OpenFile(FilePath);
        Assert.Null(file.Load());
        Assert.Equal(content, File.ReadAllText(file.BrokenFile!));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void 書いていない項目は標準の値になる()
    {
        File.WriteAllText(FilePath, """{"volume":10}""");
        var loaded = Settings.OpenFile(FilePath).Load()!;
        var standard = new Settings { Volume = 10 };
        Assert.Equal(standard with { Monitors = loaded.Monitors }, loaded);
    }

    // (値, 下限と上限に丸めた値) を、すべての数値の項目で確かめる。
    [Theory]
    [InlineData(-999, 45, 0, 40, 0, 50, 40, -60)]
    [InlineData(999, 180, 100, 90, 100, 100, 90, 60)]
    [InlineData(60, 60, 60, 60, 60, 60, 60, 60)]
    public void 範囲を外れた値を丸める(
        double value, double tilt, double volume, double view, double sway, double scale, double monitor, double yaw)
    {
        var settings = new Settings
        {
            FullLockTilt = value,
            Volume = value,
            FieldOfView = value,
            Sway = value,
            RenderScale = value,
            Monitors = [new MonitorSetting("a", MonitorView.Left, value, value)],
        }.Normalize();
        Assert.Equal(
            (tilt, volume, view, sway, scale),
            (settings.FullLockTilt, settings.Volume, settings.FieldOfView, settings.Sway, settings.RenderScale));
        Assert.Equal(new MonitorSetting("a", MonitorView.Left, monitor, yaw), settings.Monitors[0]);
    }

    [Fact]
    public void 三台のモニターに左と前と右を自動で割り当てる()
    {
        // Windowsでの番号の順は、並びの順と限らない。
        var settings = MonitorLayout.Resolve([Center, Right, Left], []);
        Assert.Equal([MonitorView.Front, MonitorView.Right, MonitorView.Left], settings.Select(s => s.View));
        Assert.Equal([58.0, 75, 58], settings.Select(s => s.FieldOfView)); // 縦向きは広めにする
    }

    // メインのモニターの場所(左から数えた番号)と台数ごとの割り当て。
    [Theory]
    [InlineData(1, 0, "Front")]
    [InlineData(2, 0, "Front Right")]
    [InlineData(2, 1, "Left Front")]
    [InlineData(3, 0, "Left Front Right")] // メインが端なら、中央を前にする
    [InlineData(3, 2, "Left Front Right")]
    [InlineData(4, 1, "Left Front Right None")]
    [InlineData(4, 3, "None Left Front Right")]
    public void 並びから割り当てを決める(int count, int primary, string expected)
    {
        var monitors = Enumerable.Range(0, count).Select(i => new Monitor(i * 1920, 0, 1920, 1080, i == primary));
        Assert.Equal(expected, Describe(MonitorLayout.Arrange([.. monitors])));
    }

    [Fact]
    public void メインのモニターが分からなくても前の景色を映す() =>
        Assert.Equal("Front", Describe(MonitorLayout.Arrange([Left])));

    [Fact]
    public void 保存した割り当てを使い外れたら一台に戻す()
    {
        MonitorSetting[] saved =
        [
            new(Left.Key, MonitorView.Right, 60, 5), new(Center.Key, MonitorView.Front, 58), new(Right.Key, MonitorView.None, 75),
        ];
        Assert.Equal(saved, MonitorLayout.Resolve([Left, Center, Right], saved));
        Assert.Equal([saved[1], saved[0]], MonitorLayout.Resolve([Center, Left], saved)); // 使っていない1台が外れた
        Assert.Equal("Front None", Describe(MonitorLayout.Resolve([Center, Right], saved))); // 使っていた1台が外れた
        Assert.Equal("None Front", Describe(MonitorLayout.Resolve([Right, Center], saved)));

        // 増えたモニターには、選ぶまで何も映さない。
        var added = new Monitor(9999, 0, 1920, 1080, false);
        Assert.Equal("Right Front None None", Describe(MonitorLayout.Resolve([Left, Center, Right, added], saved)));
    }

    [Theory]
    [InlineData(MonitorView.Left, MonitorView.Right)]
    [InlineData(MonitorView.Front, MonitorView.Front)]
    public void 前の景色が一台でなければ一台の表示に戻す(MonitorView first, MonitorView second)
    {
        MonitorSetting[] saved = [new(Left.Key, first, 58), new(Center.Key, second, 58)];
        Assert.Equal("None Front", Describe(MonitorLayout.Resolve([Left, Center], saved)));
    }

    // 3台(左、前、映さない)から、1台の景色を変える。
    [Theory]
    [InlineData(0, MonitorView.Right, "Right Front None")]
    [InlineData(0, MonitorView.None, "None Front None")]
    [InlineData(0, MonitorView.Front, "Front Left None")] // 入れ替える
    [InlineData(1, MonitorView.Left, "Front Left None")]
    [InlineData(1, MonitorView.Right, "Left Front None")] // 前がなくなる変更は認めない
    [InlineData(1, MonitorView.None, "Left Front None")]
    [InlineData(1, MonitorView.Front, "Left Front None")]
    [InlineData(2, MonitorView.Left, "None Front Left")]
    public void 映す景色を変える(int index, MonitorView view, string expected)
    {
        MonitorSetting[] settings =
            [new("a", MonitorView.Left, 58), new("b", MonitorView.Front, 58), new("c", MonitorView.None, 75)];
        var changed = MonitorLayout.SetView(settings, index, view);
        Assert.Equal(expected, Describe(changed));
        Assert.Equal(["a", "b", "c"], changed.Select(s => s.Key));
    }

    [Fact]
    public void 左右の景色は前の景色の端とつながる()
    {
        // 上下90度の正方形なら、左右も90度見える。
        Assert.Equal(-90, MonitorLayout.GetYaw(new("a", MonitorView.Left, 90), 1, 90, 1), 9);
        Assert.Equal(80, MonitorLayout.GetYaw(new("a", MonitorView.Right, 90, -10), 1, 90, 1), 9);

        // 横4Kの前(左右89.2度)と、縦フルHDの右(左右46.7度)。
        var right = MonitorLayout.GetYaw(new("a", MonitorView.Right, 75), Right.Aspect, 58, Center.Aspect);
        Assert.Equal((89.16 + 46.69) / 2, right, 1);
    }

    [Fact]
    public void ブレーキで下を向き加速で上を向く()
    {
        var sway = new HeadSway();
        Assert.Equal(0, sway.Update(0, 0.1, 100));
        Assert.Equal(0, sway.Update(5, 0, 100)); // 時間が進まなければ変えない
        var up = sway.Update(0.2, 0.1, 100);
        Assert.InRange(up, 0.5, 2);
        Assert.InRange(sway.Update(0.2, 1, 100), -0.01, 0.01); // 速さが変わらなければ戻る
        Assert.InRange(sway.Update(-50, 1, 100), -2.5, -2.4); // 急に止まっても、一定の角度まで
        Assert.Equal(0, sway.Update(0, 0.1, 0)); // 揺れを消した
    }

    [Fact]
    public void 手順が変わったときだけ音で知らせる()
    {
        var chime = new AdviceChime();
        Assert.False(chime.Update(AdviceKind.None, 0.1));
        Assert.True(chime.Update(AdviceKind.ShiftToDrive, 0.1));
        Assert.False(chime.Update(AdviceKind.ShiftToDrive, 2));
        Assert.True(chime.Update(AdviceKind.GoToStopLine, 0.1));
        Assert.False(chime.Update(AdviceKind.Steer, 0.5)); // 続けては鳴らさない
        Assert.True(chime.Update(AdviceKind.Steer, 0.6));
        Assert.False(chime.Update(AdviceKind.None, 2));
        Assert.True(chime.Update(AdviceKind.Steer, 0.1)); // 案内が再び出た
    }

    private static string Describe(IEnumerable<MonitorSetting> settings) =>
        string.Join(' ', settings.Select(s => s.View));
}
