namespace ParkingPractice.Core;

/// <summary>押されているキー。</summary>
public readonly record struct DriveKeys(bool Left, bool Right, bool Throttle, bool Brake, bool Center);

/// <summary>キーボードの操作を、ハンドルとペダルに変える(要件 F-18)。</summary>
public sealed class KeyboardDriver
{
    private const double WheelSpeed = 360;
    private const double PedalSpeed = 2.5;
    private const double ThrottleDepth = 0.5;

    private DriveInput _input;

    /// <summary>中央に戻す。</summary>
    public void Reset() => _input = default;

    /// <summary>キーの状態から操作を求める。ハンドルは、離してもその角度を保つ。</summary>
    public DriveInput Update(DriveKeys keys, double seconds)
    {
        var turn = (keys.Right ? 1 : 0) - (keys.Left ? 1 : 0);
        var wheel = keys.Center
            ? Approach(_input.WheelDegrees, 0, 2 * WheelSpeed * seconds)
            : _input.WheelDegrees + (turn * WheelSpeed * seconds);
        return _input = new DriveInput(
            Math.Clamp(wheel, -SteeringConverter.MaxWheelDegrees, SteeringConverter.MaxWheelDegrees),
            Approach(_input.Throttle, keys.Throttle ? ThrottleDepth : 0, PedalSpeed * seconds),
            Approach(_input.Brake, keys.Brake ? 1 : 0, PedalSpeed * seconds));
    }

    private static double Approach(double value, double target, double step) =>
        value + Math.Clamp(target - value, -step, step);
}
