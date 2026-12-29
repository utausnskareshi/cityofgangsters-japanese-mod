using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using CityOfGangstersJP.Core;

namespace CityOfGangstersJP.Patcher;

/// <summary>
/// 起動時の処理。ゲームを探して、見つかれば画面を出し、なければその旨を知らせて終了する。
/// ツールは同時に1つだけ動く。引数と終了コードは <see cref="CommandLine"/> を参照。
/// </summary>
public partial class App : Application
{
    internal const string Title = "City of Gangsters 日本語化パッチ";
    private const string InstanceName = @"Local\CityOfGangstersJP.Patcher";
    private const string LogName = "CityOfGangstersJP-patcher.log";
    private const int ErrorCancelled = 1223; // Windows の番号で「利用者が取り消した」
    private static readonly TimeSpan InstanceWait = TimeSpan.FromSeconds(2);

    private Mutex? instance;
    private bool quiet;
    private bool refused;

    internal static FileLog Log { get; private set; } = null!;

    internal static Payload Payload { get; private set; } = null!;

    internal static GameInstall Game { get; private set; } = null!;

    /// <summary>ゲームの設定があるフォルダ。</summary>
    internal static string UserDataDir { get; private set; } = "";

    /// <summary>動作を確認したバージョンのゲームか。</summary>
    internal static bool IsTestedGame { get; private set; }

    private static string? testedStamp;

    /// <summary>動作を確認したバージョンかどうかを調べる。ツールを開いている間にゲームが更新されたときは、調べ直す。</summary>
    internal static void CheckGameVersion()
    {
        var stamp = TestedGame.Stamp(Game.Directory);
        if (stamp != testedStamp)
        {
            testedStamp = stamp;
            IsTestedGame = TestedGame.Matches(Game.Directory, Log);
        }
    }

    internal static new App Current => (App)Application.Current;

    internal static PatchEngine CreateEngine() => new(Game.Directory, UserDataDir, Log);

    /// <summary>ツールを開いている間に、ランチャーがゲームの更新を始めたか。</summary>
    internal static bool IsGameUpdating() => GameLocator.IsUpdating(Game.Directory, new WindowsPaths(), Log);

    /// <summary>管理者として起動し直す。対象のゲームと設定のフォルダは、今と同じものを引き継ぐ。</summary>
    /// <returns>起動できたら true。このツールは終了してよい。確認の画面で「いいえ」が選ばれたら false。</returns>
    /// <exception cref="PatchException">起動できない。</exception>
    internal bool RestartElevated()
    {
        var args = CommandLine.Join([CommandLine.GameDirOption, Game.Directory, CommandLine.UserDataDirOption, UserDataDir]);
        ReleaseInstance(); // 新しいほうが起動できるように、先に手放す
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("ツールの場所がわかりません");
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            Log.Info("管理者として起動し直しました");
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Warn($"管理者として起動できません: {e.Message}");
            TakeInstance(TimeSpan.Zero);
            if (e is Win32Exception { NativeErrorCode: ErrorCancelled })
            {
                return false;
            }

            // 別の利用者の管理者で起動すると、その人の設定を切り替えることになる
            throw new PatchException(
                "管理者として起動し直せませんでした。\nツールを閉じて、CityOfGangstersJP.exe を右クリックし、「管理者として実行」を選んでください。\n" +
                $"日本語化したあともゲームが英語のままなら、{GameSettings.HowToSelectJapanese}",
                e);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log = new FileLog(Path.Combine(Path.GetTempPath(), LogName));
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error($"処理されない例外: {args.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error($"見落とされた例外: {args.Exception}");
            args.SetObserved();
        };

        try
        {
            Start(e.Args);
        }
        catch (Exception ex)
        {
            Fatal(ex);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (MainWindow is MainWindow { IsBusy: true })
        {
            e.Cancel = true; // ファイルの処理は数秒で終わるので、終わるまで待ってもらう
        }

        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ReleaseInstance();
        Log?.Info($"終了コード {e.ApplicationExitCode}");
        Log?.Dispose();
        if (refused && Log != null && !string.Equals(Path.GetFileName(Log.Path), LogName, StringComparison.OrdinalIgnoreCase))
        {
            // 二重起動を断っただけの、別名のログは残さない
            try
            {
                File.Delete(Log.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 消せなくても困らない
            }
        }

        base.OnExit(e);
    }

    /// <summary>先に起動しているツールの画面を前に出す。</summary>
    private static bool ActivateOtherCopy()
    {
        using var current = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName(current.ProcessName);
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.Id != current.Id && process.MainWindowHandle != IntPtr.Zero && NativeMethods.BringToFront(process.MainWindowHandle))
                    {
                        return true;
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception)
                {
                    // 終了したばかりか、別のユーザーのもの
                }
            }

            return false;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static int RunCommand(string command)
    {
        try
        {
            var engine = CreateEngine();
            IReadOnlyList<string> notes = command switch
            {
                CommandLine.ApplyCommand => engine.Apply(Payload, Game.Version),
                CommandLine.RestoreCommand => engine.Restore(Payload),
                _ => [],
            };
            foreach (var note in notes)
            {
                Log.Warn(note.ReplaceLineEndings(" "));
            }

            var state = engine.GetState(Payload);
            Log.Info($"状態: {state.Status} {state.InstalledVersion} {string.Join(" / ", state.Problems)}");
            return command switch
            {
                CommandLine.StatusCommand => CommandLine.ExitCodeFor(state.Status),
                CommandLine.ApplyCommand => state.Status == PatchStatus.Installed ? CommandLine.Success : CommandLine.Failed,
                _ => state.Status == PatchStatus.NotInstalled ? CommandLine.Success : CommandLine.Failed,
            };
        }
        catch (Exception ex)
        {
            Log.Error($"{command} に失敗: {ex}");
            return CommandLine.Failed;
        }
    }

    private void Start(string[] args)
    {
        Log.Info($"{Title} v{Payload.VersionOf(typeof(App).Assembly)} / 引数: {CommandLine.Join(args)}");
        CommandLine options;
        try
        {
            options = CommandLine.Parse(args);
        }
        catch (CommandLineException ex)
        {
            quiet = CommandLine.AsksForCommand(args);
            Fail($"{ex.Message}\n\n使い方: CityOfGangstersJP.exe [--game-dir フォルダ] [--user-data-dir フォルダ] [--apply | --restore | --status]", CommandLine.BadArguments);
            return;
        }

        quiet = options.Quiet;
        if (!TakeInstance(InstanceWait))
        {
            refused = true;
            if (quiet || !ActivateOtherCopy())
            {
                Fail("このツールはすでに起動しています。\n開いているウィンドウをお使いください。", CommandLine.AlreadyRunning);
            }
            else
            {
                Log.Info("すでに起動しているツールの画面を前に出しました");
                Shutdown(CommandLine.AlreadyRunning);
            }

            return;
        }

        try
        {
            Payload = Payload.FromAssembly(typeof(App).Assembly);
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Fail("日本語化のデータを読み込めませんでした。ダウンロードしたファイルが壊れている可能性があります。\nもう一度ダウンロードしてください。", CommandLine.PayloadBroken);
            return;
        }

        if (FindGame(options) is not { } game)
        {
            return;
        }

        Game = game;
        CheckGameVersion();
        Log.Info($"ゲーム: {game.Directory} / バージョン {game.Version ?? "?"} / {game.FoundBy} / {(IsTestedGame ? "確認済みの内容" : "確認していない内容")}");
        if (options.Command != null)
        {
            Shutdown(RunCommand(options.Command));
            return;
        }

        Theme.Apply(Resources);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    /// <summary>対象のゲームを決める。なければ知らせて終了し、null を返す。</summary>
    private GameInstall? FindGame(CommandLine options)
    {
        string? gameDir;
        try
        {
            gameDir = options.GameDir == null ? null : Path.GetFullPath(options.GameDir);
            UserDataDir = options.UserDataDir == null ? GameSettings.DefaultDirectory() : Path.GetFullPath(options.UserDataDir);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Fail($"フォルダの指定が正しくありません。\n{ex.Message}", CommandLine.BadArguments);
            return null;
        }

        if (gameDir != null)
        {
            var given = GameLocator.Inspect(gameDir, version: null, foundBy: CommandLine.GameDirOption, Log);
            if (given == null)
            {
                Fail($"指定されたフォルダに City of Gangsters が見つかりませんでした。\n{gameDir}", CommandLine.GameNotFound);
            }

            return given;
        }

        var (game, unfinished) = GameLocator.Find(new WindowsPaths(), Log);
        if (game == null)
        {
            Fail(
                unfinished != null
                    ? $"City of Gangsters のインストールか更新が、まだ終わっていません。\n{unfinished}\n\nEpic Games Launcher で完了してから、もう一度このツールを起動してください。\nツールを終了します。"
                    : "Epic Games 版の City of Gangsters がインストールされていません。\n\nEpic Games Launcher でゲームをインストールしてから、もう一度このツールを起動してください。\nツールを終了します。",
                CommandLine.GameNotFound);
        }

        return game;
    }

    /// <summary>ツールを1つしか動かさないための目印を取る。</summary>
    private bool TakeInstance(TimeSpan wait)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(false, InstanceName);
        }
        catch (UnauthorizedAccessException)
        {
            return false; // 管理者として動いているツールが持っている
        }
        catch (WaitHandleCannotBeOpenedException e)
        {
            Log.Warn($"二重起動を防ぐ目印を使えません: {e.Message}");
            return true;
        }

        try
        {
            if (!mutex.WaitOne(wait))
            {
                mutex.Dispose();
                return false;
            }
        }
        catch (AbandonedMutexException)
        {
            Log.Warn("前回のツールは途中で終了していました"); // 目印はこちらのものになっている
        }

        instance = mutex;
        return true;
    }

    private void ReleaseInstance()
    {
        if (instance == null)
        {
            return;
        }

        try
        {
            instance.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // このスレッドのものではない。閉じるだけでよい。
        }

        instance.Dispose();
        instance = null;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (!quiet && MainWindow is MainWindow { IsLoaded: true } window)
        {
            Log.Error($"予期しない問題: {e.Exception}");
            window.ShowUnexpectedError();
            return;
        }

        Fatal(e.Exception);
    }

    private void Fatal(Exception ex)
    {
        Log.Error($"予期しない問題: {ex}");
        if (!quiet)
        {
            MessageBox.Show(
                $"予期しない問題が発生したため、ツールを終了します。\n\n詳しくはログを確認してください:\n{Log.Path}",
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        Shutdown(CommandLine.Failed);
    }

    private void Fail(string message, int exitCode)
    {
        Log.Warn($"終了 ({exitCode}): {message.ReplaceLineEndings(" ")}");
        if (!quiet)
        {
            MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        Shutdown(exitCode);
    }
}
