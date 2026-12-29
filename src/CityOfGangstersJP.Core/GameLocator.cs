using System.Text.Json;

namespace CityOfGangstersJP.Core;

/// <summary>見つかったゲーム。</summary>
/// <param name="Version">ランチャーの記録にあるバージョン。わからなければ null。</param>
/// <param name="FoundBy">どの記録から見つけたか (ログ用)。</param>
public sealed record GameInstall(string Directory, string? Version, string FoundBy);

/// <summary>探した結果。Game と Unfinished の両方が null なら、インストールされていない。</summary>
/// <param name="Unfinished">インストールや更新の途中と記録されているフォルダ。</param>
public sealed record GameSearch(GameInstall? Game, string? Unfinished);

/// <summary>
/// Epic Games Launcher の記録から City of Gangsters を探す。新旧どちらのランチャーにも対応する。
/// <list type="number">
/// <item>新しいランチャー: %LOCALAPPDATA%\com.epicgames.eglv2\installations.jsonl (場所はレジストリの AppDataPath)</item>
/// <item>従来のランチャー: %PROGRAMDATA%\Epic\EpicGamesLauncher\Data\Manifests\*.item</item>
/// <item>従来のランチャー: %PROGRAMDATA%\Epic\UnrealEngineLauncher\LauncherInstalled.dat</item>
/// </list>
/// 記録が残っていてもフォルダが消えていることがあるので、ゲームのファイルが実際にあるかも確かめる。
/// </summary>
public static class GameLocator
{
    public const string ExeName = "CoG.exe";

    // Epic Games Store での City of Gangsters の番号
    private const string Namespace = "e33138cc2b964d38a42a812b83b6507e";
    private const string ItemId = "6b06cffad08e4f47a8200e06e7fe6101";
    private const string ArtifactId = "002b00085aeb49b1a3f3c42e3f918f2f";

    private const string LauncherKey = @"SOFTWARE\Epic Games\EpicGamesLauncher";
    private const string InstallationsFile = "installations.jsonl";

    /// <summary>ゲームのフォルダなら必ずあるファイル。</summary>
    private static readonly string[] RequiredFiles =
    [
        ExeName,
        StartupLists.AssembliesPath,
        StartupLists.MethodsPath,
        "CoG_Data/Managed/Assembly-CSharp.dll",
        "CoG_Data/StreamingAssets/Loc/en.txt",
    ];

    private sealed record Entry(string? Directory, string? Version, bool Complete, string Source);

    public static GameSearch Find(ISystemPaths system, ILog log)
    {
        // 先の記録で「途中」のフォルダは、あとの記録に「完了」と残っていても採用しない
        // (従来のランチャーの LauncherInstalled.dat には、更新中のゲームも載ったままになる)
        var unfinished = new List<string>();
        foreach (var source in Sources(system, log))
        {
            var entries = source.ToList();
            foreach (var entry in entries)
            {
                log.Info($"記録あり: {entry.Directory ?? "(フォルダ不明)"} / バージョン {entry.Version ?? "?"} / {(entry.Complete ? "完了" : "途中")} / {entry.Source}");
            }

            foreach (var entry in entries.Where(entry => entry.Complete && !string.IsNullOrWhiteSpace(entry.Directory)))
            {
                if (Inspect(entry.Directory!, entry.Version, entry.Source, log) is not { } game)
                {
                    continue;
                }

                if (!unfinished.Any(folder => SameFolder(folder, game.Directory)))
                {
                    return new GameSearch(game, null);
                }

                log.Warn($"インストールか更新の途中とも記録されているため、採用しません: {game.Directory}");
            }

            unfinished.AddRange(entries.Where(entry => !entry.Complete && !string.IsNullOrWhiteSpace(entry.Directory)).Select(entry => entry.Directory!));
        }

        return new GameSearch(null, unfinished.FirstOrDefault());
    }

    /// <summary>ランチャーが、そのフォルダのゲームを更新している途中か。記録が食い違うときは、探すときと同じく先の記録を信じる。</summary>
    public static bool IsUpdating(string directory, ISystemPaths system, ILog log)
    {
        var records = Sources(system, log)
            .Select(source => source.Where(entry => entry.Directory is { } folder && SameFolder(folder, directory)).ToList())
            .FirstOrDefault(entries => entries.Count > 0);
        return records != null && records.TrueForAll(entry => !entry.Complete);
    }

    /// <summary>そのフォルダにゲームがあれば返す。</summary>
    public static GameInstall? Inspect(string directory, string? version, string foundBy, ILog log)
    {
        if (Normalize(directory) is not { } full)
        {
            log.Warn($"フォルダの書き方が正しくありません: {directory}");
            return null;
        }

        var missing = MissingFiles(full);
        if (missing.Count > 0)
        {
            log.Warn($"ゲームのファイルがありません: {full}: {string.Join(", ", missing)}");
            return null;
        }

        return new GameInstall(full, version, foundBy);
    }

    public static IReadOnlyList<string> MissingFiles(string directory) =>
        RequiredFiles.Where(name => !File.Exists(Path.Combine(directory, name))).ToList();

    /// <summary>ランチャーの記録。信頼できる順。</summary>
    private static IEnumerable<IEnumerable<Entry>> Sources(ISystemPaths system, ILog log) =>
        [NewLauncher(system, log), OldManifests(system, log), OldInstalledList(system, log)];

    /// <summary>
    /// 新しいランチャー。1行に1件の JSON を書き足していく形式で、同じ installationId では最後の行が今の状態。
    /// </summary>
    private static IEnumerable<Entry> NewLauncher(ISystemPaths system, ILog log)
    {
        var folders = new[]
        {
            system.ReadRegistry(@"HKCU\" + LauncherKey, "AppDataPath"),
            Path.Combine(system.LocalAppData, "com.epicgames.eglv2"),
        };
        foreach (var folder in Distinct(folders))
        {
            // 書き換えの途中で読めないときのために、ランチャーが残している1つ前の内容も見る
            foreach (var path in new[] { InstallationsFile, InstallationsFile + ".prev" }.Select(name => Path.Combine(folder, name)))
            {
                if (ReadText(path, log) is not { } text)
                {
                    continue;
                }

                var latest = new Dictionary<string, Entry?>(StringComparer.OrdinalIgnoreCase);
                var readable = false;
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (Parse(line) is not { ValueKind: JsonValueKind.Object } item)
                    {
                        log.Warn($"読めない行を飛ばします: {path}");
                        continue;
                    }

                    readable = true;
                    var id = Text(item, "installationId");
                    if (id == null)
                    {
                        continue; // 1行目の見出し
                    }

                    if (IsTrue(item, "deleted"))
                    {
                        latest[id] = null;
                    }
                    else if (IsThisGame(Text(item, "namespace"), Text(item, "itemId"), Text(item, "artifactId")))
                    {
                        latest[id] = new Entry(Text(item, "dir"), Text(item, "version"), IsTrue(item, "complete"), path);
                    }
                }

                if (readable)
                {
                    foreach (var entry in latest.Values.OfType<Entry>())
                    {
                        yield return entry;
                    }

                    break;
                }
            }
        }
    }

    /// <summary>従来のランチャー。ゲームごとに1つの .item ファイルがある。</summary>
    private static IEnumerable<Entry> OldManifests(ISystemPaths system, ILog log)
    {
        var data = system.ReadRegistry(@"HKLM\" + LauncherKey, "AppDataPath");
        var folders = new[]
        {
            data == null ? null : Path.Combine(data, "Manifests"),
            system.ReadRegistry(@"HKCU\SOFTWARE\Epic Games\EOS", "ModSdkMetadataDir"),
            Path.Combine(system.ProgramData, "Epic", "EpicGamesLauncher", "Data", "Manifests"),
        };
        foreach (var folder in Distinct(folders))
        {
            string[] files;
            try
            {
                files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.item") : [];
            }
            catch (Exception e) when (FileUtil.IsIoError(e))
            {
                log.Warn($"読めないフォルダを飛ばします: {folder}: {e.Message}");
                continue;
            }

            foreach (var path in files.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (ReadText(path, log) is { } text && Parse(text) is { ValueKind: JsonValueKind.Object } item &&
                    IsThisGame(Text(item, "CatalogNamespace"), Text(item, "CatalogItemId"), Text(item, "AppName")))
                {
                    yield return new Entry(
                        Text(item, "InstallLocation"), Text(item, "AppVersionString"), !IsTrue(item, "bIsIncompleteInstall"), path);
                }
            }
        }
    }

    /// <summary>従来のランチャー。インストール済みの一覧が1つのファイルに入っている。</summary>
    private static IEnumerable<Entry> OldInstalledList(ISystemPaths system, ILog log)
    {
        var path = Path.Combine(system.ProgramData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
        if (ReadText(path, log) is not { } text || Parse(text) is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("InstallationList", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var item in list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object))
        {
            if (IsThisGame(Text(item, "NamespaceId"), Text(item, "ItemId"), Text(item, "AppName") ?? Text(item, "ArtifactId")))
            {
                yield return new Entry(Text(item, "InstallLocation"), Text(item, "AppVersion"), true, path);
            }
        }
    }

    private static string? Normalize(string directory)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory.Trim()));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool SameFolder(string recorded, string full) => string.Equals(Normalize(recorded), full, StringComparison.OrdinalIgnoreCase);

    private static bool IsThisGame(string? space, string? item, string? artifact) =>
        Same(artifact, ArtifactId) || (Same(space, Namespace) && Same(item, ItemId));

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string? Text(JsonElement item, string name)
    {
        try
        {
            return item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null; // 「\ud800」だけのような、文字にできない書き方
        }
    }

    private static bool IsTrue(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static JsonElement? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadText(string path, ILog log)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var reader = new StreamReader(new MemoryStream(FileUtil.ReadShared(path)), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (FileUtil.IsIoError(e))
        {
            log.Warn($"読めないファイルを飛ばします: {path}: {e.Message}");
            return null;
        }
    }

    private static IEnumerable<string> Distinct(IEnumerable<string?> folders) =>
        folders.Where(folder => !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder))
            .Select(folder => Normalize(folder!)).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase);
}
