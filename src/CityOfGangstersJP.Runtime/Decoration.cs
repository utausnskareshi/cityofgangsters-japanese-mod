using System;
using System.Collections.Generic;
using System.Linq;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 新聞の題字など、画面の一部だけを日本語に合わせて整える処理。なくても遊べる飾りなので、
    /// 失敗が続いたらその処理だけをやめて元の表示に戻し、フォントなどの表示調整は続ける。
    /// </summary>
    internal sealed class Decoration
    {
        private const int MaxFailures = 3;

        private readonly string name;
        private readonly Action show;
        private readonly Action remove;
        private int failures;

        public Decoration(string name, Action show, Action remove)
        {
            this.name = name;
            this.show = show;
            this.remove = remove;
        }

        /// <summary>毎フレーム呼ぶ。</summary>
        public void Show()
        {
            if (failures >= MaxFailures)
            {
                return;
            }

            try
            {
                show();
            }
            catch (Exception e)
            {
                failures++;
                ModLog.Warn(name + "を整えられませんでした", e);
                Remove(); // 途中まで変えた表示を残さない
            }
        }

        public void Remove()
        {
            try
            {
                remove();
            }
            catch (Exception e)
            {
                ModLog.Warn(name + "を元に戻せませんでした", e);
            }
        }
    }

    internal static class Destroyed
    {
        /// <summary>
        /// ゲームが破棄した画面の部品を一覧から外す。残しておくと、文字のデータがメモリから消えない。
        /// 破棄の知らせはないので、一覧に新しく加えるときに呼ぶ。
        /// </summary>
        public static void RemoveFrom<TKey, TValue>(Dictionary<TKey, TValue> items)
            where TKey : UnityEngine.Object
        {
            foreach (TKey key in items.Keys.Where(key => key == null).ToList())
            {
                items.Remove(key);
            }
        }
    }
}
