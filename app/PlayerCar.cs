using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>運転する車。車内、運転席の視点、ミラーを備える。</summary>
public partial class PlayerCar : CarModel
{
    /// <summary>運転者の目の位置。右ハンドルなので右に寄る。</summary>
    private static readonly Vector3 Eye = new(0.36f, 1.17f, -1.2f);

    /// <summary>後ろを直接見るときに、体を車の中央へ寄せた目の位置。</summary>
    private static readonly Vector3 LeaningEye = new(0, 1.24f, -1.1f);

    /// <summary>ドアミラーの曲がりの半径。乗用車の一般的な値に近づけた。</summary>
    private const float DoorMirrorRadius = 1.25f;

    private readonly SteeringWheel _wheel = new() { Position = new Vector3(0.36f, 0.81f, -1.72f) };
    private readonly Camera3D _camera = new() { Fov = 58, Near = 0.05f, Position = Eye };
    private readonly List<Mirror> _mirrors = [];
    private ViewDirection _view;
    private float _yaw;

    /// <summary>運転する車を作る。</summary>
    public PlayerCar(VehicleSpec spec)
        : base(spec, "#2f6690")
    {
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
            foreach (var mirror in _mirrors)
            {
                mirror.IsActive = _camera.Current;
            }
        }
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        base._Ready();
        AddChild(_wheel);
        AddChild(_camera);
        AddMirror(new Vector3(0, 1.32f, -1.64f), new Vector2(0.26f, 0.075f), new Vector3(-0.02f, -0.07f, 1), 5);
        AddMirror(new Vector3(-0.96f, 1.0f, -1.95f), new Vector2(0.2f, 0.14f), new Vector3(-0.13f, -0.12f, 1), DoorMirrorRadius);
        AddMirror(new Vector3(0.96f, 1.0f, -1.95f), new Vector2(0.2f, 0.14f), new Vector3(0.2f, -0.13f, 1), DoorMirrorRadius);
        foreach (var side in (int[])[-1, 1])
        {
            this.AddBar(Trim, new Vector3(side * 0.82f, 0.92f, -2.1f), new Vector3(side * 0.93f, 0.97f, -2f), 0.04f, 0.04f);
        }

        this.AddBar(Trim, new Vector3(0, RoofHeight, -1.6f), new Vector3(0, 1.34f, -1.67f), 0.02f, 0.02f);
    }

    /// <summary>首の向きを、少し時間をかけて変える。</summary>
    public void UpdateHead(double seconds)
    {
        // 左右を見るときは画角を狭め、ドアミラーを大きく見せる。
        var (target, fov) = _view switch
        {
            ViewDirection.Left => (56f, 40f),
            ViewDirection.Right => (-48f, 48f),
            ViewDirection.Back => (180f, 58f),
            _ => (0f, 58f),
        };
        var amount = 1 - Mathf.Exp(-12 * (float)seconds);
        _yaw = Mathf.Lerp(_yaw, target, amount);
        _camera.Fov = Mathf.Lerp(_camera.Fov, fov, amount);
        _camera.RotationDegrees = new Vector3(-5, _yaw, 0);
        _camera.Position = _camera.Position.Lerp(_view == ViewDirection.Back ? LeaningEye : Eye, amount);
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
        var cowl = Front - 1.15f;

        // ボンネット。
        this.AddProfile(
            Body,
            2 * HalfWidth,
            new Vector2(cowl, 0.28f),
            new Vector2(Front, 0.28f),
            new Vector2(Front, 0.68f),
            new Vector2(Front - 0.25f, 0.82f),
            new Vector2(cowl, 0.9f));

        // ダッシュボード。
        this.AddProfile(
            dark,
            1.54f,
            new Vector2(cowl - 0.42f, 0.5f),
            new Vector2(cowl, 0.5f),
            new Vector2(cowl, 0.91f),
            new Vector2(cowl - 0.3f, 0.92f),
            new Vector2(cowl - 0.42f, 0.84f));

        foreach (var side in (int[])[-1, 1])
        {
            var middle = -(cowl + Rear) / 2;
            this.AddBox(Body, new Vector3(side * (HalfWidth - 0.02f), 0.6f, middle), new Vector3(0.04f, 0.64f, cowl - Rear));
            this.AddBox(dark, new Vector3(side * (HalfWidth - 0.06f), 0.6f, middle), new Vector3(0.05f, 0.62f, cowl - Rear));
            this.AddBox(seat, new Vector3(side * 0.36f, 0.68f, -0.72f), new Vector3(0.48f, 0.66f, 0.14f));
            this.AddBox(seat, new Vector3(side * 0.36f, 0.42f, -1.05f), new Vector3(0.48f, 0.14f, 0.52f));
        }

        this.AddBox(dark, new Vector3(0, 0.26f, -(cowl + Rear) / 2), new Vector3(1.6f, 0.04f, cowl - Rear));
        this.AddBox(seat, new Vector3(0, 0.62f, 0.05f), new Vector3(1.4f, 0.58f, 0.14f));
        this.AddBox(dark, new Vector3(0, 0.78f, 0.45f), new Vector3(1.56f, 0.04f, 0.7f));
        this.AddBox(Body, new Vector3(0, 0.6f, -Rear - 0.05f), new Vector3(2 * HalfWidth, 0.64f, 0.1f));
        BuildFrame(dark);
        this.AddBox(
            Shapes.Paint("#8d9094"), new Vector3(0, RoofHeight - 0.01f, -(Front + Rear - 1.55f) / 2), new Vector3(1.24f, 0.02f, 1.95f));
    }

    private void AddMirror(Vector3 center, Vector2 size, Vector3 toward, float radius)
    {
        var mirror = new Mirror(Eye, center, size, toward, radius);
        _mirrors.Add(mirror);
        AddChild(mirror);
    }
}
