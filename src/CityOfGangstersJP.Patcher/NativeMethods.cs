using System.Runtime.InteropServices;
using System.Windows.Media;

namespace CityOfGangstersJP.Patcher;

/// <summary>WPF にない Windows の機能。</summary>
internal static class NativeMethods
{
    public const int ColorWindow = 5;
    public const int ColorWindowText = 8;
    public const int ColorHighlight = 13;
    public const int ColorHighlightText = 14;
    public const int ColorHotLight = 26;

    public const int WmSysColorChange = 0x0015;
    public const int WmSettingChange = 0x001A;
    public const int WmThemeChanged = 0x031A;

    private const uint SpiGetHighContrast = 0x0042;
    private const uint HcfHighContrastOn = 0x0001;
    private const int SwRestore = 9;

    /// <summary>
    /// ハイコントラストのテーマか。変更の通知を処理している間は WPF の SystemParameters が古いことがあるので、
    /// Windows から直接読む。
    /// </summary>
    public static bool IsHighContrast()
    {
        var value = new HighContrast { Size = (uint)Marshal.SizeOf<HighContrast>() };
        return SystemParametersInfo(SpiGetHighContrast, value.Size, ref value, 0) && (value.Flags & HcfHighContrastOn) != 0;
    }

    /// <summary>Windows の色 (COLOR_*)。</summary>
    public static Color SystemColor(int index)
    {
        var bgr = GetSysColor(index);
        return Color.FromRgb((byte)bgr, (byte)(bgr >> 8), (byte)(bgr >> 16));
    }

    /// <summary>ほかのプログラムの画面を前に出す。</summary>
    public static bool BringToFront(IntPtr window)
    {
        if (IsIconic(window))
        {
            ShowWindow(window, SwRestore);
        }

        return SetForegroundWindow(window);
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref HighContrast value, uint winIni);

    [DllImport("user32.dll")]
    private static extern uint GetSysColor(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [StructLayout(LayoutKind.Sequential)]
    private struct HighContrast
    {
        public uint Size;
        public uint Flags;
        public IntPtr DefaultScheme;
    }
}
