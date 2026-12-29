このフォルダは「City of Gangsters 日本語化パッチ（非公式）」が作ったものです。

  fonts\        日本語を表示するためのフォント（Noto Sans JP / Noto Serif JP、SIL Open Font License 1.1）
  install.json  元に戻すときに使う記録
  backup\       もともと同じ名前のファイルがあったときの控えと、Loc にあった訳の写し（ある場合だけ）

手で消さずに、日本語化パッチのツールの「元に戻す」を使ってください。
ツールをなくしたときは、次のページからもう一度ダウンロードできます。
https://github.com/utausnskareshi/cityofgangsters-japanese-mod

ツールが手に入らないときは、次の順に、手で元に戻せます。
  1. ゲームの設定画面で言語を「English」などに切り替えて、ゲームを終了します。
  2. ゲームのフォルダの CoG_Data\StreamingAssets\Loc から、ja.txt、ja2.txt、jatut.txt を削除します。自分で取った訳の写しも Loc にあれば、別の場所へ移します。
     この README.txt と同じ場所に backup\ があれば、中のファイルを Loc に移します。ただし、名前の最後が「.old1」のように「.old」と数字のものは Loc に移さず、必要なら別の場所へ移します。
  3. CoG_Data\Managed の CityOfGangstersJP.dll と、この README.txt があるフォルダ（CityOfGangstersJP）を削除します。
  4. Epic Games Launcher で City of Gangsters の「検証」を実行します。起動時の設定ファイルが元に戻ります。
