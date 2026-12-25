using Godot;

namespace ParkingPractice.App;

/// <summary>前輪の向きを、真上から見た小さな車の絵で示す。</summary>
public partial class TireIndicator : Control
{
    private static readonly Vector2 BodySize = new(26, 56);
    private static readonly Vector2 TireSize = new(8, 16);
    private static readonly Color TargetColor = new("#5fe08a");
    private float _angle;
    private float? _target;

    /// <summary>表示を作る。</summary>
    public TireIndicator()
    {
        CustomMinimumSize = new Vector2(64, 68);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>前輪の切れ角(ラジアン)。右が正。</summary>
    public double SteerAngle
    {
        set
        {
            _angle = (float)value;
            QueueRedraw();
        }
    }

    /// <summary>案内する前輪の切れ角(ラジアン)。案内がなければ null。</summary>
    public double? TargetAngle
    {
        set => _target = (float?)value;
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var center = Size / 2;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.55f));
        DrawRect(new Rect2(center - (BodySize / 2), BodySize), new Color("#5f8fb8"));
        foreach (var side in (int[])[-1, 1])
        {
            DrawTire(center + new Vector2(side * 14, 17), 0, Colors.White);
            DrawTire(center + new Vector2(side * 14, -17), _angle, new Color("#f2bf1a"));
            if (_target is { } target)
            {
                // 目標の向きは、タイヤを貫く線で示す。
                DrawSetTransform(center + new Vector2(side * 14, -17), target);
                DrawLine(new Vector2(0, -15), new Vector2(0, 15), TargetColor, 2, true);
            }
        }

        DrawSetTransform(Vector2.Zero);
    }

    private void DrawTire(Vector2 center, float angle, Color color)
    {
        DrawSetTransform(center, angle);
        DrawRect(new Rect2(-TireSize / 2, TireSize), color);
    }
}
