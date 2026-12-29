using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace CityOfGangstersJP.Core;

public enum PatchStatus
{
    /// <summary>日本語化されていない。</summary>
    NotInstalled,

    /// <summary>このツールと同じ内容で日本語化されている。</summary>
    Installed,

    /// <summary>古い版 (または同じ版で内容が違うもの) で日本語化されている。</summary>
    Outdated,

    /// <summary>このツールより新しい版で日本語化されている。</summary>
    Newer,

    /// <summary>一部が欠けているか、書き換わっている。</summary>
    Broken,
}

/// <param name="ResetByGame">ファイルはそろっていて、ゲームの起動設定だけが元に戻っている (ゲームの更新や検証のあとに起きる)。</param>
public sealed record PatchState(PatchStatus Status, string? InstalledVersion, IReadOnlyList<string> Problems, bool ResetByGame = false);

/// <summary>利用者に見せる日本語の説明を持つ失敗。</summary>
public class PatchException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class GameRunningException()
    : PatchException("City of Gangsters が起動しています。\nゲームを終了してから、もう一度お試しください。");

/// <summary>ゲームのフォルダを変更する権限がない。管理者として起動し直せば解決することがある。</summary>
public sealed class NoWriteAccessException(Exception inner) : UnauthorizedAccessException(inner.Message, inner);

/// <summary>変更する権限はあるが、ファイルがほかのプログラムに使われている。</summary>
public sealed class FileInUseException : IOException
{
    public FileInUseException(Exception inner)
        : base(inner.Message, inner) => HResult = unchecked((int)0x80070020);
}

/// <summary>
/// 日本語化と、元に戻す処理。
/// <para>ゲームのフォルダに加える変更は次のとおり。ゲームのプログラム・画像・音声のファイルには触れない。</para>
/// <list type="bullet">
/// <item>日本語の言語ファイル (Loc\ja*.txt) と、日本語フォント用の DLL を追加する</item>
/// <item>CityOfGangstersJP フォルダを作り、フォントとインストール記録を置く</item>
/// <item>起動時に読み込む部品の一覧 (JSON 2ファイル) に、DLL の項目を書き足す</item>
/// </list>
/// <para>どちらの処理も、途中で失敗したら変更をすべて取り消す。</para>
/// </summary>
public sealed class PatchEngine
{
    /// <summary>専用フォルダのほかに、ファイルを置くフォルダ。"" はゲームのフォルダ。</summary>
    private static readonly string[] ChangedFolders = ["", "CoG_Data", "CoG_Data/Managed", "CoG_Data/StreamingAssets/Loc"];

    /// <summary>ゲームに付いている言語ファイル (en.txt、en2.txt、entut.txt など)。</summary>
    private static readonly HashSet<string> GameLanguageFiles = new(
        from language in new[] { "de", "en", "es", "fr", "ru", "zh" }
        from part in new[] { "", "2", "tut" }
        select $"{Payload.LanguageFolder}{language}{part}.txt",
        StringComparer.OrdinalIgnoreCase);

    /// <summary>専用フォルダの中を調べる方法。別の場所へのリンク (ジャンクションなど) があっても、その先には入らない。</summary>
    private static readonly EnumerationOptions OwnTree = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    private readonly ILog log;
    private readonly Func<bool> isGameRunning;

    /// <param name="isGameRunning">起動中かどうかの確認。テストで差し替える。</param>
    public PatchEngine(string gameDir, string userDataDir, ILog log, Func<bool>? isGameRunning = null)
    {
        GameDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDir));
        UserDataDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(userDataDir));
        this.log = log;
        this.isGameRunning = isGameRunning ?? IsGameRunning;
    }

    public string GameDir { get; }

    public string UserDataDir { get; }

    public bool GameRunning => isGameRunning();

    /// <summary>失敗した処理の取り消しが、最後まではできなかったか。</summary>
    public bool ChangesLeft { get; private set; }

    private string OwnDir => Full(Payload.OwnFolder);

    /// <summary>ゲームが起動しているか。別の場所にある複製でも、設定ファイルを共有しているので起動中とみなす。</summary>
    public static bool IsGameRunning()
    {
        var running = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameLocator.ExeName)))
        {
            using (process)
            {
                string? path = null;
                try
                {
                    path = process.MainModule?.FileName;
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // 終了したばかりか、管理者として動いている。後者は起動中とみなす。
                }

                try
                {
                    running |= !process.HasExited && (path == null || Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, "CoG_Data")));
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    running |= path == null;
                }
            }
        }

        return running;
    }

    /// <summary>「1.2.0」のような版を比べる。</summary>
    /// <returns>installed のほうが古ければ負、同じなら 0、新しければ正。読めない書き方は古いものとして扱う。</returns>
    public static int CompareVersions(string installed, string current)
    {
        if (string.Equals(installed, current, StringComparison.Ordinal))
        {
            return 0;
        }

        return Version.TryParse(installed, out var a) && Version.TryParse(current, out var b) ? a.CompareTo(b) : -1;
    }

    /// <summary>今の状態を調べる。例外は出さない。</summary>
    public PatchState GetState(Payload payload)
    {
        try
        {
            return Inspect(payload);
        }
        catch (Exception e)
        {
            log.Error($"状態の確認に失敗: {e}");
            return new PatchState(PatchStatus.Broken, null, ["状態を確認できませんでした。ゲームのフォルダのファイルを読み込めません。"]);
        }
    }

    /// <summary>日本語化する。すでに日本語化されていれば、修復や更新になる。</summary>
    /// <returns>利用者に伝えたい補足。普段は空。</returns>
    /// <exception cref="PatchException">利用者に見せる説明を持つ失敗。</exception>
    /// <exception cref="NoWriteAccessException">ゲームのフォルダに書き込めない。</exception>
    /// <exception cref="FileInUseException">ファイルがほかのプログラムに使われている。</exception>
    public IReadOnlyList<string> Apply(Payload payload, string? gameVersion) => Explained(() => ApplyCore(payload, gameVersion));

    /// <summary>日本語化する前の状態に戻す。</summary>
    /// <returns>利用者に伝えたい補足。普段は空。</returns>
    /// <exception cref="PatchException">利用者に見せる説明を持つ失敗。</exception>
    /// <exception cref="NoWriteAccessException">ゲームのフォルダに書き込めない。</exception>
    /// <exception cref="FileInUseException">ファイルがほかのプログラムに使われている。</exception>
    public IReadOnlyList<string> Restore(Payload payload) => Explained(() => RestoreCore(payload));

    private static bool IsAccessDenied(Exception e) =>
        e is UnauthorizedAccessException || (e is IOException && e.HResult == unchecked((int)0x80070005));

    private static PatchStatus Compare(InstallManifest manifest, Payload payload)
    {
        if (manifest.Format > InstallManifest.CurrentFormat)
        {
            return PatchStatus.Newer;
        }

        var order = CompareVersions(manifest.Version, payload.Version);
        if (order != 0)
        {
            return order > 0 ? PatchStatus.Newer : PatchStatus.Outdated;
        }

        var same = manifest.Files.Count == payload.Hashes.Count && payload.Hashes.All(file =>
            manifest.Files.TryGetValue(file.Key, out var hash) && string.Equals(hash, file.Value, StringComparison.OrdinalIgnoreCase));
        return same ? PatchStatus.Installed : PatchStatus.Outdated;
    }

    private static bool IsInOwnFolder(string name) => name.StartsWith(Payload.OwnFolder + "/", StringComparison.OrdinalIgnoreCase);

    private static bool IsSettingsError(Exception e) => FileUtil.IsIoError(e) || e is FormatException or DecoderFallbackException;

    /// <summary>言語ファイルの1行目 (ゲームは読み飛ばす見出し) に、このツールの名前が入っているか。</summary>
    private static bool HasOwnMark(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8);
        return HasOwnMark(reader);
    }

    private static bool HasOwnMark(StreamReader reader) => reader.ReadLine()?.Contains(Payload.OwnFolder, StringComparison.Ordinal) == true;

    /// <summary>このツールの訳を写したもので、ゲームが同じ言語として読み込むか。ゲームは「__id」の行で言語を見分ける。</summary>
    private static bool IsCopy(string path)
    {
        // 関係のないファイルが編集中でも止まらないように、ほかのプログラムが書き込めるように開いているものも読む
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
        if (!HasOwnMark(reader))
        {
            return false;
        }

        while (reader.ReadLine() is { } line)
        {
            if (line.Split('\t') is ["__id", var language, ..])
            {
                return language == GameSettings.Japanese;
            }
        }

        return false;
    }

    private string Full(string name) => Path.Combine(GameDir, name.Replace('/', Path.DirectorySeparatorChar));

    private string BackupOf(string name) => Full(InstallManifest.BackupFolder + Path.GetFileName(name));

    private byte[] Read(string name) => File.ReadAllBytes(Full(name));

    private InstallManifest? ReadManifest() => InstallManifest.TryRead(Full(InstallManifest.RelativePath), log);

    private PatchState Inspect(Payload payload)
    {
        var manifest = ReadManifest();
        var hasStartup = HasStartupItem(StartupLists.AssembliesPath, StartupLists.HasAssembly);
        var hasMethod = HasStartupItem(StartupLists.MethodsPath, StartupLists.HasMethod);
        if (!File.Exists(Full(InstallManifest.RelativePath)) && !hasStartup && !hasMethod
            && BackedUpFiles() is { Count: 0 } backups && OwnFiles(manifest, payload, backups).Count == 0)
        {
            return new PatchState(PatchStatus.NotInstalled, null, []);
        }

        var problems = new List<string>();
        if (manifest == null)
        {
            problems.Add("インストール記録（install.json）がないか、読み込めません。");
        }
        else if (manifest.Unfinished)
        {
            problems.Add("前回の処理が、途中で終わっています。");
        }
        else if (manifest.Format <= InstallManifest.CurrentFormat)
        {
            foreach (var (name, hash) in manifest.Files)
            {
                if (!File.Exists(Full(name)))
                {
                    problems.Add($"ファイルがありません: {name}");
                }
                else if (!string.Equals(Payload.Sha256(Read(name)), hash, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"ファイルの内容が変わっています: {name}");
                }
            }
        }

        var filesAreFine = problems.Count == 0;
        if (!hasStartup || !hasMethod)
        {
            problems.Add("ゲームの起動設定から、日本語化の項目が外れています。");
        }

        return problems.Count > 0
            ? new PatchState(PatchStatus.Broken, manifest?.Version, problems, filesAreFine)
            : new PatchState(Compare(manifest!, payload), manifest!.Version, []);
    }

    private bool HasStartupItem(string name, Func<byte[], bool> has)
    {
        try
        {
            return File.Exists(Full(name)) && has(Read(name));
        }
        catch (FormatException e)
        {
            log.Warn($"{name} を読めません: {e.Message}");
            return false;
        }
    }

    /// <summary>このツールがファイルを置いたことのある名前。控えがあるのは、そこに置いたことがあるから。</summary>
    private static HashSet<string> KnownNames(InstallManifest? manifest, Payload payload, HashSet<string> backups) =>
        (manifest?.Files.Keys ?? Enumerable.Empty<string>()).Concat(payload.Files.Keys).Concat(backups).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>ゲームのフォルダに今あるファイルのうち、このツールが置いたもの。記録がなくても見分ける。</summary>
    private HashSet<string> OwnFiles(InstallManifest? manifest, Payload payload, HashSet<string> backups) =>
        KnownNames(manifest, payload, backups).Where(name => File.Exists(Full(name)) && IsOwnFile(name, manifest, payload))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 言語ファイルのフォルダにある、このツールの訳の写し。自分で直すために取った「ja - コピー.txt」「old_ja.txt」や、別の版だけにあったファイル。
    /// ゲームに付いている名前のものは、移すとゲームのファイルが欠けるので、中身がこのツールの訳でも触らない。
    /// </summary>
    private List<string> Copies(InstallManifest? manifest, Payload payload, HashSet<string> backups)
    {
        var folder = Full(Payload.LanguageFolder);
        var known = KnownNames(manifest, payload, backups);
        return !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, "*.txt")
            .Select(path => Payload.LanguageFolder + Path.GetFileName(path))
            .Where(name => !known.Contains(name) && !GameLanguageFiles.Contains(name) && IsCopy(Full(name)))
            .ToList();
    }

    /// <summary>もともと同じ場所にあった、利用者のファイルの控え。記録が失われても返せるように、控えのフォルダにあるものを見る。</summary>
    private HashSet<string> BackedUpFiles()
    {
        var folder = Full(InstallManifest.BackupFolder);
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        return files.Select(path => Payload.LanguageFolder + Path.GetFileName(path))
            .Where(name => Payload.IsLanguageFile(name) && !HasOwnMark(BackupOf(name)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private bool IsOwnFile(string name, InstallManifest? manifest, Payload payload)
    {
        if (IsInOwnFolder(name) || name.Equals(Payload.DllPath, StringComparison.OrdinalIgnoreCase))
        {
            return true; // このツールしか使わない名前
        }

        return HasOwnMark(Full(name))
            || (manifest?.Files.TryGetValue(name, out var installed) == true && Payload.Sha256(Read(name)) == installed)
            || (payload.Hashes.TryGetValue(name, out var bundled) && Payload.Sha256(Read(name)) == bundled);
    }

    private IReadOnlyList<string> ApplyCore(Payload payload, string? gameVersion)
    {
        CheckGame();
        log.Info($"日本語化を開始: v{payload.Version} → {GameDir}");
        DeleteTempFiles();
        var old = ReadManifest();
        var backups = BackedUpFiles();
        var ownFiles = OwnFiles(old, payload, backups);
        var copies = Copies(old, payload, backups);
        _ = EditStartupList(StartupLists.AssembliesPath, StartupLists.AddAssembly); // 想定と違う形なら、何も変えないうちに終える
        _ = EditStartupList(StartupLists.MethodsPath, StartupLists.AddMethod);
        var names = payload.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var foreign = names.Where(name => File.Exists(Full(name)) && !ownFiles.Contains(name)).ToList();

        // 途中で切れても続きから片付けられるように、「途中」の記録には、前の版のファイルも書いておく
        var manifest = new InstallManifest
        {
            Unfinished = true,
            Version = payload.Version,
            InstalledUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            GameVersion = gameVersion,
            PreviousSettings = old?.PreviousSettings,
            CreatedSettings = old?.CreatedSettings ?? false,
            Files = new SortedDictionary<string, string>(payload.Hashes.ToDictionary(), StringComparer.Ordinal),
        };
        foreach (var (name, hash) in old?.Files ?? [])
        {
            manifest.Files.TryAdd(name, hash);
        }

        var notes = new List<string>();
        var settings = new GameSettings(UserDataDir, log);

        // 修復や更新では、ゲームの中で選び直した言語を変えない
        var selectLanguage = old is null or { Unfinished: true };
        if (selectLanguage)
        {
            TrySettings(
                () =>
                {
                    var text = settings.ReadText();
                    if (SionText.GetLanguage(text ?? "") != GameSettings.Japanese) // 日本語なら、前の言語は今の設定からはわからない
                    {
                        manifest.PreviousSettings = text;
                        manifest.CreatedSettings = text == null;
                    }
                },
                () =>
                {
                    selectLanguage = false;
                    notes.Add("ゲームの設定ファイルを読み込めなかったため、言語は切り替えていません。\n" + GameSettings.HowToSelectJapanese);
                });
        }

        var transaction = new FileTransaction(log);
        try
        {
            // 記録を最初に書き、起動設定はファイルがそろってから変える。途中で電源が切れても、ゲームは起動でき、続きから直せる
            transaction.Write(Full(InstallManifest.RelativePath), manifest.ToBytes());
            foreach (var name in foreign)
            {
                KeepOldBackup(transaction, name);
                transaction.Write(BackupOf(name), Read(name), FileUtil.AttributesOf(Full(name)));
            }

            foreach (var (name, content) in payload.Files)
            {
                transaction.Write(Full(name), content);
            }

            foreach (var name in ownFiles.Union(backups, StringComparer.OrdinalIgnoreCase).Where(name => !names.Contains(name)))
            {
                TakeAway(transaction, name, ownFiles, backups); // 前の版だけにあったファイル
            }

            MoveCopies(transaction, copies, notes);

            // ここで読み直す。フォントなどを書いている間にランチャーが書き換えていても、古い内容に戻さない
            transaction.Write(Full(StartupLists.AssembliesPath), EditStartupList(StartupLists.AssembliesPath, StartupLists.AddAssembly));
            transaction.Write(Full(StartupLists.MethodsPath), EditStartupList(StartupLists.MethodsPath, StartupLists.AddMethod));
            if (selectLanguage)
            {
                TrySettings(
                    () => settings.SelectJapanese(transaction),
                    () => notes.Add("ゲームの言語を自動で切り替えられませんでした。\n" + GameSettings.HowToSelectJapanese));
            }

            manifest.Unfinished = false;
            manifest.Files = new SortedDictionary<string, string>(payload.Hashes.ToDictionary(), StringComparer.Ordinal);
            transaction.Write(Full(InstallManifest.RelativePath), manifest.ToBytes());
            var state = Inspect(payload);
            if (state.Status != PatchStatus.Installed)
            {
                throw new PatchException("書き込んだ内容の確認に失敗しました。\n" + string.Join("\n", state.Problems));
            }
        }
        catch (Exception e)
        {
            log.Error($"日本語化に失敗したため、変更を取り消します: {e.GetType().Name}: {e.Message}");
            ChangesLeft = !transaction.Rollback();
            throw;
        }

        transaction.DeleteUnusedFolders();
        DeleteEmptyOwnFolders();
        log.Info("日本語化が終わりました");
        return notes;
    }

    private IReadOnlyList<string> RestoreCore(Payload payload)
    {
        CheckGame();
        log.Info($"元に戻す処理を開始: {GameDir}");
        DeleteTempFiles();
        var old = ReadManifest();
        var backups = BackedUpFiles();
        var ownFiles = OwnFiles(old, payload, backups);
        var copies = Copies(old, payload, backups);
        _ = EditStartupList(StartupLists.AssembliesPath, StartupLists.RemoveAssembly); // 想定と違う形なら、何も変えないうちに終える
        _ = EditStartupList(StartupLists.MethodsPath, StartupLists.RemoveMethod);
        var notes = new List<string>();
        var settings = new GameSettings(UserDataDir, log);
        var transaction = new FileTransaction(log);
        try
        {
            if (old is { Unfinished: false, Format: <= InstallManifest.CurrentFormat })
            {
                old.Unfinished = true; // 途中で切れたあとに「修復する」を押したときは、言語も選び直す
                transaction.Write(Full(InstallManifest.RelativePath), old.ToBytes());
            }

            // 日本語化するときと同じく、書く直前に読み直す
            transaction.Write(Full(StartupLists.MethodsPath), EditStartupList(StartupLists.MethodsPath, StartupLists.RemoveMethod));
            transaction.Write(Full(StartupLists.AssembliesPath), EditStartupList(StartupLists.AssembliesPath, StartupLists.RemoveAssembly));
            foreach (var name in ownFiles.Union(backups, StringComparer.OrdinalIgnoreCase).Where(name => !IsInOwnFolder(name)))
            {
                TakeAway(transaction, name, ownFiles, backups);
            }

            MoveCopies(transaction, copies, notes);
            TrySettings(
                () => settings.Restore(transaction, old?.PreviousSettings, old?.CreatedSettings ?? false, File.Exists(Full(Payload.MainLanguageFile))),
                () => notes.Add("ゲームの言語の設定を戻せませんでした。このままだと、ゲームの百科事典の中身が表示されないことがあります。\nゲームの設定画面（Settings）の「Gameplay」にある「Language」で「English」などを選び、「Apply」を押してください。"));
            if (old?.CreatedSettings == true)
            {
                settings.DeleteEmptyFolders();
            }

            foreach (var name in ownFiles.Where(IsInOwnFolder))
            {
                transaction.Delete(Full(name));
            }

            // 途中で電源が切れても、もう一度「元に戻す」を押せるように、記録は最後に消す
            DeleteEmptyOwnFolders();
            transaction.Delete(Full(InstallManifest.RelativePath));
            var state = Inspect(payload);
            if (state.Status != PatchStatus.NotInstalled)
            {
                throw new PatchException("元に戻したあとの確認に失敗しました。\n" + string.Join("\n", state.Problems));
            }
        }
        catch (Exception e)
        {
            log.Error($"元に戻す処理に失敗したため、変更を取り消します: {e.GetType().Name}: {e.Message}");
            ChangesLeft = !transaction.Rollback();
            throw;
        }

        DeleteEmptyOwnFolders();
        if (Directory.Exists(OwnDir))
        {
            var left = Directory.GetFiles(OwnDir, "*", OwnTree).Select(path => Path.GetRelativePath(OwnDir, path)).ToList();
            log.Warn($"残ったフォルダ: {OwnDir}: {string.Join(", ", left)}");
            notes.Add(left.Count > 0
                ? $"ゲームのフォルダの「{Payload.OwnFolder}」に、もともとあった訳の控えか、このツールが置いたものではないファイルがあるため、フォルダを残しました。中身を確かめてから、不要なら削除してください。"
                : $"ゲームのフォルダに「{Payload.OwnFolder}」フォルダが残りました。不要なら削除してください。");
        }

        log.Info("元に戻しました");
        return notes;
    }

    /// <summary>ゲームの設定ファイルを扱う。失敗しても全体は続け、利用者に知らせるだけにする。</summary>
    private void TrySettings(Action action, Action whenFailed)
    {
        try
        {
            action();
        }
        catch (Exception e) when (IsSettingsError(e))
        {
            log.Warn($"ゲームの設定ファイルを扱えません: {e.Message}");
            whenFailed();
        }
    }

    /// <summary>このツールが置いたファイルを片付ける。もともと同じ場所にあったファイルの控えがあれば、そこに返す。</summary>
    private void TakeAway(FileTransaction transaction, string name, HashSet<string> ownFiles, HashSet<string> backups)
    {
        var isOwn = ownFiles.Contains(name);
        if (!backups.Contains(name))
        {
            if (isOwn)
            {
                transaction.Delete(Full(name));
            }

            return;
        }

        if (isOwn || !File.Exists(Full(name)))
        {
            transaction.Write(Full(name), File.ReadAllBytes(BackupOf(name)), FileUtil.AttributesOf(BackupOf(name)));
        }
        else
        {
            KeepOldBackup(transaction, name); // 日本語化したあとに、別のファイルが置かれている
        }

        transaction.Delete(BackupOf(name));
    }

    /// <summary>
    /// 元の場所には別のファイルがあって返せない控えを、名前を変えて残す。もともと利用者のファイルなので、消さない。
    /// </summary>
    private void KeepOldBackup(FileTransaction transaction, string name)
    {
        var backup = BackupOf(name);
        if (!File.Exists(backup))
        {
            return;
        }

        if (!File.ReadAllBytes(backup).AsSpan().SequenceEqual(Read(name)))
        {
            Keep(transaction, name, backup);
        }
    }

    /// <summary>
    /// 訳の写しを、控えのフォルダへ移す。置いたままだと、ゲームが両方を読んで訳が混ざる。利用者が作ったものかもしれないので、消さない。
    /// </summary>
    private void MoveCopies(FileTransaction transaction, List<string> copies, List<string> notes)
    {
        foreach (var name in copies)
        {
            Keep(transaction, name, Full(name));
            transaction.Delete(Full(name));
        }

        if (copies.Count > 0)
        {
            notes.Add($"訳の写し（{string.Join("、", copies.Select(Path.GetFileName))}）は、ゲームが読み込まないように、ゲームのフォルダの「{Payload.OwnFolder}\\backup」に移しました。");
        }
    }

    /// <summary>ファイルの内容を、控えのフォルダに、ほかと重ならない名前で残す。</summary>
    private void Keep(FileTransaction transaction, string name, string from)
    {
        var content = File.ReadAllBytes(from);
        for (var number = 1; ; number++)
        {
            var path = $"{BackupOf(name)}.old{number}";
            if (!File.Exists(path) || File.ReadAllBytes(path).AsSpan().SequenceEqual(content))
            {
                transaction.Write(path, content, FileUtil.AttributesOf(from));
                return;
            }
        }
    }

    private void CheckGame()
    {
        if (isGameRunning())
        {
            throw new GameRunningException();
        }

        var missing = GameLocator.MissingFiles(GameDir);
        if (missing.Count > 0)
        {
            log.Warn($"ゲームのファイルがありません: {string.Join(", ", missing)}");
            throw new PatchException(
                "ゲームのフォルダかファイルが見つかりません。\nCity of Gangsters がアンインストールされたか、移動した可能性があります。\nこのツールを起動し直してください。");
        }
    }

    private byte[] EditStartupList(string name, Func<byte[], byte[]> edit)
    {
        try
        {
            return edit(Read(name));
        }
        catch (FormatException e)
        {
            log.Error($"{name} の形が想定と違います: {e.Message}");
            throw new PatchException(
                $"ゲームの起動設定（{Path.GetFileName(name)}）の形が想定と違うため、処理できません。\n" +
                "Epic Games Launcher の「検証」でゲームのファイルを直してから、もう一度お試しください。",
                e);
        }
    }

    /// <summary>前回の処理が途中で終わったときの一時ファイルを片付ける。</summary>
    private void DeleteTempFiles()
    {
        var settingsFolder = Path.GetDirectoryName(new GameSettings(UserDataDir, log).FilePath)!;
        var folders = ChangedFolders.Select(Full).Append(settingsFolder).Where(Directory.Exists);
        var left = folders.SelectMany(folder => Directory.GetFiles(folder, "*" + FileUtil.TempSuffix))
            .Concat(Directory.Exists(OwnDir) ? Directory.GetFiles(OwnDir, "*" + FileUtil.TempSuffix, OwnTree) : []);
        foreach (var path in left)
        {
            log.Info($"一時ファイルを片付けます: {path}");
            FileUtil.TryDelete(path);
        }
    }

    private void DeleteEmptyOwnFolders()
    {
        if (!Directory.Exists(OwnDir))
        {
            return;
        }

        foreach (var folder in Directory.GetDirectories(OwnDir, "*", OwnTree).OrderByDescending(path => path.Length).Append(OwnDir))
        {
            FileTransaction.TryDeleteEmptyFolder(folder, log);
        }
    }

    /// <summary>
    /// Windows の「アクセスが拒否されました」には、権限がない場合と、ファイルが使用中の場合がある。
    /// 自分のファイルを試しに作ってみて区別し、管理者での再起動は役に立つときだけ勧められるようにする。
    /// </summary>
    private T Explained<T>(Func<T> work)
    {
        ChangesLeft = false;
        try
        {
            return work();
        }
        catch (Exception e) when (IsAccessDenied(e))
        {
            throw CanWrite() ? new FileInUseException(e) : new NoWriteAccessException(e);
        }
    }

    private bool CanWrite()
    {
        foreach (var folder in ChangedFolders.Select(Full))
        {
            var probe = Path.Combine(folder, Payload.OwnFolder + FileUtil.TempSuffix);
            try
            {
                File.WriteAllBytes(probe, []);
                File.Delete(probe);
            }
            catch (Exception e) when (FileUtil.IsIoError(e))
            {
                log.Warn($"書き込めないフォルダ: {folder}: {e.Message}");
                return false;
            }
        }

        return true;
    }
}
