namespace ParkingPractice.Core;

/// <summary>ミラーの画質。</summary>
public enum MirrorQuality
{
    /// <summary>細かく描き、毎回更新する。</summary>
    High,

    /// <summary>少し粗く描き、毎回更新する。</summary>
    Medium,

    /// <summary>粗く描き、2回に1回だけ更新する。</summary>
    Low,
}

/// <summary>次回の起動時も保つ設定。</summary>
public sealed record Settings
{
    /// <summary>視野の広さ(上下の角度)の下限。</summary>
    public const double MinFieldOfView = 40;

    /// <summary>視野の広さの上限。</summary>
    public const double MaxFieldOfView = 90;

    /// <summary>描画の解像度の下限(%)。</summary>
    public const double MinRenderScale = 50;

    /// <summary>初回の注意を読み終えたか。</summary>
    public bool HasReadNotice { get; init; }

    /// <summary>駐車の種類。</summary>
    public ParkingTask Task { get; init; }

    /// <summary>難しさ。</summary>
    public Difficulty Difficulty { get; init; } = Difficulty.Normal;

    /// <summary>車種の名前。</summary>
    public string Vehicle { get; init; } = "普通車";

    /// <summary>手順を案内するか。</summary>
    public bool ShowsGuide { get; init; } = true;

    /// <summary>いっぱいまで切るのに必要な端末の傾き(感度)。</summary>
    public double FullLockTilt { get; init; } = SteeringConverter.DefaultFullLockTilt;

    /// <summary>音量(%)。</summary>
    public double Volume { get; init; } = 70;

    /// <summary>音を消すか。</summary>
    public bool IsMuted { get; init; }

    /// <summary>前の景色の視野の広さ(上下の角度)。</summary>
    public double FieldOfView { get; init; } = 58;

    /// <summary>加速と減速での画面の揺れ(%)。</summary>
    public double Sway { get; init; } = 50;

    /// <summary>3Dを描く解像度(%)。</summary>
    public double RenderScale { get; init; } = 100;

    /// <summary>ミラーの画質。</summary>
    public MirrorQuality MirrorQuality { get; init; }

    /// <summary>モニターごとの割り当て。空なら、自動で決める。</summary>
    public IReadOnlyList<MonitorSetting> Monitors { get; init; } = [];

    /// <summary>範囲を外れた値を、範囲内に丸める。</summary>
    public Settings Normalize() => this with
    {
        FullLockTilt = Math.Clamp(FullLockTilt, SteeringConverter.MinFullLockTilt, SteeringConverter.MaxFullLockTilt),
        Volume = Math.Clamp(Volume, 0, 100),
        FieldOfView = Math.Clamp(FieldOfView, MinFieldOfView, MaxFieldOfView),
        Sway = Math.Clamp(Sway, 0, 100),
        RenderScale = Math.Clamp(RenderScale, MinRenderScale, 100),
        Monitors = [.. Monitors.Select(m => m.Normalize())],
    };

    /// <summary>保存先のファイルを用意する。</summary>
    public static JsonFile<Settings> OpenFile(string path) => new(
        path, s => s is { Vehicle: not null, Monitors: not null } && s.Monitors.All(m => m is { Key: not null }));
}
