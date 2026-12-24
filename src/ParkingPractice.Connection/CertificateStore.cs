using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ParkingPractice.Connection;

/// <summary>
/// HTTPSに必要な証明書を作り、保存する。
/// 端末に入れてもらう「親の証明書」と、それで署名した「PCの証明書」の2つを使う。
/// </summary>
/// <param name="directory">保存先のフォルダー。</param>
/// <param name="now">現在時刻を返す関数。</param>
public sealed class CertificateStore(string directory, Func<DateTimeOffset> now)
{
    private const string RootFile = "root.pfx";
    private const string ServerFile = "server.pfx";
    private static readonly TimeSpan RenewBefore = TimeSpan.FromDays(7);

    // 家庭内で使うIPv4の範囲(アドレスとマスク)。
    private static readonly byte[][] PrivateRanges =
    [
        [10, 0, 0, 0, 255, 0, 0, 0],
        [172, 16, 0, 0, 255, 240, 0, 0],
        [192, 168, 0, 0, 255, 255, 0, 0],
    ];

    /// <summary>親の証明書を返す。なければ作る。期限が近いときも作り直す。</summary>
    public X509Certificate2 GetRoot()
    {
        if (Load(RootFile) is { } saved)
        {
            if (!ExpiresSoon(saved))
            {
                return saved;
            }

            saved.Dispose();
        }

        return Save(RootFile, CreateRoot());
    }

    /// <summary>指定したアドレスで使えるPCの証明書を返す。使えるものがなければ作る。</summary>
    public X509Certificate2 GetServer(IReadOnlyCollection<IPAddress> addresses)
    {
        using var root = GetRoot();
        if (Load(ServerFile) is { } saved)
        {
            if (!ExpiresSoon(saved) && IsIssuedBy(saved, root) && Covers(saved, addresses))
            {
                return saved;
            }

            saved.Dispose();
        }

        return Save(ServerFile, CreateServer(root, addresses));
    }

    private bool ExpiresSoon(X509Certificate2 certificate) =>
        certificate.NotAfter.ToUniversalTime() - now().UtcDateTime < RenewBefore;

    private static bool IsIssuedBy(X509Certificate2 certificate, X509Certificate2 root)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid;
        return chain.Build(certificate);
    }

    private static bool Covers(X509Certificate2 certificate, IReadOnlyCollection<IPAddress> addresses)
    {
        var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().Single();
        return addresses.All(names.EnumerateIPAddresses().Contains);
    }

    private X509Certificate2 CreateRoot()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
        var request = new CertificateRequest(
            $"CN=Parking Practice Local CA {id}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(CreateNameConstraints());
        return request.CreateSelfSigned(now().AddDays(-1), now().AddYears(2));
    }

    private X509Certificate2 CreateServer(X509Certificate2 root, IEnumerable<IPAddress> addresses)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Parking Practice PC", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        foreach (var address in addresses)
        {
            names.AddIpAddress(address);
        }

        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(
            X509AuthorityKeyIdentifierExtension.CreateFromCertificate(root, true, false));

        var end = now().AddDays(365);
        if (end > root.NotAfter)
        {
            end = root.NotAfter;
        }

        using var certificate = request.Create(
            root, now().AddDays(-1), end, RandomNumberGenerator.GetBytes(16));
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>
    /// 万一この証明書の鍵が漏れても、一般のWebサイトのなりすましに使えないよう、
    /// 署名できる相手を家庭内のIPv4アドレスだけに制限する。
    /// </summary>
    private static X509Extension CreateNameConstraints()
    {
        var ip = new Asn1Tag(TagClass.ContextSpecific, 7);
        var dns = new Asn1Tag(TagClass.ContextSpecific, 2);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
        {
            foreach (var range in PrivateRanges)
            {
                using (writer.PushSequence())
                {
                    writer.WriteOctetString(range, ip);
                }
            }

            // 実在しない名前だけを許可することで、すべてのドメイン名を締め出す。
            using (writer.PushSequence())
            {
                writer.WriteCharacterString(UniversalTagNumber.IA5String, "parking-practice.invalid", dns);
            }
        }

        return new X509Extension("2.5.29.30", writer.Encode(), true);
    }

    private X509Certificate2? Load(string name)
    {
        var path = Path.Combine(directory, name);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.Exportable);
        }
        catch (CryptographicException)
        {
            // 壊れたファイルは使わず、作り直す。
            return null;
        }
    }

    private X509Certificate2 Save(string name, X509Certificate2 certificate)
    {
        using (certificate)
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, name);
            var bytes = certificate.Export(X509ContentType.Pfx);
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(path, options))
            {
                stream.Write(bytes);
            }

            // Windowsの通信機能は、メモリー上だけの鍵を使えないため、読み直したものを返す。
            return X509CertificateLoader.LoadPkcs12(bytes, null, X509KeyStorageFlags.Exportable);
        }
    }
}
