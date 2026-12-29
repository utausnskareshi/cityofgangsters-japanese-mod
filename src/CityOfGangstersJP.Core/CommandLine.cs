using System.Text;

namespace CityOfGangstersJP.Core;

/// <summary>受け付けられない引数。説明は利用者に見せる日本語。</summary>
public sealed class CommandLineException(string message) : Exception(message);

/// <summary>
/// 引数。普段は使わない。管理者としての再起動と、動作確認のためにある。
/// <code>
///   --game-dir "フォルダ"       ランチャーの記録を使わず、このフォルダのゲームを対象にする
///   --user-data-dir "フォルダ"  ゲームの設定があるフォルダ (既定は LocalLow\SomaSim\City of Gangsters)
///   --apply | --restore | --status  画面を出さずに実行する
/// </code>
/// </summary>
public sealed record CommandLine(string? Command, string? GameDir, string? UserDataDir)
{
    public const string ApplyCommand = "--apply";
    public const string RestoreCommand = "--restore";
    public const string StatusCommand = "--status";
    public const string GameDirOption = "--game-dir";
    public const string UserDataDirOption = "--user-data-dir";

    // 終了コード
    public const int Success = 0;
    public const int Failed = 1;
    public const int GameNotFound = 2;
    public const int PayloadBroken = 3;
    public const int AlreadyRunning = 5;
    public const int BadArguments = 64;

    public bool Quiet => Command != null;

    /// <summary>--status の終了コード。</summary>
    public static int ExitCodeFor(PatchStatus status) => status switch
    {
        PatchStatus.NotInstalled => 0,
        PatchStatus.Installed => 10,
        PatchStatus.Outdated => 11,
        PatchStatus.Broken => 12,
        PatchStatus.Newer => 13,
        _ => Failed,
    };

    /// <exception cref="CommandLineException">知らない引数や、値のない引数がある。</exception>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        string? command = null, gameDir = null, userDataDir = null;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case ApplyCommand or RestoreCommand or StatusCommand when command == null:
                    command = args[i];
                    break;
                case GameDirOption when gameDir == null:
                    gameDir = Folder(args, ref i);
                    break;
                case UserDataDirOption when userDataDir == null:
                    userDataDir = Folder(args, ref i);
                    break;
                default:
                    throw new CommandLineException($"この引数は使えません: {args[i]}");
            }
        }

        return new CommandLine(command, gameDir, userDataDir);
    }

    /// <summary>画面を出さない実行を頼んでいるか (引数に誤りがあるときに、待たされる窓を出さないため)。</summary>
    public static bool AsksForCommand(IEnumerable<string> args) =>
        args.SelectMany(arg => arg.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            .Any(word => word is ApplyCommand or RestoreCommand or StatusCommand);

    /// <summary>引数を1本の文字列にする。<see cref="Parse"/> で同じ内容に戻る。</summary>
    public static string Join(IEnumerable<string> args) => string.Join(' ', args.Select(Quote));

    public static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            return arg;
        }

        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            quoted.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes).Append(c);
            backslashes = 0;
        }

        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    private static string Folder(IReadOnlyList<string> args, ref int i)
    {
        var option = args[i];
        if (++i >= args.Count || args[i].StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(args[i]))
        {
            throw new CommandLineException($"{option} の後にフォルダを指定してください。");
        }

        // "D:\Games\" のように最後が \ だと、後ろの引数まで1つにつながってしまう
        return args[i].Contains('"')
            ? throw new CommandLineException($"{option} のフォルダの最後の \\ を消してください（例: \"D:\\Games\\CityofGangsters\"）。")
            : args[i];
    }
}
