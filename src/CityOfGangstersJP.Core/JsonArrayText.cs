using System.Text;
using System.Text.Json;

namespace CityOfGangstersJP.Core;

/// <summary>
/// JSON ファイルの配列に1項目だけ足したり、取り除いたりする。該当する文字だけを差し込み・削除するので、
/// 足したあとに取り除くと、元のファイルと1バイトも違わない内容に戻る。
/// </summary>
public sealed class JsonArrayText
{
    private readonly byte[] json;
    private readonly int open; // "[" の直後
    private readonly List<(int Start, int End)> items = [];

    /// <exception cref="FormatException">JSON として読めないか、その名前の配列がない。</exception>
    public JsonArrayText(byte[] json, string property)
    {
        this.json = json;
        var skip = json.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
        try
        {
            var reader = new Utf8JsonReader(json.AsSpan(skip));
            var found = false;
            while (reader.Read())
            {
                if (found || reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(property))
                {
                    continue;
                }

                reader.Read();
                if (reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new FormatException($"{property} が配列ではありません");
                }

                found = true;
                open = skip + (int)reader.BytesConsumed;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    var start = skip + (int)reader.TokenStartIndex;
                    reader.Skip();
                    items.Add((start, skip + (int)reader.BytesConsumed));
                }
            }

            if (!found)
            {
                throw new FormatException($"{property} がありません");
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new FormatException("JSON として読めません: " + e.Message, e); // 後者は、名前が文字として読めないとき
        }
    }

    public int Count => items.Count;

    public JsonElement Item(int index)
    {
        using var document = JsonDocument.Parse(json.AsMemory(items[index].Start, items[index].End - items[index].Start));
        return document.RootElement.Clone();
    }

    /// <summary>末尾に1項目足した内容。</summary>
    public byte[] Append(string item)
    {
        var at = items.Count > 0 ? items[^1].End : open;
        return [.. json.AsSpan(0, at), .. Encoding.UTF8.GetBytes((items.Count > 0 ? "," : "") + item), .. json.AsSpan(at)];
    }

    /// <summary>1項目を、区切りの「,」ごと取り除いた内容。</summary>
    public byte[] Remove(int index)
    {
        var (start, end) = items[index];
        if (index > 0)
        {
            start = items[index - 1].End;
        }
        else if (items.Count > 1)
        {
            end = items[1].Start;
        }

        return [.. json.AsSpan(0, start), .. json.AsSpan(end)];
    }
}
