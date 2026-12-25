using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>ハンドルを切る前に止まる位置を、車体の大きさの枠で路面に示す。</summary>
public partial class StopMarker : Node3D
{
    private const float LineWidth = 0.1f;

    /// <summary>車と案内に合わせて作る。</summary>
    public StopMarker(VehicleSpec spec, ParkingGuide guide)
    {
        this.Place(guide.StopPose.RearAxle, guide.StopPose.Heading);
        var paint = Shapes.Paint("#f2bf1a");
        paint.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        var (length, width) = ((float)spec.Length, (float)spec.Width + 0.3f);
        var center = -(length / 2) + (float)spec.RearOverhang;
        foreach (var side in (int[])[-1, 1])
        {
            Add(new Vector3(side * width / 2, 0, center), new Vector2(LineWidth, length));
            Add(new Vector3(0, 0, center + (side * length / 2)), new Vector2(width, LineWidth));
        }

        void Add(Vector3 position, Vector2 size) => AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size, Material = paint },
            Position = position + new Vector3(0, 0.008f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
}
