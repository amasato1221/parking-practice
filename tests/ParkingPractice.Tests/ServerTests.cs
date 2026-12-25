using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using ParkingPractice.Connection;
using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>実際に通信して確かめる、サーバーの結合テスト。</summary>
public sealed class ServerTests : IAsyncLifetime
{
    private static readonly IPAddress Address = IPAddress.Loopback;

    // 証明書は家庭内のアドレス専用のため、テストでは通信先と別のアドレスで作り、指紋で照合する。
    private static readonly IPAddress CertificateAddress = IPAddress.Parse("192.168.1.10");
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(20));
    private readonly PairingManager _pairing = new();
    private readonly ControlSession _session = new(() => Environment.TickCount64);
    private ConnectionServer _server = null!;
    private X509Certificate2 _certificate = null!;

    public Task InitializeAsync()
    {
        var store = new CertificateStore(_directory, () => DateTimeOffset.UtcNow);
        _server = new ConnectionServer(_session, _pairing, store, [CertificateAddress], 0, 0);
        _server.Start();
        _certificate = store.GetServer([CertificateAddress]);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _certificate.Dispose();
        _timeout.Dispose();
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void QRコードに入れるアドレス()
    {
        Assert.Equal($"https://127.0.0.1:{_server.SecurePort}/?t={_pairing.PairingToken}", _server.GetConnectUrl(Address));
        Assert.Equal($"http://127.0.0.1:{_server.SetupPort}/", _server.GetSetupUrl(Address));
    }

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/client-core.js", "text/javascript")]
    [InlineData("/app.css", "text/css")]
    public async Task 操作画面を配る(string path, string type)
    {
        using var client = NewClient();
        using var response = await client.GetAsync($"https://127.0.0.1:{_server.SecurePort}{path}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
    }

    // (GETか, 決まった道筋か) の組み合わせ。
    [Theory]
    [InlineData("GET", "/unknown")]
    [InlineData("POST", "/")]
    [InlineData("POST", "/app.js")]
    [InlineData("POST", "/ws")]
    [InlineData("POST", "/unknown")]
    public async Task ないものは配らない(string method, string path)
    {
        using var client = NewClient();
        foreach (var root in new[] { $"https://127.0.0.1:{_server.SecurePort}", $"http://127.0.0.1:{_server.SetupPort}" })
        {
            using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), root + path));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task 準備画面と証明書を配り秘密鍵は含めない()
    {
        using var client = NewClient();
        var root = _server.GetSetupUrl(Address);
        Assert.Contains("証明書", await client.GetStringAsync(root));
        var bytes = await client.GetByteArrayAsync(root + "parking-practice.cer");
        using var certificate = X509CertificateLoader.LoadCertificate(bytes);
        Assert.False(certificate.HasPrivateKey);
        Assert.Equal(X509ContentType.Cert, X509Certificate2.GetCertContentType(bytes));
        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, root + "parking-practice.cer"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task 不正な要求には400を返し動き続ける()
    {
        using (var tcp = new TcpClient())
        {
            await tcp.ConnectAsync(Address, _server.SetupPort);
            Assert.StartsWith("HTTP/1.1 400", await Exchange(tcp.GetStream(), "bad\r\n\r\n"));
        }

        Assert.StartsWith("HTTP/1.1 400", await SecureExchange("bad\r\n\r\n"));
        using (var plain = new TcpClient())
        {
            // 暗号化の通信口に、暗号化せずに話しかける。
            await plain.ConnectAsync(Address, _server.SecurePort);
            await plain.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        }

        using var client = NewClient();
        Assert.Contains("駐車練習", await client.GetStringAsync($"https://127.0.0.1:{_server.SecurePort}/"));
    }

    // (切り替えの要求か, 同じ画面からか) の全4通り。
    [Theory]
    [CombinatorialBooleans]
    public async Task WebSocketを受け付ける条件(bool upgrade, bool sameOrigin)
    {
        var host = $"127.0.0.1:{_server.SecurePort}";
        var text = $"GET /ws HTTP/1.1\r\nHost: {host}\r\nOrigin: https://{(sameOrigin ? host : "evil.example")}\r\n"
            + (upgrade ? "Upgrade: websocket\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n" : "") + "\r\n";
        var response = await SecureExchange(text);
        Assert.StartsWith(upgrade && sameOrigin ? "HTTP/1.1 101" : "HTTP/1.1 400", response);
    }

    [Fact]
    public async Task 傾きを送るとハンドルが動き状態が返る()
    {
        using var socket = await ConnectAsync(_pairing.PairingToken);
        Assert.NotNull((await WaitAsync(socket, "welcome")).GetProperty("key").GetString());
        var ping = await WaitAsync(socket, "ping");
        await SendAsync(socket, $$"""{"type":"pong","id":{{ping.GetProperty("id").GetInt64()}},"time":1}""");
        await SendAsync(socket, "これは読めない");
        await SendAsync(socket, """{"type":"input","time":1,"beta":0,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}""");
        for (var i = 0; i < 40; i++)
        {
            await SendAsync(socket, """{"type":"input","time":2,"beta":60,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}""");
            await Task.Delay(10);
        }

        Assert.True(_session.GetSnapshot().WheelDegrees > 200);
        Assert.NotNull(_session.GetSnapshot().NetworkLatency);
        JsonElement state;
        do
        {
            state = await WaitAsync(socket, "state");
        }
        while (state.GetProperty("wheel").GetDouble() <= 200);
        Assert.Equal("active", state.GetProperty("state").GetString());

        _session.Feedback = new VehicleFeedback(Gear.R, -3.4, Notice.Contact, 72);
        do
        {
            state = await WaitAsync(socket, "state");
        }
        while (state.GetProperty("gear").GetString() != "R");
        Assert.Equal(3, state.GetProperty("speed").GetDouble());
        Assert.Equal("Contact", state.GetProperty("notice").GetString());
        Assert.Equal(72, state.GetProperty("score").GetInt32());
    }

    [Fact]
    public async Task 違う合言葉と使用済みの合言葉を断る()
    {
        var token = _pairing.PairingToken;
        using var first = await ConnectAsync(token);
        await WaitAsync(first, "welcome");
        foreach (var secret in new[] { "wrong", token })
        {
            using var other = await ConnectAsync(secret);
            await ExpectCloseAsync(other);
            Assert.Equal(WebSocketCloseStatus.PolicyViolation, other.CloseStatus);
        }

        await SendAsync(first, """{"type":"input","time":1,"beta":0,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}"""); // 最初の端末は使い続けられる
        await WaitAsync(first, "state");
    }

    [Fact]
    public async Task 鍵でつなぎ直すと古い接続を閉じる()
    {
        using var first = await ConnectAsync(_pairing.PairingToken);
        var key = (await WaitAsync(first, "welcome")).GetProperty("key").GetString()!;
        using var second = await ConnectAsync(key);
        await WaitAsync(second, "welcome");
        await ExpectCloseAsync(first);
        await WaitAsync(second, "state");
    }

    [Fact]
    public async Task QRコードを作り直すと端末を切り離す()
    {
        _server.RenewPairing(); // 誰もつながっていないとき
        using var socket = await ConnectAsync(_pairing.PairingToken);
        await WaitAsync(socket, "welcome");
        await SendAsync(socket, """{"type":"input","time":1,"beta":0,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}""");
        await WaitUntilAsync(() => _session.GetSnapshot().State == ControlState.Active);
        _server.RenewPairing();
        await ExpectCloseAsync(socket);
        Assert.Equal(ControlState.Waiting, _session.GetSnapshot().State);
    }

    // (文字か, 1回で収まるか) の組み合わせ。両方を満たす場合は、ほかのテストで確かめている。
    [Theory]
    [InlineData(WebSocketMessageType.Binary, 4)]
    [InlineData(WebSocketMessageType.Text, 2000)]
    [InlineData(WebSocketMessageType.Binary, 2000)]
    public async Task 不正な形の操作が届いたら切断する(WebSocketMessageType type, int length)
    {
        using var socket = await ConnectAsync(_pairing.PairingToken);
        await WaitAsync(socket, "welcome");
        await socket.SendAsync(new byte[length], type, true, _timeout.Token);
        await ExpectCloseAsync(socket);
    }

    [Fact]
    public async Task 端末が急に切れると一時停止し鍵で戻れる()
    {
        string key;
        using (var socket = await ConnectAsync(_pairing.PairingToken))
        {
            key = (await WaitAsync(socket, "welcome")).GetProperty("key").GetString()!;
            await SendAsync(socket, """{"type":"input","time":1,"beta":0,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}""");
            await WaitUntilAsync(() => _session.GetSnapshot().State == ControlState.Active);
            socket.Abort();
        }

        await WaitUntilAsync(() => _session.GetSnapshot().State == ControlState.Paused);
        using var again = await ConnectAsync(key);
        await WaitAsync(again, "welcome");
        await SendAsync(again, """{"type":"input","time":1,"beta":0,"gamma":-90,"throttle":0,"brake":0,"view":"Front"}""");
        await SendAsync(again, """{"type":"resume"}""");
        await WaitUntilAsync(() => _session.GetSnapshot().State == ControlState.Active);
    }

    [Fact]
    public async Task 使用中のポートでは始められない()
    {
        var store = new CertificateStore(_directory, () => DateTimeOffset.UtcNow);
        await using var other = new ConnectionServer(_session, _pairing, store, [CertificateAddress], _server.SecurePort, 0);
        Assert.Throws<SocketException>(other.Start);
    }

    private HttpClient NewClient() => new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = (_, c, _, _) => c!.Thumbprint == _certificate.Thumbprint,
    });

    private async Task<ClientWebSocket> ConnectAsync(string secret)
    {
        var socket = new ClientWebSocket();
        socket.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        socket.Options.SetRequestHeader("Origin", $"https://127.0.0.1:{_server.SecurePort}");
        await socket.ConnectAsync(new Uri($"wss://127.0.0.1:{_server.SecurePort}/ws?t={secret}"), _timeout.Token);
        return socket;
    }

    private Task SendAsync(ClientWebSocket socket, string json) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, _timeout.Token);

    private async Task<JsonElement> WaitAsync(ClientWebSocket socket, string type)
    {
        var buffer = new byte[4096];
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, _timeout.Token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            var message = JsonDocument.Parse(buffer.AsMemory(0, result.Count)).RootElement.Clone();
            if (message.GetProperty("type").GetString() == type)
            {
                return message;
            }
        }
    }

    private async Task ExpectCloseAsync(ClientWebSocket socket)
    {
        var buffer = new byte[4096];
        try
        {
            while ((await socket.ReceiveAsync(buffer, _timeout.Token)).MessageType != WebSocketMessageType.Close)
            {
            }
        }
        catch (WebSocketException)
        {
            // 理由を告げずに閉じられた場合。
        }
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(10, _timeout.Token);
        }
    }

    private async Task<string> SecureExchange(string text)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(Address, _server.SecurePort);
        await using var stream = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
        await stream.AuthenticateAsClientAsync("127.0.0.1");
        return await Exchange(stream, text);
    }

    private async Task<string> Exchange(Stream stream, string text)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), _timeout.Token);
        var buffer = new byte[256];
        return Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer, _timeout.Token));
    }
}
