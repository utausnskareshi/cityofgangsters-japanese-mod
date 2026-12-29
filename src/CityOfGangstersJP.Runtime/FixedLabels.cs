using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 画面の部品に英語が直接書かれていて、言語を切り替えても変わらない文字がある。
    /// 日本語が選ばれている間だけ、日本語を表示する。1つのウィンドウにつき1つ使う。
    /// </summary>
    internal sealed class FixedLabels
    {
        private readonly Dictionary<string, Func<string>> labels;
        private readonly Dictionary<TMP_Text, string> original = new Dictionary<TMP_Text, string>();
        private GameObject done;

        /// <param name="labels">ウィンドウの中での部品の場所と、表示する文字。文字は、ウィンドウが開いたときに調べる。</param>
        public FixedLabels(Dictionary<string, Func<string>> labels)
        {
            this.labels = labels;
        }

        public void Show(GameObject window)
        {
            if (window == null || window == done)
            {
                return;
            }

            done = window;
            Destroyed.RemoveFrom(original);
            foreach (KeyValuePair<string, Func<string>> pair in labels)
            {
                Transform label = window.transform.Find(pair.Key);
                TMP_Text text = label == null ? null : label.GetComponent<TMP_Text>();
                if (text != null)
                {
                    original[text] = text.text;
                    text.text = pair.Value();
                }
            }
        }

        public void Remove()
        {
            foreach (KeyValuePair<TMP_Text, string> pair in original)
            {
                if (pair.Key != null)
                {
                    pair.Key.text = pair.Value;
                }
            }

            original.Clear();
            done = null;
        }
    }
}
