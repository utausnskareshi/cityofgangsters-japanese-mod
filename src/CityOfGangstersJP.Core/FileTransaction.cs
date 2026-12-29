namespace CityOfGangstersJP.Core;

/// <summary>ファイルの変更をまとめて行い、途中で失敗したら全部を元の内容に戻す。</summary>
internal sealed class FileTransaction(ILog log)
{
    private readonly List<Change> changes = [];
    private readonly List<string> createdFolders = [];

    /// <param name="attributes">付ける属性 (読み取り専用など)。省略すると、すでにあるファイルの属性を変えない。</param>
    public void Write(string path, byte[] content, FileAttributes? attributes = null)
    {
        var before = ReadIfExists(path);
        if (Same(before, content) && (attributes == null || attributes == FileUtil.AttributesOf(path)))
        {
            return;
        }

        CreateFolders(Path.GetDirectoryName(path)!);
        changes.Add(new Change(path, before, content, FileUtil.AttributesOf(path)));
        FileUtil.WriteAtomic(path, content, attributes);
        log.Info($"{(before == null ? "作成" : "更新")}: {path}");
    }

    public void Delete(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        changes.Add(new Change(path, File.ReadAllBytes(path), null, FileUtil.AttributesOf(path)));
        FileUtil.Delete(path);
        log.Info($"削除: {path}");
    }

    /// <summary>
    /// 行った変更を新しい順に取り消す。取り消せないものがあれば、そこで止める。
    /// 止めずに進むと、戻せなかったファイルの控えや、起動時に読み込む指定が残っている DLL まで消してしまう。
    /// 止めたところは、処理がそこで途切れたのと同じ状態なので、あとから続きを片付けられる。
    /// </summary>
    /// <returns>すべて元に戻せたら true。</returns>
    public bool Rollback()
    {
        if (Enumerable.Reverse(changes).Any(change => !TryUndo(change)))
        {
            log.Error("変更の取り消しを途中で止めました");
            return false;
        }

        DeleteUnusedFolders();
        log.Info("変更をすべて取り消しました");
        return true;
    }

    /// <summary>この処理で作ったのに、使わなかった空のフォルダを消す。</summary>
    public void DeleteUnusedFolders()
    {
        foreach (var folder in Enumerable.Reverse(createdFolders))
        {
            TryDeleteEmptyFolder(folder, log);
        }
    }

    public static bool TryDeleteEmptyFolder(string folder, ILog log)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                if (File.GetAttributes(folder).HasFlag(FileAttributes.ReadOnly))
                {
                    File.SetAttributes(folder, FileAttributes.Normal); // 読み取り専用のままでは消せない
                }

                Directory.Delete(folder);
                log.Info($"空のフォルダを削除: {folder}");
            }

            return !Directory.Exists(folder);
        }
        catch (Exception e) when (FileUtil.IsIoError(e))
        {
            log.Warn($"フォルダを削除できませんでした: {folder}: {e.Message}");
            return false;
        }
    }

    private static byte[]? ReadIfExists(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

    private static bool Same(byte[]? a, byte[]? b) => a == null || b == null ? a == b : a.AsSpan().SequenceEqual(b);

    private bool TryUndo(Change change)
    {
        try
        {
            var now = ReadIfExists(change.Path);
            if (!Same(now, change.Before))
            {
                // 消されていたとき (ウイルス対策ソフトの隔離など) は、元の内容に戻す
                if (now != null && !Same(now, change.After))
                {
                    log.Warn($"ほかのプログラムが書き換えたため、そのままにします: {change.Path}");
                    return true;
                }

                if (change.Before == null)
                {
                    FileUtil.Delete(change.Path);
                }
                else
                {
                    FileUtil.WriteAtomic(change.Path, change.Before);
                }
            }

            FileUtil.TrySetAttributes(change.Path, change.Attributes);
            return true;
        }
        catch (Exception e) when (FileUtil.IsIoError(e))
        {
            log.Error($"元に戻せませんでした: {change.Path}: {e.Message}");
            return false;
        }
    }

    private void CreateFolders(string folder)
    {
        var missing = new Stack<string>();
        for (var current = folder; !string.IsNullOrEmpty(current) && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            missing.Push(current);
        }

        foreach (var item in missing)
        {
            Directory.CreateDirectory(item);
            createdFolders.Add(item);
        }
    }

    /// <param name="Before">変える前の内容。ファイルがなければ null。</param>
    /// <param name="After">書いた (書こうとした) 内容。null は削除。</param>
    /// <param name="Attributes">変える前の属性。</param>
    private sealed record Change(string Path, byte[]? Before, byte[]? After, FileAttributes? Attributes);
}
