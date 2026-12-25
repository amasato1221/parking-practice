using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>走行の振り返りの操作。</summary>
public partial class ReplayPanel : DarkPanel
{
    private static readonly double[] Speeds = [1, 2, 4];
    private readonly Button _play;
    private readonly HSlider _position = new()
    {
        Step = 0.01, CustomMinimumSize = new Vector2(560, 28), FocusMode = FocusModeEnum.None,
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    private readonly Label _time = new()
    {
        CustomMinimumSize = new Vector2(110, 0), HorizontalAlignment = HorizontalAlignment.Right,
    };

    private readonly OptionButton _speed = new() { FocusMode = FocusModeEnum.None };

    /// <summary>画面を作る。</summary>
    public ReplayPanel(Action close)
    {
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        Visible = false;
        _play = NewButton(string.Empty, () => Replay.TogglePlay());
        _play.CustomMinimumSize = new Vector2(150, 0);
        _position.ValueChanged += seconds => Replay.Seek(seconds);
        foreach (var speed in Speeds)
        {
            _speed.AddItem($"{speed:0}倍の速さ");
        }

        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 12);
        controls.AddChild(_play);
        controls.AddChild(_position);
        controls.AddChild(_time);
        controls.AddChild(_speed);
        controls.AddChild(NewButton("閉じる (V)", close));
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 8);
        rows.AddChild(controls);
        var legend = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        legend.AddThemeConstantOverride("separation", 24);
        legend.AddChild(new Label { Text = "後輪の間が通った跡:" });
        legend.AddChild(new Label { Text = "━ 前進", Modulate = TrackLine.ForwardColor });
        legend.AddChild(new Label { Text = "━ 後退", Modulate = TrackLine.ReverseColor });
        rows.AddChild(legend);
        AddChild(rows);
    }

    /// <summary>再生の状態。</summary>
    public Replay Replay { get; private set; } = new([]);

    /// <summary>走行の記録を、初めから再生する。</summary>
    public void Open(IReadOnlyList<TrackPoint> track)
    {
        Replay = new Replay([.. track]);
        _position.SetBlockSignals(true);
        _position.MaxValue = Replay.Duration;
        _position.SetBlockSignals(false);
        Visible = true;
    }

    /// <summary>再生を進め、表示を合わせる。</summary>
    public void Update(double seconds)
    {
        Replay.Advance(seconds * Speeds[_speed.Selected]);
        _position.SetValueNoSignal(Replay.Position);
        _play.Text = Replay.IsPlaying ? "一時停止 (スペース)" : "再生 (スペース)";
        _time.Text = $"{Replay.Position:0} / {Replay.Duration:0} 秒";
    }
}

/// <summary>車が通った跡を、路面の線で示す。</summary>
public partial class TrackLine : MeshInstance3D
{
    /// <summary>前進した跡の色。</summary>
    public static readonly Color ForwardColor = new("#7ee0ff");

    /// <summary>後退した跡の色。</summary>
    public static readonly Color ReverseColor = new("#ffae42");

    private const float LineWidth = 0.12f;

    /// <summary>走行の記録から線を作る。</summary>
    public TrackLine(IReadOnlyList<TrackPoint> track)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 1; i < track.Count; i++)
        {
            var (from, to) = (track[i - 1].Pose, track[i].Pose);
            if ((to.RearAxle - from.RearAxle).Dot(to.RearAxle - from.RearAxle) < 1e-8)
            {
                continue;
            }

            // 線の幅は、車の左右の向きに取る。後から通った跡が上に見えるよう、少しずつ高くする。
            var height = 0.02f + (0.02f * i / track.Count);
            var (fromSide, toSide) = (Side(from), Side(to));
            var (a, b) = (from.RearAxle.ToWorld(height), to.RearAxle.ToWorld(height));
            tool.SetColor(track[i].Gear == Gear.R ? ReverseColor : ForwardColor);
            foreach (var vertex in (Vector3[])[a - fromSide, a + fromSide, b + toSide, a - fromSide, b + toSide, b - toSide])
            {
                tool.AddVertex(vertex);
            }
        }

        Mesh = tool.Commit();
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,

            // 車に隠れる部分も見えるようにする。
            NoDepthTest = true,
        };
        CastShadow = ShadowCastingSetting.Off;
    }

    private static Vector3 Side(Pose pose) =>
        Core.Point.Direction(pose.Heading + (Math.PI / 2)).ToWorld() * (LineWidth / 2);
}
