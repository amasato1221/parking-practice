using System.Text.Json;

namespace ParkingPractice.Core;

/// <summary>端末から届くメッセージ。</summary>
public abstract record ClientMessage
{
    /// <summary>端末の姿勢。</summary>
    public sealed record Input(double DeviceTime, double Beta, double Gamma) : ClientMessage;

    /// <summary>中央合わせの要求。</summary>
    public sealed record Center : ClientMessage;

    /// <summary>一時停止からの再開の要求。</summary>
    public sealed record Resume : ClientMessage;

    /// <summary>時刻合わせの応答。</summary>
    public sealed record Pong(long Id, double DeviceTime) : ClientMessage;

    /// <summary>JSONを読み取る。形式や値の範囲が正しくなければ null を返す。</summary>
    public static ClientMessage? Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type))
            {
                return null;
            }

            return type.ValueKind == JsonValueKind.String
                ? type.GetString() switch
                {
                    "input" => ParseInput(root),
                    "center" => new Center(),
                    "resume" => new Resume(),
                    "pong" => ParsePong(root),
                    _ => null,
                }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Input? ParseInput(JsonElement root)
    {
        if (Number(root, "time") is not { } time
            || Number(root, "beta") is not { } beta
            || Number(root, "gamma") is not { } gamma)
        {
            return null;
        }

        return Math.Abs(beta) <= 180 && Math.Abs(gamma) <= 90 ? new Input(time, beta, gamma) : null;
    }

    private static Pong? ParsePong(JsonElement root)
    {
        if (Number(root, "time") is not { } time
            || !root.TryGetProperty("id", out var id)
            || id.ValueKind != JsonValueKind.Number
            || !id.TryGetInt64(out var value))
        {
            return null;
        }

        return new Pong(value, time);
    }

    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var element)
        && element.ValueKind == JsonValueKind.Number
        && double.IsFinite(element.GetDouble())
            ? element.GetDouble()
            : null;
}
