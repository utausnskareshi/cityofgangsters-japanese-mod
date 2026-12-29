# City of Gangsters 日本語化パッチ（非公式）

Epic Games 版 [City of Gangsters](https://store.epicgames.com/ja/p/city-of-gangsters-6c2974) を日本語で遊べるようにする、非公式のファン翻訳パッチです。
ゲームの開発元（SomaSim）、販売元（Kasedo Games）、Epic Games とは関係ありません。不具合や誤訳のご報告は、開発元・販売元ではなく、このリポジトリの [Issues](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/issues) へお願いします。

翻訳は AI（Anthropic の Claude）を使って行いました。人による全面的な校正はしていないため、誤訳や不自然な表現が残っている可能性があります。

**権利者から指摘があった場合は、公開を停止します。**

*An unofficial Japanese fan translation for the Epic Games version of City of Gangsters. Not affiliated with SomaSim, Kasedo Games or Epic Games. It will be taken down if the rights holders ask for it.*

![日本語化ツールの画面。左は日本語化する前、右は日本語化したあと](docs/images/patcher.png)

## 特長

- **画面、会話、百科事典、チュートリアルまで翻訳**：言語ファイルにある文章をすべて訳しています。
- **ボタンひとつで日本語化・元に戻す**：「日本語化する」で日本語になり、「元に戻す」で日本語化する前の状態に戻ります。
- **ゲームの場所は自動で判定**：Epic Games Launcher の新しいバージョンと従来のバージョンの両方に対応しています。
- **オフラインで完結**：インターネット接続も、.NET などの追加インストールも不要です（必要なものはすべて exe に入っています）。
- **ゲームのプログラム・画像・音声は書き換えない**：言語ファイルやフォントを追加し、起動時の設定ファイルに読み込みの指定を書き足すだけです。
- **日本語向けの表示**：Noto Sans JP / Noto Serif JP で表示し、両端そろえの文章の空白が不自然に広がったり、文の最後の1文字だけが次の行に残ったりするのを防ぎます。新聞の題字と、絵はがきに印刷された文字も日本語になります。
- **いつでも英語に切り替え可能**：ゲームの設定画面の言語一覧に「日本語」が加わります。

人の名前、店の名前、通りの名前は、雰囲気を残すため英字のままです（組織は「Reiter一家」のように表示します）。追加コンテンツ（DLC）の文章も訳していますが、動作の確認は本編だけで行いました。

## 使い方

1. [Releases](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/releases) から `CityOfGangstersJP-v*.zip` をダウンロードし、「すべて展開」でデスクトップなど**ゲームのフォルダ以外の場所**に展開します。
2. ゲームを終了した状態で `CityOfGangstersJP.exe` を起動します。ゲームがインストールされていない場合は、その旨を表示して終了します。
3. 「日本語化する」を押します。
4. ゲームを起動します。

元に戻すときは、もう一度 `CityOfGangstersJP.exe` を起動して「元に戻す」を押します。**ゲームをアンインストールするときは、先に「元に戻す」を押してください。**

**動作環境**：Windows 10 / 11（64 ビット）、Epic Games 版 City of Gangsters（動作確認：1.4.3.5。メインメニューの表示は 1.4.3）。Steam 版などは対象外です。

### 新しいバージョンへの更新

新しいバージョンの `CityOfGangstersJP.exe` を起動して「v○○ に更新する」を押します。先に「元に戻す」をする必要はありません。

### ゲームが更新されたとき

ゲームの更新や Epic Games Launcher の「検証」で日本語化が外れることがあります。ツールを起動して「修復する」を押すと、もう一度日本語になります。更新で増えた文章は、このパッチが対応するまで英語で表示されます。

### SmartScreen の警告について

コード署名をしていないため、「Windows によって PC が保護されました」と表示されることがあります。
[Releases](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/releases) の `SHA256SUMS.txt` とハッシュ値が一致することを確認してから、「詳細情報」→「実行」で起動してください。

```powershell
Get-FileHash .\CityOfGangstersJP.exe -Algorithm SHA256
```

## しくみ

ゲームは `CoG_Data\StreamingAssets\Loc` にある言語ファイルを自動で読み込み、設定画面の言語一覧に並べます。パッチはそこに日本語のファイルを置き、足りないところ（日本語のフォントなど）を小さなプラグインで補います。

| 変更する場所 | 内容 | 元に戻すと |
|---|---|---|
| `CoG_Data\StreamingAssets\Loc\ja.txt`、`ja2.txt`、`jatut.txt` | 日本語訳（追加） | 削除 |
| `CoG_Data\Managed\CityOfGangstersJP.dll` | 日本語のフォントの表示と、言語ファイルだけでは訳せない部分（新聞の題字、絵はがきの印刷文字など）を受け持つプラグイン（追加） | 削除 |
| `CityOfGangstersJP` フォルダ | フォント、復元のための記録（追加） | 削除 |
| `CoG_Data\ScriptingAssemblies.json`、`RuntimeInitializeOnLoads.json` | 起動時にプラグインを読み込む指定を1項目ずつ書き足す | 元の内容に戻す |
| `%USERPROFILE%\AppData\LocalLow\SomaSim\City of Gangsters\prefs-epic\settings.txt` | ゲームの言語を日本語にする | 元の言語に戻す（ほかの設定は残す） |

途中で失敗したときは、処理を始める前の状態に戻します（戻しきれないときは、その旨と直し方を表示します）。セーブデータには触れません。
置いた訳（`ja.txt` など）を自分で書き換えた場合、その内容は「更新する」「修復する」「元に戻す」で失われます。残したいときは、先にゲームのフォルダ以外の場所へ写しておいてください。

## 誤訳を見つけたら

[Issues](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/issues/new/choose) の「誤訳・表記の報告」から、場面と今の訳をお知らせください。スクリーンショットがあると助かります。

次の2つは、誤訳や不具合ではありません。

- 英語版の文章に誤りがあるところ（ビールとシードルの条例の取り違えなど）は、ゲームの実際の動作に合わせて訳しています。
- 「?」とだけ表示されるところ（裏計画の結末の一部など）は、英語版にも文章が入っていません。

## 開発

| 場所 | 内容 |
|---|---|
| `translation/ja.txt`、`ja2.txt`、`jatut.txt` | 日本語訳。ゲームが読む言語ファイルそのもの（1行に「キー、タブ、訳」） |
| `src/CityOfGangstersJP.Core` | ゲームの検出、日本語化と復元の処理 |
| `src/CityOfGangstersJP.Patcher` | 日本語化ツール（WPF） |
| `src/CityOfGangstersJP.Runtime` | ゲームの中で動くプラグイン |
| `tools/check_translation.py` | 訳の検査（差し込みやタグの崩れ、訳のない項目） |
| `tools/build_release.py` | 配布用 zip の作成 |

ビルドには Windows、.NET 10 SDK、Python 3.11 以降、Git と、インストール済みのゲームが必要です。ゲームはプラグインのビルドと訳の検査のために読むだけで、変更しません。ゲームが `C:\Program Files\Epic Games\CityofGangsters` 以外の場所にあるときは、環境変数 `COG_GAME_DIR` にゲームのフォルダを設定します。

```powershell
python -I tools/build_release.py
```

`dist/` に配布用 zip、`SHA256SUMS.txt`、Release の説明文ができます。

## 権利とライセンス

このリポジトリと配布物には、ゲームのファイル、英語の原文、ゲームのプログラムを逆コンパイルしたものを含めていません。遊ぶには、正規に入手したゲームが必要です。ゲームの利用規約をご確認のうえ、ご自身の責任でお使いください。

- **プログラムと説明書**：[MIT License](LICENSE)。Copyright (c) 2026 歌うＬＩＮＥ彼氏
- **日本語訳**（`translation/ja*.txt`）：MIT License の対象外です。City of Gangsters とその文章の権利は、SomaSim、Kasedo Games などの権利者に帰属します。日本語訳は、正規に入手したゲームと組み合わせて使うためだけに提供しています。
- **フォント Noto Sans JP / Noto Serif JP**（`assets/fonts`）：[SIL Open Font License 1.1](assets/fonts/OFL.txt)。[配布元](https://github.com/notofonts/noto-cjk)のファイルを変更せずに使っています。
- **Microsoft .NET 10**（配布している `CityOfGangstersJP.exe` に入っているランタイムと WPF。このリポジトリには含みません）：MIT License。一部は Microsoft の .NET Library License と Windows SDK License です。対象のファイルと条件は、zip の `README.txt` と `licenses` フォルダをご覧ください。

権利者の方へ：公開の停止や内容の修正が必要な場合は、[Issues](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/issues) でお知らせください。速やかに対応します。

*To the rights holders: if you would like this project to be taken down or corrected, please [open an issue](https://github.com/utausnskareshi/cityofgangsters-japanese-mod/issues/new) (English is fine). It will be handled promptly.*
