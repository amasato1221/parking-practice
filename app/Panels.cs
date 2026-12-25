using Godot;
using ParkingPractice.Core;

namespace ParkingPractice.App;

/// <summary>画面の上に重ねる、暗い背景の枠。</summary>
public partial class DarkPanel : PanelContainer
{
    /// <summary>枠を作る。</summary>
    public DarkPanel()
    {
        var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.09f, 0.11f, 0.92f) };
        style.SetContentMarginAll(16);
        style.SetCornerRadiusAll(8);
        AddThemeStyleboxOverride("panel", style);
    }

    /// <summary>キー操作を奪わないボタンを作る。</summary>
    protected static Button NewButton(string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        button.Pressed += pressed;
        return button;
    }

    /// <summary>表の1マスを作る。</summary>
    protected static Label NewCell(string text, bool alignRight = false) => new()
    {
        Text = text, HorizontalAlignment = alignRight ? HorizontalAlignment.Right : HorizontalAlignment.Left,
    };

    /// <summary>中身をすべて取り除く。</summary>
    protected static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}

/// <summary>採点の結果。</summary>
public partial class ResultPanel : DarkPanel
{
    private readonly Label _title = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly GridContainer _items = new() { Columns = 3 };
    private readonly Label _note = new() { HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>画面を作る。</summary>
    public ResultPanel(Action restart, Action showReplay, Action showRecords)
    {
        // 駐車した車が見えるよう、右に寄せる。
        SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        _title.AddThemeFontSizeOverride("font_size", 36);
        _items.AddThemeConstantOverride("h_separation", 32);
        rows.AddChild(_title);
        rows.AddChild(_items);
        rows.AddChild(_note);
        rows.AddChild(NewButton("もう一度 (Backspace)", restart));
        rows.AddChild(NewButton("走行を振り返る (V)", showReplay));
        rows.AddChild(NewButton("記録を見る (L)", showRecords));
        AddChild(rows);
    }

    /// <summary>結果を表示する。</summary>
    public void Open(ParkingResult result, string note)
    {
        _title.Text = $"{Scoring.Total(result)} 点";
        Clear(_items);
        foreach (var item in Scoring.Evaluate(result))
        {
            _items.AddChild(NewCell(item.Name));
            _items.AddChild(NewCell(item.Detail, true));
            _items.AddChild(NewCell($"{item.Points} / {item.MaxPoints}", true));
        }

        _note.Text = note;
        Visible = true;
    }
}

/// <summary>記録の一覧と点数の推移。</summary>
public partial class RecordPanel : DarkPanel
{
    private const int Rows = 10;
    private readonly Label _summary = new();
    private readonly ScoreChart _chart = new();
    private readonly GridContainer _table = new() { Columns = 9 };

    /// <summary>画面を作る。</summary>
    public RecordPanel()
    {
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Visible = false;
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        _table.AddThemeConstantOverride("h_separation", 20);
        rows.AddChild(_summary);
        rows.AddChild(_chart);
        rows.AddChild(_table);
        rows.AddChild(NewButton("閉じる (L)", Hide));
        AddChild(rows);
    }

    /// <summary>同じ条件で練習した記録を表示する。</summary>
    /// <param name="records">古い順の記録。</param>
    /// <param name="condition">条件の説明。</param>
    public void Open(IReadOnlyList<PracticeRecord> records, string condition)
    {
        var recent = records.TakeLast(Rows).ToArray();
        _summary.Text = records.Count == 0
            ? $"{condition}の記録はまだありません"
            : $"{condition}: {records.Count}回、最高 {records.Max(r => r.Score)}点、"
                + $"最近{recent.Length}回の平均 {recent.Average(r => r.Score):0}点";
        _chart.Visible = records.Count > 1;
        _chart.Scores = [.. records.TakeLast(30).Select(r => r.Score)];

        Clear(_table);
        if (records.Count > 0)
        {
            AddRow("日時", "点数", "左右", "前後", "傾き", "切り返し", "時間", "接触", "案内");
        }

        foreach (var r in recent.Reverse())
        {
            AddRow(
                $"{r.At.ToLocalTime():MM/dd HH:mm}",
                $"{r.Score}",
                $"{Math.Abs(r.Result.Lateral) * 100:0} cm",
                $"{Math.Abs(r.Result.Longitudinal) * 100:0} cm",
                $"{Math.Abs(r.Result.AngleDegrees):0.0} 度",
                $"{r.Result.ExtraTurns} 回",
                $"{r.Result.Seconds:0} 秒",
                $"{r.Result.Contacts} 回",
                r.Guided ? "あり" : "なし");
        }

        Visible = true;
    }

    private void AddRow(params string[] cells)
    {
        foreach (var cell in cells)
        {
            _table.AddChild(NewCell(cell, true));
        }
    }
}

/// <summary>点数の推移の折れ線。</summary>
public partial class ScoreChart : Control
{
    private static readonly Color Line = new("#6ea0ff");
    private static readonly Color Grid = new(1, 1, 1, 0.2f);
    private IReadOnlyList<int> _scores = [];

    /// <summary>折れ線を作る。</summary>
    public ScoreChart() => CustomMinimumSize = new Vector2(620, 130);

    /// <summary>古い順の点数。</summary>
    public IReadOnlyList<int> Scores
    {
        set
        {
            _scores = value;
            QueueRedraw();
        }
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        var area = new Rect2(36, 10, Size.X - 48, Size.Y - 20);
        foreach (var score in (int[])[0, 50, 100])
        {
            var y = area.End.Y - (area.Size.Y * score / 100);
            DrawLine(new Vector2(area.Position.X, y), new Vector2(area.End.X, y), Grid);
            DrawString(font, new Vector2(0, y + 5), $"{score}", HorizontalAlignment.Right, 30, 13);
        }

        var points = _scores.Select((score, i) => new Vector2(
            area.Position.X + (area.Size.X * i / Math.Max(1, _scores.Count - 1)),
            area.End.Y - (area.Size.Y * score / 100))).ToArray();
        if (points.Length > 1)
        {
            DrawPolyline(points, Line, 2, true);
        }

        foreach (var point in points)
        {
            DrawCircle(point, 4, Line);
        }
    }
}
