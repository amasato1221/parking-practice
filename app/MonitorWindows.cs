using Godot;
using ParkingPractice.Core;
using Monitor = ParkingPractice.Core.Monitor;

namespace ParkingPractice.App;

/// <summary>左右の景色を、ほかのモニターの全体に映す。</summary>
public partial class MonitorWindows : Node
{
    private readonly List<SideWindow> _windows = [];
    private string? _frontKey;
    private double _renderScale = 100;

    /// <summary>左右の景色を映しているか。</summary>
    public bool IsActive => _windows.Count > 0;

    /// <summary>つながっているモニターを調べる。</summary>
    public static Monitor[] GetMonitors() => [.. Enumerable.Range(0, DisplayServer.GetScreenCount()).Select(i =>
    {
        var (position, size) = (DisplayServer.ScreenGetPosition(i), DisplayServer.ScreenGetSize(i));
        return new Monitor(position.X, position.Y, size.X, size.Y, i == DisplayServer.GetPrimaryScreen());
    })];

    /// <summary>割り当てに合わせて、窓を並べ直す。</summary>
    public void Apply(IReadOnlyList<Monitor> monitors, IReadOnlyList<MonitorSetting> settings, double frontFieldOfView)
    {
        var front = settings.ToList().FindIndex(s => s.View == MonitorView.Front);
        var isSame = _frontKey == settings[front].Key && _windows.Select(w => w.Key).SequenceEqual(settings.Where(IsSide).Select(s => s.Key));
        if (!isSame)
        {
            _frontKey = settings[front].Key;
            PlaceMain(front, settings.Any(IsSide));
            foreach (var window in _windows)
            {
                RemoveChild(window);
                window.QueueFree();
            }

            _windows.Clear();
        }

        for (var i = 0; i < settings.Count; i++)
        {
            if (!IsSide(settings[i]))
            {
                continue;
            }

            var window = _windows.Find(w => w.Key == settings[i].Key);
            if (window is null)
            {
                window = new SideWindow(monitors[i], i + 1) { Scaling3DScale = (float)_renderScale / 100 };
                _windows.Add(window);
                AddChild(window);
            }

            window.Yaw = (float)MonitorLayout.GetYaw(
                settings[i], monitors[i].Aspect, frontFieldOfView, monitors[front].Aspect);
            window.FieldOfView = (float)settings[i].FieldOfView;
        }
    }

    /// <summary>3Dを描く解像度(%)を変える。</summary>
    public void SetRenderScale(double percent)
    {
        _renderScale = percent;
        foreach (var window in _windows)
        {
            window.Scaling3DScale = (float)percent / 100;
        }
    }

    /// <summary>運転者の目に合わせる。</summary>
    /// <param name="car">車。</param>
    /// <param name="showsNumbers">モニターの番号を出すか。</param>
    public void Follow(PlayerCar car, bool showsNumbers)
    {
        foreach (var window in _windows)
        {
            window.Follow(car, showsNumbers);
        }
    }

    private static bool IsSide(MonitorSetting setting) => setting.View is MonitorView.Left or MonitorView.Right;

    /// <summary>左右も映すときは、前の景色をモニターの全体に広げる。</summary>
    private void PlaceMain(int screen, bool hasSides)
    {
        var main = GetWindow();
        var mode = hasSides ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Maximized;
        if (main.CurrentScreen == screen && main.Mode == mode)
        {
            return;
        }

        // 全画面や最大化のままでは、別のモニターへ移せない。
        main.Mode = Window.ModeEnum.Windowed;
        main.CurrentScreen = screen;
        main.Mode = mode;
    }

    /// <summary>1台のモニターの全体を覆う窓。3Dの空間は、メインの窓と共有する。</summary>
    private sealed partial class SideWindow : Window
    {
        private readonly Camera3D _camera = new() { Near = 0.05f, Current = true };
        private readonly Label _number;

        public SideWindow(Monitor monitor, int number)
        {
            Key = monitor.Key;
            Title = $"駐車練習ソフト モニター{number}";

            // 隠れている間にしか変えられない。
            Visible = false;
            ForceNative = true;
            Borderless = true;
            InitialPosition = WindowInitialPosition.Absolute;
            Position = new Vector2I(monitor.X, monitor.Y);
            Size = new Vector2I(monitor.Width, monitor.Height);

            // キーの操作は、メインの窓だけで受ける。
            Unfocusable = true;
            Msaa3D = Msaa.Msaa4X;
            _number = new Label { Text = $"モニター{number}", Position = new Vector2(40, 40) };
            _number.AddThemeFontSizeOverride("font_size", monitor.Height / 15);
            _number.AddThemeConstantOverride("outline_size", 16);
            _number.AddThemeColorOverride("font_outline_color", Colors.Black);
        }

        public string Key { get; }

        public float Yaw { get; set; }

        public float FieldOfView
        {
            set => _camera.Fov = value;
        }

        public override void _Ready()
        {
            AddChild(_camera);
            AddChild(_number);
            Show();

            // 窓ごとに画面の更新を待つと、その分だけ全体が遅くなるため、メインの窓だけで待つ。
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled, GetWindowId());
        }

        public void Follow(PlayerCar car, bool showsNumbers)
        {
            _camera.GlobalTransform = car.GetEye(Yaw);
            _number.Visible = showsNumbers;
        }
    }
}
