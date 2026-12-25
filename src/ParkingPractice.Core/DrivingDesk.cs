namespace ParkingPractice.Core;

/// <summary>端末とキーボードのどちらで運転するかを選び、操作を車に伝える。</summary>
public sealed class DrivingDesk(ControlSession session, Practice practice)
{
    private readonly KeyboardDriver _keyboard = new();
    private readonly Queue<ClientMessage> _keyCommands = new();
    private ViewDirection _keyView;

    /// <summary>キーボードで運転するか。端末の接続を待っている間だけ使える。</summary>
    public bool UsesKeyboard { get; private set; } = true;

    /// <summary>見る方向。</summary>
    public ViewDirection View { get; private set; }

    /// <summary>今の操作。</summary>
    public DriveInput Input { get; private set; }

    /// <summary>キーボードでのシフトの切り替え。</summary>
    public void PressGear(Gear gear) => _keyCommands.Enqueue(new ClientMessage.Shift(gear));

    /// <summary>キーボードでのやり直し。</summary>
    public void PressRestart() => _keyCommands.Enqueue(new ClientMessage.Restart());

    /// <summary>キーボードでの見回し。</summary>
    public void PressView(ViewDirection view) => _keyView = view;

    /// <summary>1画面分の時間を進める。</summary>
    public void Update(DriveKeys keys, double seconds)
    {
        var snapshot = session.GetSnapshot();
        var commands = session.TakeCommands();
        UsesKeyboard = snapshot.State == ControlState.Waiting;
        if (UsesKeyboard)
        {
            Input = _keyboard.Update(keys, seconds);
            View = _keyView;
            commands = [.. _keyCommands];
        }
        else
        {
            // 次にキーボードへ戻ったとき、前の操作が残らないようにする。
            _keyboard.Reset();
            _keyView = ViewDirection.Front;
            Input = snapshot.Drive;
            View = snapshot.View;

            // やり直しだけは、端末で運転していてもPCから行える(要件 F-08)。
            commands = [.. commands, .. _keyCommands.OfType<ClientMessage.Restart>()];
        }

        _keyCommands.Clear();
        foreach (var command in commands)
        {
            if (command is ClientMessage.Shift shift)
            {
                practice.Shift(shift.Gear, Input.Brake);
            }
            else
            {
                practice.Restart();
                _keyboard.Reset();
            }
        }

        practice.Advance(Input, seconds);
        session.Feedback = new VehicleFeedback(
            practice.Vehicle.Gear, practice.Vehicle.Speed * 3.6, practice.Notice, practice.Score);
    }
}
