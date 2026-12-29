using System;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 日本語は単語の区切りで折り返さないので、段落の最後の行に「す。」の1文字だけが残ることがある。
    /// 段落の終わりの語を、途中で折り返されないひとまとまりにする (「…しま/す。」が「…し/ます。」になる)。
    /// 最後の行に1文字以上あった段落だけが変わるので、行は増えない。
    /// </summary>
    internal static class SentenceEndings
    {
        private const string Open = "<nobr>";
        private const string Close = "</nobr>";
        private const string Closers = "」』）";
        private const string SmallKana = "っゃゅょぁぃぅぇぉッャュョァィゥェォー";
        private const int ShortestParagraph = 12;
        private const int LongestWord = 5;
        private const int LookBack = 12;
        private static readonly char[] Stops = { '。', '！', '？', '…' };
        private static readonly char[] Marks = { '。', '！', '？', '、' };

        // 句点がなくても、文だとわかる終わり方
        private static readonly string[] Polite =
        {
            "ます", "です", "ません", "ました", "でした", "ましょう", "でしょう", "ください", "ございます",
        };

        // ひらがなだけで終わるときの、切り離すと読みにくい語
        private static readonly string[] Plain =
        {
            "だった", "だろう", "なのだ", "なんだ", "のだ", "んだ", "のか", "ある", "いる", "する", "なる", "やる", "くる", "いく",
            "できる", "わかる", "わかった", "もらう", "もらおう", "もらえる", "しまう", "おこう", "しよう", "みよう", "やろう", "いこう",
            "おくれ", "くれ", "くれる", "される", "それから", "うれしい", "おしまい", "ない", "なし", "いい", "よい", "らしい", "ほしい", "はず", "べき", "つもり", "とおり", "こと", "もの",
            "とき", "ところ", "ため", "わけ", "まま", "そう", "よう", "だけ", "まで", "なら", "ので", "のに", "どう", "どうした", "どうぞ",
            "ありがとう",
        };

        // 上の語の後ろに付く、だ・よ・ね など
        private static readonly string[] Particles =
        {
            "", "だ", "で", "が", "か", "と", "よ", "ね", "な", "さ", "わ", "ぞ", "から", "けど", "よね", "ねえ", "かな", "かと", "とか", "とな", "とね",
            "だよ", "だね", "だな", "だが", "だから", "からね", "からな", "けどね", "がね", "がな",
        };

        /// <summary>
        /// 文の段落ごとに、終わりの語をひとまとまりにする。すでに手を加えてある段落と、文ではないものは変えない
        /// (名前は、ゲームが途中で切って表に入れることがあるので、タグを入れると崩れる)。
        /// </summary>
        public static string Keep(string text)
        {
            string[] paragraphs = text.Split('\n');
            for (int i = 0; i < paragraphs.Length; i++)
            {
                paragraphs[i] = KeepParagraph(paragraphs[i]);
            }

            return string.Join("\n", paragraphs);
        }

        private static string KeepParagraph(string paragraph)
        {
            if (paragraph.Length < ShortestParagraph || paragraph.Contains(Open))
            {
                return paragraph;
            }

            // 終わりの句点・閉じかっこ・閉じるタグより前が、終わりの語
            int end = paragraph.Length;
            bool sentence = false;
            while (end > 0)
            {
                if (Array.IndexOf(Stops, paragraph[end - 1]) >= 0)
                {
                    end--;
                    sentence = true;
                }
                else if (Closers.IndexOf(paragraph[end - 1]) >= 0)
                {
                    end--;
                    sentence = sentence || paragraph.IndexOfAny(Marks) >= 0; // 「（リンゴ）」のように、名前に付くかっこもある
                }
                else
                {
                    int tag = paragraph[end - 1] == '>' ? paragraph.LastIndexOf('<', end - 1) : -1;
                    if (tag < 0 || paragraph[tag + 1] != '/')
                    {
                        break;
                    }

                    end = tag;
                }
            }

            int start = end;
            while (start > 0 && end - start < LookBack && IsJapanese(paragraph[start - 1]))
            {
                start--;
            }

            string tail = paragraph.Substring(start, end - start);
            int length = WordLength(tail, sentence);
            while (length > 1 && length < tail.Length && IsInsideWord(tail, tail.Length - length))
            {
                length++;
            }

            return length < 2
                ? paragraph
                : paragraph.Substring(0, end - length) + Open + paragraph.Substring(end - length, length) + Close + paragraph.Substring(end);
        }

        /// <summary>終わりの語の文字数。ひとまとまりにするものがなければ 0 か 1。</summary>
        private static int WordLength(string tail, bool sentence)
        {
            int known = Math.Max(Longest(tail, Polite), sentence ? Longest(tail, Plain) : 0);
            if (known > 0 || !sentence)
            {
                return known;
            }

            // 漢字やカタカナで始まる語 (「支払う」「歓迎だ」)。長い熟語は、後ろの2文字から
            int kana = 0;
            while (kana < tail.Length && IsHiragana(tail[tail.Length - 1 - kana]))
            {
                kana++;
            }

            int stem = 0;
            while (kana + stem < tail.Length && !IsHiragana(tail[tail.Length - 1 - kana - stem]))
            {
                stem++;
            }

            int word = kana + (kana + stem > LongestWord ? Math.Min(stem, 2) : stem);
            return stem > 0 && word >= 2 && word <= LongestWord ? word : Math.Min(tail.Length, 3);
        }

        /// <summary>i 文字目が、前の文字と切り離せないか。「なか/った」「進/んだ」など。</summary>
        private static bool IsInsideWord(string text, int i)
        {
            return SmallKana.IndexOf(text[i]) >= 0 || (text[i] == 'ん' && !IsHiragana(text[i - 1]));
        }

        private static int Longest(string tail, string[] words)
        {
            int longest = 0;
            foreach (string particle in Particles)
            {
                if (!EndsWith(tail, tail.Length, particle))
                {
                    continue;
                }

                foreach (string word in words)
                {
                    int length = word.Length + particle.Length;
                    if (length > longest && EndsWith(tail, tail.Length - particle.Length, word))
                    {
                        longest = length;
                    }
                }
            }

            return longest;
        }

        /// <summary>text の end 文字目までが word で終わるか。</summary>
        private static bool EndsWith(string text, int end, string word)
        {
            return end >= word.Length && string.CompareOrdinal(text, end - word.Length, word, 0, word.Length) == 0;
        }

        private static bool IsHiragana(char c)
        {
            return c >= 'ぁ' && c <= 'ゖ';
        }

        private static bool IsJapanese(char c)
        {
            return IsHiragana(c) || (c >= 'ァ' && c <= 'ヺ') || c == 'ー' || c == '々' || (c >= '一' && c <= '\u9fff');
        }
    }
}
