using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace CityOfGangstersJP
{
    /// <summary>
    /// ゲームのフォントに、日本語の字形を持つフォント (Noto Sans JP / Noto Serif JP) を予備として加える。
    /// 英数字はゲーム本来のフォントのまま、漢字とかなだけが日本語の字形になる。
    /// 変更するのはメモリ上のデータだけで、ゲームのファイルには手を加えない。
    /// </summary>
    internal sealed class JapaneseFonts
    {
        private const string FontFolder = "CityOfGangstersJP/fonts";
        private const int AtlasSize = 2048;
        private const int BoldWeight = 7;
        private const int CharactersPerFrame = 20;

        // 欧文フォントにもあるが、日本語の文では全角の字形にしたい記号
        private static readonly uint[] PreferJapanese = { 0x2026, 0x2014, 0x2015, 0x00D7 };

        private readonly Dictionary<TMP_FontAsset, TMP_FontAsset> linked = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
        private readonly HashSet<TMP_FontAsset> own = new HashSet<TMP_FontAsset>();
        private TMP_FontAsset regular;
        private TMP_FontAsset bold;
        private TMP_FontAsset ledger;
        private TMP_FontAsset ledgerBold;
        private bool active;

        public TMP_FontAsset Serif { get; private set; }

        public bool PreloadStarted { get; private set; }

        /// <summary>読み込み済みのすべてのフォントに日本語フォントをつなぐ。何度呼んでもよい。</summary>
        public bool Enable()
        {
            if (regular == null && !Create())
            {
                return false;
            }

            bool added = !active;
            active = true;
            foreach (TMP_FontAsset font in GameFonts().ToArray())
            {
                TMP_FontAsset japanese = ChooseFor(font);
                if (font.fallbackFontAssetTable == null)
                {
                    font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                }

                if (!font.fallbackFontAssetTable.Contains(japanese))
                {
                    font.fallbackFontAssetTable.Insert(0, japanese);
                    linked[font] = japanese;
                    added = true;
                }
            }

            if (added)
            {
                Refresh();
            }

            return true;
        }

        /// <summary>つないだ日本語フォントを外し、ゲーム本来の状態に戻す。</summary>
        public void Disable()
        {
            if (!active)
            {
                return;
            }

            active = false;
            foreach (KeyValuePair<TMP_FontAsset, TMP_FontAsset> pair in linked)
            {
                if (pair.Key != null)
                {
                    pair.Key.fallbackFontAssetTable.Remove(pair.Value);
                }
            }

            linked.Clear();
            Refresh();
        }

        /// <summary>
        /// 翻訳文で使う文字を、使う回数の多い順に少しずつ用意しておく。
        /// 初めて出る文字が多い画面を開いたときに、動きが止まるのを防ぐ。
        /// </summary>
        public IEnumerator Preload()
        {
            PreloadStarted = true;
            var watch = Stopwatch.StartNew();
            double busy = 0, longest = 0;
            string body, labels;
            CollectCharacters(out body, out labels);
            yield return null;
            var work = new[]
            {
                new KeyValuePair<TMP_FontAsset, string>(regular, body),
                new KeyValuePair<TMP_FontAsset, string>(bold, labels),
                new KeyValuePair<TMP_FontAsset, string>(Serif, labels),
            };
            foreach (KeyValuePair<TMP_FontAsset, string> item in work)
            {
                for (int i = 0; i < item.Value.Length; i += CharactersPerFrame)
                {
                    double start = watch.Elapsed.TotalMilliseconds;
                    Add(item.Key, item.Value.Substring(i, Math.Min(CharactersPerFrame, item.Value.Length - i)));
                    double took = watch.Elapsed.TotalMilliseconds - start;
                    busy += took;
                    longest = Math.Max(longest, took);
                    yield return null;
                }

                Protect(item.Key);
            }

            ModLog.Info(string.Format(
                "文字の準備が終わりました (本文 {0}字/{1}枚、太字 {2}字/{3}枚、見出し {4}字/{5}枚。処理 {6:0}ミリ秒、1回の最長 {7:0.0}ミリ秒、開始から {8:0.0}秒)",
                regular.characterTable.Count, regular.atlasTextureCount,
                bold.characterTable.Count, bold.atlasTextureCount,
                Serif.characterTable.Count, Serif.atlasTextureCount,
                busy, longest, watch.Elapsed.TotalSeconds));
        }

        private static void Add(TMP_FontAsset font, string characters)
        {
            try
            {
                string missing;
                font.TryAddCharacters(characters, out missing);
            }
            catch (Exception e)
            {
                ModLog.Warn("文字の準備に失敗しました", e);
            }
        }

        private static void CollectCharacters(out string body, out string labels)
        {
            var all = new Dictionary<char, int>();
            var shortTexts = new Dictionary<char, int>();
            try
            {
                string folder = Path.Combine(Application.streamingAssetsPath, "Loc");
                foreach (string file in Directory.GetFiles(folder, "ja*.txt"))
                {
                    foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        int tab = line.IndexOf('\t');
                        if (tab < 0)
                        {
                            continue;
                        }

                        bool isShort = line.Length - tab <= 24 || line.IndexOf("<b>", StringComparison.Ordinal) >= 0;
                        for (int i = tab + 1; i < line.Length; i++)
                        {
                            char c = line[i];
                            if (c < 0x2000 || char.IsSurrogate(c))
                            {
                                continue;
                            }

                            Count(all, c);
                            if (isShort)
                            {
                                Count(shortTexts, c);
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ModLog.Warn("翻訳ファイルの文字を調べられませんでした", e);
            }

            body = ByFrequency(all);
            labels = ByFrequency(shortTexts);
        }

        private static void Count(Dictionary<char, int> counts, char c)
        {
            int n;
            counts.TryGetValue(c, out n);
            counts[c] = n + 1;
        }

        private static string ByFrequency(Dictionary<char, int> counts)
        {
            return new string(counts.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => p.Key).ToArray());
        }

        private bool Create()
        {
            TMP_FontAsset ui = TMP_Settings.defaultFontAsset;
            if (ui == null)
            {
                return false;
            }

            // 見出し用も画面用のフォントに合わせる。見出しのフォントは後から読み込まれるので、
            // そちらに合わせると、日本語で起動したときと途中で日本語にしたときで、文字の高さが変わってしまう
            TMP_FontAsset sans = Load("NotoSansJP-Regular", 42, 6, ui);
            TMP_FontAsset sansBold = LoadOr(sans, "NotoSansJP-Bold", 42, 6, ui);
            TMP_FontAsset serif = LoadOr(sansBold, "NotoSerifJP-Bold", 50, 5, ui);

            UseForBold(sans, sansBold);
            regular = sans;
            bold = sansBold;
            Serif = serif;
            ModLog.Info("日本語フォントを読み込みました");
            return true;
        }

        /// <summary>
        /// 帳簿の表に使う等幅フォント用。ゲームは漢字とかなを半角 2 文字分と数えて空白で桁をそろえるので、
        /// 字送りを、ちょうど半角 2 文字分にする。
        /// </summary>
        private void CreateForLedger(TMP_FontAsset monospaced)
        {
            TMP_Character digit = monospaced.characterLookupTable['0'];
            float halfWidth = digit.glyph.metrics.horizontalAdvance * digit.glyph.scale * digit.scale
                * monospaced.faceInfo.scale / monospaced.faceInfo.pointSize;
            TMP_FontAsset sans = Load("NotoSansJP-Regular", 42, 6, monospaced);
            TMP_FontAsset sansBold = LoadOr(sans, "NotoSansJP-Bold", 42, 6, monospaced);
            foreach (TMP_FontAsset asset in new[] { sans, sansBold }.Distinct())
            {
                asset.name += " (等幅)";
                asset.normalSpacingOffset = (halfWidth * 2 - 1) * 100; // 単位は文字の大きさの 1/100
            }

            UseForBold(sans, sansBold);
            ledger = sans;
            ledgerBold = sansBold;
        }

        /// <summary>太字の指定 (&lt;b&gt;) で、線を太らせる代わりに本物の太字を使うようにする。</summary>
        private static void UseForBold(TMP_FontAsset font, TMP_FontAsset boldFont)
        {
            if (boldFont != font)
            {
                font.fontWeightTable[BoldWeight].regularTypeface = boldFont;
            }
        }

        /// <summary>読み込めなければ、代わりのフォントを使う。</summary>
        private TMP_FontAsset LoadOr(TMP_FontAsset substitute, string name, int pointSize, int padding, TMP_FontAsset model)
        {
            try
            {
                return Load(name, pointSize, padding, model);
            }
            catch (Exception e)
            {
                ModLog.Warn(name + " の代わりに、ほかの日本語フォントを使います", e);
                return substitute;
            }
        }

        private TMP_FontAsset Load(string name, int pointSize, int padding, TMP_FontAsset model)
        {
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), FontFolder, name + ".otf");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("日本語フォントがありません", path);
            }

            var font = new Font(path);
            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(
                font, pointSize, padding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
            if (asset == null)
            {
                throw new InvalidDataException("日本語フォントを開けません: " + path);
            }

            own.Add(asset);
            asset.name = "CityOfGangstersJP " + name;
            asset.faceInfo = MatchLineHeight(asset.faceInfo, model.faceInfo);
            font.hideFlags = HideFlags.HideAndDontSave;
            asset.hideFlags = HideFlags.HideAndDontSave;
            Protect(asset);
            return asset;
        }

        /// <summary>
        /// 行の高さをゲームのフォントに合わせる。日本語フォントは行の高さが大きく作られているため、
        /// そのままでは行間が広がり、英語用に作られた枠から文字がはみ出す。
        /// </summary>
        private static FaceInfo MatchLineHeight(FaceInfo japanese, FaceInfo model)
        {
            float ratio = japanese.pointSize / (float)model.pointSize * model.scale;
            japanese.ascentLine = model.ascentLine * ratio;
            japanese.descentLine = model.descentLine * ratio;
            japanese.lineHeight = model.lineHeight * ratio;
            japanese.capLine = model.capLine * ratio;
            japanese.meanLine = model.meanLine * ratio;
            japanese.underlineOffset = model.underlineOffset * ratio;
            japanese.underlineThickness = model.underlineThickness * ratio;
            japanese.strikethroughOffset = model.strikethroughOffset * ratio;
            japanese.strikethroughThickness = model.strikethroughThickness * ratio;
            return japanese;
        }

        private static void Protect(TMP_FontAsset asset)
        {
            // 場面の切り替えで「使われていない」と判断されて消されないようにする
            if (asset.material != null)
            {
                asset.material.hideFlags = HideFlags.HideAndDontSave;
            }

            foreach (Texture2D texture in asset.atlasTextures)
            {
                if (texture != null)
                {
                    texture.hideFlags = HideFlags.HideAndDontSave;
                }
            }
        }

        private static bool IsHeadline(TMP_FontAsset font)
        {
            return font.name.StartsWith("Headline", StringComparison.Ordinal);
        }

        private static bool IsMonospaced(TMP_FontAsset font)
        {
            return font.name.StartsWith("Monospaced", StringComparison.Ordinal);
        }

        private TMP_FontAsset ChooseFor(TMP_FontAsset font)
        {
            if (IsHeadline(font))
            {
                return Serif;
            }

            bool isBold = font.name.IndexOf("Bold", StringComparison.Ordinal) >= 0;
            if (IsMonospaced(font))
            {
                if (ledger == null)
                {
                    try
                    {
                        CreateForLedger(font);
                    }
                    catch (Exception e)
                    {
                        ModLog.Warn("帳簿用のフォントを用意できないため、表の桁がそろわないことがあります", e);
                        ledger = regular;
                        ledgerBold = bold;
                    }
                }

                return isBold ? ledgerBold : ledger;
            }

            return isBold ? bold : regular;
        }

        private IEnumerable<TMP_FontAsset> GameFonts()
        {
            // 中国語用の予備フォントには足さない。つなぐ先が循環しないようにするためでもある。
            return Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where(f =>
                f != null && !own.Contains(f) && !f.name.StartsWith("CJK", StringComparison.Ordinal));
        }

        private static void UseJapaneseSymbols(TMP_FontAsset font, TMP_FontAsset japanese)
        {
            foreach (uint code in PreferJapanese)
            {
                TMP_Character character;
                japanese.TryAddCharacters(new string((char)code, 1));
                if (japanese.characterLookupTable.TryGetValue(code, out character))
                {
                    font.characterLookupTable[code] = character;
                }
            }
        }

        /// <summary>
        /// 全角の英数字と記号（「（」「：」など）を、半角の字形で表示する。
        /// 帳簿の桁をそろえるとき、ゲームはこれらを漢字やかなと違って半角 1 文字分と数えるため。
        /// </summary>
        private static void NarrowFullWidth(TMP_FontAsset font)
        {
            for (uint code = 0xFF01; code <= 0xFF5E; code++)
            {
                TMP_Character narrow;
                if (font.characterLookupTable.TryGetValue(code - 0xFEE0, out narrow))
                {
                    font.characterLookupTable[code] = narrow;
                }
            }
        }

        /// <summary>TextMeshPro が覚えている字形の対応を作り直し、表示中の文字を組み直す。</summary>
        private void Refresh()
        {
            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (own.Contains(font))
                {
                    continue;
                }

                font.ReadFontAssetDefinition();
                TMP_FontAsset japanese;
                if (active && linked.TryGetValue(font, out japanese))
                {
                    if (IsMonospaced(font))
                    {
                        NarrowFullWidth(font);
                    }
                    else
                    {
                        UseJapaneseSymbols(font, japanese);
                    }
                }
            }

            foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text.gameObject.scene.IsValid())
                {
                    text.havePropertiesChanged = true;
                    text.SetAllDirty();
                }
            }
        }
    }
}
