using Godot;

namespace ParkingPractice.App;

/// <summary>試作用の3Dのハンドル。</summary>
public partial class SteeringWheel : Node3D
{
    private readonly Node3D _rotor = new();

    /// <summary>ハンドルの角度(右が正)を画面に反映する。</summary>
    public double WheelDegrees
    {
        // 運転席から見て時計回りが右。手前がZ軸の正の向きなので符号を反転する。
        set => _rotor.RotationDegrees = new Vector3(0, 0, (float)-value);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        // 実車のように、上側を奥へ少し倒す。
        RotationDegrees = new Vector3(-20, 0, 0);
        AddChild(_rotor);

        var leather = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.6f };
        var metal = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.57f, 0.6f), Metallic = 0.7f, Roughness = 0.35f,
        };
        var mark = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.75f, 0.1f) };

        var rim = Add(new TorusMesh { InnerRadius = 0.165f, OuterRadius = 0.195f }, leather, Vector3.Zero);
        rim.RotationDegrees = new Vector3(90, 0, 0);
        var hub = Add(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 0.03f }, leather, Vector3.Zero);
        hub.RotationDegrees = new Vector3(90, 0, 0);
        Add(new BoxMesh { Size = new Vector3(0.13f, 0.03f, 0.012f) }, metal, new Vector3(-0.11f, 0, 0));
        Add(new BoxMesh { Size = new Vector3(0.13f, 0.03f, 0.012f) }, metal, new Vector3(0.11f, 0, 0));
        Add(new BoxMesh { Size = new Vector3(0.03f, 0.13f, 0.012f) }, metal, new Vector3(0, -0.11f, 0));

        // 中央の位置が分かるよう、上端に目印を付ける。
        Add(new BoxMesh { Size = new Vector3(0.014f, 0.036f, 0.036f) }, mark, new Vector3(0, 0.18f, 0));
    }

    private MeshInstance3D Add(PrimitiveMesh mesh, Material material, Vector3 position)
    {
        mesh.Material = material;
        var instance = new MeshInstance3D { Mesh = mesh, Position = position };
        _rotor.AddChild(instance);
        return instance;
    }
}
