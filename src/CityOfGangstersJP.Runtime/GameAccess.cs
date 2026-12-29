using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.Services;
using Game.UI;
using Game.UI.Session;
using Game.UI.Session.Politics;
using UnityEngine;

namespace CityOfGangstersJP
{
    /// <summary>
    /// ゲーム本体のクラスに触れる処理をここだけに集める。ゲームの更新でクラスの形が変わると、
    /// 呼び出した時点で例外になるので、呼び出し側でまとめて受け止める。そのためインライン化を禁止している。
    /// </summary>
    internal static class GameAccess
    {
        /// <summary>選ばれている言語 (ja など)。まだ読み込まれていなければ null。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string CurrentLanguage()
        {
            LocalizationService service = Loc.instance;
            return service == null ? null : service.currentLang;
        }

        /// <summary>表示中の新聞ウィンドウ。なければ null。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static GameObject OpenNewspaper()
        {
            if (Game.Game.ctx == null || Game.Game.serv == null || Game.Game.serv.ui == null)
            {
                return null;
            }

            NewspaperPopup popup = Game.Game.serv.ui.GetActivePopup<NewspaperPopup>();
            return popup == null ? null : popup.GameObject;
        }

        /// <summary>表示中の写真と絵はがきのウィンドウ。なければ null。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static GameObject OpenPhotoWindow()
        {
            if (Game.Game.ctx == null || Game.Game.serv == null || Game.Game.serv.ui == null)
            {
                return null;
            }

            PhotoPopup popup = Game.Game.serv.ui.GetActivePopup<PhotoPopup>();
            return popup == null ? null : popup.GameObject;
        }

        /// <summary>表示中のセーブ・ロードの画面。なければ null。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static GameObject OpenSaveWindow()
        {
            if (Game.Game.serv == null || !Game.Game.serv.IsInitialized)
            {
                return null;
            }

            SaveLoadPopup popup = Game.Game.serv.ui.GetActivePopup<SaveLoadPopup>();
            return popup == null ? null : popup.GameObject;
        }

        /// <summary>表示中の、選挙の投票日のウィンドウ。なければ null。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static GameObject OpenElectionDay()
        {
            if (Game.Game.ctx == null || Game.Game.serv == null || Game.Game.serv.ui == null)
            {
                return null;
            }

            ElectionDayPopup popup = Game.Game.serv.ui.GetActivePopup<ElectionDayPopup>();
            return popup == null ? null : popup.GameObject;
        }

        /// <summary>言語ファイルの項目の、選ばれている言語での文字。</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Translation(string key)
        {
            return Loc.Get(key);
        }

        /// <summary>
        /// 選ばれている言語の文を、ゲームが読み込んだデータの上ですべて書き換える。言語ファイルは変わらない。
        /// 百科事典だけは文を控えているので、作り直してもらう。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void RewriteTexts(Func<string, string> rewrite)
        {
            LocalizationService service = Loc.instance;
            MethodInfo data = typeof(LocalizationService).GetMethod("GetLangDataUnsafe", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (data == null)
            {
                throw new MissingMethodException("LocalizationService", "GetLangDataUnsafe");
            }

            foreach (List<string> texts in ((Dictionary<string, List<string>>)data.Invoke(service, null)).Values)
            {
                for (int i = 0; i < texts.Count; i++)
                {
                    texts[i] = rewrite(texts[i]);
                }
            }

            service.pedia.Rebuild();
        }
    }
}
