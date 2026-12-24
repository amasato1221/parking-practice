using QRCoder;

namespace ParkingPractice.Connection;

/// <summary>QRコードの画像を作る。</summary>
public static class QrCode
{
    /// <summary>文字列をQRコードにし、PNG形式で返す。</summary>
    public static byte[] CreatePng(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(8);
    }
}
