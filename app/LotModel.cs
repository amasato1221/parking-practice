using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>駐車場の見た目。</summary>
public partial class LotModel(ParkingLot lot, VehicleSpec spec) : Node3D
{
    private const float LineWidth = 0.12f;
    private const float WallHeight = 1.3f;
    private const float CurbHeight = 0.15f;
    private static readonly string[] Colors = ["#d9dbdd", "#5b6168", "#8c2f2b", "#e8e4da", "#3c4b3f"];

    /// <inheritdoc/>
    public override void _Ready()
    {
        AddGround();
        AddLight();

        var line = Shapes.Paint("#f1f1ec");
        foreach (var slot in lot.Slots)
        {
            AddOutline(line, slot);
        }

        // 目標の枠だけ色を付ける。
        var target = Shapes.Paint("#2f6fed");
        target.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        target.AlbedoColor = target.AlbedoColor with { A = 0.45f };
        AddFlat(target, lot.Slot with { Width = lot.Slot.Width - LineWidth }, 0.004f);

        var wall = Shapes.Paint("#b9b6ae");
        var index = 0;
        foreach (var obstacle in lot.Obstacles)
        {
            if (obstacle.Kind != ObstacleKind.Car)
            {
                var height = obstacle.Kind == ObstacleKind.Wall ? WallHeight : CurbHeight;
                var size = new Vector3((float)obstacle.Box.Width, height, (float)obstacle.Box.Length);
                var box = this.AddBox(wall, obstacle.Box.Center.ToWorld(height / 2), size);

                // 遠くの壁の影は、ミラーの中で境目が粗く見えるため落とさない。
                box.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                continue;
            }

            var car = new CarModel(spec, Colors[index++ % Colors.Length]);
            var rearAxle = obstacle.Box.Center
                - (obstacle.Box.Forward * ((spec.Length / 2) - spec.RearOverhang));
            car.Place(rearAxle, obstacle.Box.Heading);
            AddChild(car);
        }
    }

    private void AddGround()
    {
        // 粗い舗装の模様を付け、動いていることが分かるようにする。
        var noise = new NoiseTexture2D
        {
            Seamless = true,
            Noise = new FastNoiseLite { Frequency = 0.05f, Seed = 1 },
            ColorRamp = new Gradient { Colors = [new Color("#4a4c50"), new Color("#66686c")], Offsets = [0.2f, 0.8f] },
            GenerateMipmaps = true,
        };
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(200, 200) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = noise,
                Uv1Scale = new Vector3(60, 60, 60),
                Roughness = 1,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            },
        });
    }

    private void AddLight()
    {
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-55, -35, 0),
            LightEnergy = 1.1f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 40,
        });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color("#5d8fc4"),
                        SkyHorizonColor = new Color("#c9d8e4"),
                        GroundHorizonColor = new Color("#a9b0b3"),
                        GroundBottomColor = new Color("#6e7376"),
                    },
                },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.9f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
    }

    private void AddOutline(Material material, Box slot)
    {
        foreach (var side in (int[])[-1, 1])
        {
            AddFlat(material, slot with { Center = slot.Center + (slot.Right * (side * slot.Width / 2)), Width = LineWidth }, 0.006f);
        }

        // 直角の枠は、通路側を空ける。
        foreach (var end in (int[])(lot.Task == ParkingTask.Parallel ? [-1, 1] : [-1]))
        {
            AddFlat(material, slot with { Center = slot.Center + (slot.Forward * (end * slot.Length / 2)), Length = LineWidth }, 0.006f);
        }
    }

    private void AddFlat(Material material, Box area, float height)
    {
        var flat = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2((float)area.Width, (float)area.Length), Material = material },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        flat.Place(area.Center, area.Heading);
        flat.Position += new Vector3(0, height, 0);
        AddChild(flat);
    }
}
