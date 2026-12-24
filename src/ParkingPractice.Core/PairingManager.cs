using System.Security.Cryptography;
using System.Text;

namespace ParkingPractice.Core;

/// <summary>
/// 接続できる端末を1台に限る。
/// QRコードの合言葉は一度だけ使え、同じ端末の再接続には接続時に渡した鍵を使う。
/// </summary>
public sealed class PairingManager
{
    private readonly Lock _lock = new();
    private string _pairingToken = NewSecret();
    private bool _tokenUsed;
    private string? _sessionKey;

    /// <summary>QRコードに含める合言葉。</summary>
    public string PairingToken
    {
        get
        {
            lock (_lock)
            {
                return _pairingToken;
            }
        }
    }

    /// <summary>合言葉を作り直し、これまでの端末を無効にする。</summary>
    public void Renew()
    {
        lock (_lock)
        {
            _pairingToken = NewSecret();
            _tokenUsed = false;
            _sessionKey = null;
        }
    }

    /// <summary>合言葉または再接続の鍵を確かめ、認めたときは再接続の鍵を返す。</summary>
    public string? Authenticate(string? secret)
    {
        lock (_lock)
        {
            if (string.IsNullOrEmpty(secret))
            {
                return null;
            }

            if (_sessionKey is not null && Matches(secret, _sessionKey))
            {
                return _sessionKey;
            }

            if (_tokenUsed || !Matches(secret, _pairingToken))
            {
                return null;
            }

            _tokenUsed = true;
            return _sessionKey = NewSecret();
        }
    }

    private static string NewSecret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    // 照合にかかる時間から合言葉を推測されないよう、一定時間で比べる。
    private static bool Matches(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
