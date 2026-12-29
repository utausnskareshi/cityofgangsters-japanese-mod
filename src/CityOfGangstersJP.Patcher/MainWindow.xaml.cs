using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CityOfGangstersJP.Core;

namespace CityOfGangstersJP.Patcher;

public partial class MainWindow : Window
{
    private const string PageUrl = "https://github.com/utausnskareshi/cityofgangsters-japanese-mod";
    private const int MaxProblemsShown = 5;
    private const string LogHint = "詳しくは「ログを開く」から確認できます。";
    private const string LanguageHint = "ゲームが英語で表示される場合は、" + GameSettings.HowToSelectJapanese;

    /// <summary>ボタンの働きが変わってから、押されたことを認めるまでの間。</summary>
    private static readonly TimeSpan TimeToNotice = TimeSpan.FromMilliseconds(700);

    private static readonly Color Gray = Color.FromRgb(0x80, 0x80, 0x80);
    private static readonly Color Green = Color.FromRgb(0x2E, 0x8B, 0x57);
    private static readonly Color Orange = Color.FromRgb(0xC0, 0x7A, 0x00);
    private static readonly Color Red = Color.FromRgb(0xC0, 0x39, 0x2B);

    private PatchState state = new(PatchStatus.NotInstalled, null, []);
    private string? loggedState;
    private Operation? primaryAction;
    private Operation? secondaryAction;
    private long actionsChanged;

    public MainWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        VersionText.Text = $"非公式ファン翻訳（AI翻訳）  v{App.Payload.Version}";
        GamePathText.Text = App.Game.Directory;
        Refresh();

        // 画面が後ろにある間に、ゲームが起動・更新・削除されているかもしれない
        Activated += (_, _) =>
        {
            if (IsBusy)
            {
                return;
            }

            var shown = primaryAction;
            Refresh();
            if (primaryAction != shown)
            {
                actionsChanged = Stopwatch.GetTimestamp();
            }
        };
    }

    private enum Operation { Apply, Restore }

    /// <summary>日本語化や復元の処理中か。この間は画面を閉じられない。</summary>
    internal bool IsBusy { get; private set; }

    internal void ShowUnexpectedError()
    {
        try
        {
            ShowMessage($"予期しない問題が発生しました。\n\n{LogHint}", MessageBoxImage.Error);
            if (!IsBusy)
            {
                Refresh();
            }
        }
        catch (Exception e)
        {
            App.Log.Error($"エラーの表示に失敗: {e}");
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WatchTheme);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (IsBusy)
        {
            // 裏で動いている処理が、途中で切れてしまうのを防ぐ
            e.Cancel = true;
            ShowMessage("処理中です。終わるまでお待ちください。", MessageBoxImage.Information);
        }

        base.OnClosing(e);
    }

    private static string DoneMessage(Operation action, PatchState before)
    {
        if (action == Operation.Restore)
        {
            return "元に戻しました。\n\n日本語化する前の状態に戻っています。";
        }

        var payload = App.Payload.Version;
        return before.Status switch
        {
            PatchStatus.NotInstalled =>
                "日本語化しました。\n\nゲームを起動すると日本語で表示されます。\n言語は、ゲームの設定画面でいつでも切り替えられます。",
            PatchStatus.Outdated when IsSameVersion(before) => $"このツールの内容で入れ直しました。\n\n{LanguageHint}",
            PatchStatus.Outdated => $"v{payload} に更新しました。\n\n{LanguageHint}",
            PatchStatus.Newer or PatchStatus.Broken when IsNewer(before) => $"v{payload} に戻しました。\n\n{LanguageHint}",
            _ => $"修復しました。\n\n{LanguageHint}",
        };
    }

    private static bool IsSameVersion(PatchState state) =>
        state.InstalledVersion != null && PatchEngine.CompareVersions(state.InstalledVersion, App.Payload.Version) == 0;

    private static bool IsNewer(PatchState state) =>
        state.Status == PatchStatus.Newer ||
        (state.InstalledVersion != null && PatchEngine.CompareVersions(state.InstalledVersion, App.Payload.Version) > 0);

    private static string Describe(PatchState state) =>
        $"{state.Status} {state.InstalledVersion} {string.Join(" / ", state.Problems)}";

    /// <summary>ファイル・フォルダ・ウェブページを開く。開くプログラムが決まっていないファイルは、エクスプローラーで示す。</summary>
    private static void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception e) when (File.Exists(path))
        {
            App.Log.Warn($"開けません: {path}: {e.Message}");
            // 名前だけだと、今いるフォルダにある同じ名前のプログラムが動いてしまうことがある
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, $"/select,{CommandLine.Quote(path)}") { UseShellExecute = true })?.Dispose();
        }
    }

    private IntPtr WatchTheme(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is NativeMethods.WmSysColorChange or NativeMethods.WmSettingChange or NativeMethods.WmThemeChanged)
        {
            // WPF 自身が変更を処理したあとに行う
            Dispatcher.InvokeAsync(() => Theme.Apply(Application.Current.Resources), DispatcherPriority.Background);
        }

        return IntPtr.Zero;
    }

    /// <summary>今の状態を調べ直して、画面に出す。</summary>
    private void Refresh()
    {
        App.CheckGameVersion();
        state = App.CreateEngine().GetState(App.Payload);
        var described = Describe(state);
        if (described != loggedState)
        {
            App.Log.Info($"状態: {described}");
            loggedState = described;
        }

        var installed = $"日本語化済み（v{state.InstalledVersion}）";
        var payload = App.Payload.Version;
        var details = new List<string>();
        var warning = false;
        (primaryAction, secondaryAction) = (Operation.Restore, Operation.Apply);
        switch (state.Status)
        {
            case PatchStatus.NotInstalled:
                SetStatus(Gray, "日本語化されていません");
                (primaryAction, secondaryAction) = (Operation.Apply, null);
                break;
            case PatchStatus.Installed:
                SetStatus(Green, installed);
                SecondaryButton.Content = "修復する（入れ直す）";
                break;
            case PatchStatus.Outdated when IsSameVersion(state):
                SetStatus(Orange, $"{installed}／ ファイルの内容がこのツールと異なります");
                SecondaryButton.Content = "このツールの内容で入れ直す";
                break;
            case PatchStatus.Outdated:
                SetStatus(Orange, $"{installed}／ このツールで v{payload} に更新できます");
                SecondaryButton.Content = $"v{payload} に更新する";
                break;
            case PatchStatus.Newer:
                SetStatus(Green, installed);
                SecondaryButton.Content = $"v{payload} に戻す（古いバージョン）";
                details.Add($"このツール（v{payload}）より新しいバージョンが入っています。\n修復や更新には、新しいバージョンのツールを使ってください。");
                break;
            case PatchStatus.Broken:
                warning = true;
                SetStatus(state.ResetByGame ? Orange : Red, state.ResetByGame ? "日本語化が外れています" : "日本語化の状態が不完全です");
                if (IsNewer(state))
                {
                    // 修復すると古い版になってしまうので、勧めはしない
                    SecondaryButton.Content = $"v{payload} で入れ直す（古いバージョン）";
                }
                else
                {
                    (primaryAction, secondaryAction) = (Operation.Apply, Operation.Restore);
                    SecondaryButton.Content = "元に戻す";
                }

                if (state.ResetByGame)
                {
                    details.Add("ゲームの更新か「検証」で、日本語化の設定が元に戻ったようです。「修復する」を押すと、もう一度日本語になります。");
                }
                else
                {
                    details.AddRange(state.Problems.Take(MaxProblemsShown));
                    if (state.Problems.Count > MaxProblemsShown)
                    {
                        details.Add($"…ほか {state.Problems.Count - MaxProblemsShown} 件（{LogHint}）");
                    }
                }

                if (IsNewer(state))
                {
                    details.Add($"このツール（v{payload}）より新しいバージョン（v{state.InstalledVersion}）が入っています。修復には、新しいバージョンのツールを使ってください。");
                }

                break;
        }

        if (GameLocator.MissingFiles(App.Game.Directory).Count > 0)
        {
            SetStatus(Red, "ゲームが見つかりません");
            details = ["City of Gangsters がアンインストールされたか、移動した可能性があります。\nこのツールを起動し直してください。"];
            (primaryAction, secondaryAction, warning) = (null, null, true);
        }
        else if (!App.IsTestedGame)
        {
            details.Add($"ゲームのファイルが、動作を確認したバージョン（{TestedGame.Version}）と異なります。\n日本語化はできますが、一部が英語で表示されることがあります。");
        }

        PrimaryButton.Content = primaryAction == Operation.Restore ? "元に戻す"
            : state.Status == PatchStatus.Broken ? "修復する"
            : "日本語化する";
        PrimaryButton.IsEnabled = primaryAction != null && !IsBusy;
        SecondaryButton.Visibility = secondaryAction != null ? Visibility.Visible : Visibility.Collapsed;
        DetailText.Text = string.Join("\n", details);
        DetailText.Visibility = details.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailText.SetResourceReference(TextBlock.ForegroundProperty, warning ? "Warning" : "SubInk");
    }

    private void SetStatus(Color color, string text)
    {
        StatusDot.Fill = new SolidColorBrush(color);
        StatusText.Text = text;
    }

    private async void PrimaryButton_Click(object sender, RoutedEventArgs e) => await Run(primaryAction);

    private async void SecondaryButton_Click(object sender, RoutedEventArgs e) => await Run(secondaryAction);

    private async Task Run(Operation? action)
    {
        if (action == null || IsBusy)
        {
            return;
        }

        if (Stopwatch.GetElapsedTime(actionsChanged) < TimeToNotice)
        {
            // 後ろにあった画面のボタンを直接押したら、押す直前にボタンの働きが変わった。見えていたのと違うことはしない
            App.Log.Info("画面の表示が変わったばかりなので、ボタンを押し直してもらいます");
            return;
        }

        var engine = App.CreateEngine();
        if (engine.GameRunning)
        {
            ShowMessage(new GameRunningException().Message, MessageBoxImage.Information);
            return;
        }

        if (App.IsGameUpdating())
        {
            ShowMessage(
                "City of Gangsters のインストールか更新が、まだ終わっていません。\nEpic Games Launcher で完了してから、もう一度お試しください。",
                MessageBoxImage.Information);
            return;
        }

        var before = state;
        App.Log.Info($"{(action == Operation.Apply ? "日本語化・修復" : "元に戻す")}のボタン / 状態: {Describe(before)}");
        IReadOnlyList<string> notes;
        SetBusy(true);
        try
        {
            notes = await Task.Run(() => action == Operation.Apply ? engine.Apply(App.Payload, App.Game.Version) : engine.Restore(App.Payload));
        }
        catch (Exception ex)
        {
            App.Log.Error($"失敗: {ex}");
            SetBusy(false);
            Refresh();
            if (ex is NoWriteAccessException && !Environment.IsPrivilegedProcess)
            {
                OfferElevation();
                return;
            }

            var text = ErrorText.Describe(ex);
            if (ex is not GameRunningException)
            {
                var result = engine.ChangesLeft
                    ? "\n\n変更の一部を取り消せませんでした。原因を取り除いてから、「修復する」か「元に戻す」を押してください。"
                    : Describe(state) == Describe(before) ? "\n\nゲームのフォルダは、処理を始める前の状態のままです。" : "";
                text = $"処理に失敗しました。\n\n{text}{result}\n\n{LogHint}";
            }

            ShowMessage(text, ex is GameRunningException ? MessageBoxImage.Information : MessageBoxImage.Error);
            return;
        }

        SetBusy(false);
        Refresh();
        var message = DoneMessage(action.Value, before);
        if (notes.Count > 0)
        {
            message += "\n\n" + string.Join("\n", notes);
        }

        ShowMessage(message, notes.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void OfferElevation()
    {
        var answer = MessageBox.Show(
            this,
            "ゲームのフォルダに書き込む権限がありません。\n管理者として起動し直しますか？\n\n起動し直したら、もう一度ボタンを押してください。",
            App.Title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            if (App.Current.RestartElevated())
            {
                Application.Current.Shutdown();
            }
        }
        catch (PatchException e)
        {
            ShowMessage($"{e.Message}\n\n{LogHint}", MessageBoxImage.Error);
        }
    }

    private void SetBusy(bool busy)
    {
        IsBusy = busy;
        PrimaryButton.IsEnabled = !busy && primaryAction != null;
        SecondaryButton.IsEnabled = !busy;
        OpenFolderButton.IsEnabled = !busy;
        Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        Cursor = busy ? Cursors.Wait : null;
    }

    private void ShowMessage(string text, MessageBoxImage image) =>
        MessageBox.Show(this, text, App.Title, MessageBoxButton.OK, image);

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e) =>
        Open(App.Game.Directory, $"ゲームのフォルダを開けませんでした。\n{App.Game.Directory}");

    private void OpenLogButton_Click(object sender, RoutedEventArgs e) =>
        Open(App.Log.Path, $"ログを開けませんでした。ログは次の場所にあります。\n{App.Log.Path}");

    /// <summary>このツールでインターネットにつながるのはここだけ。押したときに、ブラウザーでページを開く。</summary>
    private void OpenPageButton_Click(object sender, RoutedEventArgs e) =>
        Open(PageUrl, $"配布ページを開けませんでした。ブラウザーで次のアドレスを開いてください。\n{PageUrl}");

    private void Open(string path, string failure)
    {
        try
        {
            OpenPath(path);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            App.Log.Warn($"開けません: {path}: {ex.Message}");
            ShowMessage(failure, MessageBoxImage.Information);
        }
    }
}
