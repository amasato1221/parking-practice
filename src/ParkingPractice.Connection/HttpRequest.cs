using System.Text;

namespace ParkingPractice.Connection;

/// <summary>操作画面の配信に必要な分だけを読み取ったHTTPの要求。</summary>
public sealed record HttpRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string> Query,
    IReadOnlyDictionary<string, string> Headers)
{
    /// <summary>要求の先頭部分の上限。これを超えたら不正な要求とみなす。</summary>
    public const int MaxHeaderBytes = 8192;

    /// <summary>WebSocketへの切り替えを求めているか。</summary>
    public bool IsWebSocketUpgrade =>
        Headers.TryGetValue("Upgrade", out var upgrade)
        && upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase)
        && Headers.ContainsKey("Sec-WebSocket-Key");

    /// <summary>この画面自身から開かれた接続か。ほかのサイトからの接続を断るために使う。</summary>
    public bool IsSameOrigin =>
        Headers.TryGetValue("Origin", out var origin)
        && Headers.TryGetValue("Host", out var host)
        && origin.Equals($"https://{host}", StringComparison.OrdinalIgnoreCase);

    /// <summary>空行までを読み取る。途中で切れたり、長すぎたり、形式が違えば null を返す。</summary>
    public static async Task<HttpRequest?> ReadAsync(Stream stream, CancellationToken cancellation)
    {
        var buffer = new byte[MaxHeaderBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), cancellation);
            if (read == 0)
            {
                return null;
            }

            length += read;
            var end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
            {
                return Parse(Encoding.ASCII.GetString(buffer, 0, end));
            }
        }

        return null;
    }

    /// <summary>要求の先頭部分の文字列を解釈する。</summary>
    public static HttpRequest? Parse(string text)
    {
        var lines = text.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[1].StartsWith('/') || !first[2].StartsWith("HTTP/1."))
        {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                return null;
            }

            headers[line[..colon]] = line[(colon + 1)..].Trim();
        }

        var target = first[1].Split('?', 2);
        var query = new Dictionary<string, string>();
        if (target.Length == 2)
        {
            foreach (var pair in target[1].Split('&'))
            {
                var parts = pair.Split('=', 2);
                query[parts[0]] = parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "";
            }
        }

        return new HttpRequest(first[0], target[0], query, headers);
    }
}
