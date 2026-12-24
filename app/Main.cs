using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Godot;
using ParkingPractice.Connection;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>バック駐車の練習画面。端末またはキーボードの操作で車を動かす。</summary>
public partial class Main : Node3D
{
    private const int SecurePort = 47443;
    private const int SetupPort = 47080;

    /// <summary>要件 N-01 の目標(ミリ秒)。</summary>
    private const double TargetLatency = 100;

    private readonly ControlSession _session = new(Now);
    private readonly PairingManager _pairing = new();
    private readonly LatencyMeter _latency = new();
    private readonly Practice _practice;
    private readonly DrivingDesk _desk;
    private readonly PlayerCar _car;
    private readonly Camera3D _topCamera = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, Size = 13.5f, RotationDegrees = new Vector3(-90, 0, 0),
    };

    private readonly Sounds _sounds = new();
    private readonly PanelContainer _menu = new();
    private readonly ConnectionPanel _panel = new() { Visible = false };
    private readonly Label _status = new();
    private readonly Label _drive = new();
    private readonly TireIndicator _tires = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
    private readonly Label _latencyText = new();
    private readonly Label _sensitivity = new();
    private readonly VehicleSpec _spec = VehicleSpec.LoadStandard();
    private IReadOnlyList<IPAddress> _addresses = [];
    private int _addressIndex;
    private int _contactCount;
    private bool _wasCompleted;
    private bool _usedKeyboard = true;
    private string? _serverError;
    private ConnectionServer? _server;

    /// <summary>練習の準備をする。</summary>
    public Main()
    {
        _practice = new Practice(_spec, ParkingLot.CreateReverse(_spec));
        _desk = new DrivingDesk(_session, _practice);
        _car = new PlayerCar(_spec);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        AddChild(new LotModel(_practice.Lot, _spec));
        AddChild(_car);
        AddChild(_topCamera);
        AddChild(_sounds);
        BuildInterface();
        StartServer();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        _desk.Update(ReadKeys(), delta);
        var snapshot = _session.GetSnapshot();
        _latency.OnFrame(snapshot, Now(), delta * 1000);
        ShowCar(delta);
        ShowStatus(snapshot);
        PlaySounds();

        // 端末がつながったら景色を広く見せ、接続をやり直すときは再びQRコードを出す。
        if (_desk.UsesKeyboard != _usedKeyboard)
        {
            _usedKeyboard = _desk.UsesKeyboard;
            _menu.Visible = _usedKeyboard;
        }
    }

    /// <inheritdoc/>
    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.P: _desk.PressGear(Gear.P); break;
            case Key.R: _desk.PressGear(Gear.R); break;
            case Key.N: _desk.PressGear(Gear.N); break;
            case Key.D: _desk.PressGear(Gear.D); break;
            case Key.Q: _desk.PressView(ViewDirection.Left); break;
            case Key.W: _desk.PressView(ViewDirection.Front); break;
            case Key.E: _desk.PressView(ViewDirection.Right); break;
            case Key.S: _desk.PressView(ViewDirection.Back); break;
            case Key.T: _desk.PressView(ViewDirection.Top); break;
            case Key.Backspace: _desk.PressRestart(); break;
            case Key.Escape: ToggleMenu(); break;
        }
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // 画面のスレッドを待たせても進むよう、別のスレッドで後始末をする。
        if (_server is { } server)
        {
            Task.Run(() => server.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(2));
        }
    }

    private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    private static DriveKeys ReadKeys() => new(
        Input.IsKeyPressed(Key.Left),
        Input.IsKeyPressed(Key.Right),
        Input.IsKeyPressed(Key.Up),
        Input.IsKeyPressed(Key.Down) || Input.IsKeyPressed(Key.Space),
        Input.IsKeyPressed(Key.C));

    private void ShowCar(double delta)
    {
        var pose = _practice.DisplayPose;
        _car.Place(pose.RearAxle, pose.Heading);
        _car.WheelDegrees = _desk.Input.WheelDegrees;
        _car.SteerAngle = _practice.Vehicle.SteerAngle;
        _tires.SteerAngle = _practice.Vehicle.SteerAngle;
        _car.View = _desk.View;
        _car.UpdateHead(delta);
        _topCamera.Current = _desk.View == ViewDirection.Top;
        _topCamera.Position = new Vector3((float)pose.RearAxle.X, 30, 0);
    }

    private void ShowStatus(ControlSnapshot snapshot)
    {
        _status.Text = snapshot switch
        {
            { State: ControlState.Paused, CanResume: true } => "一時停止中です。iPhoneの「再開」を押してください",
            { State: ControlState.Paused } => "操作が途切れたため停止しました",
            _ => _practice.Notice switch
            {
                Notice.Contact => "当たりました。反対の方向へ動かしてください",
                Notice.BrakeToShift => "止まってブレーキを踏みながら切り替えてください",
                Notice.OutsideSlot => "枠に収まっていません。ブレーキを踏んで切り替え、動かし直してください",
                Notice.WrongDirection => "前後の向きが逆です。後ろ向きに入れてください",
                Notice.Completed => $"駐車できました。時間 {_practice.ElapsedSeconds:0}秒、接触 {_practice.ContactCount}回",
                _ when snapshot is { State: ControlState.Active, IsTiltReliable: false } => "iPhoneを立てて持ってください",
                _ when _practice.Vehicle.Gear == Gear.P => "青い枠へ後ろ向きに入れ、「P」で終わります",
                _ => string.Empty,
            },
        };
        var warns = _practice.Notice == Notice.Contact;
        _status.AddThemeColorOverride("font_color", warns ? new Color("#ff8a7a") : Colors.White);
        _drive.Text = $"{_practice.Vehicle.Gear}   {Math.Abs(_practice.Vehicle.Speed * 3.6):0} km/h   "
            + $"ハンドル {DescribeWheel(_desk.Input.WheelDegrees)}   接触 {_practice.ContactCount}回";
        _latencyText.Text = _serverError ?? DescribeLatency();
    }

    private static string DescribeWheel(double degrees) => Math.Abs(degrees) < 5
        ? "まっすぐ"
        : $"{(degrees > 0 ? "右" : "左")}へ{Math.Abs(degrees) / 360:0.0}回転";

    private void PlaySounds()
    {
        if (_practice.ContactCount > _contactCount)
        {
            _sounds.PlayContact();
        }

        if (_practice.IsCompleted && !_wasCompleted)
        {
            _sounds.PlayCompleted();
        }

        _contactCount = _practice.ContactCount;
        _wasCompleted = _practice.IsCompleted;
    }

    private void ToggleMenu() => _menu.Visible = !_menu.Visible;

    private string DescribeLatency()
    {
        if (_latency.Median is not { } median || _latency.Percentile95 is not { } high)
        {
            return "操作の遅れ: 測定中";
        }

        var result = high <= TargetLatency ? "目標内" : "目標超過";
        return $"操作の遅れ: 中央値 {median:0}ミリ秒、95% {high:0}ミリ秒 ({result}、目標 {TargetLatency:0}ミリ秒)";
    }

    private void StartServer()
    {
        _addresses = AddressSelector.GetLocalAddresses();
        if (_addresses.Count == 0)
        {
            _serverError = "ネットワークにつながっていません。Wi-Fiなどに接続してから起動し直してください";
            return;
        }

        var certificates = new CertificateStore(
            ProjectSettings.GlobalizePath("user://certificates"), () => DateTimeOffset.UtcNow);
        var server = new ConnectionServer(
            _session, _pairing, certificates, _addresses, SecurePort, SetupPort);
        try
        {
            server.Start();
        }
        catch (SocketException)
        {
            _serverError = "通信を始められません。このソフトを二重に起動していないか確認してください";
            return;
        }

        _server = server;
        _panel.Visible = true;
        _panel.NextAddressRequested += () =>
        {
            _addressIndex = (_addressIndex + 1) % _addresses.Count;
            ShowAddress();
        };
        _panel.RenewRequested += () =>
        {
            server.RenewPairing();
            _latency.Clear();
            ShowAddress();
        };
        ShowAddress();
    }

    private void ShowAddress()
    {
        var address = _addresses[_addressIndex];
        _panel.ShowUrls(
            _server!.GetSetupUrl(address), _server.GetConnectUrl(address), address.ToString(), _addresses.Count > 1);
    }

    private void BuildInterface()
    {
        var root = new MarginContainer
        {
            Theme = new Theme
            {
                DefaultFont = new SystemFont { FontNames = ["Yu Gothic UI", "Meiryo", "Noto Sans CJK JP"] },
                DefaultFontSize = 16,
            },
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in (string[])["margin_left", "margin_top", "margin_right", "margin_bottom"])
        {
            root.AddThemeConstantOverride(side, 16);
        }

        var toggle = new Button
        {
            Text = "接続と設定 (Esc)",
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        toggle.Pressed += ToggleMenu;
        root.AddChild(toggle);
        root.AddChild(BuildCaptions());
        root.AddChild(_menu);
        BuildMenu();

        var layer = new CanvasLayer();
        layer.AddChild(root);
        AddChild(layer);
    }

    /// <summary>景色の下端に出す、知らせ、タイヤの向き、車の状態。</summary>
    private VBoxContainer BuildCaptions()
    {
        var captions = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkEnd,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        foreach (var (label, size) in ((Label, int)[])[(_status, 24), (_drive, 20)])
        {
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeConstantOverride("outline_size", 8);
            label.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.75f));
            captions.AddChild(label);
        }

        captions.AddChild(_tires);
        captions.MoveChild(_tires, 1);
        return captions;
    }

    private void BuildMenu()
    {
        _menu.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _menu.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        _menu.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.11f, 0.92f),
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
        });

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 24);
        _menu.AddChild(columns);
        columns.AddChild(_panel);

        var settings = new VBoxContainer { CustomMinimumSize = new Vector2(330, 0) };
        settings.AddThemeConstantOverride("separation", 10);
        columns.AddChild(settings);

        var slider = new HSlider
        {
            MinValue = SteeringConverter.MinFullLockTilt,
            MaxValue = SteeringConverter.MaxFullLockTilt,
            Step = 5,
            Value = _session.FullLockTiltDegrees,
            CustomMinimumSize = new Vector2(0, 28),
            FocusMode = Control.FocusModeEnum.None, // 矢印キーは運転に使う
        };
        slider.ValueChanged += SetSensitivity;
        foreach (var label in (Label[])[_sensitivity, _latencyText])
        {
            label.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        }

        settings.AddChild(_sensitivity);
        settings.AddChild(slider);
        settings.AddChild(_latencyText);
        settings.AddChild(new Label
        {
            Text = "キーボードの操作 (iPhoneをつなぐまで)\n"
                + "← →  ハンドル    C  中央に戻す\n"
                + "↑  アクセル    ↓ / スペース  ブレーキ\n"
                + "P  R  N  D  シフト\n"
                + "Q  左    W  前    E  右    S  後ろ    T  真上\n"
                + "Backspace  やり直す (いつでも使えます)",
        });
        SetSensitivity(slider.Value);
    }

    private void SetSensitivity(double tilt)
    {
        _session.FullLockTiltDegrees = tilt;
        _sensitivity.Text = $"感度: 端末を{tilt:0}度傾けると、ハンドルをいっぱいまで切ります";
    }
}
