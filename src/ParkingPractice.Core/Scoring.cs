namespace ParkingPractice.Core;

/// <summary>駐車の結果。</summary>
/// <param name="Lateral">枠の中心からの左右のずれ(メートル)。右が正。</param>
/// <param name="Longitudinal">枠の中心からの前後のずれ(メートル)。前が正。</param>
/// <param name="AngleDegrees">枠に対する車の傾き(度)。右が正。</param>
/// <param name="ExtraTurns">前進と後退を切り替えた回数。後ろ向きに入れる課題では、最初の後退より後だけを数える。</param>
/// <param name="Seconds">かかった時間(秒)。</param>
/// <param name="Contacts">接触した回数。</param>
public sealed record ParkingResult(
    double Lateral, double Longitudinal, double AngleDegrees, int ExtraTurns, double Seconds, int Contacts);

/// <summary>採点の1項目。</summary>
/// <param name="Name">項目名。</param>
/// <param name="Detail">測った値。</param>
/// <param name="Points">得点。</param>
/// <param name="MaxPoints">満点。</param>
public sealed record ScoreItem(string Name, string Detail, int Points, int MaxPoints);

/// <summary>100点満点の採点(要件 F-05)。</summary>
public static class Scoring
{
    /// <summary>項目ごとに採点する。満点の合計は100点。</summary>
    public static IReadOnlyList<ScoreItem> Evaluate(ParkingResult result) =>
    [
        Grade("左右のずれ", $"{Side(result.Lateral, 0.01, "右", "左")}{Math.Abs(result.Lateral) * 100:0} cm", 20,
            Math.Abs(result.Lateral), 0.1, 0.4),
        Grade("前後のずれ", $"{Side(result.Longitudinal, 0.01, "前", "後ろ")}{Math.Abs(result.Longitudinal) * 100:0} cm", 10,
            Math.Abs(result.Longitudinal), 0.2, 0.8),
        Grade("車の傾き", $"{Side(result.AngleDegrees, 0.1, "右", "左")}{Math.Abs(result.AngleDegrees):0.0} 度", 20,
            Math.Abs(result.AngleDegrees), 1, 8),
        Grade("切り返し", $"{result.ExtraTurns} 回", 15, result.ExtraTurns, 0, 6),
        Grade("時間", $"{result.Seconds:0} 秒", 10, result.Seconds, 60, 180),
        Grade("接触", $"{result.Contacts} 回", 25, result.Contacts, 0, 2),
    ];

    /// <summary>合計点。</summary>
    public static int Total(ParkingResult result) => Evaluate(result).Sum(item => item.Points);

    /// <summary>満点になる値から0点になる値まで、一定の割合で点を減らす。</summary>
    private static ScoreItem Grade(string name, string detail, int max, double value, double best, double worst)
    {
        var ratio = Math.Clamp((worst - value) / (worst - best), 0, 1);
        return new ScoreItem(name, detail, (int)Math.Round(max * ratio, MidpointRounding.AwayFromZero), max);
    }

    private static string Side(double value, double threshold, string positive, string negative) =>
        Math.Abs(value) < threshold ? string.Empty : value > 0 ? positive + "へ " : negative + "へ ";
}
