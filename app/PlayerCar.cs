using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>運転する車。車内、運転席の視点、ミラーを備える。</summary>
public partial class PlayerCar : CarModel
{
    /// <summary>ドアミラーの曲がりの半径。乗用車の一般的な値に近づけた。</summary>
    private const float DoorMirrorRadius = 1.25f;

    /// <summary>視線を下へ向ける角度。</summary>
    private const float LookDown = -5;

    private readonly SteeringWheel _wheel = new();
    private readonly Camera3D _camera = new() { Near = 0.05f };

    /// <summary>運転者の目の位置。右ハンドルなので右に寄る。</summary>
    private readonly Vector3 _eye;

    /// <summary>後ろを直接見るときに、体を車の中央へ寄せた目の位置。</summary>
    private readonly Vector3 _leaningEye;

    private readonly List<Mirror> _mirrors = [];
    private ViewDirection _view;
    private float _yaw;
    private float _fieldOfView = 58;

    /// <summary>運転する車を作る。</summary>
    public PlayerCar(VehicleSpec spec)
        : base(spec, "#2f6690")
    {
        // 背の高い車では、座る位置も高くなる。
        var raise = (RoofHeight - 1.44f) * 0.6f;
        _eye = Inside(0.36f, 1.17f + raise, 1.15f);
        _leaningEye = Inside(0, 1.24f + raise, 1.25f);
        _camera.Position = _eye;
        _wheel.Position = Inside(0.36f, 0.81f + (raise * 0.7f), 0.63f);
    }

    /// <summary>ハンドルの角度(右が正)。</summary>
    public double WheelDegrees
    {
        set => _wheel.WheelDegrees = value;
    }

    /// <summary>見る方向。</summary>
    public ViewDirection View
    {
        set
        {
            _view = value;
            _camera.Current = value != ViewDirection.Top;
        }
    }

    /// <summary>前を見るときの視野の広さ(上下の角度)。</summary>
    public double FieldOfView
    {
        set => _fieldOfView = (float)value;
    }

    /// <summary>加速と減速での揺れ。上向きの角度(度)。</summary>
    public double Sway { get; set; }

    /// <summary>ミラーに景色を描くか。見えないときは止めて負荷を下げる。</summary>
    public bool ShowsMirrors
    {
        set => _mirrors.ForEach(mirror => mirror.IsActive = value);
    }

    /// <summary>ミラーの画質。</summary>
    public MirrorQuality MirrorQuality
    {
        set => _mirrors.ForEach(mirror => mirror.Quality = value);
    }

    /// <summary>運転者の目の位置と、ある方向を見る向き。</summary>
    /// <param name="yaw">車の前から右への角度(度)。</param>
    public Transform3D GetEye(float yaw)
    {
        var basis = Basis.FromEuler(new Vector3(Mathf.DegToRad(LookDown + (float)Sway * Mathf.Cos(Mathf.DegToRad(yaw))), Mathf.DegToRad(-yaw), 0));
        return GlobalTransform * new Transform3D(basis, _eye);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        base._Ready();
        AddChild(_wheel);
        AddChild(_camera);
        var top = RoofHeight - 0.12f;
        AddMirror(Inside(0, top, 0.71f), new Vector2(0.26f, 0.075f), new Vector3(-0.02f, -0.07f, 1), 5);
        AddMirror(Inside(-0.96f, 1.0f, 0.4f), new Vector2(0.2f, 0.14f), new Vector3(-0.13f, -0.12f, 1), DoorMirrorRadius);
        AddMirror(Inside(0.96f, 1.0f, 0.4f), new Vector2(0.2f, 0.14f), new Vector3(0.2f, -0.13f, 1), DoorMirrorRadius);
        foreach (var side in (int[])[-1, 1])
        {
            this.AddBar(Trim, Inside(side * 0.82f, 0.92f, 0.25f), Inside(side * 0.93f, 0.97f, 0.35f), 0.04f, 0.04f);
        }

        this.AddBar(Trim, Inside(0, RoofHeight, 0.75f), Inside(0, top + 0.02f, 0.68f), 0.02f, 0.02f);
    }

    /// <summary>首の向きを、少し時間をかけて変える。</summary>
    public void UpdateHead(double seconds)
    {
        // 左右を見るときは画角を狭め、ドアミラーを大きく見せる。
        var (target, fov) = _view switch
        {
            ViewDirection.Left => (56f, _fieldOfView * 0.69f),
            ViewDirection.Right => (-48f, _fieldOfView * 0.83f),
            ViewDirection.Back => (180f, _fieldOfView),
            _ => (0f, _fieldOfView),
        };
        var amount = 1 - Mathf.Exp(-12 * (float)seconds);
        _yaw = Mathf.Lerp(_yaw, target, amount);
        _camera.Fov = Mathf.Lerp(_camera.Fov, fov, amount);
        _camera.RotationDegrees = new Vector3(LookDown + ((float)Sway * Mathf.Cos(Mathf.DegToRad(_yaw))), _yaw, 0);
        _camera.Position = _camera.Position.Lerp(_view == ViewDirection.Back ? _leaningEye : _eye, amount);
        foreach (var mirror in _mirrors)
        {
            mirror.Follow(this);
        }
    }

    /// <inheritdoc/>
    protected override void BuildBody()
    {
        var dark = Shapes.Paint("#26282c");
        var seat = Shapes.Paint("#3a3d44");

        // ボンネット。
        this.AddProfile(
            Body,
            2 * HalfWidth,
            new Vector2(Cowl, 0.28f),
            new Vector2(Front, 0.28f),
            new Vector2(Front, 0.68f),
            new Vector2(Front - 0.25f, 0.82f),
            new Vector2(Cowl, 0.9f));

        // ダッシュボード。
        this.AddProfile(
            dark,
            1.54f * WidthScale,
            new Vector2(Cowl - 0.42f, 0.5f),
            new Vector2(Cowl, 0.5f),
            new Vector2(Cowl, 0.91f),
            new Vector2(Cowl - 0.3f, 0.92f),
            new Vector2(Cowl - 0.42f, 0.84f));

        foreach (var side in (int[])[-1, 1])
        {
            var middle = -(Cowl + Rear) / 2;
            this.AddBox(Body, new Vector3(side * (HalfWidth - 0.02f), 0.6f, middle), new Vector3(0.04f, 0.64f, Cowl - Rear));
            this.AddBox(dark, new Vector3(side * (HalfWidth - 0.06f), 0.6f, middle), new Vector3(0.05f, 0.62f, Cowl - Rear));
            this.AddBox(seat, Inside(side * 0.36f, 0.68f, 1.63f), new Vector3(0.48f, 0.66f, 0.14f));
            this.AddBox(seat, Inside(side * 0.36f, 0.42f, 1.3f), new Vector3(0.48f, 0.14f, 0.52f));
        }

        this.AddBox(dark, new Vector3(0, 0.26f, -(Cowl + Rear) / 2), new Vector3(1.6f * WidthScale, 0.04f, Cowl - Rear));

        // 後ろの座席と荷室。
        var back = -Rear - (0.194f * (float)Spec.Length);
        this.AddBox(seat, new Vector3(0, 0.62f, back), new Vector3(1.4f * WidthScale, 0.58f, 0.14f));
        this.AddBox(
            dark, new Vector3(0, 0.78f, (back - Rear) / 2), new Vector3(1.56f * WidthScale, 0.04f, -Rear - back));
        this.AddBox(Body, new Vector3(0, 0.6f, -Rear - 0.05f), new Vector3(2 * HalfWidth, 0.64f, 0.1f));
        BuildFrame(dark);
        this.AddBox(
            Shapes.Paint("#8d9094"), new Vector3(0, RoofHeight - 0.01f, -(RoofFront + RoofRear) / 2),
            new Vector3(1.24f * WidthScale, 0.02f, RoofFront - RoofRear));
    }

    /// <summary>車内の位置。前後はボンネットの後端から後ろへの距離、左右は普通車での位置で表す。</summary>
    private Vector3 Inside(float x, float height, float behindCowl) =>
        new(x * WidthScale, height, -(Cowl - behindCowl));

    private void AddMirror(Vector3 center, Vector2 size, Vector3 toward, float radius)
    {
        var mirror = new Mirror(_eye, center, size, toward, radius);
        _mirrors.Add(mirror);
        AddChild(mirror);
    }
}
