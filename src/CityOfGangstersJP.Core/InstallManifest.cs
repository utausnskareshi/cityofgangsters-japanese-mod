using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace CityOfGangstersJP.Core;

/// <summary>インストール記録 (CityOfGangstersJP\install.json)。元に戻すときに使う。</summary>
public sealed class InstallManifest
{
    public const string RelativePath = Payload.OwnFolder + "/install.json";

    /// <summary>もともと同じ名前のファイルがあったとき、その控えを置くフォルダ。</summary>
    public const string BackupFolder = Payload.OwnFolder + "/backup/";

    public const int CurrentFormat = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public string Note { get; set; } = "City of Gangsters 日本語化パッチの記録です。元に戻すときに使うので、消したり書き換えたりしないでください。";

    public int Format { get; set; } = CurrentFormat;

    /// <summary>処理の途中。日本語化が終わると false にし、元に戻し終わると記録ごと消すので、true で残っていれば途中で切れている。</summary>
    public bool Unfinished { get; set; }

    public string Mod { get; set; } = Payload.OwnFolder;

    public string Version { get; set; } = "";

    public string InstalledUtc { get; set; } = "";

    public string? GameVersion { get; set; }

    /// <summary>日本語化する前のゲームの設定ファイルの全文。言語を戻すときに使う。</summary>
    public string? PreviousSettings { get; set; }

    /// <summary>ゲームの設定ファイルがなく、このツールが作った。</summary>
    public bool CreatedSettings { get; set; }

    /// <summary>置いたファイルと SHA-256。</summary>
    public SortedDictionary<string, string> Files { get; set; } = new(StringComparer.Ordinal);

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    /// <summary>記録を読む。無いとき、壊れているとき、このツールのものでないときは null。</summary>
    /// <exception cref="IOException">ほかのプログラムが使っていて、今は読めない。無いものとして進めると、日本語化する前の言語がわからなくなる。</exception>
    /// <exception cref="UnauthorizedAccessException">読む権限がない。</exception>
    public static InstallManifest? TryRead(string path, ILog log)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var manifest = JsonSerializer.Deserialize<InstallManifest>(FileUtil.ReadShared(path), Options);
            if (manifest is not { Version.Length: > 0, Files: not null } || manifest.Mod != Payload.OwnFolder)
            {
                log.Warn("インストール記録の内容が正しくありません");
                return null;
            }

            var bad = manifest.Files.Keys.FirstOrDefault(name => !Payload.IsAllowed(name));
            if (bad != null)
            {
                log.Warn($"インストール記録に、このツールが扱わない場所が書かれています: {bad}");
                return null;
            }

            manifest.Files = new SortedDictionary<string, string>(manifest.Files, StringComparer.Ordinal);
            return manifest;
        }
        catch (Exception e) when ((e is IOException && !FileUtil.IsInUse(e)) || e is JsonException or NotSupportedException or ArgumentException)
        {
            log.Warn($"インストール記録を読めません: {e.Message}");
            return null;
        }
    }
}
