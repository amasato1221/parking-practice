using System.Text;
using ParkingPractice.Core;

namespace ParkingPractice.Tests;

/// <summary>接続の状態、合言葉、メッセージの解釈のテスト。</summary>
public class SessionTests
{
    private double _now = 1000;

    // 右の縁を上にして持ち、時計回りに tilt 度傾けた姿勢。gamma が-90度なら面内の角度は beta に等しい。
    private static ClientMessage.Input Held(double tilt, double time = 0) => new(time, tilt, -90, 0, 0, ViewDirection.Front);

    private static ClientMessage.Input Flat => new(0, 0, 0, 0, 0, ViewDirection.Front);

    private ControlSession NewSession() => new(() => _now) { FullLockTiltDegrees = 90 };

    private ControlSnapshot Hold(ControlSession session, double tilt, double milliseconds)
    {
        for (var end = _now + milliseconds; _now < end;)
        {
            _now += 16;
            session.Handle(Held(tilt));
        }

        return session.GetSnapshot();
    }

    [Fact]
    public void 最初の姿勢を中央とし右に傾けると右へ切れる()
    {
        var session = NewSession();
        Assert.Equal(ControlState.Waiting, session.GetSnapshot().State);
        var start = Hold(session, 5, 100);
        Assert.Equal(ControlState.Active, start.State);
        Assert.Equal(0, start.WheelDegrees);
        var right = Hold(session, 51, 2000);
        Assert.Equal(46, right.TiltDegrees, 3);
        Assert.Equal(270, right.WheelDegrees, 0);
        Assert.InRange(Hold(session, -60, 2000).WheelDegrees, -540, -300);
    }

    [Fact]
    public void 中央合わせでハンドルが戻る()
    {
        var session = NewSession();
        Hold(session, 0, 100);
        Assert.True(Hold(session, 40, 1000).WheelDegrees > 100);
        session.Handle(new ClientMessage.Center());
        Assert.Equal(0, session.GetSnapshot().WheelDegrees);
        Assert.Equal(0, Hold(session, 40, 100).WheelDegrees);
    }

    [Fact]
    public void 水平に置いたときはハンドルを動かさない()
    {
        var session = NewSession();
        Hold(session, 0, 100);
        var before = Hold(session, 40, 1000);
        session.Handle(Flat);
        var after = session.GetSnapshot();
        Assert.False(after.IsTiltReliable);
        Assert.Equal(before.WheelDegrees, after.WheelDegrees);
    }

    [Theory]
    [InlineData(499, ControlState.Active)]
    [InlineData(500, ControlState.Paused)]
    public void 途切れた時間で一時停止を判断する(double gap, ControlState expected)
    {
        var session = NewSession();
        Hold(session, 0, 100);
        _now += gap;
        Assert.Equal(expected, session.GetSnapshot().State);
    }

    // CanResume の複数条件網羅: (一時停止中, 操作が届いている) の全4通り。
    [Theory]
    [InlineData(true, true, ControlState.Active)]
    [InlineData(true, false, ControlState.Paused)]
    [InlineData(false, true, ControlState.Active)]
    [InlineData(false, false, ControlState.Waiting)]
    public void 再開できる条件(bool paused, bool fresh, ControlState expected)
    {
        var session = NewSession();
        if (paused || fresh)
        {
            Hold(session, 0, 50);
        }

        if (paused)
        {
            _now += 600;
            Assert.Equal(ControlState.Paused, session.GetSnapshot().State);
            if (fresh)
            {
                session.Handle(Held(0));
            }
        }

        Assert.Equal(paused && fresh, session.GetSnapshot().CanResume);
        session.Handle(new ClientMessage.Resume());
        Assert.Equal(expected, session.GetSnapshot().State);
    }

    [Fact]
    public void 途切れた後の最初の操作だけでは再開しない()
    {
        var session = NewSession();
        Hold(session, 0, 100);
        var wheel = Hold(session, 30, 1000).WheelDegrees;
        _now += 600; // 状態を問い合わせないまま、次の操作が届く
        session.Handle(Held(80));
        var paused = Hold(session, 80, 300);
        Assert.Equal(ControlState.Paused, paused.State);
        Assert.Equal(wheel, paused.WheelDegrees);
        session.Handle(new ClientMessage.Resume());
        Assert.True(Hold(session, 80, 1000).WheelDegrees > wheel);
    }

    [Fact]
    public void やり直すと最初の状態に戻る()
    {
        var session = NewSession();
        Hold(session, 0, 50);
        Hold(session, 40, 500);
        session.Reset();
        var snapshot = session.GetSnapshot();
        Assert.Equal(ControlState.Waiting, snapshot.State);
        Assert.Equal(0, snapshot.WheelDegrees);
        Assert.Equal(0, Hold(session, 40, 100).WheelDegrees);
    }

    [Fact]
    public void 感度を変えられる()
    {
        var session = NewSession();
        session.FullLockTiltDegrees = 45;
        Assert.Equal(45, session.FullLockTiltDegrees);
        Hold(session, 0, 50);
        Assert.Equal(540, Hold(session, 50, 2000).WheelDegrees, 0);
    }

    [Fact]
    public void 時刻合わせの後に通信の遅れを推定する()
    {
        var session = NewSession();
        session.Handle(Held(0, 5000));
        Assert.Null(session.GetSnapshot().NetworkLatency);
        var id = session.CreatePing();
        _now += 10;
        session.Handle(new ClientMessage.Pong(id + 99, 0)); // 覚えのない番号
        session.Handle(Held(0, 5000));
        Assert.Null(session.GetSnapshot().NetworkLatency);
        session.Handle(new ClientMessage.Pong(id, 5005)); // 端末の5005 = PCの1005
        _now += 20; // PCの1030
        session.Handle(Held(0, 5022)); // PCの1022に測った姿勢
        Assert.Equal(8, session.GetSnapshot().NetworkLatency);
        session.OnConnected();
        Assert.Null(session.GetSnapshot().NetworkLatency);
    }

    [Fact]
    public void 応答のない時刻合わせを溜め続けない()
    {
        var session = NewSession();
        var first = session.CreatePing();
        for (var i = 0; i < 16; i++)
        {
            session.CreatePing();
        }

        session.Handle(new ClientMessage.Pong(first, 0));
        session.Handle(Held(0));
        Assert.Null(session.GetSnapshot().NetworkLatency);
    }

    [Fact]
    public void ペダルと見る方向を伝え途切れたらブレーキをかける()
    {
        var session = NewSession();
        Assert.Equal(1, session.GetSnapshot().Brake);
        session.Handle(new ClientMessage.Input(0, 0, -90, 0.4, 0.2, ViewDirection.Left));
        var active = session.GetSnapshot();
        Assert.Equal((0.4, 0.2, ViewDirection.Left), (active.Throttle, active.Brake, active.View));
        Assert.Equal(new DriveInput(0, 0.4, 0.2), active.Drive);
        _now += 600;
        var paused = session.GetSnapshot();
        Assert.Equal((0, 1), (paused.Throttle, paused.Brake));
        session.Reset();
        Assert.Equal(ViewDirection.Front, session.GetSnapshot().View);
    }

    [Fact]
    public void 指で回した角度をそのままハンドルに伝える()
    {
        var session = NewSession();
        session.Handle(new ClientMessage.Wheel(0, -200, 0.4, 0.2, ViewDirection.Left));
        var active = session.GetSnapshot();
        Assert.Equal(new DriveInput(-200, 0.4, 0.2), active.Drive);
        Assert.Equal((ControlState.Active, true, ViewDirection.Left), (active.State, active.IsTiltReliable, active.View));

        // 途切れて一時停止した後は、再開するまで動かさない。
        _now += 600;
        session.Handle(new ClientMessage.Wheel(0, 100, 0, 1, ViewDirection.Front));
        Assert.Equal((ControlState.Paused, -200.0, true), (session.GetSnapshot().State, session.GetSnapshot().WheelDegrees, session.GetSnapshot().CanResume));
        session.Handle(new ClientMessage.Resume());
        session.Handle(new ClientMessage.Wheel(0, 100, 0, 1, ViewDirection.Front));
        Assert.Equal(100, session.GetSnapshot().WheelDegrees);

        // 傾きの操作に変えると、そのときの持ち方が中央になる。
        session.Handle(Held(40));
        Assert.Equal(0, session.GetSnapshot().WheelDegrees);
    }

    [Fact]
    public void シフトとやり直しは操作中だけ届いた順に受け付ける()
    {
        var session = NewSession();
        session.Handle(new ClientMessage.Shift(Gear.D)); // 接続を待っている間
        session.Handle(Held(0));
        session.Handle(new ClientMessage.Shift(Gear.R));
        session.Handle(new ClientMessage.Restart());
        Assert.Equal([new ClientMessage.Shift(Gear.R), new ClientMessage.Restart()], session.TakeCommands());
        Assert.Empty(session.TakeCommands());
        _now += 600;
        session.Handle(new ClientMessage.Shift(Gear.R)); // 一時停止中
        session.Handle(new ClientMessage.Restart());
        Assert.Empty(session.TakeCommands());
    }

    [Fact]
    public void 車の状態を端末へ渡せる()
    {
        var session = NewSession();
        session.Feedback = new VehicleFeedback(Gear.R, -3, Notice.Contact);
        Assert.Equal(new VehicleFeedback(Gear.R, -3, Notice.Contact), session.Feedback);
    }

    [Fact]
    public void 合言葉は一度だけ使え鍵で再接続できる()
    {
        var pairing = new PairingManager();
        var token = pairing.PairingToken;
        Assert.Null(pairing.Authenticate(null));
        Assert.Null(pairing.Authenticate(""));
        Assert.Null(pairing.Authenticate("wrong")); // 未使用・不一致
        var key = pairing.Authenticate(token); // 未使用・一致
        Assert.NotNull(key);
        Assert.Null(pairing.Authenticate(token)); // 使用済み・一致
        Assert.Null(pairing.Authenticate("wrong")); // 使用済み・不一致
        Assert.Equal(key, pairing.Authenticate(key)); // 鍵で再接続
        pairing.Renew();
        Assert.NotEqual(token, pairing.PairingToken);
        Assert.Null(pairing.Authenticate(key));
        Assert.Null(pairing.Authenticate(token));
        Assert.NotNull(pairing.Authenticate(pairing.PairingToken));
    }

    [Theory]
    [InlineData("""{"type":"input","time":1.5,"beta":10,"gamma":-20,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":180,"gamma":90,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":-180,"gamma":-90,"throttle":0,"brake":1,"view":"Front"}""")]
    public void 姿勢を読み取る(string json) => Assert.IsType<ClientMessage.Input>(Parse(json));

    [Theory]
    [InlineData(-540)]
    [InlineData(540)]
    public void 指で回した角度を読み取る(double degrees) => Assert.Equal(
        new ClientMessage.Wheel(1.5, degrees, 0.5, 1, ViewDirection.Top),
        Parse($$"""{"type":"wheel","time":1.5,"degrees":{{degrees}},"throttle":0.5,"brake":1,"view":"Top"}"""));

    [Fact]
    public void そのほかのメッセージを読み取る()
    {
        Assert.IsType<ClientMessage.Center>(Parse("""{"type":"center"}"""));
        Assert.IsType<ClientMessage.Restart>(Parse("""{"type":"restart"}"""));
        Assert.Equal(new ClientMessage.Shift(Gear.R), Parse("""{"type":"shift","gear":"R"}"""));
        Assert.IsType<ClientMessage.Resume>(Parse("""{"type":"resume"}"""));
        Assert.Equal(new ClientMessage.Pong(3, 4.5), Parse("""{"type":"pong","id":3,"time":4.5}"""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("1")]
    [InlineData("{}")]
    [InlineData("""{"type":1}""")]
    [InlineData("""{"type":"other"}""")]
    // 姿勢: 3つの値のどれか1つが欠けた場合
    [InlineData("""{"type":"input","beta":1,"gamma":1,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"gamma":1,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":1,"throttle":0,"brake":1,"view":"Front"}""")]
    // 数値の条件: 型が違う、有限でない
    [InlineData("""{"type":"input","time":"1","beta":1,"gamma":1,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1e999,"beta":1,"gamma":1,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":null,"gamma":null,"throttle":0,"brake":1,"view":"Front"}""")]
    // 範囲の複数条件網羅: betaだけ、gammaだけ、両方が範囲外
    [InlineData("""{"type":"input","time":1,"beta":181,"gamma":0,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":91,"throttle":0,"brake":1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":181,"gamma":91,"throttle":0,"brake":1,"view":"Front"}""")]
    // ペダルの複数条件網羅: アクセルだけ、ブレーキだけ、両方が範囲外。下限側も確かめる
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":1.1,"brake":0,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":0,"brake":1.1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":1.1,"brake":1.1,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":-0.1,"brake":0,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"brake":0,"view":"Front"}""")]
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":0,"view":"Front"}""")]
    // 指で回した角度: ない、範囲外、押し続けている操作が欠けている
    [InlineData("""{"type":"wheel","time":1,"throttle":0,"brake":0,"view":"Front"}""")]
    [InlineData("""{"type":"wheel","time":1,"degrees":541,"throttle":0,"brake":0,"view":"Front"}""")]
    [InlineData("""{"type":"wheel","degrees":1,"throttle":0,"brake":0,"view":"Front"}""")]
    // 見る方向とシフト: ない、文字でない、決められた名前でない
    [InlineData("""{"type":"input","time":1,"beta":0,"gamma":0,"throttle":0,"brake":0}""")]
    [InlineData("""{"type":"shift"}""")]
    [InlineData("""{"type":"shift","gear":1}""")]
    [InlineData("""{"type":"shift","gear":"1"}""")]
    [InlineData("""{"type":"shift","gear":"X"}""")]
    // 時刻合わせ: 4つの条件のどれか1つだけが不正
    [InlineData("""{"type":"pong","id":1}""")]
    [InlineData("""{"type":"pong","time":1}""")]
    [InlineData("""{"type":"pong","id":"1","time":1}""")]
    [InlineData("""{"type":"pong","id":1.5,"time":1}""")]
    public void 不正なメッセージを捨てる(string json) => Assert.Null(Parse(json));

    private static ClientMessage? Parse(string json) => ClientMessage.Parse(Encoding.UTF8.GetBytes(json));
}
