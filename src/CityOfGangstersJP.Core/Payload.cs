using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace CityOfGangstersJP.Core;

/// <summary>ツールに入っている、ゲームのフォルダへ置くファイル一式。名前はゲームのフォルダからの相対パス。</summary>
public sealed class Payload
{
    /// <summary>このツールだけが使うフォルダ。</summary>
    public const string OwnFolder = "CityOfGangstersJP";

    public const string DllPath = "CoG_Data/Managed/CityOfGangstersJP.dll";
    public const string LanguageFolder = "CoG_Data/StreamingAssets/Loc/";
    public const string MainLanguageFile = LanguageFolder + "ja.txt";

    /// <exception cref="InvalidDataException">必要なファイルがないか、置いてはいけない場所のファイルがある。</exception>
    public Payload(string version, IReadOnlyDictionary<string, byte[]> files)
    {
        foreach (var name in files.Keys)
        {
            if (!IsAllowed(name))
            {
                throw new InvalidDataException($"置いてはいけない場所のファイルです: {name}");
            }
        }

        foreach (var name in new[] { DllPath, MainLanguageFile })
        {
            if (!files.ContainsKey(name))
            {
                throw new InvalidDataException($"必要なファイルがありません: {name}");
            }
        }

        Version = version;
        Files = files;
        Hashes = files.ToDictionary(file => file.Key, file => Sha256(file.Value), StringComparer.Ordinal);
    }

    public string Version { get; }

    public IReadOnlyDictionary<string, byte[]> Files { get; }

    public IReadOnlyDictionary<string, string> Hashes { get; }

    /// <exception cref="InvalidDataException">中身が壊れている。</exception>
    public static Payload FromZip(Stream zip, string version)
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            using var input = entry.Open();
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            var content = buffer.ToArray();
            if (content.Length != entry.Length || Crc32(content) != entry.Crc32)
            {
                throw new InvalidDataException($"壊れています: {entry.FullName}");
            }

            if (!files.TryAdd(entry.FullName, content))
            {
                throw new InvalidDataException($"同じ名前のファイルが2つあります: {entry.FullName}");
            }
        }

        return new Payload(version, files);
    }

    public static Payload FromAssembly(Assembly assembly, string resourceName = "payload.zip")
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"{resourceName} が入っていません");
        return FromZip(stream, VersionOf(assembly));
    }

    public static string VersionOf(Assembly assembly)
    {
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }

    /// <summary>
    /// このツールが置いてよい場所か。専用フォルダの中、専用の DLL、日本語の言語ファイルだけを認める。
    /// インストール記録 (install.json) を読むときにも使い、書き換えられた記録で無関係なファイルを消さないようにする。
    /// </summary>
    public static bool IsAllowed(string name)
    {
        if (name.Contains('\\') || name.Contains(':') || name.Split('/').Any(part => part is "" or "." or ".." || part.EndsWith('.') || part.EndsWith(' ')))
        {
            return false;
        }

        if (name.Equals(DllPath, StringComparison.OrdinalIgnoreCase) || IsLanguageFile(name))
        {
            return true;
        }

        return name.StartsWith(OwnFolder + "/", StringComparison.OrdinalIgnoreCase)
            && !name.Equals(InstallManifest.RelativePath, StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith(InstallManifest.BackupFolder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>ja.txt、ja2.txt、jatut.txt など。</summary>
    public static bool IsLanguageFile(string name) =>
        name.StartsWith(LanguageFolder, StringComparison.OrdinalIgnoreCase)
        && name[LanguageFolder.Length..] is var file && !file.Contains('/')
        && file.StartsWith("ja", StringComparison.OrdinalIgnoreCase) && file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    public static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// <summary>zip に記録されている検査値 (CRC-32)。</summary>
    private static uint Crc32(byte[] data)
    {
        var table = new uint[256];
        for (var n = 0u; n < table.Length; n++)
        {
            table[n] = n;
            for (var k = 0; k < 8; k++)
            {
                table[n] = (table[n] & 1) != 0 ? 0xEDB88320u ^ (table[n] >> 1) : table[n] >> 1;
            }
        }

        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }
}
