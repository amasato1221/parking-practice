using Godot;
using ParkingPractice.Core;
using Monitor = ParkingPractice.Core.Monitor;

namespace ParkingPractice.App;

/// <summary>練習、画面、モニター、音の設定。変えた内容は、すぐに反映して知らせる。</summary>
public partial class SettingsPanel : TabContainer
{
    private static readonly string[] ViewNames = ["映さない", "前の景色と操作", "左の景色", "右の景色"];
    private readonly VBoxContainer _monitorRows = new();
    private readonly CheckButton _guide;
    private Settings _settings;
    private IReadOnlyList<Monitor> _monitors = [];
    private IReadOnlyList<MonitorSetting> _assignments = [];

    /// <summary>設定が変わった。</summary>
    public event Action<Settings>? Changed;

    /// <summary>画面を作る。</summary>
    /// <param name="settings">今の設定。</param>
    /// <param name="vehicles">選べる車種の名前。</param>
    /// <param name="latency">操作の遅れの表示。</param>
    /// <param name="showNotice">初回の注意を開く操作。</param>
    public SettingsPanel(Settings settings, string[] vehicles, Label latency, Action showNotice)
    {
        _settings = settings;
        CustomMinimumSize = new Vector2(380, 0);
        GetTabBar().FocusMode = FocusModeEnum.None;

        var practice = AddTab("練習");
        AddChoice(
            practice, "課題", Enum.GetValues<ParkingTask>().Select(ParkingLot.NameOf), (int)settings.Task,
            i => _settings with { Task = (ParkingTask)i });
        AddChoice(
            practice, "難しさ", Enum.GetValues<Difficulty>().Select(ParkingLot.NameOf), (int)settings.Difficulty,
            i => _settings with { Difficulty = (Difficulty)i });
        AddChoice(
            practice, "車種", vehicles, Math.Max(0, Array.IndexOf(vehicles, settings.Vehicle)),
            i => _settings with { Vehicle = vehicles[i] });
        AddNote(practice, "どれかを変えると、最初からやり直します");
        _guide = AddSwitch(
            practice, "手順を案内する (G)", settings.ShowsGuide, on => _settings with { ShowsGuide = on });
        AddSlider(
            practice, v => $"感度: 端末を{v:0}度傾けると、いっぱいまで切ります", settings.FullLockTilt,
            SteeringConverter.MinFullLockTilt, SteeringConverter.MaxFullLockTilt, v => _settings with { FullLockTilt = v });
        latency.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        practice.AddChild(latency);
        practice.AddChild(NewButton("ソフトを終了する", () => GetTree().Quit()));

        var keys = AddTab("キー");
        keys.AddChild(new Label
        {
            Text = "iPhoneをつなぐまで\n"
                + "← →  ハンドル    C  中央に戻す\n"
                + "↑  アクセル    ↓ / スペース  ブレーキ\n"
                + "P  R  N  D  シフト\n"
                + "Q  左    W  前    E  右    S  後ろ    T  真上\n\n"
                + "いつでも\n"
                + "Backspace  やり直す\n"
                + "G  案内の切り替え    L  記録\n"
                + "V  走行の振り返り (駐車し終えた後)\n"
                + "Esc  この画面を開く、閉じる",
        });
        keys.AddChild(NewButton("はじめの注意をもう一度読む", showNotice));

        var picture = AddTab("画面");
        AddSlider(
            picture, v => $"前の景色の視野の広さ: 上下{v:0}度", settings.FieldOfView,
            Settings.MinFieldOfView, Settings.MaxFieldOfView, v => _settings with { FieldOfView = v });
        AddSlider(
            picture, v => v > 0 ? $"加速と減速での揺れ: {v:0}%" : "加速と減速での揺れ: なし", settings.Sway,
            0, 100, v => _settings with { Sway = v });
        AddSlider(
            picture, v => $"3Dを描く解像度: {v:0}%", settings.RenderScale,
            Settings.MinRenderScale, 100, v => _settings with { RenderScale = v });
        AddChoice(
            picture, "ミラーの画質", ["高い", "ふつう", "低い"], (int)settings.MirrorQuality,
            i => _settings with { MirrorQuality = (MirrorQuality)i });
        AddNote(picture, "動きがかくつくときは、解像度かミラーの画質を下げます");
        picture.AddChild(FrameRate);

        var screens = AddTab("モニター");
        _monitorRows.AddThemeConstantOverride("separation", 8);
        screens.AddChild(_monitorRows);
        screens.AddChild(NewButton("自動で並べ直す", () => ChangeMonitors([])));

        var sound = AddTab("音");
        AddSlider(sound, v => $"音量: {v:0}%", settings.Volume, 0, 100, v => _settings with { Volume = v });
        AddSwitch(sound, "音を消す", settings.IsMuted, on => _settings with { IsMuted = on });
    }

    /// <summary>描画の速さの表示。</summary>
    public Label FrameRate { get; } = new();

    /// <summary>手順の案内を切り替える。</summary>
    public void ToggleGuide() => _guide.ButtonPressed = !_guide.ButtonPressed;

    /// <summary>モニターごとの設定を表示し直す。</summary>
    public void ShowMonitors(IReadOnlyList<Monitor> monitors, IReadOnlyList<MonitorSetting> assignments)
    {
        _monitors = monitors;
        _assignments = assignments;
        foreach (var child in _monitorRows.GetChildren())
        {
            _monitorRows.RemoveChild(child);
            child.QueueFree();
        }

        for (var i = 0; i < monitors.Count; i++)
        {
            var index = i;
            var (monitor, setting) = (monitors[i], assignments[i]);
            _monitorRows.AddChild(new Label { Text = $"モニター{i + 1}: {monitor.Width}×{monitor.Height}" });
            _monitorRows.AddChild(NewChoice(string.Empty, ViewNames, (int)setting.View, view =>
                ChangeMonitors(MonitorLayout.SetView(_assignments, index, (MonitorView)view))));
            if (setting.View is not (MonitorView.Left or MonitorView.Right))
            {
                continue;
            }

            NewSlider(
                _monitorRows, v => $"見える角度: 上下{v:0}度", setting.FieldOfView,
                Settings.MinFieldOfView, Settings.MaxFieldOfView,
                v => Replace(index, _assignments[index] with { FieldOfView = v }));
            NewSlider(
                _monitorRows, v => $"向き: {DescribeYaw(v)}", setting.YawAdjustment,
                -MonitorSetting.MaxYawAdjustment, MonitorSetting.MaxYawAdjustment,
                v => Replace(index, _assignments[index] with { YawAdjustment = v }));
        }
    }

    private static string DescribeYaw(double degrees) => degrees switch
    {
        0 => "前の景色とつながる位置",
        > 0 => $"右へ{degrees:0}度ずらす",
        _ => $"左へ{-degrees:0}度ずらす",
    };

    private void Replace(int index, MonitorSetting setting)
    {
        _assignments = [.. _assignments.Select((s, i) => i == index ? setting : s)];
        Change(_settings with { Monitors = _assignments });
    }

    /// <summary>割り当てを変え、表示も作り直す。</summary>
    private void ChangeMonitors(IReadOnlyList<MonitorSetting> assignments)
    {
        Change(_settings with { Monitors = assignments });

        // 選んだ部品の処理が終わってから、その部品を作り直す。
        Callable.From(() => ShowMonitors(_monitors, MonitorLayout.Resolve(_monitors, assignments))).CallDeferred();
    }

    private void Change(Settings settings)
    {
        _settings = settings;
        Changed?.Invoke(settings);
    }

    private VBoxContainer AddTab(string title)
    {
        var rows = new VBoxContainer { Name = title };
        rows.AddThemeConstantOverride("separation", 10);
        AddChild(rows);
        return rows;
    }

    private static void AddNote(Control parent, string text) => parent.AddChild(new Label
    {
        Text = text, Modulate = new Color(1, 1, 1, 0.7f), AutowrapMode = TextServer.AutowrapMode.Arbitrary,
    });

    private static Button NewButton(string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        button.Pressed += pressed;
        return button;
    }

    private static OptionButton NewChoice(string title, IEnumerable<string> names, int selected, Action<int> select)
    {
        var choice = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var name in names)
        {
            choice.AddItem(title.Length > 0 ? $"{title}: {name}" : name);
        }

        choice.Selected = selected;
        choice.ItemSelected += index => select((int)index);
        return choice;
    }

    private void AddChoice(
        Control parent, string title, IEnumerable<string> names, int selected, Func<int, Settings> change) =>
        parent.AddChild(NewChoice(title, names, selected, index => Change(change(index))));

    private CheckButton AddSwitch(Control parent, string text, bool value, Func<bool, Settings> change)
    {
        var button = new CheckButton { Text = text, ButtonPressed = value, FocusMode = FocusModeEnum.None };
        button.Toggled += on => Change(change(on));
        parent.AddChild(button);
        return button;
    }

    private void AddSlider(
        Control parent, Func<double, string> describe, double value, double min, double max, Func<double, Settings> change) =>
        NewSlider(parent, describe, value, min, max, v => Change(change(v)));

    private static void NewSlider(
        Control parent, Func<double, string> describe, double value, double min, double max, Action<double> change)
    {
        var label = new Label { Text = describe(value), AutowrapMode = TextServer.AutowrapMode.Arbitrary };
        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = 1,
            Value = value,
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = FocusModeEnum.None, // 矢印キーは運転に使う
            Scrollable = false,
        };
        slider.ValueChanged += v =>
        {
            label.Text = describe(v);
            change(v);
        };
        parent.AddChild(label);
        parent.AddChild(slider);
    }
}
