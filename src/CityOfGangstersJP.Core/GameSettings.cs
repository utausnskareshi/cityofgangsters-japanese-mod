using System.Runtime.InteropServices;
using System.Text;

namespace CityOfGangstersJP.Core;

/// <summary>
/// ゲームの設定ファイル。日本語化したときに言語を「日本語」にし、元に戻すときは前の言語に戻す。
/// セーブデータや、ほかの設定には触れない。
/// </summary>
public sealed class GameSettings(string userDataDir, ILog log)
{
    public const string Japanese = "ja";

    /// <summary>手動で日本語に切り替える方法の案内。英語で表示されているときに読むので、画面の表記は英語で書く。</summary>
    public const string HowToSelectJapanese = "ゲームの設定画面（Settings）の「Gameplay」にある「Language」で「日本語」を選び、「Apply」を押してください。";

    public string FilePath { get; } = Path.Combine(userDataDir, "prefs-epic", "settings.txt");

    /// <summary>設定ファイルのあるフォルダ (Windows の LocalLow)。</summary>
    public static string DefaultDirectory()
    {
        string? localLow = null;
        if (SHGetKnownFolderPath(new Guid("A520A1A4-1780-4FF6-BD18-167343C5AF16"), 0, IntPtr.Zero, out var pointer) == 0)
        {
            localLow = Marshal.PtrToStringUni(pointer);
        }

        Marshal.FreeCoTaskMem(pointer);
        if (string.IsNullOrEmpty(localLow))
        {
            localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");
        }

        return Path.Combine(localLow, "SomaSim", "City of Gangsters");
    }

    public bool Exists => File.Exists(FilePath);

    /// <summary>今の設定の全文。ファイルがなければ null。</summary>
    /// <exception cref="ArgumentException">UTF-8 ではない。</exception>
    public string? ReadText() => Exists ? new UTF8Encoding(false, true).GetString(FileUtil.ReadShared(FilePath)) : null;

    /// <summary>言語を日本語にする。</summary>
    internal void SelectJapanese(FileTransaction transaction)
    {
        Write(transaction, SionText.SetLanguage(ReadText() ?? "", Japanese));
        log.Info("ゲームの言語を日本語に設定しました");
    }

    /// <summary>
    /// 言語が日本語のままなら、日本語化する前の言語に戻す。ゲームの中でほかの言語を選んでいた場合は、その選択を残す。
    /// </summary>
    /// <param name="previousText">日本語化する前の設定の全文。ファイルがなかったか、わからなければ null。</param>
    /// <param name="fileWasCreated">日本語化する前はファイルがなく、このツールが作った。</param>
    /// <param name="japaneseRemains">
    /// もともとあった別の日本語ファイルが残る。残らないのに言語だけが日本語だと、ゲームの百科事典が空になる。
    /// </param>
    internal void Restore(FileTransaction transaction, string? previousText, bool fileWasCreated, bool japaneseRemains)
    {
        if (ReadText() is not { } text)
        {
            return;
        }

        if (SionText.GetLanguage(text) != Japanese)
        {
            log.Info("ゲームの言語は日本語ではないため、そのままにします");
            return;
        }

        if (fileWasCreated && text == SionText.SetLanguage("", Japanese))
        {
            // 日本語化したあと一度もゲームを起動していない。ツールが作ったものだけなので、丸ごと消す。
            transaction.Delete(FilePath);
            return;
        }

        var known = previousText != null || fileWasCreated;
        var previousLanguage = previousText == null ? null : SionText.GetLanguage(previousText);
        if (japaneseRemains && (previousLanguage == Japanese || !known))
        {
            log.Info("もともとあった日本語ファイルが残るため、ゲームの言語は日本語のままにします");
            return;
        }

        if (previousText != null && previousLanguage != Japanese && text == SionText.SetLanguage(previousText, Japanese))
        {
            Write(transaction, previousText); // ゲームがまだ書き直していないので、元の内容をそのまま戻せる
            log.Info("ゲームの設定を元の内容に戻しました");
            return;
        }

        var restored = previousLanguage is null or Japanese ? SionText.RemoveLanguage(text) : SionText.SetLanguage(text, previousLanguage);
        Write(transaction, restored);
        log.Info($"ゲームの言語を元に戻しました ({SionText.GetLanguage(restored) ?? "指定なし"})");
    }

    /// <summary>設定ファイルのために作ったフォルダを、空なら消す。3つまでで、Windows の LocalLow には手を付けない。</summary>
    internal void DeleteEmptyFolders()
    {
        var folder = Path.GetDirectoryName(FilePath)!;
        while (Path.GetFileName(folder) is "prefs-epic" or "City of Gangsters" or "SomaSim" && FileTransaction.TryDeleteEmptyFolder(folder, log))
        {
            folder = Path.GetDirectoryName(folder)!;
        }
    }

    private void Write(FileTransaction transaction, string text) => transaction.Write(FilePath, Encoding.UTF8.GetBytes(text));

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
}
