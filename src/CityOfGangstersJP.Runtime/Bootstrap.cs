using System;
using UnityEngine;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 起動時に Unity から呼ばれる入口。パッチツールが RuntimeInitializeOnLoads.json にこのメソッドを登録する。
    /// ここで失敗してもゲームは止めない。その場合は日本語がゲーム内蔵のフォントで表示されるだけになる。
    /// </summary>
    public static class Bootstrap
    {
        public static void Init()
        {
            try
            {
                var host = new GameObject("CityOfGangstersJP");
                host.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<JapaneseSupport>();
            }
            catch (Exception e)
            {
                ModLog.Warn("起動できませんでした", e);
            }
        }
    }

    internal static class ModLog
    {
        // 例外としては記録しない。ゲーム側の不具合報告に、この MOD の問題を混ぜないため。
        public static void Info(string message)
        {
            Debug.Log("[CityOfGangstersJP] " + message);
        }

        public static void Warn(string message, Exception e)
        {
            Debug.Log("[CityOfGangstersJP] 警告: " + message + ": " + e);
        }
    }
}
