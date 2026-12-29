using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CityOfGangstersJP.Core;

public interface ILog
{
    void Info(string message);

    void Warn(string message);

    void Error(string message);
}

/// <summary>
/// 起動のたびに末尾へ書き足すログ。大きくなったら *.prev.log に切り替える。
/// 不具合の報告にそのまま貼れるよう、ユーザーのフォルダ名は %USERPROFILE% に置き換える。
/// </summary>
public sealed class FileLog : ILog, IDisposable
{
    public const long MaxSize = 1024 * 1024;

    private static readonly Regex? ProfilePattern = BuildProfilePattern(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    private readonly object gate = new();
    private readonly StreamWriter? writer;

    public FileLog(string path)
    {
        Path = path;
        writer = Open(path);
        if (writer == null)
        {
            // もう1つのツールが使っているときは、別の名前で書く
            Path = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(path) ?? "",
                $"{System.IO.Path.GetFileNameWithoutExtension(path)}-{Environment.ProcessId}{System.IO.Path.GetExtension(path)}");
            writer = Open(Path);
        }

        WriteLine("");
        Info($"----- 開始 (プロセス {Environment.ProcessId}) -----");
    }

    public string Path { get; }

    public static string Mask(string text) => ProfilePattern?.Replace(text, "%USERPROFILE%") ?? text;

    /// <summary>ユーザーのフォルダを探す式。フォルダが不明かドライブ直下なら null。</summary>
    public static Regex? BuildProfilePattern(string profile)
    {
        profile = System.IO.Path.TrimEndingDirectorySeparator(profile ?? "");
        if (profile.Length < 4)
        {
            return null;
        }

        var spellings = new[] { profile, profile.Replace('\\', '/'), profile.Replace(@"\", @"\\") }.Distinct(StringComparer.Ordinal).Select(Regex.Escape);
        return new Regex(
            $"(?:{string.Join("|", spellings)})(?=$|[\\\\/\\s\"'`:;,)\\]}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message) => Write("ERROR", message);

    public void Dispose()
    {
        try
        {
            writer?.Dispose();
        }
        catch (IOException)
        {
            // 書き残した分を書けなかった
        }
    }

    private static StreamWriter? Open(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length > MaxSize)
            {
                File.Move(path, System.IO.Path.ChangeExtension(path, ".prev.log"), overwrite: true);
            }

            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            return new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Write(string level, string message) =>
        WriteLine($"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} [{level}] {Mask(message)}");

    private void WriteLine(string line)
    {
        lock (gate)
        {
            try
            {
                writer?.WriteLine(line);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // ディスクがいっぱいでも、ログのせいで処理を失敗させない
            }
        }
    }
}
