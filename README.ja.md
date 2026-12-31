# D365FO.SmartDiff

[English](README.md) | [简体中文](README.zh-CN.md) | **日本語**

![Visual Studio で X++ コードと AOT プロパティの差分を表示](docs/images/SmartDiff-ja.png)

D365FO.SmartDiff は、TFVC で管理している Dynamics 365 Finance & Operations の変更をレビューするための拡張機能です。Visual Studio 2022 と 2026 に対応しています。

AOT の XML ファイルには、X++ のメソッドとメタデータが一緒に保存されていることがあります。SmartDiff では、コードの差分をメソッドごとに、プロパティの変更前後の値を AOT の要素ごとに確認できます。元の XML を確認したいときは、ファイルごとに「生 XML」に切り替えられます。

## 変更セットのレビュー

1. チーム エクスプローラーで「変更セットの詳細」を開き、**D365FO SmartDiff** を展開します。
2. 「比較対象」で「前のバージョン」を選び、「PR レビュー表示」をオンにして「すべてのファイル」をクリックします。
3. 左側の一覧からファイルを選んで差分を確認します。レビューが済んだら「確認済み」にチェックを入れると、そのファイルが折りたたまれます。

---

## 主な機能

- **GitHub PR 風マルチファイルレビューウィンドウ**
  - **マルチセッション独立タブ**：保留中の変更、変更セット、シェルブセット、コードレビュー（`ViewCodeReview`）をそれぞれ独立した MDI タブで開くことができ、相互に上書きしません。
  - **ファイル単位の動的切替（`D365 スマート` | `生 XML`）**：各 D365 XML カード上で、スマート解析表示とネイティブ生 XML 比較を即座に切り替え可能。**「↗ 個別比較」**ボタンもそのカードの現在モードに従って `.xpp` または生 `.xml` の VS 比較タブを開きます。
  - **充実したレビュー操作**：Unified（統合） / Split（並べて表示）切替、空白を無視、行内ワード単位ハイライト、X++/XML シンタックス色分け、コンテキスト折りたたみ（既定 3 行、クリック展開可）、`確認済 (Viewed)` チェックと進捗表示、クイックフィルター（`すべて` / `コード変更` / `メタデータ` / `BP 指摘` / `未確認`）、コード・Diff・XPath コピー、大規模シェルブセット向けの WPF 仮想化・自動折りたたみに対応。
- **TFVC ネイティブ右クリックメニューの統合**
  - チームエクスプローラーの **含まれる変更 / 除外された変更 / 変更セットの詳細 / シェルブセットの詳細 / コードレビューの詳細 / シェルブセットの検索** の比較メニューを自動フック。
  - `.xml` ファイルの右クリックメニューに **「D365 スマート比較 (X++ & メタデータ)」** と **「ネイティブ XML 比較 (生 XML)」** を直接追加します。
- **Microsoft 公式 D365 ツール準拠の解析ロジック**
  - **X++ 抽出**：`<Declaration>`、`<UnparsableSource>`（構文エラー時の未解析ソース）、ソート済み `<Methods>`、Form の `<DataSources>` / `<Fields>` / `<DataControls>` / `<Members>/<Conflict>` / `DeltaMethods`、および `<AxMacroDictionary>`（`<Source>` / `<Macros>`）を網羅。CDATA/XML 実体参照を復元し、文字列リテラル内の `\t` を保持したまま行頭インデントのタブのみを正規化します。
  - **ノイズ除去メタデータ比較＋完全 XPath 表示**：Microsoft 公式 `Microsoft.Dynamics.AX.Metadata` の `IKeyedObject` 複合キー（`Name`、`DataField`、`MapField`+`MapFieldTo`、リレーション制約、EDT 参照など）で XML 並び順ノイズを排除。セキュリティ権限の `<Methods>`（`AxSecurityDataEntityMethodPermission`）も欠落なく比較し、公式 AOT プロパティ表示名と完全な **XML XPath**（右クリックで **XPath をコピー** 可能）を表示。さらに編集中の `.label.txt` と `%SERVICEDRIVE%\AosService\PackagesLocalDirectory` から `@Model:LabelId` / `@SYS12345` をインライン翻訳します。
  - **厳格な XML フィルタと安全性**：ホワイトリスト内の有効な D365 AOT XML のみ変換し、`.csproj`、`.rnrproj`、`App.config`、`AxLabelFile`、`AxResource`、一般 XML は 100% そのまま透過します。DTD および外部実体は無効化（XXE 対策済み）。
- **オンデマンド非同期 Best Practice (BP) チェック**
  - 日常の比較速度を優先し既定では無効（`false`）。PR レビューウィンドウ上部の **「BP チェック実行」** からいつでも非同期・並列・キャンセル可能で実行できます。
  - 最新の `BPCheck.xml`、`SERVICEDRIVE` / `DynamicsVSTools` から動的検出する外部プロセス `xppbp.exe`（絶対パスハードコードなし）、および静的ルール（`ttsbegin`/`ttscommit` 不整合、`while select` 内 `ttsbegin`、ハードコード文字列、XML ドキュメント欠落、Public Data Entity 命名、テーブルインデックス/キャッシュ）を組み合わせて判定します。
- **日・英・中の 3 言語自動ローカライズ**
  - 起動時に Visual Studio の表示言語（`IUIHostLocale` / `DTE2.LocaleID`）を自動検出し、すべての UI（チームエクスプローラー、右クリックメニュー、PR レビュー画面、進捗ダイアログ、通知、オプション画面）および D365 Label 参照優先言語（未翻訳キーは `en-US` へフォールバック）を自動切替します。
- **高パフォーマンス・UI 非ブロック設計**
  - `SemaphoreSlim(4)` 並列ダウンロード/解析とネイティブ `IVsThreadedWaitDialog2` 進捗・キャンセル対応、省メモリ Myers Diff、イベント駆動 `WindowEvents.WindowClosing` タブ管理を採用。

---

## 設定と構成可能なオプション

- **Visual Studio 2026**：新しい **Unified Settings UI**（`ツール -> オプション -> D365FO SmartDiff`）へ完全移行済み。5 つのカテゴリ（`全般`、`D365 スマート解析と BP`、`PR レビュー表示`、`パフォーマンスと並列処理`、`比較ツールとメンテナンス`）およびネイティブ操作ボタン（**TFVC 外部比較ツールの構成...**、**BP・ラベル キャッシュをクリア**）を提供します。
- **Visual Studio 2022**：従来のタブ形式の **ツール -> オプション -> D365FO SmartDiff** ページ（`General` / `Diff Tool`）からすべてのオプションをそのまま構成できます。

| カテゴリ | オプション | 既定値 | 説明 |
| --- | --- | :---: | --- |
| **全般** | 比較モードと既定モード | 切替可（PR レビュー表示） | PR レビュー表示、個別比較、または Team Explorer 切替と初期状態を設定します。 |
| **全般** | TFVC 右クリック比較メニューの自動ルーティング | **オン (`true`)** | D365 AOT XML の右クリック比較を自動的にスマート比較へ送ります。 |
| **全般** | UI およびラベル解決の言語 | **自動** | Visual Studio の表示言語に追従するか、英語 / 中国語 / 日本語に固定します。 |
| **全般** | 新規・削除ファイルの比較と無視拡張子 | **オン** / バイナリ類 | 新規・削除ファイルの対象可否と除外拡張子を設定します。 |
| **D365 スマート解析と BP** | D365 F&O スマート XML 解析 | **オン (`true`)** | 対象 D365 AOT XML を X++ とメタデータ差分ビューへ変換します。 |
| **D365 スマート解析と BP** | 変更されたメタデータ プロパティのみ表示 | **オン (`true`)** | 追加・削除・変更されたプロパティのみを表示し順序ノイズを除外します。 |
| **D365 スマート解析と BP** | D365 ラベルのインライン ヒント表示 | **オン (`true`)** | `@Model:Label` / `@SYS` をコード差分とメタデータ変更にインライン表示します。 |
| **D365 スマート解析と BP** | 自動 BP チェックと `xppbp.exe` タイムアウト | **オフ** / `45 秒` | BP 自動実行の有効化と 1 オブジェクトあたりの待機秒数（`5–300 秒`）を設定します。 |
| **D365 スマート解析と BP** | カスタム `PackagesLocalDirectory` パス | *（自動検出）* | `%SERVICEDRIVE%` 以外のパスを使う場合の任意フォルダー指定です。 |
| **PR レビュー表示** | 既定レイアウト / 前後行数 / 空白無視 / 単語差分 | `統合` / `3 行` / **オフ** / **オン** | PR レビュー画面を開いたときの初期表示設定を構成します。 |
| **PR レビュー表示** | 自動折りたたみしきい値と確認済み折りたたみ | `15` 件 / `350` 行 / **オン** | 大規模変更時のカード自動折りたたみ基準と確認済み時の動作を調整します。 |
| **パフォーマンス** | ダウンロード・解析の最大並列数 | `4`（`1–16`） | PR レビュー時の TFVC ダウンロードおよび XML/X++ 前処理の並列数を調整します。 |
| **パフォーマンス** | BP チェックの最大並列数 | `3`（`1–8`） | PR レビュー画面でのオンデマンド BP チェック並列数を調整します。 |
| **パフォーマンス** | 一時キャッシュ保持期間と進行状況ダイアログ | `24 時間`（`1–720`）/ **オン** | 起動時クリーンアップの保持時間とキャンセル可能な進行状況ダイアログを設定します。 |
| **比較ツール** | TFVC 外部比較ツールの使用とキャッシュ クリア | **オン (`true`)** | 外部ツールの使用有無、`tf.exe diff /configure` 起動、キャッシュ クリアを行います。 |

---

## ソリューション構成

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — D365 XML 判定、X++ 抽出、XPath 付きメタデータ平坦化、AOT プロパティ名解決、Label 翻訳、Myers Diff、BP チェック、3 言語ローカライズ。
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — コア解析・XPath・ローカライズ単体テスト。
- `D365FO.SmartDiff.Shared` (`.shproj`) — 共有 VS UI、チームエクスプローラーセクション、右クリックフック、GitHub PR 風 ToolWindow、進捗ダイアログ、オプション画面。
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 用 VSIX プロジェクト。
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 用 VSIX プロジェクト。

---

## Tier 1 Windows 開発環境でのビルド・パッケージ化・デバッグ

### 前提条件
1. **Visual Studio 2022 (17.x)** または **Visual Studio 2026 (18.x)**（**Visual Studio 拡張機能の開発（VSSDK）** ワークロード導入済み）。
2. **.NET Framework 4.8 Developer Pack** および **.NET 10.0 SDK (LTS)**（単体テスト実行用）。
3. Tier 1 環境変数 `SERVICEDRIVE`（および任意で `DynamicsVSTools`）が設定済みであること（ビルド時に公式 D365 DLL への強結合はありません）。

### 1. 単体テストの実行
```powershell
dotnet test D365FO.SmartDiff.Core.Tests\D365FO.SmartDiff.Core.Tests.csproj -c Release
```

### 2. `.vsix` パッケージのビルド
1. Visual Studio 2022 または VS 2026 で `D365FO.SmartDiff.sln` を開きます。
2. ソリューションを右クリックして **NuGet パッケージの復元** を実行します。
3. 構成を **Release | Any CPU** に切り替え、対象プロジェクトをビルドします：
   - VS 2022：`D365FO.SmartDiff.VS2022` → `D365FO.SmartDiff.VS2022\bin\Release\D365FO.SmartDiff.VS2022.vsix`
   - VS 2026：`D365FO.SmartDiff.VS2026` → `D365FO.SmartDiff.VS2026\bin\Release\D365FO.SmartDiff.VS2026.vsix`

**Developer Command Prompt for VS** からビルドする場合：
```powershell
msbuild D365FO.SmartDiff.VS2022\D365FO.SmartDiff.VS2022.csproj /t:Restore;Build /p:Configuration=Release
```

### 3. インストールとデバッグ
- **インストール**：すべての Visual Studio を終了し、生成された `.vsix` をダブルクリックしてインストールします。再起動後、チームエクスプローラーの各画面に **D365FO SmartDiff** が表示されます。
- **F5 デバッグ**：`D365FO.SmartDiff.VS2022`（または `VS2026`）をスタートアッププロジェクトに設定し、**F5** で実験用インスタンス（`devenv.exe /rootsuffix Exp`）を起動してデバッグできます。

---

## 謝辞とライセンス

- パブリッシャー：**Kurokawa_Nene**
- チームエクスプローラーホスト基盤、TFVC アダプター、外部差分ツール連携機能は **Daniel Schroeder** 氏のオープンソースプロジェクト [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles)（MIT License）をベースに派生開発しています。
- `D365FO.SmartDiff` は VSIX Identity、Package / Section / ToolWindow GUID、署名キーをすべて新規発行しているため、オリジナルの `VS.DiffAllFiles` と競合せず独立してインストールできます。
- 本プロジェクトは [MIT License](LICENSE) の下で公開されています。
