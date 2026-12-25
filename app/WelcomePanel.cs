using Godot;

namespace ParkingPractice.App;

/// <summary>初回に出す、使い方の注意と、通信の許可の手順。</summary>
public partial class WelcomePanel : DarkPanel
{
    /// <summary>画面を作る。</summary>
    public WelcomePanel(Action close)
    {
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var rows = new VBoxContainer { CustomMinimumSize = new Vector2(720, 0) };
        rows.AddThemeConstantOverride("separation", 10);
        AddHeading("はじめにお読みください");
        AddText("このソフトは、駐車の手順とハンドルを切る時機を練習するためのものです。実車の運転の技能を保証するものではありません。"
            + "実車では、必ず周囲を自分の目で確かめてください。");
        AddText("画面で酔ったと感じたら、すぐに休んでください。「接続と設定」の「画面」で、揺れと視野の広さを変えられます。");
        AddHeading("iPhoneをつなぐために");
        AddText("1. Windowsに通信の許可を求められたら、「プライベート ネットワーク」だけを許可します。\n"
            + "2. iPhoneを、このPCと同じWi-Fiにつなぎます。\n"
            + "3. 「接続と設定」のQRコードを、iPhoneのカメラで読み取ります。");
        AddText("許可を断ってしまったときは、「Windows セキュリティ」の「ファイアウォールとネットワーク保護」、"
            + "「ファイアウォールによるアプリケーションの許可」で、このソフトの「プライベート」にチェックを入れます。");
        AddText("iPhoneがなくても、キーボードで同じ練習ができます。");
        rows.AddChild(NewButton("はじめる", close));
        AddChild(rows);

        void AddHeading(string text)
        {
            var label = new Label { Text = text };
            label.AddThemeFontSizeOverride("font_size", 22);
            rows.AddChild(label);
        }

        void AddText(string text) =>
            rows.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.Arbitrary });
    }
}
