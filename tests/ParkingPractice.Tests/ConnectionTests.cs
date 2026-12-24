using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ParkingPractice.Connection;

namespace ParkingPractice.Tests;

/// <summary>アドレスの選択、証明書、HTTPの解釈のテスト。</summary>
public sealed class ConnectionTests : IDisposable
{
    private static readonly IPAddress Home = IPAddress.Parse("192.168.1.10");
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [Theory]
    [InlineData("10.0.0.1", true)]
    [InlineData("172.15.0.1", false)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("192.169.0.1", false)]
    [InlineData("8.168.0.1", false)]
    [InlineData("fe80::1", false)]
    public void 家庭内のアドレスを見分ける(string address, bool expected) =>
        Assert.Equal(expected, AddressSelector.IsPrivate(IPAddress.Parse(address)));

    // 3条件の複数条件網羅: 全8通り。
    [Theory]
    [CombinatorialBooleans]
    public void 使えるアドレスの条件(bool up, bool loopback, bool isPrivate)
    {
        var address = isPrivate ? Home : IPAddress.Parse("8.8.8.8");
        var result = AddressSelector.Select([new AddressCandidate(address, up, loopback, true)]);
        Assert.Equal(up && !loopback && isPrivate, result.Count == 1);
    }

    [Fact]
    public void ゲートウェイのある接続を優先し重複を除く()
    {
        var virtualNetwork = IPAddress.Parse("172.20.0.1");
        var result = AddressSelector.Select(
        [
            new(virtualNetwork, true, false, false), new(Home, true, false, true), new(Home, true, false, true),
        ]);
        Assert.Equal([Home, virtualNetwork], result);
        Assert.All(AddressSelector.GetLocalAddresses(), a => Assert.True(AddressSelector.IsPrivate(a)));
    }

    [Fact]
    public void 同じ条件なら保存した証明書を使い続ける()
    {
        using var root = Store().GetRoot();
        using var server = Store().GetServer([Home]);
        using var rootAgain = Store().GetRoot();
        using var serverAgain = Store().GetServer([Home]);
        Assert.Equal(root.Thumbprint, rootAgain.Thumbprint);
        Assert.Equal(server.Thumbprint, serverAgain.Thumbprint);
        Assert.True(server.HasPrivateKey);
        Assert.Equal(X509ChainStatusFlags.NoError, Verify(root, server));
    }

    // 再利用の3条件(期限に余裕がある、今の親が署名した、アドレスを含む)の全8通り。
    [Theory]
    [CombinatorialBooleans]
    public void PCの証明書を再利用する条件(bool valid, bool sameRoot, bool covers)
    {
        using var server = Store().GetServer([Home]);
        if (!sameRoot)
        {
            File.Delete(Path.Combine(_directory, "root.pfx"));
        }

        if (!valid)
        {
            _now = _now.AddDays(360);
        }

        using var next = Store().GetServer([covers ? Home : IPAddress.Parse("10.0.0.5")]);
        Assert.Equal(valid && sameRoot && covers, server.Thumbprint == next.Thumbprint);
    }

    [Fact]
    public void 期限が近い親の証明書と壊れたファイルは作り直す()
    {
        using var first = Store().GetRoot();
        _now = _now.AddDays(727);
        using var second = Store().GetRoot();
        Assert.NotEqual(first.Thumbprint, second.Thumbprint);
        File.WriteAllText(Path.Combine(_directory, "root.pfx"), "broken");
        using var third = Store().GetRoot();
        Assert.NotEqual(second.Thumbprint, third.Thumbprint);
    }

    [Fact]
    public void PCの証明書は親の期限を超えない()
    {
        using var root = Store().GetRoot();
        _now = _now.AddDays(600);
        using var server = Store().GetServer([Home]);
        Assert.Equal(root.NotAfter, server.NotAfter);
    }

    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData("8.8.8.8", false)]
    public void 親の証明書は家庭内のアドレスにしか使えない(string address, bool allowed)
    {
        using var root = Store().GetRoot();
        using var server = Store().GetServer([IPAddress.Parse(address)]);
        Assert.Equal(allowed, Verify(root, server) == X509ChainStatusFlags.NoError);
    }

    [Fact]
    public void 秘密鍵のファイルは本人だけが読める()
    {
        Store().GetRoot().Dispose();
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(_directory, "root.pfx")));
        }
    }

    [Fact]
    public void 要求を読み取る()
    {
        var request = HttpRequest.Parse("GET /ws?t=a%20b&x HTTP/1.1\r\nHost: pc\r\nEmpty:");
        Assert.NotNull(request);
        Assert.Equal(("GET", "/ws", "a b", ""), (request.Method, request.Path, request.Query["t"], request.Query["x"]));
        Assert.Equal("pc", request.Headers["host"]);
        Assert.Empty(HttpRequest.Parse("GET / HTTP/1.1")!.Query);
    }

    [Theory]
    [InlineData("GET /")]
    [InlineData("GET x HTTP/1.1")]
    [InlineData("GET / HTTP/2")]
    [InlineData("GET x HTTP/2")]
    [InlineData("GET / HTTP/1.1\r\nno-colon")]
    [InlineData("GET / HTTP/1.1\r\n: empty-name")]
    public void 不正な要求を断る(string text) => Assert.Null(HttpRequest.Parse(text));

    // (Upgradeあり, 値がwebsocket, 鍵あり) の組み合わせ。Upgradeがなければ値は存在しない。
    [Theory]
    [InlineData(null, true, false)]
    [InlineData(null, false, false)]
    [InlineData("h2c", true, false)]
    [InlineData("h2c", false, false)]
    [InlineData("WebSocket", true, true)]
    [InlineData("WebSocket", false, false)]
    public void WebSocketへの切り替えを見分ける(string? upgrade, bool hasKey, bool expected)
    {
        var text = "GET /ws HTTP/1.1"
            + (upgrade is null ? "" : $"\r\nUpgrade: {upgrade}")
            + (hasKey ? "\r\nSec-WebSocket-Key: x" : "");
        Assert.Equal(expected, HttpRequest.Parse(text)!.IsWebSocketUpgrade);
    }

    // (Originあり, Hostあり, 一致) の組み合わせ。どちらかがなければ一致は判定されない。
    [Theory]
    [InlineData(null, null, false)]
    [InlineData(null, "pc:1", false)]
    [InlineData("https://pc:1", null, false)]
    [InlineData("https://pc:1", "pc:1", true)]
    [InlineData("https://evil", "pc:1", false)]
    [InlineData("http://pc:1", "pc:1", false)]
    public void ほかのサイトからの接続を見分ける(string? origin, string? host, bool expected)
    {
        var text = "GET /ws HTTP/1.1"
            + (origin is null ? "" : $"\r\nOrigin: {origin}")
            + (host is null ? "" : $"\r\nHost: {host}");
        Assert.Equal(expected, HttpRequest.Parse(text)!.IsSameOrigin);
    }

    [Fact]
    public async Task 途中で切れた要求と長すぎる要求を断る()
    {
        Assert.Null(await Read("GET / HTTP/1.1\r\n"));
        Assert.Null(await Read("GET /" + new string('a', HttpRequest.MaxHeaderBytes)));
        Assert.NotNull(await Read("GET / HTTP/1.1\r\n\r\n"));

        static Task<HttpRequest?> Read(string text) =>
            HttpRequest.ReadAsync(new MemoryStream(Encoding.ASCII.GetBytes(text)), default);
    }

    [Fact]
    public void QRコードをPNGで作る() =>
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], QrCode.CreatePng("https://192.168.1.10:47443/")[..4]);

    private CertificateStore Store() => new(_directory, () => _now);

    private X509ChainStatusFlags Verify(X509Certificate2 root, X509Certificate2 server)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = _now.UtcDateTime;
        chain.Build(server);
        return chain.ChainStatus.Aggregate(X509ChainStatusFlags.NoError, (all, s) => all | s.Status);
    }
}
