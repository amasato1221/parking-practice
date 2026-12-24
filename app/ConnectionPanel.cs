using Godot;
using ParkingPractice.Connection;

namespace ParkingPractice.App;

/// <summary>QRコードと、接続に関する操作をまとめた画面の部品。</summary>
public partial class ConnectionPanel : VBoxContainer
{
    private readonly TextureRect _setupQr = NewQr();
    private readonly TextureRect _connectQr = NewQr();
    private readonly Label _address = new() { AutowrapMode = TextServer.AutowrapMode.Arbitrary };
    private readonly Button _nextAddress = new() { Text = "別のアドレスを使う", FocusMode = FocusModeEnum.None };
    private readonly Button _renew = new() { Text = "QRコードを作り直す", FocusMode = FocusModeEnum.None };

    /// <summary>別のアドレスを求められた。</summary>
    public event Action? NextAddressRequested;

    /// <summary>QRコードの作り直しを求められた。</summary>
    public event Action? RenewRequested;

    /// <inheritdoc/>
    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(260, 0);
        AddThemeConstantOverride("separation", 8);
        AddChild(new Label { Text = "1. 初回だけ: 証明書の準備" });
        AddChild(_setupQr);
        AddChild(new Label { Text = "2. 接続" });
        AddChild(_connectQr);
        AddChild(_address);
        AddChild(_nextAddress);
        AddChild(_renew);
        _nextAddress.Pressed += () => NextAddressRequested?.Invoke();
        _renew.Pressed += () => RenewRequested?.Invoke();
    }

    /// <summary>表示するアドレスを切り替える。</summary>
    public void ShowUrls(string setupUrl, string connectUrl, string address, bool hasOtherAddress)
    {
        _setupQr.Texture = ToTexture(setupUrl);
        _connectQr.Texture = ToTexture(connectUrl);
        _address.Text = $"PCのアドレス: {address}";
        _nextAddress.Visible = hasOtherAddress;
    }

    private static TextureRect NewQr() => new()
    {
        CustomMinimumSize = new Vector2(170, 170),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspect,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
    };

    private static ImageTexture ToTexture(string text)
    {
        var image = new Image();
        image.LoadPngFromBuffer(QrCode.CreatePng(text));
        return ImageTexture.CreateFromImage(image);
    }
}
