namespace CityOfGangstersJP.Core;

/// <summary>
/// 動作を確認したゲームのバージョンかどうか。違っていても日本語化はできるので、注意を出すだけに使う。
/// </summary>
public static class TestedGame
{
    public const string Version = "1.4.3.5";

    private static readonly Dictionary<string, string> Hashes = new()
    {
        ["CoG_Data/StreamingAssets/Loc/en.txt"] = "c36ad9d6f2e21a9d71f9028ec7fa584a9a09373ad2506af7a0a3348130bbe8b4",
        ["CoG_Data/StreamingAssets/Loc/en2.txt"] = "895dafcad0e572c0aa30996d4ae3409041db5bcee64e24f6a00e6d16e0b57361",
        ["CoG_Data/StreamingAssets/Loc/entut.txt"] = "ac3172b0a8541cf2cfd05c6602943aef9ed14501ebd96d416223730ff701f627",
        ["CoG_Data/Managed/Assembly-CSharp.dll"] = "af761c1490456ba8a4c4b53f3c52eaf0428c04140a38ddb83f7af3418cd48ea9",
    };

    /// <summary>調べるファイルの大きさと日時。これが前と同じなら、<see cref="Matches"/> で調べ直さなくてよい。</summary>
    public static string Stamp(string gameDir) => string.Join("|", Hashes.Keys.Select(name =>
    {
        var file = new FileInfo(Path.Combine(gameDir, name));
        return file.Exists ? $"{file.Length}:{file.LastWriteTimeUtc.Ticks}" : "-";
    }));

    public static bool Matches(string gameDir, ILog log)
    {
        var same = true;
        foreach (var (name, hash) in Hashes)
        {
            try
            {
                if (Payload.Sha256(File.ReadAllBytes(Path.Combine(gameDir, name))) != hash)
                {
                    log.Info($"確認済みのバージョンと内容が違います: {name}");
                    same = false;
                }
            }
            catch (Exception e) when (FileUtil.IsIoError(e))
            {
                log.Warn($"読めません: {name}: {e.Message}");
                same = false;
            }
        }

        return same;
    }
}
