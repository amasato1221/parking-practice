using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Godot;
using ParkingPractice.Connection;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>接続の試作の画面。端末の傾きに合わせてハンドルを回し、遅れを表示する。</summary>
public partial class Main : Node3D
{
    private const int SecurePort = 47443;
    private const int SetupPort = 47080;

    /// <summary>要件 N-01 の目標(ミリ秒)。</summary>
    private const double TargetLatency = 100;

    private readonly ControlSession _session = new(Now);
    private readonly PairingManager _pairing = new();
    private readonly LatencyMeter _latency = new();
    private readonly SteeringWheel _wheel = new();
    private readonly ConnectionPanel _panel = new();
    private readonly Label _status = new();
    private readonly Label _details = new();
    private readonly Label _sensitivity = new();
    private IReadOnlyList<IPAddress> _addresses = [];
    private int _addressIndex;
    private ConnectionServer? _server;

    /// <inheritdoc/>
    public override void _Ready()
    {
        BuildScene();
        BuildInterface();
        StartServer();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_server is null)
        {
            return;
        }

        var snapshot = _session.GetSnapshot();
        _latency.OnFrame(snapshot, Now(), delta * 1000);
        _wheel.WheelDegrees = snapshot.WheelDegrees;
        _status.Text = snapshot switch
        {
            { State: ControlState.Waiting } => "iPhoneの接続を待っています",
            { State: ControlState.Paused, CanResume: true } => "一時停止中です。iPhoneの「再開」を押してください",
            { State: ControlState.Paused } => "操作が途切れたため停止しました",
            { IsTiltReliable: false } => "iPhoneを立てて持ってください",
            _ => "操作できます",
        };
        _details.Text = $"ハンドル: {snapshot.WheelDegrees:+0;-0;0}度 ({snapshot.WheelDegrees / 360:+0.0;-0.0;0.0}回転)\n"
            + $"端末の傾き: {snapshot.TiltDegrees:+0;-0;0}度\n"
            + DescribeLatency();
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
            _status.Text = "ネットワークにつながっていません。Wi-Fiなどに接続してから起動し直してください";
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
            _status.Text = "通信を始められません。このソフトを二重に起動していないか確認してください";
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

    private void BuildScene()
    {
        AddChild(_wheel);

        // 左の操作欄と下の文字に重ならないよう、ハンドルを右上寄りに映す。
        AddChild(new Camera3D { Position = new Vector3(-0.13f, -0.03f, 0.75f), Fov = 50 });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40, -30, 0), LightEnergy = 1.2f });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.32f, 0.36f, 0.42f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White,
                AmbientLightEnergy = 0.6f,
            },
        });
    }

    private void BuildInterface()
    {
        var root = new MarginContainer
        {
            Theme = new Theme
            {
                DefaultFont = new SystemFont { FontNames = ["Yu Gothic UI", "Meiryo", "Noto Sans CJK JP"] },
                DefaultFontSize = 18,
            },
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in (string[])["margin_left", "margin_top", "margin_right", "margin_bottom"])
        {
            root.AddThemeConstantOverride(side, 24);
        }

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 32);
        root.AddChild(columns);
        columns.AddChild(_panel);
        _panel.Visible = false;

        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        columns.AddChild(right);
        _status.AddThemeFontSizeOverride("font_size", 28);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_status);
        right.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        right.AddChild(_details);

        var slider = new HSlider
        {
            MinValue = SteeringConverter.MinFullLockTilt,
            MaxValue = SteeringConverter.MaxFullLockTilt,
            Step = 5,
            Value = _session.FullLockTiltDegrees,
            CustomMinimumSize = new Vector2(320, 32),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
        };
        slider.ValueChanged += SetSensitivity;
        right.AddChild(_sensitivity);
        right.AddChild(slider);
        SetSensitivity(slider.Value);

        var layer = new CanvasLayer();
        layer.AddChild(root);
        AddChild(layer);
    }

    private void SetSensitivity(double tilt)
    {
        _session.FullLockTiltDegrees = tilt;
        _sensitivity.Text = $"感度: 端末を{tilt:0}度傾けると、ハンドルをいっぱいまで切ります";
    }
}
