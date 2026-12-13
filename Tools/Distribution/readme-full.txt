Town Of Host-Wakaba  導入方法
==================================================

Town Of Host-Wakaba は、Among Us のホスト Mod「Town Of Host-K」の
非公式フォーク(わかば村向けの改造版)です。
部屋主(ホスト)だけが導入すれば遊べます。参加する人は導入しなくても参加できます。


■ 必要なもの
--------------------------------------------------
・PC 版の Among Us(Steam 版 / Epic Games 版)
・初回起動時のインターネット接続(BepInEx が必要なファイルを自動でダウンロードします)


■ 導入方法(かんたん)
--------------------------------------------------
1. この ZIP を右クリック →「すべて展開」で展開します。
   (ZIP を開いただけの状態では動きません。必ず展開してください)
2. 展開したフォルダの中の「インストール.bat」をダブルクリックします。
   ・「Windows によって PC が保護されました」と出たら、
     「詳細情報」→「実行」を押してください。
   ・Among Us のフォルダを自動で探します。表示されたフォルダでよければ Y を押して Enter。
     見つからないときは、フォルダを選ぶ画面が出るので Among Us のフォルダを選びます。
   ・Among Us を起動したままだと、終了するまで待ちます。
   ・ほかの Mod が入っていた場合、そのファイルは Among Us のフォルダの中の
     「TOHW_backup」フォルダへよけます(消しません)。
3. 「完了しました」と出たら、いつもどおり Among Us を起動します。
   ・初回だけ、起動までに数分かかります(黒い画面や反応がない状態が続きます)。
     終わるまでそのまま待ってください。
   ・タイトル画面の右上に「Town Of Host-Wakaba」と表示されれば導入完了です。


■ 新しい版が配られたとき
--------------------------------------------------
・「アップデート.bat」が入った小さい ZIP(…-update.zip)が配られたら、
  同じように展開して「アップデート.bat」をダブルクリックするだけで入れ替わります。
・前の版は「TOHW_backup」フォルダに3つまで残ります。
・完全版の ZIP がもう一度配られたときは、「インストール.bat」をもう一度実行すれば上書きされます。


■ 手動で導入する方法(bat が使えないとき)
--------------------------------------------------
1. この ZIP を展開します。
2. 「files」フォルダの中身(BepInEx フォルダ、dotnet フォルダ、winhttp.dll など)を、
   すべて Among Us のフォルダにコピーします。
   ・Steam 版:Steam のライブラリで Among Us を右クリック
     →「管理」→「ローカルファイルを閲覧」で開くフォルダ
     (「Among Us.exe」があるフォルダです)
3. いつもどおり Among Us を起動します。


■ うまく起動しないとき
--------------------------------------------------
・初回起動はインターネットに接続した状態で行ってください。
・bat の画面に赤い文字でエラーが出たときは、画面を撮影して部屋主に送ってください。
・ウイルス対策ソフトが winhttp.dll を止めることがあります。その場合は除外設定をしてください。
・Among Us がアップデートされた直後は、Mod が動かないことがあります。
・不具合は https://github.com/asieses-daniel/TownOfHost-Wakaba/issues で受け付けています。
  Town Of Host / Town Of Host-K / Innersloth には問い合わせないでください。


■ アンインストール(Mod なしに戻す)方法
--------------------------------------------------
Among Us のフォルダから、次のファイルとフォルダを削除してください。
  ・winhttp.dll
  ・doorstop_config.ini
  ・.doorstop_version
  ・changelog.txt
  ・BepInEx フォルダ
  ・dotnet フォルダ
  ・Language フォルダ / TOH_WAKABA_DATA フォルダ / TOHW_backup フォルダ(Mod が作ったフォルダです)
削除するだけで元の Among Us に戻ります。
(心配な場合は Steam の「ゲームファイルの整合性を確認」も行ってください)


■ 守ってほしいこと
--------------------------------------------------
・このファイルを、誰でもアクセスできる場所(Web サイト、SNS、公開 Discord サーバーなど)で
  公開・再配布しないでください。
・ゲームを始める前に、参加者全員へ「Town Of Host-K の非公式フォークを使っている」と伝えてください。
・この Mod を導入した状態で公開ルームを建てないでください。
・公開ルームから Mod の部屋へ人を誘わないでください(勧誘部屋の禁止)。
・Town Of Host-K や Town Of Host の公式版だと名乗って使わないでください。
・配信や動画投稿をするときは、画面右上の Mod の表示(Mod スタンプ)を隠さないでください。


■ ライセンス・ソースコード
--------------------------------------------------
・Town Of Host-Wakaba:GNU General Public License v3.0
  ソースコード:https://github.com/asieses-daniel/TownOfHost-Wakaba
・BepInEx 6.0.0-be.735(Mod を動かすための土台):GNU LGPL v2.1
  https://github.com/BepInEx/BepInEx


This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein
is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained
herein are property of Innersloth LLC. © Innersloth LLC.
