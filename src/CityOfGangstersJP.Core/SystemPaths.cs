using Microsoft.Win32;

namespace CityOfGangstersJP.Core;

/// <summary>Epic Games Launcher の記録を探す場所。テストでは偽物に差し替える。</summary>
public interface ISystemPaths
{
    /// <summary>%LOCALAPPDATA%</summary>
    string LocalAppData { get; }

    /// <summary>%PROGRAMDATA%</summary>
    string ProgramData { get; }

    /// <param name="key">HKCU\ または HKLM\ で始まるキー。HKLM は 32 ビット側と 64 ビット側の両方を見る。</param>
    string? ReadRegistry(string key, string value);
}

public sealed class WindowsPaths : ISystemPaths
{
    public string LocalAppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public string ProgramData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    public string? ReadRegistry(string key, string value)
    {
        var split = key.IndexOf('\\');
        var hive = key[..split] == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var sub = root.OpenSubKey(key[(split + 1)..]);
                if (sub?.GetValue(value) is string { Length: > 0 } text)
                {
                    return text;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // 読めないキーは、無いものとして扱う
            }
        }

        return null;
    }
}
