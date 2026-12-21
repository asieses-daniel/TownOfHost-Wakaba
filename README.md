<h1 align="center"><img src="./docs/images/banner.webp" alt="Town Of Host-Wakaba" width="100%"></h1>

Among Us のホスト Mod [Town Of Host-K](https://github.com/KYMario/TownOfHost-K) を、**Discord で集まって Among Us を遊ぶ人・配信する人** 向けに改変した、非公式のフォークです。<br>
Town Of Host-K は [Town Of Host](https://github.com/tukasa0001/TownOfHost) のフォークです。

## TOHW の特徴

### 🎙️ Discord の自動ミュート
Discord の bot と連携して、ボイスチャンネルのミュートをゲームの進行に合わせて自動で切り替えます。手で切り替える手間も、切り替え忘れもなくなります。

- タスク中は、生きている人をミュートし、スピーカーもミュートします。死んだ人どうしは話せます。
- 会議中は、生きている人が話せて、死んだ人は聞くだけになります。
- 死んだ扱いになるのは会議が始まったときなので、キルされたことが声でばれません。
- ゲームの名前と Discord の名前が同じ人は、ボタン 1 つで紐づきます。違う人は、ロビーのパネルで手動で紐づけられます。
- bot を増やすと、人数が多くてもミュートが速く届きます。

➡ 設定のしかた: [Discord との連携の設定](./docs/discord-setup.md#discord-の自動ミュート)

### 📺 配信の概要欄にそのまま貼れる文面を Discord に投稿
ロビーのボタン 1 つで、**参加者の一覧と配役の設定** を、YouTube などの概要欄にそのまま貼れる文面にして Discord に投稿します。<br>
遊び方・ルール・登場する役職とその説明も入るので、Mod を知らない視聴者にも伝わります。参加者の一覧を載せるかどうかは設定で選べます。

➡ 設定のしかた: [ウェブフックの送信](./docs/discord-setup.md#ウェブフックの送信)

### 🏆 試合結果を Discord に自動で投稿
試合が終わると、結果画面の画像と、陣営ごとに並べた試合結果の文字を Discord に投稿します。<br>
あわせて、死んだ順やキルした人などが入った集計用の `result.json` も付けるので、戦績の集計にも使えます。

➡ 設定のしかた: [ウェブフックの送信](./docs/discord-setup.md#ウェブフックの送信)

### 🎭 オリジナル役職
TOHW オリジナルの役職を 16 個入れています。はしごを外して転落させる「はしご外し」、ベントのつながりに沿って自動で移動する「ベントウォーカー」、「肉」と「うどん」をそろえると単独勝利する「肉うどん」などです。<br>
ほかの Mod から移植した役職や、TOH-K から仕様を変えた役職もあります。

➡ 役職の使い方: [役職の説明](./docs/roles/README.md) / TOH-K からの変更点: [CHANGES-from-TOHK.md](./CHANGES-from-TOHK.md)

### 🤝 Mod なしの参加者も同じように遊べる
ホスト Mod なので、参加者は Mod を入れなくても遊べます。役職は、ホスト・Mod あり・Mod なしで同じように使えるように作っています。

> [!IMPORTANT]
> この Mod は Town Of Host / Town Of Host-K の**非公式なフォーク**です。<br>
> Town Of Host-K 本体ではありません。この Mod についての質問や不具合報告を Town Of Host・Town Of Host-K・その他の Mod の開発者へ送らないでください。

## Among Us / Innersloth について

この Mod は非公式のものです。開発元の Innersloth はこの Mod の開発に一切関わっていません。<br>
この Mod の問題について Among Us の公式サポートへ問い合わせないでください。

This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained herein are property of Innersloth LLC. © Innersloth LLC.

この Mod は Innersloth の [Among Us Mod Policy](https://www.innersloth.com/among-us-mod-policy/) に従って開発・利用します。

## 導入方法

ビルド済みのファイルは [Releases](https://github.com/asieses-daniel/TownOfHost-Wakaba/releases) で配布しています。用途に合わせて、次のどれかをダウンロードしてください。

| ファイル | こんな人向け |
|---|---|
| `TownOfHost-Wakaba-<版>.zip` | はじめて入れる人。中の bat を実行すると、Among Us のフォルダへ BepInEx と Mod を入れます |
| `TownOfHost-Wakaba-<版>-update.zip` | すでに入れている人。中の bat を実行すると、Mod だけを新しい版に入れ替えます |
| `TownOfHost-Wakaba-<版>-manual.zip` | 自分で入れられる人。中身を Among Us のフォルダへそのままコピーします |
| `TownOfHost-Wakaba-<版>-dll.zip` | `TownOfHost-Wakaba.dll` だけ。`BepInEx\plugins` の dll を差し替えます |

自分でビルドして使うこともできます（[ビルド方法](#ビルド方法)）。

### 利用する方へのお願い

- ゲームを始める前に、参加者全員へ「Town Of Host-K の非公式フォークを使っている」と伝えてください。
- この Mod を導入した状態で**公開ルームを建てないでください**（Mod 側でも建てられないようにしています）。
- Town Of Host-K や Town Of Host の公式版だと名乗って使わないでください。
- Among Us やこの Mod で不正行為ができる機能を追加しないでください。
- この Mod を改変して配布するときは、[GNU General Public License v3.0](./LICENSE) とフォーク元の[フォークガイドライン](./ForkGuideline.md)に従ってください。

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
- 知り合いどうしのコミュニティ内で非公開ルームのコードを共有し、身内で Mod 部屋を開く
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
TOH-K から追加・変更・削除した役職と機能は、[CHANGES-from-TOHK.md](./CHANGES-from-TOHK.md) にまとめています。<br>
追加・変更した役職の詳しい使い方は、[役職の説明](./docs/roles/README.md) をご覧ください。

Discord の自動ミュートや、試合結果・配役設定のウェブフック送信を使うときは、[Discord との連携の設定](./docs/discord-setup.md) をご覧ください。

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
TOHW で新しく移植した役職です（詳しくは [Credits.md](./Credits.md)）。<br>
TOH-K から追加・変更・削除した役職と機能は [CHANGES-from-TOHK.md](./CHANGES-from-TOHK.md) にまとめています。

- [Town Of Host-Pko](https://github.com/satokazoku/TownOfHost-Pko): 波動砲、波動砲ジャッカル、弾（元ネタ: [SuperNewRoles](https://github.com/SuperNewRoles/SuperNewRoles)）
- [EndlessHostRoles](https://github.com/Gurge44/EndlessHostRoles): 自爆魔
- [The Other Roles](https://github.com/TheOtherRolesAU/TheOtherRoles): ゲッサー、イビルゲッサー（TOH-K の属性を、独立した役職に作り直し）
- [SuperNewRoles](https://github.com/SuperNewRoles/SuperNewRoles): 純愛者（会議中に告白して相手を選ぶ形に仕様を変更）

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
