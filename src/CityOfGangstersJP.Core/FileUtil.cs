namespace CityOfGangstersJP.Core;

/// <summary>読み取り専用のファイルも扱え、途中で失敗しても中途半端な内容を残さないファイル操作。</summary>
public static class FileUtil
{
    public const string TempSuffix = ".cogjp-tmp";

    private const FileAttributes KeptAttributes =
        FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive | FileAttributes.NotContentIndexed;

    private const int Attempts = 4;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    public static bool IsIoError(Exception e) => e is IOException or UnauthorizedAccessException;

    /// <summary>ほかのプログラムが使っていて、今は開けないという失敗か。</summary>
    public static bool IsInUse(Exception e) => e is IOException && e.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021);

    /// <summary>引き継ぐ属性 (読み取り専用など)。ファイルがなければ null。</summary>
    public static FileAttributes? AttributesOf(string path) => File.Exists(path) ? File.GetAttributes(path) & KeptAttributes : null;

    /// <summary>
    /// 隣に一時ファイルを書いてから名前を変えて置き換える。途中で電源が切れても、前の内容か新しい内容のどちらかが残る。
    /// </summary>
    /// <param name="attributes">付ける属性。省略すると、元のファイルの属性を引き継ぐ。</param>
    public static void WriteAtomic(string path, byte[] content, FileAttributes? attributes = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + TempSuffix;
        Delete(temp);
        var old = AttributesOf(path);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                FlushToDisk(stream); // 中身を書き切る前に名前を変えると、電源が切れたときに空のファイルが残ることがある
            }

            TrySetAttributes(temp, attributes ?? old);
            if (old?.HasFlag(FileAttributes.ReadOnly) == true)
            {
                File.SetAttributes(path, FileAttributes.Normal); // 読み取り専用のままでは置き換えられない
            }

            Retry(() => File.Move(temp, path, overwrite: true));
            TrySetAttributes(path, attributes ?? old); // 名前を変えると、Windows が「アーカイブ」の属性を付ける
        }
        catch
        {
            TryDelete(temp);
            TrySetAttributes(path, old);
            throw;
        }
    }

    /// <summary>読み取り専用でも削除する。もともと無ければ何もしない。</summary>
    public static void Delete(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReadOnly) != 0)
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        Retry(() => File.Delete(path));
    }

    /// <summary>一時ファイルを消す。消せなくても困らないので、例外は出さない。</summary>
    public static void TryDelete(string path)
    {
        try
        {
            Delete(path);
        }
        catch (Exception e) when (IsIoError(e))
        {
            // 次に同じファイルを書くときか、次の処理の始めに、もう一度消す
        }
    }

    /// <summary>ランチャーなどが開いたままのファイルも読む。</summary>
    public static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void FlushToDisk(FileStream stream)
    {
        stream.Flush(); // 書けなかったときは、ここで失敗する
        try
        {
            stream.Flush(flushToDisk: true);
        }
        catch (IOException)
        {
            // 書き切ったことを確かめられない装置では、確かめずに進む
        }
    }

    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (IsIoError(e) && attempt < Attempts)
            {
                Thread.Sleep(RetryDelay); // ウイルス対策ソフトなどが、作りたてのファイルを一瞬だけ開くことがある
            }
        }
    }

    /// <summary>属性を付ける。null なら何もしない。失敗しても例外は出さない。</summary>
    public static void TrySetAttributes(string path, FileAttributes? attributes)
    {
        try
        {
            if (attributes is { } value && File.Exists(path))
            {
                File.SetAttributes(path, value == 0 ? FileAttributes.Normal : value);
            }
        }
        catch (Exception e) when (IsIoError(e))
        {
            // 属性だけのことなので、失敗しても先へ進む
        }
    }
}
