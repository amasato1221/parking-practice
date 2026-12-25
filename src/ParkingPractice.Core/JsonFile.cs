using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParkingPractice.Core;

/// <summary>PCの中に保存するJSONのファイル。壊れたファイルは、名前を変えて残す。</summary>
/// <param name="path">保存先。</param>
/// <param name="isComplete">読み取った内容に、欠けたところがないかを調べる関数。</param>
public sealed class JsonFile<T>(string path, Func<T, bool> isComplete)
    where T : class
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>壊れていて読めなかったファイルを残した場所。壊れていなければ null。</summary>
    public string? BrokenFile { get; private set; }

    /// <summary>読み取る。ファイルがないか、壊れていれば null を返す。</summary>
    public T? Load()
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            if (JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) is { } value && isComplete(value))
            {
                return value;
            }
        }
        catch (JsonException)
        {
            // 下で名前を変えて残す。
        }

        BrokenFile = $"{path}.{Guid.NewGuid():N}.broken";
        File.Move(path, BrokenFile);
        return null;
    }

    /// <summary>保存する。書いている途中で止まっても前の内容が失われないよう、別のファイルに書いてから置き換える。</summary>
    public void Save(T value)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
