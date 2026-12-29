using System.Windows;
using System.Windows.Media;

namespace CityOfGangstersJP.Patcher;

/// <summary>
/// 画面の色 (App.xaml)。ハイコントラストのテーマでは、すべて Windows の色にする。
/// 画面は DynamicResource で色を使うので、表示中にテーマが変わってもすぐに反映される。
/// </summary>
internal static class Theme
{
    private static readonly (string Key, int SystemColor)[] HighContrastColors =
    [
        ("Ink", NativeMethods.ColorWindowText),
        ("SubInk", NativeMethods.ColorWindowText),
        ("Accent", NativeMethods.ColorHighlight),
        ("AccentDark", NativeMethods.ColorHighlight),
        ("AccentText", NativeMethods.ColorHighlightText),
        ("Link", NativeMethods.ColorHotLight),
        ("Paper", NativeMethods.ColorWindow),
        ("Line", NativeMethods.ColorWindowText),
        ("Warning", NativeMethods.ColorWindowText),
        ("FocusLine", NativeMethods.ColorWindowText),
    ];

    private static Dictionary<string, object>? ownColors;

    public static void Apply(ResourceDictionary resources)
    {
        ownColors ??= HighContrastColors.ToDictionary(c => c.Key, c => resources[c.Key]);
        var highContrast = NativeMethods.IsHighContrast();
        foreach (var (key, index) in HighContrastColors)
        {
            resources[key] = highContrast ? Frozen(new SolidColorBrush(NativeMethods.SystemColor(index))) : ownColors[key];
        }
    }

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
