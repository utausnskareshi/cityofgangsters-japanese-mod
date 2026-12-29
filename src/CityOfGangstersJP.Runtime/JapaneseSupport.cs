using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CityOfGangstersJP
{
    /// <summary>
    /// 言語の設定を見張り、日本語が選ばれている間だけ、日本語フォントなどの表示調整を有効にする。
    /// ほかの言語に切り替えると、ゲーム本来の表示に戻す。
    /// </summary>
    internal sealed class JapaneseSupport : MonoBehaviour
    {
        private const string Japanese = "ja";
        private const int MaxFailures = 3;

        private readonly JapaneseFonts fonts = new JapaneseFonts();
        private readonly NewspaperMasthead masthead = new NewspaperMasthead();
        private readonly PostcardPrint postcard = new PostcardPrint();
        private readonly JustifiedText justified = new JustifiedText();

        // 言語ファイルに訳の項目があるのに、使われていない
        private readonly FixedLabels saveWindow = new FixedLabels(new Dictionary<string, Func<string>>
        {
            { "Panel/Buttons/Load/Text", () => GameAccess.Translation("ui.saveload.load") },
            { "Panel/Buttons/Save/Text", () => GameAccess.Translation("ui.saveload.save") },
            { "Panel/Buttons/Delete/Text", () => GameAccess.Translation("ui.saveload.delete") },
        });

        // 言語ファイルに項目がない
        private readonly FixedLabels electionDay = new FixedLabels(new Dictionary<string, Func<string>>
        {
            { "Panel/Election Info/Counting", () => "開票中……" },
        });

        private string language; // 表示の調整が済んだ言語
        private bool sceneChanged;
        private bool fontsReady;
        private bool endingsKept;
        private int failures;
        private Decoration[] decorations;

        private void Awake()
        {
            decorations = new[]
            {
                new Decoration("新聞の題字", () => masthead.Show(GameAccess.OpenNewspaper(), fonts.Serif), masthead.Remove),
                new Decoration("絵はがきの文字", () => postcard.Show(GameAccess.OpenPhotoWindow(), fonts.Serif), postcard.Remove),
                new Decoration("セーブ画面のボタン", () => saveWindow.Show(GameAccess.OpenSaveWindow()), saveWindow.Remove),
                new Decoration("開票中の文字", () => electionDay.Show(GameAccess.OpenElectionDay()), electionDay.Remove),
                new Decoration("文の終わりの折り返し", KeepSentenceEndings, () => { }),
            };
        }

        /// <summary>ゲームは言語ファイルを起動したときに1度だけ読み込むので、1度だけ行えばよい。日本語の文しか変わらないので、元に戻す必要はない。</summary>
        private void KeepSentenceEndings()
        {
            if (!endingsKept)
            {
                GameAccess.RewriteTexts(SentenceEndings.Keep);
                endingsKept = true;
            }
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            sceneChanged = true;
        }

        // ゲームの処理が終わったあと、画面の文字が組まれる前に動くよう LateUpdate を使う。
        private void LateUpdate()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                ModLog.Warn("処理に失敗しました", e);
                failures++;
                if (failures >= MaxFailures)
                {
                    ModLog.Info("日本語の表示調整を停止します。文字はゲーム内蔵のフォントで表示されます。");
                    enabled = false;
                    RestoreOriginalDisplay();
                }
            }
        }

        /// <summary>ゲーム本来の表示に戻す。1つ失敗しても、残りは戻す。</summary>
        private void RestoreOriginalDisplay()
        {
            foreach (Action undo in new Action[] { justified.Disable, fonts.Disable })
            {
                try
                {
                    undo();
                }
                catch (Exception e)
                {
                    ModLog.Warn("表示を元に戻せませんでした", e);
                }
            }

            foreach (Decoration decoration in decorations)
            {
                decoration.Remove();
            }
        }

        private void Step()
        {
            string now = GameAccess.CurrentLanguage();
            if (now == null)
            {
                return;
            }

            bool changed = now != language;
            if (now == Japanese)
            {
                // 場面が変わると、新しく読み込まれたフォントが増えていることがある
                if (changed || sceneChanged || !fontsReady)
                {
                    fontsReady = fonts.Enable();
                    if (fontsReady && !fonts.PreloadStarted)
                    {
                        StartCoroutine(fonts.Preload());
                    }
                }

                justified.Enable();
                justified.Apply();
                foreach (Decoration decoration in decorations)
                {
                    decoration.Show();
                }
            }
            else if (changed)
            {
                RestoreOriginalDisplay();
            }

            // 途中で失敗したときは、次のフレームでもう一度行う
            language = now;
            sceneChanged = false;
        }
    }
}
