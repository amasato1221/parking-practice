using Godot;

namespace ParkingPractice.App;

/// <summary>接触と終了を知らせる音。音の素材を持たず、計算で作る。</summary>
public partial class Sounds : Node
{
    private const int Rate = 44100;

    // 低く鈍い音と、上がる2音。
    private readonly AudioStreamPlayer _contact = new()
    {
        Stream = Create(0.45, t => Math.Exp(-9 * t) * (Math.Sin(2 * Math.PI * 70 * t) + (0.5 * Math.Sin(2 * Math.PI * 173 * t)))),
    };

    private readonly AudioStreamPlayer _completed = new()
    {
        Stream = Create(0.8, t => t < 0.2
            ? Math.Exp(-5 * t) * Math.Sin(2 * Math.PI * 660 * t)
            : Math.Exp(-5 * (t - 0.2)) * Math.Sin(2 * Math.PI * 880 * t)),
        VolumeDb = -8,
    };

    /// <inheritdoc/>
    public override void _Ready()
    {
        AddChild(_contact);
        AddChild(_completed);
    }

    /// <summary>接触の音を鳴らす。</summary>
    public void PlayContact() => _contact.Play();

    /// <summary>終了の音を鳴らす。</summary>
    public void PlayCompleted() => _completed.Play();

    private static AudioStreamWav Create(double seconds, Func<double, double> wave)
    {
        var data = new byte[(int)(seconds * Rate) * 2];
        for (var i = 0; i < data.Length / 2; i++)
        {
            var value = (short)(Math.Clamp(wave((double)i / Rate) * 0.6, -1, 1) * short.MaxValue);
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), value);
        }

        return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate };
    }
}
