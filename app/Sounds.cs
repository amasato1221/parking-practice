using Godot;

namespace ParkingPractice.App;

/// <summary>エンジン音と、接触、手順、終了を知らせる音。音の素材を持たず、計算で作る。</summary>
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

    // 手順が変わったことを知らせる、短く柔らかい音。
    private readonly AudioStreamPlayer _guide = new()
    {
        Stream = Create(0.25, t => Math.Min(1, t * 200) * Math.Exp(-14 * t) * Math.Sin(2 * Math.PI * 1046 * t)),
        VolumeDb = -14,
    };

    // 1秒でちょうど元に戻る周波数だけを重ね、つなぎ目なく繰り返す。
    private readonly AudioStreamPlayer _engine = new()
    {
        Stream = Create(1, t => (0.5 * Wave(44, t)) + (0.35 * Wave(88, t)) + (0.2 * Wave(132, t))
            + (0.12 * Wave(22, t)) + (0.08 * Wave(220, t))),
        VolumeDb = -22,
    };

    /// <inheritdoc/>
    public override void _Ready()
    {
        var loop = (AudioStreamWav)_engine.Stream;
        loop.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        loop.LoopEnd = Rate;
        AddChild(_engine);
        AddChild(_guide);
        _engine.Play();
        AddChild(_contact);
        AddChild(_completed);
    }

    /// <summary>接触の音を鳴らす。</summary>
    public void PlayContact() => _contact.Play();

    /// <summary>終了の音を鳴らす。</summary>
    public void PlayCompleted() => _completed.Play();

    /// <summary>手順が変わったことを知らせる音を鳴らす。</summary>
    public void PlayGuide() => _guide.Play();

    /// <summary>エンジン音を、アクセルの深さと速さに合わせる。</summary>
    /// <param name="throttle">アクセルの深さ。</param>
    /// <param name="speed">速さ(メートル毎秒)。</param>
    /// <param name="seconds">経過した時間。</param>
    public void UpdateEngine(double throttle, double speed, double seconds)
    {
        var target = 1 + (0.7 * throttle) + (0.12 * Math.Abs(speed));
        _engine.PitchScale = (float)Mathf.Lerp(_engine.PitchScale, target, 1 - Math.Exp(-4 * seconds));
    }

    /// <summary>エンジン音を止めるか、再び鳴らす。</summary>
    public void PauseEngine(bool paused) => _engine.StreamPaused = paused;

    /// <summary>全体の音量を変える。</summary>
    public static void SetVolume(double percent, bool isMuted)
    {
        AudioServer.SetBusVolumeDb(0, (float)Mathf.LinearToDb(percent / 100));
        AudioServer.SetBusMute(0, isMuted || percent == 0);
    }

    private static double Wave(int frequency, double seconds) => Math.Sin(2 * Math.PI * frequency * seconds);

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
