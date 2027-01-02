# Dynamics 365 FnO Smart Diff (`D365FO.SmartDiff`)

[English](README.md) | [简体中文](README.zh-CN.md) | **日本語**

[![CI/CD](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml/badge.svg?branch=main&event=push)](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml)
[![VS 2022 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2022 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2026 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
[![VS 2026 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)

![Visual Studio で X++ コードと AOT プロパティの差分を表示](https://raw.githubusercontent.com/IShiraiKurokoI/D365FO.SmartDiff/main/docs/images/SmartDiff-ja.png)

**Dynamics 365 FnO Smart Diff**（`D365FO.SmartDiff`）は、TFVC で管理している Dynamics 365 Finance & Operations の変更をレビューするための Visual Studio 拡張機能です。**Visual Studio 2022 (17.x)** および **Visual Studio 2026 (18.x)** に対応しています。

D365 AOT の XML ファイルには X++ コードとメタデータ プロパティが混在しています。Smart Diff は両者を分離し、Visual Studio 標準の X++ エディターと同じ構造でコード差分を表示しつつ、メタデータの変更を公式プロパティ表示名と完全な XML XPath 付きで整理して比較します。元の XML を確認したいときは、ファイルごとにワンクリックで **生 XML** へ切り替えられます。

- **Visual Studio Marketplace からインストール**: [Visual Studio 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) | [Visual Studio 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
- **不具合報告・機能要望**: [GitHub Issues](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/issues/new/choose)

## クイック スタート：変更セット / シェルブセットのレビュー

1. チーム エクスプローラーで **保留中の変更**、**変更セットの詳細**、**シェルブセットの詳細**、または **コード レビューの詳細** を開き、**D365FO SmartDiff** を展開します。
2. **比較対象**（例：「前のバージョン」）を選び、**PR レビュー表示** をオンにして **すべてのファイル**（または **含まれる / 除外 / 選択項目**）をクリックします。
3. 左側の一覧からファイルを選択して確認します（**フラット | タイプ別グループ** を画面上で即時切替・自動記憶）。下にスクロールすると折りたたまれたカードが自動展開され、**確認済み** にチェックを入れると完了ファイルが折りたたまれます。

---

## 主な機能

- **GitHub PR 風マルチファイル レビュー ウィンドウ**
  - **マルチセッション独立タブ**：保留中の変更、変更セット、シェルブセット、コードレビュー（`ViewCodeReview`）をそれぞれ独立した MDI タブで開くことができ、相互に上書きしません。
  - **レスポンシブ折り返しツールバー**：ウィンドウ幅が狭い場合でもツールバーのボタンが自動的に折り返され、見切れません。
  - **ファイル単位の動的切替（`D365 スマート` | `生 XML`、ラベルは `ラベル表` | `生テキスト`）**：各カードでスマート表示と生 XML/生テキストを即座に切替可能。**個別比較** はそのカードの現在モードで VS 差分タブを開き、**編集** からローカル ワークスペースのソースを直接開けます。
  - **快適なコードレビュー機能**：
    - **統合 (Unified) / 左右分割 (Split)** 切替、**空白を無視**、行内トークン単位ハイライト、X++/XML シンタックス色分け、**マウス ドラッグでのテキスト選択・コピー** に対応。
    - **スクロール自動展開**：大規模変更の自動折りたたみ保護に加え、スクロールで表示領域に入ったカードを自動展開（ツールバーおよび設定で切替可）。**すべて展開 / すべて折りたたむ** も利用可能。
    - **サイドバーとフィルター設定の自動記憶**：**フラット | グループ** 切替や **変更なしを隠す** を画面上からワンクリックで切替・永続化。
    - **検索・フィルター・ナビゲーション**：ファイル名検索と **コード/属性内を検索**、クイック フィルター（`すべて` / `コード変更` / `メタデータ` / `BP 指摘` / `未確認`）、**確認済み (Viewed)** 進捗表示、**前/次の未確認**、単キー ショートカット（`J`/`K`、`N`/`P`、`V`、`Ctrl+F`）。
    - **エクスポート・更新・バイナリ保護**：**MD コピー** でレビュー要約を Markdown 出力、**更新** でその場リロード、バイナリ ファイルは自動検出して文字化けを防止。
- **Visual Studio 差分ウィンドウ自動スマート比較＋上部ワンクリック切替バー（100% 公式 MEF API）**
  - チーム エクスプローラー（**含まれる変更 / 除外された変更 / 変更セットの詳細 / シェルブセットの詳細 / コードレビューの詳細** の右クリックおよびダブルクリック）、**ソース管理エクスプローラー**、**履歴の表示**、**ソリューション エクスプローラー**、さらには **Git の変更** まで、Visual Studio 内のあらゆる比較入口から開いた D365 AOT XML 差分を自動検知してスマート比較へ切り替えます。
  - 単一ファイル差分ウィンドウの上部に VS テーマ準拠の軽量バーを表示し、**D365 スマート比較** と **生 XML** をワンクリックで往復可能。D365 以外のファイルには一切影響しません。
- **Microsoft 公式 D365 ランタイム連携（バージョン非依存・安全フォールバック）**
  - **公式 X++ `SourceBuilder` 直接呼び出し**：Visual Studio 実行時に、ロード済みの公式 `Microsoft.Dynamics.AX.Metadata.dll` および `Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.GetCompleteSource(...)` を動的に呼び出します（AppDomain 優先、未ロード時は `%DynamicsVSTools%` / `%SERVICEDRIVE%\AosService\PackagesLocalDirectory\bin` から解決。**コンパイル時のバージョン固定・CopyLocal・絶対パス埋め込みゼロ**）。クラス・テーブル・ビュー・データ エンティティ・フォーム（`[DataSource]`/`[DataField]`/`[Control]`）・クエリ・マクロ・`<UnparsableSource>` 下書きを VS の F7 コード エディターと完全一致で再構成し、公式 DLL が未導入の場合や将来的な破壊的シグネチャ変更時は自動的に `D365XppExtractor` へフォールバックします。
  - **順序ノイズを排除したメタデータ比較＋完全 XPath 表示**：公式 `IKeyedObject` 複合キーで XML 順序ノイズを除去し、ロード済み `Microsoft.Dynamics.Framework.Tools.AutomationObjects*` / `AX.Metadata` へのリフレクションで公式 AOT プロパティ表示名を解決。すべての行とグループに正確な **XML XPath**（右クリックで **XPath をコピー**）を表示し、`@Model:LabelId` / `@SYS12345` をインライン翻訳します。
  - **構造化 `.label.txt` 差分と多言語未翻訳チェック（任意）**：ラベルの追加・変更・削除をテーブル形式で比較でき、任意設定で他言語ファイルの未翻訳アラートも有効化できます（既定オフ）。
  - **厳格な XML 対象判定とセキュリティ**：ホワイトリスト内の D365 AOT XML のみ変換し、`.csproj`・`.rnrproj`・`App.config`・`AxLabelFile`・`AxResource`・一般 XML は 100% そのまま透過。DTD および外部実体は無効化（XXE 対策済み）。
- **オンデマンド非同期 Best Practice (BP) チェック**
  - 既定では無効（`false`）で軽快に動作。PR レビュー上部の **BP チェック実行** からいつでも非同期・並列・キャンセル可能で実行できます。
  - 最新の `BPCheck.xml`、外部プロセス `xppbp.exe`（`SERVICEDRIVE` / `DynamicsVSTools` から動的検出）、静的ルールを併用し、ワークスペース側の `xppbp.exe` 診断とベースライン差分を分離表示します。
- **任意利用のワンクリック AI コードレビュー（既定オフ・無効時は外部通信ゼロ）**
  - 既定では完全に無効で、ユーザーが有効化・プロバイダー設定を行わない限り**外部へのネットワーク通信は一切行いません**。
  - **プライバシー**：AI レビューを実行すると、選択したコードとメタデータの差分、ファイル名、関連するレビュー情報が設定済みのエンドポイントに送信されます。リモートサービスを利用する場合、データの取り扱いと保持にはプロバイダーのポリシーが適用されます。
  - **OpenAI 互換**、**Azure OpenAI**、**Anthropic (Claude)**、ローカル **Ollama** に対応し、拡張可能な `IAiCodeReviewProvider` インターフェースを備えています。
  - API キーは環境変数または **Windows DPAPI** ローカル暗号化保存に対応（平文設定ファイルには保存しません）。
  - PR 全体・ファイル単位のワンクリック AI レビューを実行でき、指摘項目から該当ファイル カードへ直接ジャンプできます。
- **日・英・中の 3 言語自動ローカライズ**
  - Visual Studio の表示言語（`IUIHostLocale` / `DTE2.LocaleID`）を自動検出し、全 UI・設定画面・D365 ラベル解決の優先言語を自動切替します（手動固定も可能）。

---

## 設定と構成可能なオプション

- **Visual Studio 2026**：新しいネイティブ **Unified Settings UI**（`ツール -> オプション -> Dynamics 365 FnO Smart Diff`）に対応し、7 つの分かりやすいカテゴリに整理されています：
  1. **全般と比較モード**
  2. **X++ 解析・メタデータ・BP チェック**
  3. **PR レビュー表示**
  4. **パフォーマンスとキャッシュ**
  5. **外部比較ツールとメンテナンス**（**TFVC 外部比較ツールの構成...** / **BP・ラベル キャッシュをクリア** ボタン付き）
  6. **AI コードレビュー（任意）**
  7. **概要とフィードバック**（**GitHub リポジトリを開く** / **Issue を報告 / フィードバック** ボタン付き）
- **Visual Studio 2022**：従来の **ツール -> オプション -> Dynamics 365 FnO Smart Diff**（`General` / `External Diff Tool & Maintenance`）からすべての設定を構成でき、画面下部から **GitHub リポジトリ** および **Issue を報告** を直接開けます。

| カテゴリ | オプション | 既定値 | 説明 |
| --- | --- | :---: | --- |
| **全般と比較モード** | 比較モードと既定モード | 切替可（PR レビュー表示） | PR レビュー表示、個別比較、または Team Explorer 切替と初期状態を設定します。 |
| **全般と比較モード** | TFVC 右クリック比較メニューの自動ルーティング | **オン (`true`)** | D365 AOT XML の右クリック比較を自動的にスマート比較へ送ります。 |
| **全般と比較モード** | UI およびラベル解決の言語 | **自動** | Visual Studio の表示言語に追従するか、英語 / 中国語 / 日本語に固定します。 |
| **全般と比較モード** | 新規・削除ファイルの比較と無視拡張子 | **オン** / バイナリ類 | 新規・削除ファイルの対象可否と除外拡張子を設定します。 |
| **X++ 解析・メタデータ・BP チェック** | D365 F&O スマート XML 解析 | **オン (`true`)** | 公式 `SourceBuilder`（およびフォールバック）で X++ とメタデータ差分を生成します。 |
| **X++ 解析・メタデータ・BP チェック** | 変更されたメタデータ プロパティのみ表示 | **オン (`true`)** | 追加・削除・変更されたプロパティのみを正確な XPath 付きで表示します。 |
| **X++ 解析・メタデータ・BP チェック** | ラベル インライン ヒントと構造化 `.label.txt` 差分 | **オン (`true`)** | `@Model:Label` / `@SYS` をインライン表示し、`.label.txt` をテーブル比較します。 |
| **X++ 解析・メタデータ・BP チェック** | 多言語ラベルの未翻訳アラート | **オフ (`false`)** | 同一レビュー内で片言語のみ追加されたラベル ID の翻訳漏れを任意で検出します。 |
| **X++ 解析・メタデータ・BP チェック** | 自動 BP チェック、ワークスペース BP 分離、`xppbp.exe` タイムアウト | **オフ** / **オン** / `45 秒` | BP 自動実行、ローカル `xppbp.exe` 診断の分離、待機秒数（`5–300 秒`）を設定します。 |
| **X++ 解析・メタデータ・BP チェック** | カスタム `PackagesLocalDirectory` パス | *（自動検出）* | `%SERVICEDRIVE%\AosService\PackagesLocalDirectory` 以外のパスを使う場合の任意指定です。 |
| **PR レビュー表示** | 既定レイアウト / 前後行数 / 空白無視 / 単語差分 | `統合` / `3 行` / **オフ** / **オン** | PR レビュー画面を開いたときの初期表示設定を構成します。 |
| **PR レビュー表示** | サイドバーのグループ化 / 変更なしを隠す / 全文検索 / ショートカット | **オフ** / **オフ** / **オン** / **オン** | サイドバー・変更なしフィルター（画面上の切替も自動記憶）、検索、ショートカットを設定します。 |
| **PR レビュー表示** | 自動折りたたみしきい値・スクロール自動展開・確認済み折りたたみ | `15` 件 / `350` 行 / **オン** / **オン** | 大規模変更時のカード折りたたみ基準とスクロール時の自動展開動作を調整します。 |
| **パフォーマンスとキャッシュ** | ダウンロード・解析 / BP 並列数、キャッシュ保持期間、進捗ダイアログ | `4` / `3` / `24 時間` / **オン** | 並列ワーカー数、一時フォルダー自動削除、キャンセル可能な進行状況ダイアログを調整します。 |
| **外部比較ツールとメンテナンス** | TFVC 外部比較ツールの使用とキャッシュ クリア | **オン (`true`)** | 外部ツール連携の切替、`tf.exe diff /configure` 起動、キャッシュ クリアを行います。 |
| **AI コードレビュー（任意）** | 有効化・プロバイダー・エンドポイント・モデル・認証・プロンプト | **オフ (`false`)** | OpenAI 互換 / Azure OpenAI / Anthropic / Ollama を任意設定し、PR 全体・ファイル別レビューを実行します。 |
| **概要とフィードバック** | GitHub リポジトリ・Issue 報告 | — | ドキュメント、リリース、および構造化 Issue テンプレートへワンクリックでアクセスします。 |

---

## ソリューション構成

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — 公式 `SourceBuilder` ランタイム ブリッジ、D365 XML 判定、フォールバック X++ 抽出、XPath 付きメタデータ平坦化、AOT プロパティ名解決、Label 翻訳・構造化差分エンジン、Myers Diff、BP サービス、Markdown エクスポート、任意 AI レビュー エンジン、3 言語ローカライズ。
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — 公式ブリッジのシグネチャ フォールバック、X++ / `<UnparsableSource>`、XPath メタデータ比較、非 D365 XML 透過、XXE 対策、ラベル・未翻訳検出、BP、AI プロバイダー、3 言語ローカライズを検証する 35+ 件の単体テスト。
- `D365FO.SmartDiff.Shared` (`.shproj`) — 共有 VS UI、チーム エクスプローラー セクション、右クリック フック、GitHub PR 風 ToolWindow、DPAPI シークレット保存、進捗ダイアログ、Unified Settings ブリッジ、オプション画面。
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 専用 VSIX プロジェクト（`[17.0,18.0)`）。
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 専用 VSIX プロジェクト（`[18.0,19.0)`、Unified Settings マニフェストおよび VSCT コマンド搭載）。

---

## Tier 1 Windows 開発環境でのビルド・パッケージ化・デバッグ

### 前提条件
1. **Visual Studio 2022 (17.x)** または **Visual Studio 2026 (18.x)**（**Visual Studio 拡張機能の開発（VSSDK）** ワークロード導入済み）。
2. **.NET Framework 4.8 Developer Pack** および **.NET 10.0 SDK (LTS)**（単体テスト実行用）。
3. Tier 1 環境変数 `SERVICEDRIVE` および/または `DynamicsVSTools` が設定済みであること（ビルド時に公式 D365 DLL への参照は一切ありません）。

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
- **Marketplace からインストール（推奨）**：Visual Studio の **拡張機能 -> 拡張機能の管理**、または Visual Studio Marketplace（[VS 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) / [VS 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)）から直接インストールできます。
- **ローカル `.vsix` インストール**：すべての Visual Studio を終了し、対応バージョンの `.vsix` をダブルクリックしてインストールします。再起動後、チーム エクスプローラーの各画面に **D365FO SmartDiff** が表示されます。
- **F5 デバッグ**：`D365FO.SmartDiff.VS2022`（または `VS2026`）をスタートアップ プロジェクトに設定し、**F5** で実験用インスタンス（`devenv.exe /rootsuffix Exp`）を起動してデバッグできます。

---

## 謝辞とライセンス

- パブリッシャー：**黒川寧々**（`Kurokawa-Nene`）・[IShiraiKurokoI/D365FO.SmartDiff](https://github.com/IShiraiKurokoI/D365FO.SmartDiff)
- チーム エクスプローラー ホスト基盤、TFVC アダプター、外部差分ツール連携機能は **Daniel Schroeder** 氏のオープンソース プロジェクト [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles)（MIT License）をベースに派生開発しています。
- `D365FO.SmartDiff` は VSIX Identity、Package / Section / ToolWindow GUID、署名キーをすべて新規発行しているため、オリジナルの `VS.DiffAllFiles` と競合せず独立してインストールできます。
- 本プロジェクトは [MIT License](LICENSE) の下で公開されています。
