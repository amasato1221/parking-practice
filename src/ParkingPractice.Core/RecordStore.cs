using System.Text.Json;

namespace ParkingPractice.Core;

/// <summary>1回の練習の記録。</summary>
/// <param name="At">終了した日時。</param>
/// <param name="Task">課題の名前。</param>
/// <param name="Vehicle">車種の名前。</param>
/// <param name="Guided">手順の案内を出していたか。</param>
/// <param name="Score">合計点。</param>
/// <param name="Result">駐車の結果。</param>
/// <param name="Difficulty">難しさの名前。難しさを選べなかった頃の記録には項目がないため、ふつうとみなす。</param>
public sealed record PracticeRecord(
    DateTimeOffset At, string Task, string Vehicle, bool Guided, int Score, ParkingResult Result,
    string Difficulty = "ふつう");

/// <summary>練習の記録をPCの中のファイルに保存する(要件 F-07、N-06)。</summary>
public sealed class RecordStore
{
    private readonly string _path;
    private readonly List<PracticeRecord> _records;

    /// <summary>保存先を開く。壊れたファイルは、名前を変えて残す。</summary>
    public RecordStore(string path)
    {
        _path = path;
        _records = Load();
    }

    /// <summary>古い順の記録。</summary>
    public IReadOnlyList<PracticeRecord> Records => _records;

    /// <summary>壊れていて読めなかったファイルを残した場所。壊れていなければ null。</summary>
    public string? BrokenFile { get; private set; }

    /// <summary>記録を加えて保存する。保存できなければ <see cref="IOException"/> などになるが、起動中は一覧に残る。</summary>
    public void Add(PracticeRecord record)
    {
        _records.Add(record);

        // 書いている途中で止まっても前の記録が失われないよう、別のファイルに書いてから置き換える。
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_records, JsonSerializerOptions.Web));
        File.Move(temporary, _path, overwrite: true);
    }

    private List<PracticeRecord> Load()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        try
        {
            var records = JsonSerializer.Deserialize<List<PracticeRecord?>>(
                File.ReadAllText(_path), JsonSerializerOptions.Web);
            if (records is not null && records.All(IsComplete))
            {
                return records!;
            }
        }
        catch (JsonException)
        {
            // 下で名前を変えて残す。
        }

        BrokenFile = $"{_path}.{Guid.NewGuid():N}.broken";
        File.Move(_path, BrokenFile);
        return [];
    }

    private static bool IsComplete(PracticeRecord? record) =>
        record is { Task: not null, Vehicle: not null, Result: not null, Difficulty: not null };
}
