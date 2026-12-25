namespace ParkingPractice.Core;

/// <summary>モニターに映す景色。</summary>
public enum MonitorView
{
    /// <summary>何も映さない。</summary>
    None,

    /// <summary>前の景色と操作の画面。</summary>
    Front,

    /// <summary>左の景色。</summary>
    Left,

    /// <summary>右の景色。</summary>
    Right,
}

/// <summary>つながっているモニター。</summary>
/// <param name="X">画面全体の中での左端。</param>
/// <param name="Y">画面全体の中での上端。</param>
/// <param name="Width">横の画素数。</param>
/// <param name="Height">縦の画素数。</param>
/// <param name="IsPrimary">Windowsのメインのモニターか。</param>
public readonly record struct Monitor(int X, int Y, int Width, int Height, bool IsPrimary)
{
    /// <summary>次回も同じモニターだと見分けるための目印。</summary>
    public string Key => $"{X},{Y},{Width}x{Height}";

    /// <summary>縦に対する横の比率。</summary>
    public double Aspect => (double)Width / Height;
}

/// <summary>1台のモニターの設定。</summary>
/// <param name="Key">モニターの目印。</param>
/// <param name="View">映す景色。</param>
/// <param name="FieldOfView">左右の景色の視野の広さ(上下の角度)。前の景色では使わない。</param>
/// <param name="YawAdjustment">前の景色とつながる向きから、右へずらす角度。前の景色では使わない。</param>
public sealed record MonitorSetting(string Key, MonitorView View, double FieldOfView, double YawAdjustment = 0)
{
    /// <summary>向きをずらせる角度の上限。</summary>
    public const double MaxYawAdjustment = 60;

    /// <summary>範囲を外れた値を、範囲内に丸める。</summary>
    public MonitorSetting Normalize() => this with
    {
        FieldOfView = Math.Clamp(FieldOfView, Settings.MinFieldOfView, Settings.MaxFieldOfView),
        YawAdjustment = Math.Clamp(YawAdjustment, -MaxYawAdjustment, MaxYawAdjustment),
    };
}

/// <summary>どのモニターに何を映すかを決める(要件 F-15、F-16)。</summary>
public static class MonitorLayout
{
    /// <summary>縦向きのモニターは横が狭いため、視野を広めにする。</summary>
    private const double PortraitFieldOfView = 75;

    private const double LandscapeFieldOfView = 58;

    /// <summary>モニターごとの設定を、モニターと同じ順に決める。前の景色は、必ず1台に映す。</summary>
    /// <param name="monitors">つながっているモニター。1台以上。</param>
    /// <param name="saved">保存した設定。</param>
    public static IReadOnlyList<MonitorSetting> Resolve(
        IReadOnlyList<Monitor> monitors, IReadOnlyList<MonitorSetting> saved)
    {
        if (saved.Count == 0)
        {
            return Arrange(monitors);
        }

        // 使っていたモニターが外れたら、1台の表示に戻す。
        var isMissing = saved.Any(s => s.View != MonitorView.None && monitors.All(m => m.Key != s.Key));
        if (isMissing || saved.Count(s => s.View == MonitorView.Front) != 1)
        {
            var main = GetPrimary(monitors);
            return [.. monitors.Select((m, i) => NewSetting(m, i == main ? MonitorView.Front : MonitorView.None))];
        }

        return [.. monitors.Select(m => saved.FirstOrDefault(s => s.Key == m.Key) ?? NewSetting(m, MonitorView.None))];
    }

    /// <summary>モニターの並びから、割り当てを自動で決める。</summary>
    public static IReadOnlyList<MonitorSetting> Arrange(IReadOnlyList<Monitor> monitors)
    {
        var order = Enumerable.Range(0, monitors.Count).OrderBy(i => monitors[i].X).ToArray();
        var front = Array.IndexOf(order, GetPrimary(monitors));

        // 3台以上でメインが端にあれば、左右に並ぶよう、中央のモニターを前にする。
        if (monitors.Count > 2 && (front == 0 || front == monitors.Count - 1))
        {
            front = monitors.Count / 2;
        }

        return [.. monitors.Select((m, i) => NewSetting(m, (Array.IndexOf(order, i) - front) switch
        {
            0 => MonitorView.Front,
            -1 => MonitorView.Left,
            1 => MonitorView.Right,
            _ => MonitorView.None,
        }))];
    }

    /// <summary>1台に映す景色を変える。同じ景色を映していたモニターがあれば、入れ替える。</summary>
    public static IReadOnlyList<MonitorSetting> SetView(
        IReadOnlyList<MonitorSetting> settings, int index, MonitorView view)
    {
        // 前の景色がなくならないよう、前から外すときは、ほかの1台と入れ替えるときだけ認める。
        var previous = settings[index].View;
        var other = view == MonitorView.None ? -1 : settings.ToList().FindIndex(s => s.View == view);
        if (previous == MonitorView.Front && other < 0)
        {
            return settings;
        }

        return [.. settings.Select((s, i) => i == index ? s with { View = view }
            : i == other ? s with { View = previous }
            : s)];
    }

    /// <summary>左右の景色の向き。前の景色の端とつながる角度に、調整した分を加える。右が正。</summary>
    /// <param name="setting">左右の景色を映すモニターの設定。</param>
    /// <param name="aspect">そのモニターの縦横の比率。</param>
    /// <param name="frontFieldOfView">前の景色の視野の広さ。</param>
    /// <param name="frontAspect">前の景色を映すモニターの縦横の比率。</param>
    public static double GetYaw(
        MonitorSetting setting, double aspect, double frontFieldOfView, double frontAspect)
    {
        var yaw = (GetWidth(frontFieldOfView, frontAspect) + GetWidth(setting.FieldOfView, aspect)) / 2;
        return (setting.View == MonitorView.Left ? -yaw : yaw) + setting.YawAdjustment;
    }

    /// <summary>左右に見える角度。</summary>
    private static double GetWidth(double fieldOfView, double aspect) =>
        2 * Math.Atan(Math.Tan(fieldOfView * Math.PI / 360) * aspect) * 180 / Math.PI;

    private static MonitorSetting NewSetting(Monitor monitor, MonitorView view) =>
        new(monitor.Key, view, monitor.Aspect < 1 ? PortraitFieldOfView : LandscapeFieldOfView);

    private static int GetPrimary(IReadOnlyList<Monitor> monitors) =>
        Math.Max(0, monitors.ToList().FindIndex(m => m.IsPrimary));
}
