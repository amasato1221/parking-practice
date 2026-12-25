using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using ParkingPractice.Core;

namespace ParkingPractice.Connection;

/// <summary>
/// 端末へ操作画面を配り、操作を受け取る小さなサーバー。
/// ゲームエンジンの中でも追加の部品なしで動くよう、.NET の標準機能だけで作る。
/// </summary>
public sealed class ConnectionServer : IAsyncDisposable
{
    private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private const int MaxMessageBytes = 1024;
    private const int MaxConnections = 32;
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StateInterval = TimeSpan.FromMilliseconds(100);

    private readonly ControlSession _session;
    private readonly PairingManager _pairing;
    private readonly X509Certificate2 _root;
    private readonly X509Certificate2 _server;
    private readonly TcpListener _secureListener;
    private readonly TcpListener _setupListener;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(MaxConnections);
    private readonly Lock _lock = new();
    private CancellationTokenSource? _current;
    private Task _loops = Task.CompletedTask;

    /// <summary>サーバーを準備する。ポートに0を渡すと空いているものを使う。</summary>
    public ConnectionServer(
        ControlSession session,
        PairingManager pairing,
        CertificateStore certificates,
        IReadOnlyCollection<IPAddress> addresses,
        int securePort,
        int setupPort)
    {
        _session = session;
        _pairing = pairing;
        _root = certificates.GetRoot();
        _server = certificates.GetServer(addresses);
        _secureListener = new TcpListener(IPAddress.Any, securePort);
        _setupListener = new TcpListener(IPAddress.Any, setupPort);
    }

    /// <summary>操作画面(HTTPS)のポート。</summary>
    public int SecurePort => ((IPEndPoint)_secureListener.LocalEndpoint).Port;

    /// <summary>証明書を渡す準備画面(HTTP)のポート。</summary>
    public int SetupPort => ((IPEndPoint)_setupListener.LocalEndpoint).Port;

    /// <summary>接続用のQRコードに入れるアドレス。</summary>
    public string GetConnectUrl(IPAddress address) => $"https://{address}:{SecurePort}/?t={_pairing.PairingToken}";

    /// <summary>証明書の準備用のQRコードに入れるアドレス。</summary>
    public string GetSetupUrl(IPAddress address) => $"http://{address}:{SetupPort}/";

    /// <summary>待ち受けを始める。ポートが使用中なら <see cref="SocketException"/> になる。</summary>
    public void Start()
    {
        _secureListener.Start();
        _setupListener.Start();
        _loops = Task.WhenAll(
            AcceptAsync(_secureListener, HandleSecureAsync),
            AcceptAsync(_setupListener, HandleSetupAsync));
    }

    /// <summary>合言葉を作り直し、つながっている端末を切り離す。</summary>
    public void RenewPairing()
    {
        lock (_lock)
        {
            _pairing.Renew();
            _current?.Cancel();
            _session.Reset();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _secureListener.Stop();
        _setupListener.Stop();
        await _loops;
        _root.Dispose();
        _server.Dispose();
    }

    private async Task AcceptAsync(TcpListener listener, Func<NetworkStream, Task> handler)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await _slots.WaitAsync(_stop.Token);
                var client = await listener.AcceptTcpClientAsync(_stop.Token);
                _ = HandleAsync(client, handler);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                _slots.Release();
            }
        }
    }

    private async Task HandleAsync(TcpClient client, Func<NetworkStream, Task> handler)
    {
        try
        {
            using (client)
            {
                // 小さな操作データをまとめ送りすると遅れるため、すぐに送る。
                client.NoDelay = true;
                await handler(client.GetStream());
            }
        }
        catch (Exception e) when (e is IOException or AuthenticationException or OperationCanceledException
            or WebSocketException or SocketException)
        {
            // 端末側の都合による切断は日常的に起きる。操作の途絶は ControlSession が検知する。
        }
        finally
        {
            _slots.Release();
        }
    }

    private async Task HandleSetupAsync(NetworkStream stream)
    {
        using var timeout = CreateTimeout();
        var request = await HttpRequest.ReadAsync(stream, timeout.Token);
        await (request switch
        {
            null => WriteAsync(stream, "400 Bad Request", "text/plain", [], timeout.Token),
            { Method: "GET", Path: "/" } => WriteAssetAsync(stream, "setup.html", timeout.Token),
            { Method: "GET", Path: "/parking-practice.cer" } => WriteAsync(
                stream, "200 OK", "application/x-x509-ca-cert", _root.RawData, timeout.Token),
            _ => WriteAsync(stream, "404 Not Found", "text/plain", [], timeout.Token),
        });
    }

    private async Task HandleSecureAsync(NetworkStream network)
    {
        await using var stream = new SslStream(network);
        HttpRequest? request;
        using (var timeout = CreateTimeout())
        {
            await stream.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions { ServerCertificate = _server }, timeout.Token);
            request = await HttpRequest.ReadAsync(stream, timeout.Token);
            if (request is not { Method: "GET", Path: "/ws" })
            {
                await (request switch
                {
                    null => WriteAsync(stream, "400 Bad Request", "text/plain", [], timeout.Token),
                    { Method: "GET", Path: "/" } => WriteAssetAsync(stream, "index.html", timeout.Token),
                    { Method: "GET", Path: "/app.js" or "/client-core.js" or "/app.css" } =>
                        WriteAssetAsync(stream, request.Path[1..], timeout.Token),
                    _ => WriteAsync(stream, "404 Not Found", "text/plain", [], timeout.Token),
                });
                return;
            }

            if (!request.IsWebSocketUpgrade || !request.IsSameOrigin)
            {
                await WriteAsync(stream, "400 Bad Request", "text/plain", [], timeout.Token);
                return;
            }
        }

        await HandleWebSocketAsync(stream, request);
    }

    private async Task HandleWebSocketAsync(SslStream stream, HttpRequest request)
    {
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        string? key;
        lock (_lock)
        {
            key = _pairing.Authenticate(request.Query.GetValueOrDefault("t"));
            if (key is not null)
            {
                // 同じ端末がつなぎ直したときは、古い接続を閉じて新しい方だけを使う。
                _current?.Cancel();
                _current = connection;
                _session.OnConnected();
            }
        }

        try
        {
            using var socket = await AcceptWebSocketAsync(stream, request, connection.Token);
            if (key is null)
            {
                // ブラウザは切り替え前の失敗の理由を画面側へ伝えないため、つないでから理由付きで閉じる。
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "pairing", connection.Token);
                return;
            }

            await SendAsync(socket, new { type = "welcome", key }, connection.Token);
            var sending = SendStateAsync(socket, connection.Token);
            try
            {
                await ReceiveAsync(socket, connection.Token);
            }
            finally
            {
                await connection.CancelAsync();
                await sending;
            }
        }
        finally
        {
            lock (_lock)
            {
                if (_current == connection)
                {
                    _current = null;
                }
            }
        }
    }

    private static async Task<WebSocket> AcceptWebSocketAsync(
        SslStream stream, HttpRequest request, CancellationToken cancellation)
    {
        var accept = Convert.ToBase64String(
            SHA1.HashData(Encoding.ASCII.GetBytes(request.Headers["Sec-WebSocket-Key"] + WebSocketGuid)));
        await stream.WriteAsync(
            Encoding.ASCII.GetBytes(
                "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                + $"Sec-WebSocket-Accept: {accept}\r\n\r\n"),
            cancellation);
        return WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
    }

    private async Task ReceiveAsync(WebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[MaxMessageBytes];
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);

            // 正規の操作は必ず1回で収まる。収まらないものは不正として切断する。
            if (result.MessageType != WebSocketMessageType.Text || !result.EndOfMessage)
            {
                return;
            }

            if (ClientMessage.Parse(buffer.AsSpan(0, result.Count)) is { } message)
            {
                lock (_lock)
                {
                    // 切り離した端末の操作が、作り直した後の状態に混ざらないようにする。
                    cancellation.ThrowIfCancellationRequested();
                    _session.Handle(message);
                }
            }
        }
    }

    private async Task SendStateAsync(WebSocket socket, CancellationToken cancellation)
    {
        try
        {
            using var timer = new PeriodicTimer(StateInterval);
            while (true)
            {
                var snapshot = _session.GetSnapshot();
                var feedback = _session.Feedback;
                await SendAsync(socket, new { type = "ping", id = _session.CreatePing() }, cancellation);
                await SendAsync(
                    socket,
                    new
                    {
                        type = "state",
                        state = snapshot.State.ToString().ToLowerInvariant(),
                        wheel = Math.Round(snapshot.WheelDegrees),
                        reliable = snapshot.IsTiltReliable,
                        canResume = snapshot.CanResume,
                        gear = feedback.Gear.ToString(),
                        speed = Math.Round(Math.Abs(feedback.SpeedKmh)),
                        notice = feedback.Notice.ToString(),
                        score = feedback.Score,
                    },
                    cancellation);
                await timer.WaitForNextTickAsync(cancellation);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException)
        {
            // 受信側が接続の終了を処理する。
        }
    }

    private CancellationTokenSource CreateTimeout()
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        source.CancelAfter(HandshakeTimeout);
        return source;
    }

    private static ValueTask SendAsync(WebSocket socket, object message, CancellationToken cancellation) =>
        socket.SendAsync(
            JsonSerializer.SerializeToUtf8Bytes(message).AsMemory(),
            WebSocketMessageType.Text,
            true,
            cancellation);

    private static async Task WriteAssetAsync(Stream stream, string name, CancellationToken cancellation)
    {
        await using var resource = typeof(ConnectionServer).Assembly.GetManifestResourceStream(name)!;
        using var memory = new MemoryStream();
        await resource.CopyToAsync(memory, cancellation);
        var type = Path.GetExtension(name) switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            _ => "text/css; charset=utf-8",
        };
        await WriteAsync(stream, "200 OK", type, memory.ToArray(), cancellation);
    }

    private static async Task WriteAsync(
        Stream stream, string status, string type, byte[] body, CancellationToken cancellation)
    {
        var header = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n"
            + "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n"
            + "Content-Security-Policy: default-src 'self'; style-src 'self' 'unsafe-inline'; "
            + "frame-ancestors 'none'\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(header), .. body], cancellation);
        await stream.FlushAsync(cancellation);
    }
}
