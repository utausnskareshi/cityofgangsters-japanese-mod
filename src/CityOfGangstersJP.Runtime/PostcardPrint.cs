using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 出来事を知らせる絵はがきには、「POST CARD」などの文字が画像として印刷されている。
    /// 表示のときだけ、画像の写しを作って印刷文字を同じ紙の無地の部分で埋め、その上に日本語を置く。
    /// ゲームのファイルは書き換えず、配布物にもゲームの画像は入れていない。
    /// あわせて、絵はがきに書かれる文の行の長さをそろえる (日本語は単語の区切りで折り返さないので、
    /// そのままだと最後の行に1～2文字だけ残ることがある)。
    /// </summary>
    internal sealed class PostcardPrint
    {
        private const string OverlayName = "CityOfGangstersJP Postcard";
        private const string SpriteName = "Postcard";

        // 画像 (700x500) の中での位置。原点は左上。Blank… は、印刷文字を埋めるのに使う無地の部分。
        private const int ImageWidth = 700;
        private const int ImageHeight = 500;
        private static readonly RectInt TitleArea = new RectInt(224, 54, 248, 66);
        private static readonly RectInt StampArea = new RectInt(598, 57, 50, 54);
        private static readonly RectInt StampText = new RectInt(583, 57, 78, 54);
        private static readonly RectInt AddressArea = new RectInt(48, 428, 166, 22);
        private static readonly RectInt AddressText = new RectInt(53, 428, 260, 22);
        private static readonly RectInt BlankForTitle = new RectInt(110, 170, 248, 66);
        private static readonly RectInt BlankForStamp = new RectInt(254, 192, 50, 54);
        private static readonly RectInt BlankForAddress = new RectInt(232, 174, 166, 22);
        private static readonly Color Ink = new Color(0.12f, 0.12f, 0.12f, 0.92f);
        private const int CenteredBit = 0x2; // TextAlignmentOptions のうち、左右中央ぞろえを表すビット

        private readonly Dictionary<Image, Sprite> replaced = new Dictionary<Image, Sprite>();
        private readonly List<GameObject> overlays = new List<GameObject>();
        private readonly Dictionary<TMP_Text, Vector4> margins = new Dictionary<TMP_Text, Vector4>();
        private readonly Dictionary<TMP_Text, string> balanced = new Dictionary<TMP_Text, string>();
        private Sprite blank;
        private bool unavailable;

        /// <summary>写真のウィンドウに絵はがきが出ていれば日本語にする。毎フレーム呼び、絵はがきの濃さと大きさに合わせる。</summary>
        public void Show(GameObject window, TMP_FontAsset font)
        {
            Transform container = unavailable || window == null || font == null ? null : window.transform.Find("Panel/Photo Container");
            if (container == null)
            {
                return;
            }

            foreach (Transform card in container)
            {
                Balance(card.Find("Border/Text"));
                Transform picture = card.Find("Border/Image");
                Image image = picture == null ? null : picture.GetComponent<Image>();
                if (image == null)
                {
                    continue;
                }

                // ゲームは、カードを出すたびに元の画像を入れ直す。絵はがきなら、印刷文字を消した写しに差し替える
                if (IsPostcard(image.sprite))
                {
                    if (blank == null && (blank = MakeBlank(image.sprite)) == null)
                    {
                        unavailable = true;
                        return;
                    }

                    Destroyed.RemoveFrom(replaced);
                    replaced[image] = image.sprite;
                    image.sprite = blank;
                }

                // カードは使い回されるので、絵はがき以外の写真になっていたら日本語を隠す
                Transform found = picture.Find(OverlayName);
                if (image.sprite != blank || blank == null)
                {
                    if (found != null)
                    {
                        found.gameObject.SetActive(false);
                    }

                    continue;
                }

                GameObject overlay = found == null ? Create(picture, font) : found.gameObject;
                overlay.SetActive(true);
                Follow(overlay, image);
            }
        }

        public void Remove()
        {
            foreach (KeyValuePair<Image, Sprite> pair in replaced)
            {
                if (pair.Key != null && pair.Key.sprite == blank && blank != null)
                {
                    pair.Key.sprite = pair.Value;
                }
            }

            foreach (GameObject overlay in overlays)
            {
                if (overlay != null)
                {
                    Object.Destroy(overlay);
                }
            }

            foreach (KeyValuePair<TMP_Text, Vector4> pair in margins)
            {
                if (pair.Key != null)
                {
                    pair.Key.margin = pair.Value;
                }
            }

            if (blank != null)
            {
                Object.Destroy(blank.texture);
                Object.Destroy(blank);
            }

            replaced.Clear();
            overlays.Clear();
            margins.Clear();
            balanced.Clear();
            blank = null;
        }

        /// <summary>
        /// 文の左右の余白を広げて、行数を変えずに各行の長さをそろえる。文が変わったときだけ計算する。
        /// </summary>
        private void Balance(Transform label)
        {
            TMP_Text text = label == null || !label.gameObject.activeInHierarchy ? null : label.GetComponent<TMP_Text>();
            if (text == null || !text.enableWordWrapping || ((int)text.alignment & CenteredBit) == 0)
            {
                return;
            }

            string now = text.text;
            string before;
            if (string.IsNullOrEmpty(now) || (balanced.TryGetValue(text, out before) && before == now))
            {
                return;
            }

            Vector4 original;
            if (!margins.TryGetValue(text, out original))
            {
                Destroyed.RemoveFrom(margins);
                Destroyed.RemoveFrom(balanced);
                margins[text] = original = text.margin;
            }

            balanced[text] = now;
            float full = text.rectTransform.rect.width - original.x - original.z;
            text.margin = original;
            if (full <= 0f)
            {
                return;
            }

            // 元の余白での行数と文字の大きさ (枠に収まらない長い文は、ゲームが文字を小さくして収める)
            text.ForceMeshUpdate();
            int lines = text.textInfo.lineCount;
            float size = text.fontSize;
            if (lines < 2)
            {
                return;
            }

            // 行数も文字の大きさも変わらない、いちばん狭い幅を探す
            float narrow = full * 0.5f;
            float wide = full;
            for (int i = 0; i < 8; i++)
            {
                float middle = (narrow + wide) / 2f;
                if (Fits(text, original, full - middle, lines, size))
                {
                    wide = middle;
                }
                else
                {
                    narrow = middle;
                }
            }

            if (!Fits(text, original, Mathf.Max(0f, full - wide - 2f), lines, size))
            {
                text.margin = original;
            }
        }

        /// <summary>左右の余白を合わせて spare だけ広げても、行数と文字の大きさが変わらないかを確かめる。</summary>
        private static bool Fits(TMP_Text text, Vector4 original, float spare, int lines, float size)
        {
            float extra = spare / 2f;
            text.margin = new Vector4(original.x + extra, original.y, original.z + extra, original.w);
            text.ForceMeshUpdate();
            return text.textInfo.lineCount == lines && Mathf.Abs(text.fontSize - size) < 0.01f;
        }

        private static bool IsPostcard(Sprite sprite)
        {
            return sprite != null && sprite.texture != null && (sprite.name == SpriteName || sprite.name == SpriteName + "(Clone)");
        }

        /// <summary>絵はがきの画像の写しを作り、印刷文字を無地の部分で埋める。できなければ null。</summary>
        private static Sprite MakeBlank(Sprite source)
        {
            Vector4 uv = DataUtility.GetOuterUV(source);
            RenderTexture previous = RenderTexture.active;
            RenderTexture buffer = RenderTexture.GetTemporary(ImageWidth, ImageHeight, 0, RenderTextureFormat.ARGB32);
            var copy = new Texture2D(ImageWidth, ImageHeight, TextureFormat.RGBA32, true);
            try
            {
                // 画像は、大きな1枚の画像の一部として入っている。その部分だけを取り出す
                Graphics.Blit(source.texture, buffer, new Vector2(uv.z - uv.x, uv.w - uv.y), new Vector2(uv.x, uv.y));
                RenderTexture.active = buffer;
                copy.ReadPixels(new Rect(0, 0, ImageWidth, ImageHeight), 0, 0, false);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
            }

            Color32[] pixels = copy.GetPixels32();
            if (!LooksLikePaper(pixels))
            {
                Object.Destroy(copy);
                ModLog.Info("絵はがきの画像を読み取れなかったので、絵はがきの文字は英語のまま表示します。");
                return null;
            }

            Fill(pixels, TitleArea, BlankForTitle, 0.969f);
            Fill(pixels, StampArea, BlankForStamp, 0.952f);
            Fill(pixels, AddressArea, BlankForAddress, 0.962f);
            copy.SetPixels32(pixels);
            copy.Apply(true, true);
            copy.name = OverlayName;
            copy.wrapMode = TextureWrapMode.Clamp;
            copy.filterMode = source.texture.filterMode;
            copy.anisoLevel = source.texture.anisoLevel;

            Sprite sprite = Sprite.Create(copy, new Rect(0, 0, ImageWidth, ImageHeight), new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = OverlayName;
            return sprite;
        }

        /// <summary>取り出した画像が、明るい紙の色をしているか (真っ黒・透明なら読み取りに失敗している)。</summary>
        private static bool LooksLikePaper(Color32[] pixels)
        {
            long sum = 0;
            for (int y = 150; y < 350; y += 10)
            {
                for (int x = 150; x < 550; x += 10)
                {
                    Color32 c = pixels[y * ImageWidth + x];
                    sum += c.a < 250 ? 0 : (c.r + c.g + c.b) / 3;
                }
            }

            return sum / (20 * 40) > 150;
        }

        /// <summary>blank の部分を、明るさを合わせて target に写す。画像のデータは下の行から並んでいる。</summary>
        private static void Fill(Color32[] pixels, RectInt target, RectInt source, float shade)
        {
            for (int row = 0; row < target.height; row++)
            {
                int from = (ImageHeight - 1 - (source.y + row)) * ImageWidth + source.x;
                int to = (ImageHeight - 1 - (target.y + row)) * ImageWidth + target.x;
                for (int column = 0; column < target.width; column++)
                {
                    Color32 c = pixels[from + column];
                    pixels[to + column] = new Color32((byte)(c.r * shade), (byte)(c.g * shade), (byte)(c.b * shade), c.a);
                }
            }
        }

        private GameObject Create(Transform picture, TMP_FontAsset font)
        {
            var overlay = new GameObject(OverlayName, typeof(RectTransform), typeof(CanvasGroup));
            overlays.RemoveAll(old => old == null);
            overlays.Add(overlay); // 途中で失敗しても Remove で片付けられるように、先に覚えておく
            overlay.layer = picture.gameObject.layer;
            var root = (RectTransform)overlay.transform;
            root.SetParent(picture, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(ImageWidth, ImageHeight);
            CanvasGroup group = overlay.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            Write(root, font, TitleArea, "郵便はがき", 41f, 6f, TextAlignmentOptions.Center);
            Write(root, font, StampText, "切手を\nお貼り\nください", 12.5f, 0f, TextAlignmentOptions.Center);
            Write(root, font, AddressText, "この面に宛名をお書きください", 13.5f, 0f, TextAlignmentOptions.Left);
            return overlay;
        }

        /// <summary>絵はがきは、少しずつ濃くなりながら現れる。重ねた文字も同じ濃さ・同じ大きさにする。</summary>
        private static void Follow(GameObject overlay, Image image)
        {
            Rect area = image.rectTransform.rect;
            float x = area.width / ImageWidth;
            float y = area.height / ImageHeight;
            if (image.preserveAspect)
            {
                x = y = Mathf.Min(x, y);
            }

            overlay.transform.localScale = new Vector3(x, y, 1f);
            overlay.GetComponent<CanvasGroup>().alpha = image.color.a;
        }

        private static void Write(RectTransform root, TMP_FontAsset font, RectInt target, string text, float size, float spacing, TextAlignmentOptions alignment)
        {
            var child = new GameObject(OverlayName + " part", typeof(RectTransform));
            child.layer = root.gameObject.layer;
            var rect = (RectTransform)child.transform;
            rect.SetParent(root, false);
            rect.anchorMin = new Vector2(target.x / (float)ImageWidth, 1f - target.yMax / (float)ImageHeight);
            rect.anchorMax = new Vector2(target.xMax / (float)ImageWidth, 1f - target.y / (float)ImageHeight);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            TextMeshProUGUI label = child.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.characterSpacing = spacing;
            label.lineSpacing = -12f;
            label.color = Ink;
            label.alignment = alignment;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.text = text;
        }
    }
}
