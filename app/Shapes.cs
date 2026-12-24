using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>3Dの部品を組み立てるための補助。</summary>
internal static class Shapes
{
    /// <summary>単色の材質を作る。</summary>
    public static StandardMaterial3D Paint(string color, float roughness = 0.8f, float metallic = 0) => new()
    {
        AlbedoColor = new Color(color), Roughness = roughness, Metallic = metallic,
    };

    /// <summary>直方体を加える。</summary>
    public static MeshInstance3D AddBox(this Node3D parent, Material material, Vector3 center, Vector3 size)
    {
        var box = new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = material }, Position = center };
        parent.AddChild(box);
        return box;
    }

    /// <summary>2点を結ぶ柱を加える。</summary>
    public static void AddBar(this Node3D parent, Material material, Vector3 from, Vector3 to, float width, float depth)
    {
        var bar = parent.AddBox(material, (from + to) / 2, new Vector3(width, depth, from.DistanceTo(to)));
        bar.Basis = Basis.LookingAt(to - from, Vector3.Right);
    }

    /// <summary>横から見た輪郭を、車幅の方向に伸ばした立体を加える。輪郭は(前方向, 高さ)で表す。</summary>
    public static void AddProfile(this Node3D parent, Material material, float width, params Vector2[] outline) =>
        parent.AddChild(new CsgPolygon3D
        {
            Polygon = outline,
            Depth = width,
            Material = material,
            // 輪郭の右を車の前(Z軸の負の向き)に合わせる。
            RotationDegrees = new Vector3(0, 90, 0),
            Position = new Vector3(width / 2, 0, 0),
        });

    /// <summary>地面の位置を3D空間の位置に変える。北がZ軸の負の向きになる。</summary>
    public static Vector3 ToWorld(this Core.Point point, float height = 0) =>
        new((float)point.X, height, (float)-point.Y);

    /// <summary>位置と向きを3D空間に反映する。</summary>
    public static void Place(this Node3D node, Core.Point point, double heading)
    {
        node.Position = point.ToWorld();
        node.Rotation = new Vector3(0, (float)-heading, 0);
    }
}
