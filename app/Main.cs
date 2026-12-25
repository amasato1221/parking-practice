using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Godot;
using ParkingPractice.Connection;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>駐車の練習画面。端末またはキーボードの操作で車を動かす。</summary>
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
    private PlayerCar _car;
    private StopMarker _marker;
    private LotModel _lotModel;
    private TrackLine? _trackLine;
    private readonly Camera3D _topCamera = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, RotationDegrees = new Vector3(-90, 0, 0),
    };

    private readonly Sounds _sounds = new();
    private readonly DarkPanel _menu = new();
    private readonly ResultPanel _result;
    private readonly RecordPanel _recordPanel = new();
    private readonly ReplayPanel _replayPanel;
    private readonly Label _guideText = new();
    private readonly ConnectionPanel _panel = new() { Visible = false };
    private readonly Label _status = new();
    private readonly Label _drive = new();
    private readonly TireIndicator _tires = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
    private readonly Label _latencyText = new();
    private readonly VehicleSpec[] _vehicles = [VehicleSpec.LoadStandard(), VehicleSpec.LoadKei()];
    private readonly RecordStore _records = new(ProjectSettings.GlobalizePath("user://records.json"));
    private readonly JsonFile<Settings> _settingsFile =
        Settings.OpenFile(ProjectSettings.GlobalizePath("user://settings.json"));

    private readonly SettingsPanel _settingsPanel;
    private readonly WelcomePanel _welcome;
    private readonly MonitorWindows _monitorWindows = new();
    private readonly HeadSway _sway = new();
    private readonly AdviceChime _chime = new();
    private Settings _settings;
    private Core.Monitor[] _monitors = [];
    private bool _hasUnsavedSettings;
    private double _untilCheck;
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
        _settings = _settingsFile.Load()?.Normalize() ?? new Settings();
        _practice = new Practice(SelectedVehicle, CreateLot());
        _desk = new DrivingDesk(_session, _practice);
        _car = new PlayerCar(_practice.Spec);
        _marker = new StopMarker(_practice.Spec, _practice.Guide);
        _lotModel = new LotModel(_practice.Lot, _vehicles[0]);
        _result = new ResultPanel(_desk.PressRestart, ToggleReplay, ToggleRecords) { Visible = false };
        _replayPanel = new ReplayPanel(ToggleReplay);
        _settingsPanel = new SettingsPanel(
            _settings, [.. _vehicles.Select(v => v.Name)], _latencyText, () => ShowWelcome(true));
        _settingsPanel.Changed += ChangeSettings;
        _welcome = new WelcomePanel(CloseWelcome);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        AddChild(_lotModel);
        AddChild(_car);
        AddChild(_marker);
        AddChild(_topCamera);
        FitTopCamera();
        AddChild(_sounds);
        AddChild(_monitorWindows);
        BuildInterface();
        ShowWelcome(!_settings.HasReadNotice);
        ApplySettings();
        CheckMonitors();
        StartServer();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        _desk.Update(ReadKeys(), delta);
        var snapshot = _session.GetSnapshot();
        _latency.OnFrame(snapshot, Now(), delta * 1000);
        if (_replayPanel.Visible && !_practice.IsCompleted)
        {
            ToggleReplay(); // やり直したら、振り返りを終える
        }

        if (_replayPanel.Visible)
        {
            _replayPanel.Update(delta);
        }

        ShowCar(delta);
        ShowGuide(delta);
        ShowStatus(snapshot);
        NotifyChanges();

        // モニターの確認と設定の保存は、時々で足りる。
        _untilCheck -= delta;
        if (_untilCheck <= 0)
        {
            _untilCheck = 1;
            CheckMonitors();
            SaveSettings();
            _settingsPanel.FrameRate.Text = $"今の速さ: 毎秒{Engine.GetFramesPerSecond():0}コマ";
        }

        // 端末がつながったら景色を広く見せ、接続をやり直すときは再びQRコードを出す。
        if (_desk.UsesKeyboard != _usedKeyboard)
        {
            _usedKeyboard = _desk.UsesKeyboard;
            _menu.Visible = _usedKeyboard;
            _welcome.Visible = false;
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
            case Key.G: _settingsPanel.ToggleGuide(); break;
            case Key.L: ToggleRecords(); break;
            case Key.V: ToggleReplay(); break;
            case Key.Space when _replayPanel.Visible: _replayPanel.Replay.TogglePlay(); break;
            case Key.Escape: ToggleMenu(); break;
        }
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        SaveSettings();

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
        var replayed = _replayPanel.Visible ? _replayPanel.Replay.Current : (TrackPoint?)null;
        var pose = replayed?.Pose ?? _practice.DisplayPose;
        var wheel = replayed?.WheelDegrees ?? _desk.Input.WheelDegrees;
        var steer = replayed is null ? _practice.Vehicle.SteerAngle : ToSteerAngle(wheel);
        var view = replayed is null ? _desk.View : ViewDirection.Top;
        _car.Place(pose.RearAxle, pose.Heading);
        _car.WheelDegrees = wheel;
        _car.SteerAngle = steer;
        _tires.SteerAngle = steer;
        _car.View = view;
        _car.ShowsMirrors = view != ViewDirection.Top || _monitorWindows.IsActive;
        _car.Sway = _sway.Update(replayed is null ? _practice.Vehicle.Speed : 0, delta, _settings.Sway);
        _car.UpdateHead(delta);
        _monitorWindows.Follow(_car, _menu.Visible);
        _sounds.UpdateEngine(_desk.Input.Throttle, _practice.Vehicle.Speed, delta);
        _sounds.PauseEngine(_practice.IsCompleted);
        _topCamera.Current = view == ViewDirection.Top;
        if (replayed is null)
        {
            _topCamera.Position = _topCamera.Position with { X = (float)pose.RearAxle.X };
        }
    }

    private double ToSteerAngle(double wheelDegrees) =>
        wheelDegrees / SteeringConverter.MaxWheelDegrees * _practice.Spec.MaxSteerAngle;

    /// <summary>振り返りでは、操作の枠や知らせに隠れないように、走行の全体を収める。</summary>
    private void FitTopCameraToTrack()
    {
        var xs = _practice.Track.Select(point => point.Pose.RearAxle.X).Append(_practice.Lot.Slot.Center.X).ToArray();
        var screen = GetViewport().GetVisibleRect().Size;
        var width = (float)(xs.Max() - xs.Min()) + 10;
        FitTopCamera();
        _topCamera.Size = Mathf.Max(_topCamera.Size / 0.68f, width * screen.Y / screen.X);
        _topCamera.Position = _topCamera.Position with { X = (float)(xs.Max() + xs.Min()) / 2 };
    }

    /// <summary>真上からの視点に、駐車場の奥行きがちょうど収まるようにする。</summary>
    private void FitTopCamera()
    {
        var walls = _practice.Lot.Obstacles.SelectMany(o => o.Box.Corners).Select(corner => corner.Y).ToArray();
        _topCamera.Size = (float)(walls.Max() - walls.Min()) + 0.6f;
        _topCamera.Position = new Vector3(0, 30, (float)-(walls.Max() + walls.Min()) / 2);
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
                Notice.WrongDirection => "前後の向きが逆です。入れ直してください",
                Notice.Completed => "駐車できました",
                _ when snapshot is { State: ControlState.Active, IsTiltReliable: false } => "iPhoneを立てて持ってください",
                _ when _practice.Vehicle.Gear == Gear.P && !_settings.ShowsGuide => DescribeGoal(),
                _ => string.Empty,
            },
        };
        var warns = _practice.Notice == Notice.Contact;
        _status.AddThemeColorOverride("font_color", warns ? new Color("#ff8a7a") : Colors.White);
        if (_replayPanel.Visible)
        {
            var point = _replayPanel.Replay.Current;
            _status.Text = string.Empty;
            _drive.Text = $"{point.Gear}   ハンドル {DescribeWheel(point.WheelDegrees)}";
            return;
        }

        _drive.Text = $"{_practice.Vehicle.Gear}   {Math.Abs(_practice.Vehicle.Speed * 3.6):0} km/h   "
            + $"ハンドル {DescribeWheel(_desk.Input.WheelDegrees)}   接触 {_practice.ContactCount}回";
        _latencyText.Text = _serverError ?? DescribeLatency();
    }

    private string DescribeGoal() => _practice.Lot.Task switch
    {
        ParkingTask.Reverse => "青い枠へ後ろ向きに入れ、「P」で終わります",
        ParkingTask.Forward => "青い枠へ前向きに入れ、「P」で終わります",
        _ => "左側の青い枠へ後ろから入れ、「P」で終わります",
    };

    private static string DescribeWheel(double degrees) => Math.Abs(degrees) < 18
        ? "まっすぐ"
        : $"{(degrees > 0 ? "右" : "左")}へ{Math.Abs(degrees) / 360:0.0}回転";

    /// <summary>次の手順、目標のタイヤの向き、止まる位置を示す。</summary>
    private void ShowGuide(double delta)
    {
        var advice = _settings.ShowsGuide && !_practice.IsCompleted
            ? _practice.Guide.GetAdvice(_practice.Vehicle, _desk.Input.WheelDegrees)
            : default;
        if (_chime.Update(advice.Kind, delta))
        {
            _sounds.PlayGuide();
        }

        _guideText.Text = advice.Kind switch
        {
            AdviceKind.ShiftToDrive when _practice.HasReversed && _practice.Lot.Task == ParkingTask.Forward =>
                "止まって「D」に入れ、枠へ入れ直します",
            AdviceKind.ShiftToDrive when _practice.HasReversed => "止まって「D」に入れ、前へ出て位置を直します",
            AdviceKind.ShiftToDrive => "ブレーキを踏みながら「D」に入れます",
            AdviceKind.ShiftToReverse => "止まって、ブレーキを踏みながら「R」に入れます",
            AdviceKind.GoToStopLine => $"黄色い枠まで進んで止まります。あと {advice.Distance:0.0} m",
            AdviceKind.Steer => $"止まったまま、ハンドルを{DescribeTarget(advice.WheelDegrees)}",
            AdviceKind.ReverseTurning => "ハンドルはそのままで、ゆっくり下がります",
            AdviceKind.ReverseStraight when advice.Distance is { } distance => $"まっすぐ下がります。あと {distance:0.0} m",
            AdviceKind.ReverseStraight => "まっすぐ下がります",
            AdviceKind.ForwardTurning => "ハンドルはそのままで、ゆっくり進みます",
            AdviceKind.ForwardStraight when advice.Distance is { } distance => $"まっすぐ進みます。あと {distance:0.0} m",
            AdviceKind.ForwardStraight => "まっすぐ進みます",
            AdviceKind.BackOut => "後ろを確かめながらゆっくり下がり、位置を直します",
            AdviceKind.PullForward => "ゆっくり前へ出て、位置を直します",
            AdviceKind.Park => "止まって「P」に入れます",
            _ => string.Empty,
        };
        _guideText.GetParent<Control>().Visible = _guideText.Text.Length > 0;

        // 止まる位置から動き出したら、枠は役目を終える。
        var turned = Math.Abs(_practice.Vehicle.Pose.Heading - _practice.Lot.Start.Heading);
        _marker.Visible = _settings.ShowsGuide && !_practice.HasReversed && turned < 0.4 && !_practice.IsCompleted;
        _tires.TargetAngle = advice.Kind == AdviceKind.None
            ? null
            : ToSteerAngle(advice.WheelDegrees);
    }

    private static string DescribeTarget(double degrees) => Math.Abs(degrees) switch
    {
        < 5 => "まっすぐに戻します",
        >= SteeringConverter.MaxWheelDegrees => $"{(degrees > 0 ? "右" : "左")}へいっぱいに切ります",
        _ => $"{DescribeWheel(degrees)}の位置に合わせます",
    };

    /// <summary>接触と終了を音で知らせ、終了したら採点して記録する。</summary>
    private void NotifyChanges()
    {
        if (_practice.ContactCount > _contactCount)
        {
            _sounds.PlayContact();
        }

        if (_practice.IsCompleted && !_wasCompleted)
        {
            _sounds.PlayCompleted();
            _recordPanel.Visible = false;
            _result.Open(_practice.Result, SaveRecord());
        }
        else
        {
            _result.Visible = _practice.IsCompleted && !_recordPanel.Visible && !_replayPanel.Visible;
        }

        _contactCount = _practice.ContactCount;
        _wasCompleted = _practice.IsCompleted;
    }

    /// <summary>記録を保存し、結果に添える文を返す。</summary>
    private string SaveRecord()
    {
        var best = GetRecords().Max(r => (int?)r.Score);
        var score = _practice.Score!.Value;
        try
        {
            _records.Add(new PracticeRecord(
                DateTimeOffset.Now,
                ParkingLot.NameOf(_practice.Lot.Task),
                _practice.Spec.Name,
                _settings.ShowsGuide,
                score,
                _practice.Result,
                ParkingLot.NameOf(_practice.Lot.Difficulty)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushError(e.ToString());
            return "記録をファイルに保存できませんでした。空き容量などを確認してください";
        }

        return best switch
        {
            null => "この条件での最初の記録です",
            { } value when score > value => $"この条件での最高記録です(これまで {value}点)",
            { } value => $"この条件での最高は {value}点です",
        };
    }

    /// <summary>今と同じ課題、難しさ、車種の記録。</summary>
    private PracticeRecord[] GetRecords() => [.. _records.Records.Where(r =>
        r.Task == ParkingLot.NameOf(_practice.Lot.Task)
        && r.Difficulty == ParkingLot.NameOf(_practice.Lot.Difficulty)
        && r.Vehicle == _practice.Spec.Name)];

    /// <summary>選ばれた課題と難しさの駐車場を作る。周りに停めてある車は、選んだ車種によらず普通車にする。</summary>
    private ParkingLot CreateLot() => ParkingLot.Create(
        _settings.Task, _settings.Difficulty, _vehicles[0]);

    /// <summary>選ばれた車種。名前が見つからなければ、最初の車種にする。</summary>
    private VehicleSpec SelectedVehicle =>
        _vehicles.FirstOrDefault(v => v.Name == _settings.Vehicle) ?? _vehicles[0];

    /// <summary>変えた設定を反映する。課題、難しさ、車種が変わったら、最初からやり直す。</summary>
    private void ChangeSettings(Settings settings)
    {
        var previous = _settings;
        _settings = settings with { HasReadNotice = previous.HasReadNotice };
        _hasUnsavedSettings = true;
        if ((previous.Task, previous.Difficulty, previous.Vehicle)
            != (settings.Task, settings.Difficulty, settings.Vehicle))
        {
            RebuildScene();
        }

        ApplySettings();
        ArrangeMonitors();
    }

    private void ApplySettings()
    {
        _session.FullLockTiltDegrees = _settings.FullLockTilt;
        Sounds.SetVolume(_settings.Volume, _settings.IsMuted);
        _car.FieldOfView = _settings.FieldOfView;
        _car.MirrorQuality = _settings.MirrorQuality;
        GetViewport().Scaling3DScale = (float)_settings.RenderScale / 100;
        _monitorWindows.SetRenderScale(_settings.RenderScale);
    }

    /// <summary>変えた設定をファイルに残す。</summary>
    private void SaveSettings()
    {
        if (!_hasUnsavedSettings)
        {
            return;
        }

        _hasUnsavedSettings = false;
        try
        {
            _settingsFile.Save(_settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 残せなくても、今の練習は続けられる。
            GD.PushWarning(e.ToString());
        }
    }

    /// <summary>初回の注意を開くか閉じる。設定の画面とは重ねない。</summary>
    private void ShowWelcome(bool isVisible)
    {
        _welcome.Visible = isVisible;
        _menu.Visible = !isVisible;
    }

    private void CloseWelcome()
    {
        ShowWelcome(false);
        _settings = _settings with { HasReadNotice = true };
        _hasUnsavedSettings = true;
    }

    /// <summary>モニターがつながったり外れたりしたら、並べ直す。</summary>
    private void CheckMonitors()
    {
        var monitors = MonitorWindows.GetMonitors();
        if (monitors.SequenceEqual(_monitors))
        {
            return;
        }

        _monitors = monitors;
        _settingsPanel.ShowMonitors(monitors, ArrangeMonitors());
    }

    private IReadOnlyList<MonitorSetting> ArrangeMonitors()
    {
        var assignments = MonitorLayout.Resolve(_monitors, _settings.Monitors);
        _monitorWindows.Apply(_monitors, assignments, _settings.FieldOfView);
        return assignments;
    }

    /// <summary>選ばれた課題、難しさ、車種に変えて、最初からやり直す。</summary>
    private void RebuildScene()
    {
        _practice.Configure(SelectedVehicle, CreateLot());
        foreach (var node in (Node[])[_lotModel, _car, _marker])
        {
            RemoveChild(node);
            node.QueueFree();
        }

        _lotModel = new LotModel(_practice.Lot, _vehicles[0]);
        _car = new PlayerCar(_practice.Spec);
        _marker = new StopMarker(_practice.Spec, _practice.Guide);
        AddChild(_lotModel);
        AddChild(_car);
        AddChild(_marker);
        FitTopCamera();
        _recordPanel.Visible = false;
    }

    /// <summary>駐車し終えた後に、走行の振り返りを開く。開いていれば閉じる。</summary>
    private void ToggleReplay()
    {
        _trackLine?.QueueFree();
        _trackLine = null;
        if (_replayPanel.Visible || !_practice.IsCompleted)
        {
            _replayPanel.Visible = false;
            FitTopCamera();
            return;
        }

        _recordPanel.Visible = false;
        _menu.Visible = false;
        _trackLine = new TrackLine(_practice.Track);
        AddChild(_trackLine);
        FitTopCameraToTrack();
        _replayPanel.Open(_practice.Track);
    }

    private void ToggleRecords()
    {
        if (_recordPanel.Visible)
        {
            _recordPanel.Visible = false;
            return;
        }

        if (_replayPanel.Visible)
        {
            ToggleReplay();
        }

        _recordPanel.Open(
            GetRecords(),
            $"{ParkingLot.NameOf(_practice.Lot.Task)}、{ParkingLot.NameOf(_practice.Lot.Difficulty)}、{_practice.Spec.Name}");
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
        root.AddChild(_result);
        root.AddChild(_recordPanel);
        root.AddChild(_replayPanel);
        root.AddChild(_welcome);
        BuildMenu();

        var layer = new CanvasLayer();
        layer.AddChild(root);
        AddChild(layer);
    }

    /// <summary>次の手順の枠。ミラーと窓の景色を隠さないよう、下端の知らせの上に置く。</summary>
    private DarkPanel BuildGuide()
    {
        var panel = new DarkPanel
        {
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _guideText.AddThemeFontSizeOverride("font_size", 24);
        panel.AddChild(_guideText);
        return panel;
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
        var guide = BuildGuide();
        captions.AddChild(guide);
        captions.MoveChild(guide, 0);
        return captions;
    }

    private void BuildMenu()
    {
        _menu.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _menu.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 24);
        _menu.AddChild(columns);
        columns.AddChild(_panel);

        columns.AddChild(_settingsPanel);
    }
}
