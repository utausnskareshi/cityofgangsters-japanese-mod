using System.Text.Json;

namespace CityOfGangstersJP.Core;

/// <summary>
/// ゲームが起動時に読み込む部品の一覧 (JSON 2ファイル) に、日本語フォント用の DLL を足したり外したりする。
/// 足すのは次の3か所だけで、ゲームのプログラムや画像・音声のファイルは書き換えない。
/// <list type="bullet">
/// <item>ScriptingAssemblies.json の names と types に1項目ずつ</item>
/// <item>RuntimeInitializeOnLoads.json の root に1項目</item>
/// </list>
/// </summary>
public static class StartupLists
{
    public const string AssembliesPath = "CoG_Data/ScriptingAssemblies.json";
    public const string MethodsPath = "CoG_Data/RuntimeInitializeOnLoads.json";
    public const string AssemblyName = "CityOfGangstersJP";

    private const string DllName = AssemblyName + ".dll";
    private const int UserAssembly = 16; // Unity が使う番号で「ゲーム側の DLL」
    private const string Method =
        "{\"assemblyName\":\"" + AssemblyName + "\",\"nameSpace\":\"" + AssemblyName +
        "\",\"className\":\"Bootstrap\",\"methodName\":\"Init\",\"loadTypes\":0,\"isUnityClass\":false}";

    public static bool HasAssembly(byte[] json) => IndexOfAssembly(new JsonArrayText(json, "names")) >= 0;

    public static bool HasMethod(byte[] json) => IndexOfMethod(new JsonArrayText(json, "root")) >= 0;

    public static byte[] AddAssembly(byte[] json)
    {
        CheckSameLength(json);
        if (HasAssembly(json))
        {
            return json;
        }

        var named = new JsonArrayText(json, "names").Append($"\"{DllName}\"");
        return new JsonArrayText(named, "types").Append($"{UserAssembly}");
    }

    public static byte[] RemoveAssembly(byte[] json)
    {
        CheckSameLength(json);
        for (int index; (index = IndexOfAssembly(new JsonArrayText(json, "names"))) >= 0;)
        {
            json = new JsonArrayText(new JsonArrayText(json, "types").Remove(index), "names").Remove(index);
        }

        return json;
    }

    public static byte[] AddMethod(byte[] json) => HasMethod(json) ? json : new JsonArrayText(json, "root").Append(Method);

    public static byte[] RemoveMethod(byte[] json)
    {
        for (int index; (index = IndexOfMethod(new JsonArrayText(json, "root"))) >= 0;)
        {
            json = new JsonArrayText(json, "root").Remove(index);
        }

        return json;
    }

    private static void CheckSameLength(byte[] json)
    {
        if (new JsonArrayText(json, "names").Count != new JsonArrayText(json, "types").Count)
        {
            throw new FormatException("names と types の数が一致しません");
        }
    }

    private static int IndexOfAssembly(JsonArrayText names) => IndexOf(names, item => IsText(item, DllName));

    private static int IndexOfMethod(JsonArrayText root) => IndexOf(root, item =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("assemblyName", out var name) && IsText(name, AssemblyName));

    private static bool IsText(JsonElement item, string text)
    {
        try
        {
            return item.ValueKind == JsonValueKind.String && string.Equals(item.GetString(), text, StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException)
        {
            return false; // 文字として読めない項目は、このツールのものではない
        }
    }

    private static int IndexOf(JsonArrayText array, Func<JsonElement, bool> matches)
    {
        for (var i = 0; i < array.Count; i++)
        {
            if (matches(array.Item(i)))
            {
                return i;
            }
        }

        return -1;
    }
}
