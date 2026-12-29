using System;
using TMPro;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 新聞の題字は画像に描かれているので、翻訳ファイルでは日本語にできない。
    /// 同じ画像の無地の部分を題字の上に重ね、その上に日本語の題字を置く。
    /// ゲームの画像を加工したり、配布物に入れたりはしていない。
    /// </summary>
    internal sealed class NewspaperMasthead
    {
        private const string OverlayName = "CityOfGangstersJP Masthead";

        // 画像 (770x550) の中での位置。原点は左上。
        private const float ImageWidth = 770f;
        private const float ImageHeight = 550f;
        private static readonly Rect TitleArea = new Rect(150, 37, 474, 44);
        private static readonly Rect InfoArea = new Rect(62, 87, 644, 11);
        private static readonly Rect InfoText = new Rect(68, 87, 636, 11);
        private static readonly Rect BlankForTitle = new Rect(150, 116, 474, 44);
        private static readonly Rect BlankForInfo = new Rect(120, 150, 586, 11);
        private static readonly Color Ink = new Color(0.10f, 0.10f, 0.10f, 0.95f);

        private GameObject overlay;

        public void Show(GameObject newspaper, TMP_FontAsset font)
        {
            if (newspaper == null || font == null || overlay != null)
            {
                return;
            }

            Transform background = newspaper.transform.Find("Panel/BG");
            Image image = background == null ? null : background.GetComponent<Image>();
            if (image == null || image.sprite == null || image.sprite.texture == null)
            {
                return;
            }

            overlay = new GameObject(OverlayName, typeof(RectTransform));
            overlay.layer = newspaper.layer;
            var root = (RectTransform)overlay.transform;
            root.SetParent(background, false);
            Stretch(root, Vector2.zero, Vector2.one);

            Cover(root, image, TitleArea, BlankForTitle, 0.905f);
            Cover(root, image, InfoArea, BlankForInfo, 0.93f);
            Write(root, font, TitleArea, "シティ・デイリー・トリビューン", 31f, TextAlignmentOptions.Center);
            Write(root, font, InfoText, "第79巻　第113号", 9f, TextAlignmentOptions.Left);
            Write(root, font, InfoText, "編集長　ジョン・ドゥ", 9f, TextAlignmentOptions.Center);
            Write(root, font, InfoText, "定価2セント", 9f, TextAlignmentOptions.Right);
        }

        public void Remove()
        {
            if (overlay != null)
            {
                UnityEngine.Object.Destroy(overlay);
                overlay = null;
            }
        }

        private static void Cover(RectTransform root, Image image, Rect target, Rect blank, float shade)
        {
            Vector4 uv = DataUtility.GetOuterUV(image.sprite);
            float width = uv.z - uv.x;
            float height = uv.w - uv.y;
            RawImage cover = Child(root, target).AddComponent<RawImage>();
            cover.texture = image.sprite.texture;
            cover.uvRect = new Rect(
                uv.x + width * blank.x / ImageWidth,
                uv.y + height * (1f - blank.yMax / ImageHeight),
                width * blank.width / ImageWidth,
                height * blank.height / ImageHeight);
            cover.color = new Color(shade, shade, shade, 1f);
            cover.raycastTarget = false;
        }

        private static void Write(RectTransform root, TMP_FontAsset font, Rect target, string text, float size, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI label = Child(root, target).AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = size;
            label.color = Ink;
            label.alignment = alignment;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.text = text;
        }

        private static GameObject Child(RectTransform root, Rect area)
        {
            var child = new GameObject(OverlayName + " part", typeof(RectTransform));
            child.layer = root.gameObject.layer;
            var rect = (RectTransform)child.transform;
            rect.SetParent(root, false);
            Stretch(
                rect,
                new Vector2(area.x / ImageWidth, 1f - area.yMax / ImageHeight),
                new Vector2(area.xMax / ImageWidth, 1f - area.y / ImageHeight));
            return child;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
