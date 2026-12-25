using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>車の外観。後輪の軸の中央の地面を原点とし、前をZ軸の負の向きとする。</summary>
public partial class CarModel : Node3D
{
    /// <summary>窓の下端の高さ。</summary>
    protected const float Belt = 0.92f;

    private const float WheelRadius = 0.3f;
    private readonly Node3D[] _frontWheels = [new(), new()];

    /// <summary>車の外観を作る。</summary>
    public CarModel(VehicleSpec spec, string color)
    {
        Spec = spec;
        Front = (float)(spec.Length - spec.RearOverhang);
        Rear = (float)-spec.RearOverhang;
        HalfWidth = (float)spec.Width / 2;
        Cowl = Front - (0.262f * (float)spec.Length);
        RoofHeight = (float)spec.Height - 0.06f;
        RoofFront = Cowl - (0.18f * (float)spec.Length);
        RoofRear = Rear + (spec.Length > 4 ? 0.4f : 0.15f);
        WidthScale = HalfWidth / 0.85f;
        Body = Shapes.Paint(color, 0.35f, 0.3f);
    }

    /// <summary>車の寸法。</summary>
    protected VehicleSpec Spec { get; }

    /// <summary>原点から前端まで。</summary>
    protected float Front { get; }

    /// <summary>原点から後端まで(負の値)。</summary>
    protected float Rear { get; }

    /// <summary>車幅の半分。</summary>
    protected float HalfWidth { get; }

    /// <summary>ボンネットの後端(フロントガラスの下端)の位置。</summary>
    protected float Cowl { get; }

    /// <summary>屋根の下面の高さ。</summary>
    protected float RoofHeight { get; }

    /// <summary>屋根の前端の位置。</summary>
    protected float RoofFront { get; }

    /// <summary>屋根の後端の位置。</summary>
    protected float RoofRear { get; }

    /// <summary>普通車の幅を1とした、部品の左右の位置の比率。</summary>
    protected float WidthScale { get; }

    /// <summary>車体の塗装。</summary>
    protected Material Body { get; }

    /// <summary>樹脂の部品の材質。</summary>
    protected Material Trim { get; } = Shapes.Paint("#1c1d20");

    /// <summary>前輪の切れ角(ラジアン)。右が正。</summary>
    public double SteerAngle
    {
        set
        {
            foreach (var wheel in _frontWheels)
            {
                wheel.Rotation = new Vector3(0, (float)-value, 0);
            }
        }
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        BuildBody();
        BuildDetails();
    }

    /// <summary>車体を作る。</summary>
    protected virtual void BuildBody()
    {
        var glass = Shapes.Paint("#15191f", 0.1f, 0.2f);
        this.AddProfile(
            Body,
            2 * HalfWidth,
            new Vector2(Rear, 0.28f),
            new Vector2(Front, 0.28f),
            new Vector2(Front, 0.68f),
            new Vector2(Front - 0.25f, 0.82f),
            new Vector2(Cowl, Belt),
            new Vector2(Rear, Belt));
        this.AddProfile(
            glass,
            1.42f * WidthScale,
            new Vector2(Rear + 0.08f, Belt),
            new Vector2(Cowl, Belt),
            new Vector2(RoofFront, RoofHeight),
            new Vector2(RoofRear, RoofHeight));
        BuildFrame(Body);
    }

    /// <summary>屋根と窓枠を作る。</summary>
    protected void BuildFrame(Material pillar)
    {
        this.AddBox(
            Body,
            new Vector3(0, RoofHeight + 0.03f, -(RoofFront + RoofRear) / 2),
            new Vector3(1.32f * WidthScale, 0.06f, RoofFront - RoofRear));
        var middle = Cowl - 1.55f;
        foreach (var side in (float[])[-WidthScale, WidthScale])
        {
            Bar(new Vector3(side * 0.76f, Belt, -Cowl), new Vector3(side * 0.63f, RoofHeight, -RoofFront), 0.07f);
            Bar(new Vector3(side * 0.78f, Belt, -middle), new Vector3(side * 0.64f, RoofHeight, -middle), 0.09f);
            Bar(new Vector3(side * 0.76f, Belt, -Rear - 0.06f), new Vector3(side * 0.63f, RoofHeight, -RoofRear), 0.13f);
            Bar(new Vector3(side * 0.63f, RoofHeight, -RoofFront), new Vector3(side * 0.63f, RoofHeight, -RoofRear), 0.07f);
        }

        void Bar(Vector3 from, Vector3 to, float width) => this.AddBar(pillar, from, to, 0.05f, width);
    }

    private void BuildDetails()
    {
        var lamp = Shapes.Paint("#e9edf2", 0.2f);
        var tail = Shapes.Paint("#a51d1d", 0.3f);
        var plate = Shapes.Paint("#f0f0ea");
        foreach (var side in (int[])[-1, 1])
        {
            this.AddBox(lamp, new Vector3(side * (HalfWidth - 0.2f), 0.64f, -Front + 0.02f), new Vector3(0.3f, 0.1f, 0.05f));
            this.AddBox(tail, new Vector3(side * (HalfWidth - 0.12f), 0.74f, -Rear - 0.02f), new Vector3(0.18f, 0.24f, 0.05f));

            var x = side * ((float)Spec.Track / 2);
            this.AddWheel(new Vector3(x, WheelRadius, 0), this);
            var front = _frontWheels[(side + 1) / 2];
            front.Position = new Vector3(x, WheelRadius, (float)-Spec.Wheelbase);
            AddChild(front);
            this.AddWheel(Vector3.Zero, front);
        }

        this.AddBox(plate, new Vector3(0, 0.45f, -Front), new Vector3(0.33f, 0.165f, 0.02f));
        this.AddBox(plate, new Vector3(0, 0.55f, -Rear), new Vector3(0.33f, 0.165f, 0.02f));
    }

    private void AddWheel(Vector3 center, Node3D parent)
    {
        foreach (var (radius, width, color) in ((float, float, string)[])[(WheelRadius, 0.21f, "#17181a"), (0.19f, 0.22f, "#a9adb3")])
        {
            parent.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh
                {
                    TopRadius = radius, BottomRadius = radius, Height = width, Material = Shapes.Paint(color, 0.7f),
                },
                Position = center,
                RotationDegrees = new Vector3(0, 0, 90),
            });
        }
    }
}
