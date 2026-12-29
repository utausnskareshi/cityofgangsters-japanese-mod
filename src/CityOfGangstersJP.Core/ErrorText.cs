namespace CityOfGangstersJP.Core;

/// <summary>失敗の原因と対処を日本語で説明する。.NET の英語の説明はログだけに書く。</summary>
public static class ErrorText
{
    private const int ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorHandleDiskFull = 39;
    private const int ErrorDiskFull = 112;

    public static string Describe(Exception e) => e switch
    {
        PatchException => e.Message,
        DirectoryNotFoundException or FileNotFoundException or DriveNotFoundException =>
            "ゲームのフォルダかファイルが見つかりません。\nCity of Gangsters がアンインストールされたか、移動した可能性があります。このツールを起動し直してください。",
        PathTooLongException =>
            "ファイルの場所を表す文字列が長すぎます。\nゲームを短い名前のフォルダに移してから、もう一度お試しください。",
        UnauthorizedAccessException =>
            "ゲームのフォルダへの書き込みが拒否されました。\nウイルス対策ソフト（Windows セキュリティの「コントロールされたフォルダー アクセス」など）が止めている可能性があります。",
        IOException when Win32Code(e) is ErrorSharingViolation or ErrorLockViolation or ErrorAccessDenied =>
            "ゲームのフォルダのファイルが、ほかのプログラムで使われています。\nEpic Games Launcher の更新が終わるのを待つか、ファイルを開いているプログラムを閉じてから、もう一度お試しください。",
        IOException when Win32Code(e) is ErrorDiskFull or ErrorHandleDiskFull =>
            "ディスクの空き容量が足りません。\n空き容量を増やしてから、もう一度お試しください。",
        IOException => "ファイルの読み書きに失敗しました。",
        _ => "予期しない問題が発生しました。",
    };

    private static int Win32Code(Exception e) =>
        (e.HResult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? e.HResult & 0xFFFF : -1;
}
