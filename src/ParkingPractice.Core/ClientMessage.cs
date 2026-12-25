using System.Text.Json;

namespace ParkingPractice.Core;

/// <summary>運転席から見る方向。</summary>
public enum ViewDirection
{
    /// <summary>前。</summary>
    Front,

    /// <summary>左。</summary>
    Left,

    /// <summary>右。</summary>
    Right,

    /// <summary>後ろ。</summary>
    Back,

    /// <summary>真上から。</summary>
    Top,
}

/// <summary>端末から届くメッセージ。</summary>
public abstract record ClientMessage
{
    /// <summary>端末の姿勢と、押し続けている操作。</summary>
    public sealed record Input(
        double DeviceTime, double Beta, double Gamma, double Throttle, double Brake, ViewDirection View)
        : ClientMessage;

    /// <summary>指で回したハンドルの角度(右が正)と、押し続けている操作。</summary>
    public sealed record Wheel(
        double DeviceTime, double Degrees, double Throttle, double Brake, ViewDirection View)
        : ClientMessage;

    /// <summary>シフトの切り替えの要求。</summary>
    public sealed record Shift(Gear Gear) : ClientMessage;

    /// <summary>やり直しの要求。</summary>
    public sealed record Restart : ClientMessage;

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
                    "wheel" => ParseWheel(root),
                    "center" => new Center(),
                    "resume" => new Resume(),
                    "restart" => new Restart(),
                    "shift" => Name<Gear>(root, "gear") is { } gear ? new Shift(gear) : null,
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

    private static Input? ParseInput(JsonElement root) =>
        Number(root, "beta") is { } beta
        && Number(root, "gamma") is { } gamma
        && Math.Abs(beta) <= 180
        && Math.Abs(gamma) <= 90
        && ParseHeld(root) is var (time, throttle, brake, view)
            ? new Input(time, beta, gamma, throttle, brake, view)
            : null;

    private static Wheel? ParseWheel(JsonElement root) =>
        Number(root, "degrees") is { } degrees
        && Math.Abs(degrees) <= SteeringConverter.MaxWheelDegrees
        && ParseHeld(root) is var (time, throttle, brake, view)
            ? new Wheel(time, degrees, throttle, brake, view)
            : null;

    /// <summary>時刻と、押し続けている操作を読み取る。</summary>
    private static (double Time, double Throttle, double Brake, ViewDirection View)? ParseHeld(JsonElement root)
    {
        if (Number(root, "time") is not { } time
            || Number(root, "throttle") is not { } throttle
            || Number(root, "brake") is not { } brake
            || Name<ViewDirection>(root, "view") is not { } view)
        {
            return null;
        }

        return IsDepth(throttle) && IsDepth(brake) ? (time, throttle, brake, view) : null;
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

    private static bool IsDepth(double value) => value is >= 0 and <= 1;

    // 名前と完全に一致するものだけを認める。数字による指定は受け付けない。
    private static T? Name<T>(JsonElement root, string name)
        where T : struct, Enum
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = element.GetString();
        foreach (var value in Enum.GetValues<T>())
        {
            if (value.ToString() == text)
            {
                return value;
            }
        }

        return null;
    }

    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var element)
        && element.ValueKind == JsonValueKind.Number
        && double.IsFinite(element.GetDouble())
            ? element.GetDouble()
            : null;
}
