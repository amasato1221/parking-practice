using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>
/// 鏡。鏡に映った目の位置に置いたカメラから、鏡の枠を通して見える景色を描く。
/// そのため、映る範囲と左右の反転が実物と同じになる。
/// </summary>
public partial class Mirror : Node3D
{
    private const int PixelsPerMeter = 3600;
    private const float Border = 0.014f;

    private readonly SubViewport _viewport;
    private readonly Camera3D _camera;
    private readonly Transform3D _cameraInCar;
    private readonly Vector2 _size;
    private bool _isActive;
    private int _interval = 1;
    private int _frame;

    /// <summary>鏡を作る。位置はすべて車の座標で表す。</summary>
    /// <param name="eye">運転者の目。</param>
    /// <param name="center">鏡の中心。</param>
    /// <param name="size">鏡の幅と高さ。</param>
    /// <param name="toward">鏡の中心に映したい方向。</param>
    /// <param name="radius">鏡の面の曲がりの半径(メートル)。小さいほど凸面が強く、広い範囲が小さく映る。</param>
    public Mirror(Vector3 eye, Vector3 center, Vector2 size, Vector3 toward, float radius)
    {
        _size = size;

        // 目と映したい方向のちょうど中間へ、鏡を向ける。
        var normal = ((eye - center).Normalized() + toward.Normalized()).Normalized();
        Transform = new Transform3D(Basis.LookingAt(-normal, Vector3.Up), center);

        // 鏡に映った目。凸面鏡では、曲がりが強いほど像が鏡に近づく。
        var widening = 1 + (2 * eye.DistanceTo(center) / radius);
        var image = eye - (normal * (2 * (eye - center).Dot(normal)));
        var origin = center + ((image - center) / widening);
        var basis = Basis.LookingAt(normal, Vector3.Up);
        _cameraInCar = new Transform3D(basis, origin);

        var offset = basis.Inverse() * (center - origin);
        var distance = -offset.Z;
        _camera = new Camera3D();
        _camera.SetFrustum(size.Y, new Vector2(offset.X, offset.Y), distance, 200);

        _viewport = new SubViewport
        {
            Size = new Vector2I((int)(size.X * PixelsPerMeter), (int)(size.Y * PixelsPerMeter)),
            Msaa3D = Viewport.Msaa.Msaa4X,
        };
        _viewport.AddChild(_camera);
        AddChild(_viewport);

        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = _viewport.GetTexture(),
                // 後ろ向きのカメラの絵を、左右を反転して貼る。
                Uv1Scale = new Vector3(-1, 1, 1),
                Uv1Offset = new Vector3(1, 0, 0),
            },
        });
        this.AddBox(
            Shapes.Paint("#1c1d20"),
            new Vector3(0, 0, -0.021f),
            new Vector3(size.X + (2 * Border), size.Y + (2 * Border), 0.04f));
    }

    /// <summary>景色を描くか。見えないときは止めて負荷を下げる。</summary>
    public bool IsActive
    {
        set
        {
            _isActive = value;
            SetUpdateMode();
        }
    }

    /// <summary>景色の細かさと、更新の回数。</summary>
    public MirrorQuality Quality
    {
        set
        {
            var scale = value switch
            {
                MirrorQuality.High => 1,
                MirrorQuality.Medium => 0.6f,
                _ => 0.4f,
            };
            _interval = value == MirrorQuality.Low ? 2 : 1;
            var pixels = _size * PixelsPerMeter * scale;
            _viewport.Size = new Vector2I((int)pixels.X, (int)pixels.Y);
            SetUpdateMode();
        }
    }

    /// <summary>車の動きに合わせる。</summary>
    public void Follow(Node3D car)
    {
        _camera.GlobalTransform = car.GlobalTransform * _cameraInCar;
        if (_isActive && _interval > 1 && ++_frame % _interval == 0)
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
    }

    // 間引いて更新するときは、Follow で1回ずつ描かせる。
    private void SetUpdateMode() => _viewport.RenderTargetUpdateMode = _isActive && _interval == 1
        ? SubViewport.UpdateMode.Always
        : SubViewport.UpdateMode.Disabled;
}
