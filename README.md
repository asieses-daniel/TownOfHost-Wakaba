# Town Of Host-Wakaba

**わかば村**で利用・改変するために開発している、Among Us のホスト Mod です。<br>
[Town Of Host-K](https://github.com/KYMario/TownOfHost-K) をフォークしたものです。Town Of Host-K は [Town Of Host](https://github.com/tukasa0001/TownOfHost) のフォークです。

> [!IMPORTANT]
> この Mod は Town Of Host / Town Of Host-K の**非公式なプライベートフォーク**です。<br>
> Town Of Host-K 本体ではありません。この Mod についての質問や不具合報告を Town Of Host・Town Of Host-K・その他の Mod の開発者へ送らないでください。

## Among Us / Innersloth について

この Mod は非公式のものです。開発元の Innersloth はこの Mod の開発に一切関わっていません。<br>
この Mod の問題について Among Us の公式サポートへ問い合わせないでください。

This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained herein are property of Innersloth LLC. © Innersloth LLC.

この Mod は Innersloth の [Among Us Mod Policy](https://www.innersloth.com/among-us-mod-policy/) に従って開発・利用します。

## 配布について

- ソースコードはこのリポジトリで公開しています。
- **ビルド済みファイル（DLL）は配布していません。** GitHub の Release も作成しません。
- 使いたい方は、ご自身でビルドしてご利用ください（[ビルド方法](#ビルド方法)）。

### ビルドして利用する方へのお願い

この Mod はフォーク元の[フォークガイドライン](./ForkGuideline.md)でいう「プライベートフォーク」です。ビルドして利用する場合も、次のことを守ってください。

- ビルド済みファイルを、誰でもアクセスできる場所（Web サイト、SNS、公開 Discord サーバーなど）で公開・再配布しないでください。
- ゲームを始める前に、参加者全員へ「Town Of Host-K の非公式フォークを使っている」と伝えてください。
- この Mod を導入した状態で**公開ルームを建てないでください**。
- Town Of Host-K や Town Of Host の公式版だと名乗って使わないでください。
- Among Us やこの Mod で不正行為ができる機能を追加しないでください。

## 不具合報告・要望

不具合報告は、このリポジトリの [GitHub Issues](https://github.com/asieses-daniel/TownOfHost-Wakaba/issues) **のみ**で受け付けています。

- 報告するときは、Among Us のバージョン、この Mod のバージョン（コミット）、再現手順を書いてください。ログ（`BepInEx/LogOutput.log`）があると助かります。
- Issues 以外（DM・SNS など）での報告や問い合わせには対応しません。
- この Mod の不具合を Town Of Host・Town Of Host-K・Innersloth へ報告しないでください。

## 勧誘部屋について

公開ルームからこの Mod の部屋へ人を誘うこと（いわゆる勧誘部屋）は禁止です。<br>
Mod だと知らない一般のプレイヤーが参加してしまう可能性があるためです。

**禁止される行為**
- 非公開の Mod 部屋のコードを公開ルームで伝え、公開ルームの利用者を誘う
  - 部屋主や参加者がサブアカウントなどで公開ルームを建て、そこから非公開ルームへ誘う
  - 部屋主や参加者が公開ルームに入り、そこから非公開ルームへ誘う

**禁止されない行為**
- わかば村のコミュニティ内で非公開ルームのコードを共有し、身内で Mod 部屋を開く
- 上の禁止行為に当たらない参加型・身内村の配信

## ビルド方法

### 必要なもの
- [.NET SDK](https://dotnet.microsoft.com/download)（`net6.0` をビルドできるもの）
- [BepInEx](https://builds.bepinex.dev/projects/bepinex_be) **6.0.0-be.735**（`BepInEx-Unity.IL2CPP-win-x64`）を導入済みの Among Us（Steam 版など）
  - ビルドには、BepInEx の `core` と `interop` の DLL を参照します。一度 Among Us を起動して `BepInEx/interop` を生成しておいてください。

### 手順
1. このリポジトリをクローンします。
   ```powershell
   git clone https://github.com/asieses-daniel/TownOfHost-Wakaba.git
   ```
2. 環境変数 `AmongUs` に、BepInEx を導入した Among Us のフォルダを設定してビルドします。
   ```powershell
   $env:AmongUs = "C:\Program Files (x86)\Steam\steamapps\common\Among Us"
   dotnet build -c Release
   ```
3. ビルドが成功すると、`TownOfHost-Wakaba.dll` が `$(AmongUs)\BepInEx\plugins\` に自動でコピーされます。
4. Among Us を起動します。

> [!WARNING]
> - クローン先のフォルダのパスに日本語などの全角文字が含まれていると、ビルドに失敗します（GitInfo パッケージが Git を実行できないため）。`C:\src\TownOfHost-Wakaba` のように半角英数字だけのパスでビルドしてください。
> - Town Of Host-K（`TownOfHost-K.dll`）と同時に `plugins` フォルダへ入れないでください。

> [!NOTE]
> 対応する Among Us のバージョンは、フォーク元の Town Of Host-K に準じます（**19.0.0** 以降）。

## この Mod について

ホスト Mod なので、部屋主が Mod を導入していれば、参加者は Mod の導入やカスタムサーバーの追加なしで遊べます。

役職・モード・機能の詳細は、フォーク元の [Town Of Host-K Wiki](https://github.com/KYMario/TownOfHost-K/wiki) やゲーム内でご確認ください。<br>
わかば村向けに変更した内容は、このリポジトリのコミット履歴をご確認ください。

> [!NOTE]
> - 読み上げ設定は、棒読みちゃんを起動しているときだけ ON にしてください（自動で OFF になります）。
> - ポートは `TOH_WAKABA_DATA\options.txt` で設定できます。

## ライセンス

[GNU General Public License v3.0](./LICENSE) です。フォーク元のライセンスを引き継いでいます。

Town Of Host-K のボタン・ラベル・タブなどの画像は使用していません。

## クレジット

### フォーク元
[Town Of Host-K](https://github.com/KYMario/TownOfHost-K)<br>
　この Mod の直接のフォーク元です。<br>
　開発者: KY/けーわい、タイガー、夜藍、ねむa、はろん　／　サポーター: りぃりぃ

[Town Of Host](https://github.com/tukasa0001/TownOfHost)<br>
　Town Of Host-K のフォーク元（本家）です。

### TOHW で移植した Mod
TOHW で新しく移植した役職です（詳しくは [Credits.md](./Credits.md)）。

- [Town Of Host-Pko](https://github.com/satokazoku/TownOfHost-Pko): 波動砲、波動砲ジャッカル、弾（元ネタ: [SuperNewRoles](https://github.com/SuperNewRoles/SuperNewRoles)）
- [EndlessHostRoles](https://github.com/Gurge44/EndlessHostRoles): 自爆魔

### Town Of Host-K のクレジット
Town Of Host-K が参考・移植した Mod です（詳しくは [Credits.md](./Credits.md)）。

- [Town Of Host_Y](https://github.com/Yumenopai/TownOfHost_Y): 会議時の役職表示、会議拡張、ワーカホリック、属性名、一部役職
- [Town Of Host For E](https://github.com/AsumuAkaguma/TownOfHost_ForE): 機能やコメント取得の一部処理
- [Revolutionary Host Roles](https://github.com/sansaaaaai/Revolutionary-host-roles): カスタムボタン、リローダー、スタッフ、インセンダー
- [Town Of Host-H](https://github.com/Hyz-sui/TownOfHost-H): 10.24 アップデートへの対応
- [SuperNewRoles](https://github.com/ykundesu/SuperNewRoles): 天秤、ミーティングシェリフ、トイレファン、イビルギャンブラー、ペンギン、マッドスーサイド、ブラックリストなど
- [TheOtherRoles](https://github.com/TheOtherRolesAU/TheOtherRoles): カモフラージャー、ゲッサーなど
- [TheOtherRole GM](https://github.com/yukinogatari/TheOtherRoles-GM): 一部役職
- TOR_GM_Haoming_Edition: イビルトラッカー、シュレディンガーの猫など
- [Nebula On The Ship](https://github.com/Dolly1016/Nebula/): ドクター、スナイパー
- [au.libhalt.net](https://au.libhalt.net/): マッドジェスター
- [ExtremeRoles](https://github.com/yukieiji/ExtremeRoles): アサシン、マーリン
