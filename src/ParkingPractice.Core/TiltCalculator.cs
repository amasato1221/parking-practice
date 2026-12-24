namespace ParkingPractice.Core;

/// <summary>端末の姿勢から、画面の面内で「上」がどちらを向くかを求めた結果。</summary>
/// <param name="AngleDegrees">画面右方向を0度とした反時計回りの角度。</param>
/// <param name="IsReliable">端末が十分に立っていて、角度を信頼できるか。</param>
public readonly record struct TiltReading(double AngleDegrees, bool IsReliable);

/// <summary>ブラウザの DeviceOrientation の値から、ハンドルとしての傾きを求める。</summary>
public static class TiltCalculator
{
    /// <summary>
    /// 面内成分の下限。端末を水平に置くと重力が画面の面内に現れず角度が定まらないため、
    /// 水平から約15度以上立っているときだけ信頼する。
    /// </summary>
    public const double MinimumInPlaneMagnitude = 0.26;

    /// <summary>beta(前後)と gamma(左右)から面内の「上」の角度を計算する。</summary>
    /// <remarks>
    /// W3C の定義 R = Rz(alpha)Rx(beta)Ry(gamma) の3行目が、端末座標で見た鉛直上向きになる。
    /// 三角関数を通すので、beta や gamma の値が不連続に切り替わる姿勢でも結果は連続する。
    /// </remarks>
    public static TiltReading Calculate(double betaDegrees, double gammaDegrees)
    {
        var beta = double.DegreesToRadians(betaDegrees);
        var gamma = double.DegreesToRadians(gammaDegrees);
        var x = -Math.Cos(beta) * Math.Sin(gamma);
        var y = Math.Sin(beta);
        var angle = double.RadiansToDegrees(Math.Atan2(y, x));
        return new TiltReading(angle, Math.Sqrt((x * x) + (y * y)) >= MinimumInPlaneMagnitude);
    }
}
