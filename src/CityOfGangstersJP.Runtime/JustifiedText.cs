using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 両端をそろえる文章の、余白の割り振り方を日本語向けにする。
    /// ゲームの設定は英語向けで、行の余りの大部分を単語の間の空白に割り振る。日本語の行には空白がほとんどないので、
    /// そのままでは人名などの空白だけが大きく開いたり、つぶれて消えたりする。すべての文字の間に均等に割り振る。
    /// </summary>
    internal sealed class JustifiedText
    {
        private const float SpreadOverCharacters = 1f;

        private readonly Dictionary<TMP_Text, float> original = new Dictionary<TMP_Text, float>();
        private readonly List<TMP_Text> waiting = new List<TMP_Text>();
        private bool active;

        public void Enable()
        {
            if (!active)
            {
                active = true;
                TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            }
        }

        /// <summary>見つけておいた文章に設定する。文字を組んでいる最中には変えられないため、分けて行う。</summary>
        public void Apply()
        {
            if (waiting.Count == 0)
            {
                return;
            }

            Destroyed.RemoveFrom(original);
            foreach (TMP_Text text in waiting)
            {
                if (text != null && !original.ContainsKey(text))
                {
                    original[text] = text.wordWrappingRatios;
                    text.wordWrappingRatios = SpreadOverCharacters;
                }
            }

            waiting.Clear();
        }

        public void Disable()
        {
            if (!active)
            {
                return;
            }

            active = false;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            waiting.Clear();
            foreach (KeyValuePair<TMP_Text, float> pair in original)
            {
                if (pair.Key != null)
                {
                    pair.Key.wordWrappingRatios = pair.Value;
                }
            }

            original.Clear();
        }

        private void OnTextChanged(Object changed)
        {
            var text = changed as TMP_Text;
            if (text == null || text.wordWrappingRatios == SpreadOverCharacters)
            {
                return;
            }

            // 一部だけを <align=justified> で指定した文章もあるので、行ごとの指定を見る
            TMP_TextInfo info = text.textInfo;
            for (int i = 0; i < info.lineCount && i < info.lineInfo.Length; i++)
            {
                if (IsJustified(info.lineInfo[i].alignment))
                {
                    waiting.Add(text);
                    return;
                }
            }
        }

        private static bool IsJustified(HorizontalAlignmentOptions alignment)
        {
            return alignment == HorizontalAlignmentOptions.Justified || alignment == HorizontalAlignmentOptions.Flush;
        }
    }
}
