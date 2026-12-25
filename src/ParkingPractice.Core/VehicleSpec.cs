using System.Text.Json;

namespace ParkingPractice.Core;

/// <summary>車の寸法(メートル)。</summary>
/// <param name="Name">車種の名前。</param>
/// <param name="Length">全長。</param>
/// <param name="Width">全幅。</param>
/// <param name="Height">全高。</param>
/// <param name="Wheelbase">前輪と後輪の軸の間隔。</param>
/// <param name="RearOverhang">後輪の軸から車体の後端まで。</param>
/// <param name="Track">左右のタイヤの間隔。</param>
/// <param name="MinTurningRadius">最小回転半径。外側の前輪が描く円の半径。</param>
public sealed record VehicleSpec(
    string Name,
    double Length,
    double Width,
    double Height,
    double Wheelbase,
    double RearOverhang,
    double Track,
    double MinTurningRadius)
{
    /// <summary>ハンドルをいっぱいまで切ったときの、左右の前輪の中央での切れ角(ラジアン)。</summary>
    public double MaxSteerAngle
    {
        get
        {
            var outerRear = Math.Sqrt((MinTurningRadius * MinTurningRadius) - (Wheelbase * Wheelbase));
            return Math.Atan(Wheelbase / (outerRear - (Track / 2)));
        }
    }

    /// <summary>普通車の寸法を、付属の設定ファイルから読み取る。</summary>
    public static VehicleSpec LoadStandard() => Load("standard.json");

    /// <summary>軽自動車の寸法を、付属の設定ファイルから読み取る。</summary>
    public static VehicleSpec LoadKei() => Load("kei.json");

    private static VehicleSpec Load(string name)
    {
        using var stream = typeof(VehicleSpec).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>設定ファイルを読み取る。値に矛盾があれば <see cref="FormatException"/> になる。</summary>
    public static VehicleSpec Parse(string json)
    {
        VehicleSpec? spec;
        try
        {
            spec = JsonSerializer.Deserialize<VehicleSpec>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new FormatException("車の設定ファイルを読み取れません", e);
        }

        return spec is not null && spec.IsValid
            ? spec
            : throw new FormatException("車の設定ファイルの寸法に矛盾があります");
    }

    private bool IsValid =>
        Height > 0
        && Wheelbase > 0
        && RearOverhang >= 0
        && Length >= Wheelbase + RearOverhang
        && Track > 0
        && Width >= Track
        && MinTurningRadius > Math.Sqrt((Wheelbase * Wheelbase) + (Track * Track / 4));
}
