# Dynamics 365 FnO Smart Diff (`D365FO.SmartDiff`)

**English** | [简体中文](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/blob/main/README.zh-CN.md) | [日本語](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/blob/main/README.ja.md)

[![CI/CD](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml/badge.svg?branch=main&event=push)](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml)
[![VS 2022 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2022 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2026 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
[![VS 2026 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)

![X++ code and AOT property changes in Visual Studio](https://raw.githubusercontent.com/IShiraiKurokoI/D365FO.SmartDiff/main/docs/images/SmartDiff-en.png)

**Dynamics 365 FnO Smart Diff** (`D365FO.SmartDiff`) is a Visual Studio extension for reviewing Dynamics 365 Finance & Operations changes in TFVC. It supports **Visual Studio 2022 (17.x)** and **Visual Studio 2026 (18.x)**.

A single D365 AOT XML file can contain both X++ code and metadata properties. Smart Diff separates X++ source code from metadata noise, shows clean class/method diffs matching Visual Studio's own X++ editor, and groups property changes by AOT element with official display names and exact XML XPaths. Any file can be toggled back to **Raw XML** with one click.

- **Install from Visual Studio Marketplace**: [Visual Studio 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) | [Visual Studio 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
- **Bug Reports & Feature Requests**: [GitHub Issues](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/issues/new/choose)

## Quick Start: Review a Changeset or Shelveset

1. Open **Pending Changes**, **Changeset Details**, **Shelveset Details**, or **Code Review Details** in Team Explorer and expand **D365FO SmartDiff**.
2. Set **Baseline** (e.g., **Previous Version** or **Unmodified Version**), enable **PR Review View**, and click **All Files** (or **Included** / **Excluded** / **Selected**).
3. Click any file in the left sidebar (switchable between **Flat** and **Grouped by AOT Type**). Cards automatically expand as you scroll down, and checking **Viewed** collapses finished files.

---

## Key Features

- **GitHub PR-Style Multi-File Review Window**
  - **Multi-session document tabs**: Pending Changes, Changesets, Shelvesets, and Code Reviews (`ViewCodeReview`) open in separate MDI tabs without overwriting one another.
  - **Responsive auto-wrapping toolbar**: Adapts cleanly to narrow docked Visual Studio panes without clipping controls.
  - **Per-file dynamic mode toggle (`D365 Smart` | `Raw XML`, or `Labels` | `Raw Text`)**: Switch any D365 XML or `.label.txt` card between structured smart view and raw source on the fly; **Open Diff** automatically opens the single-file VS diff tab in that file's active mode, and **Edit** opens the local workspace source file directly in VS.
  - **Modern review ergonomics**:
    - **Unified** and **Split** (side-by-side) diff views, **Ignore Whitespace**, intra-line word-level highlighting, X++/XML syntax coloring, and **mouse-selectable / copyable diff text**.
    - **Scroll-based auto-expand** for auto-collapsed cards (toggleable in the toolbar and persisted in settings), plus **Expand All** / **Collapse All**.
    - **Persistent sidebar & filter toggles**: Switch **Flat | Group** sidebar grouping and **Hide Unchanged** directly in the UI with automatic preference persistence.
    - **Search, filters & navigation**: Filename and **In Code/Props** full-text search, quick filter chips (`All`, `Code Changes`, `Metadata`, `BP Issues`, `Unviewed`), **Viewed** checkboxes with progress counter, **Prev / Next Unviewed**, and single-key keyboard shortcuts (`J`/`K`, `N`/`P`, `V`, `Ctrl+F`).
    - **Export, refresh & safety**: **Copy MD** exports a GitHub/Azure DevOps-ready Markdown review summary, **Refresh** reloads the session in place, and binary files are automatically detected and skipped to prevent unreadable text diffs.
- **Universal VS Diff Window Auto-Smart-Diff & Top Toggle Bar (100% Official MEF API)**
  - Automatically detects Dynamics 365 F&O AOT XML comparisons opened from **any Visual Studio entry point** — Team Explorer (**Included Changes**, **Excluded Changes**, **Changeset Details**, **Shelveset Details**, **Code Review Details** right-click & double-click), **Source Control Explorer**, **View History**, **Solution Explorer**, and **Git Changes** — and switches them to D365 Smart Diff automatically.
  - Renders a sleek VS-themed top toggle bar directly inside every D365 single-file diff window so you can flip between **D365 Smart Diff** and **Raw XML** in one click without closing your workflow. Non-D365 files remain 100% untouched with zero UI clutter.
- **Official Microsoft D365 Runtime Integration (Version-Agnostic + Safe Fallback)**
  - **Official X++ `SourceBuilder` bridge**: At runtime inside Visual Studio, `D365OfficialSourceBridge` dynamically invokes Microsoft's already-loaded `Microsoft.Dynamics.AX.Metadata.dll` and `Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.GetCompleteSource(...)` (locating assemblies via AppDomain, `%DynamicsVSTools%`, or `%SERVICEDRIVE%\AosService\PackagesLocalDirectory\bin` with **zero compile-time strong-version binding**, **zero CopyLocal**, and **zero hardcoded paths**). Classes, tables, views, data entities, maps, forms (`[DataSource]`/`[DataField]`/`[Control]`), queries, macros, and `<UnparsableSource>` drafts render identically to Visual Studio's F7 code editor. If official DLLs are unavailable or a future D365 update introduces a breaking method signature, it seamlessly falls back to the built-in `SourceBuilder`-aligned `D365XppExtractor`.
  - **Order-independent metadata diff with exact XPath**: Uses official `IKeyedObject` composite keys to eliminate XML ordering noise, resolves official D365 AOT Designer property display names via runtime reflection over loaded `Microsoft.Dynamics.Framework.Tools.AutomationObjects*` / `AX.Metadata` assemblies, displays the exact **XML XPath** on every property row & group header (with right-click **Copy XPath**), and translates `@Model:LabelId` / `@SYS12345` labels inline.
  - **Structured `.label.txt` diff & optional missing-translation alert**: Displays added, modified, and removed label entries in a structured table with raw-text toggle, plus an opt-in multi-language missing-translation check (disabled by default).
  - **Strict XML scope & security**: Only whitelisted D365 AOT XML root types are transformed; `.csproj`, `.rnrproj`, `App.config`, `AxLabelFile`, `AxResource`, and generic XML pass through 100% untouched. XML parsing strictly prohibits DTDs and external entities (XXE-safe).
- **On-Demand Asynchronous Best Practice (BP) Checks**
  - Disabled by default (`false`) for instant daily diffs; run asynchronously at any time via **Run BP Check** in the PR Review toolbar (cancellable, concurrent, cached).
  - Combines fresh `BPCheck.xml` logs, out-of-process `xppbp.exe` (via `SERVICEDRIVE` / `DynamicsVSTools`), and symmetric static X++/metadata rules, separating workspace-side `xppbp.exe` diagnostics from baseline delta issues.
- **Optional One-Click AI Code Review (Opt-In · Zero Network When Disabled)**
  - Strictly disabled by default—**zero outbound network traffic** unless you explicitly enable it and configure a provider.
  - **Privacy**: When you run an AI review, the extension sends the selected code and metadata changes, file names, and related review context to your configured endpoint. For remote providers, their data handling and retention policies apply.
  - Supports **OpenAI Compatible**, **Azure OpenAI**, **Anthropic (Claude)**, and local **Ollama**, plus an extensible `IAiCodeReviewProvider` interface.
  - API keys are read from an environment variable or stored locally using **Windows DPAPI** encryption (never stored in plain-text settings).
  - Supports both PR-level and per-file one-click AI review with clickable findings that jump directly to the referenced file card.
- **Automatic Trilingual Localization (English / 中文 / 日本語)**
  - Automatically follows Visual Studio's active UI language (`IUIHostLocale` / `DTE2.LocaleID`) across Team Explorer, context menus, PR Review, progress dialogs, Options/Unified Settings, and D365 Label resolution (with manual override available).

---

## Settings & Configurable Options

- **Visual Studio 2026**: Native **Unified Settings UI** (`Tools -> Options -> Dynamics 365 FnO Smart Diff`) organized into 7 clear categories:
  1. **General & Compare Modes**
  2. **X++ Parsing, Metadata & Best Practice**
  3. **PR Review Experience**
  4. **Performance & Caching**
  5. **External Diff Tool & Maintenance** *(includes native **Configure TFVC Diff Tool...** & **Clear BP & Label Caches** buttons)*
  6. **AI Code Review (Optional)**
  7. **About & Feedback** *(includes native **Open GitHub Repository** & **Report an Issue / Feedback** buttons)*
- **Visual Studio 2022**: Classic tabbed **Tools -> Options -> Dynamics 365 FnO Smart Diff** (`General` and `External Diff Tool & Maintenance`) with full parity across all options, plus **GitHub Repository** and **Report an Issue** buttons directly in the Options footer.

| Category | Option | Default | Description |
| --- | --- | :---: | --- |
| **General & Compare Modes** | Comparison mode & default mode | Allow switching (`PR Review`) | Choose PR Review mode, Individual mode, or Team Explorer toggle + initial state. |
| **General & Compare Modes** | Intercept TFVC right-click Compare menus | **On (`true`)** | Route Team Explorer right-click Compare commands for D365 XML through Smart Diff. |
| **General & Compare Modes** | UI & label resolution language | **Auto** | Follow Visual Studio's display language or pin English / Simplified Chinese / Japanese. |
| **General & Compare Modes** | Compare new / deleted files & ignored extensions | **On** / binaries | Control file inclusion and comma-separated extension filters. |
| **X++ Parsing, Metadata & Best Practice** | Enable D365 F&O smart XML parsing | **On (`true`)** | Transform whitelisted D365 AOT XML via official `SourceBuilder` (with fallback) and flattened metadata views. |
| **X++ Parsing, Metadata & Best Practice** | Only show changed metadata properties | **On (`true`)** | Display only added, removed, or modified metadata properties with exact XPath. |
| **X++ Parsing, Metadata & Best Practice** | Inline D365 label hints & structured `.label.txt` diff | **On (`true`)** | Resolve `@Model:Label` / `@SYS` inline and render `.label.txt` as structured key/value tables. |
| **X++ Parsing, Metadata & Best Practice** | Missing multi-language label translation alert | **Off (`false`)** | Optionally warn when a label ID is added in one language file but missing in other cultures in the same review. |
| **X++ Parsing, Metadata & Best Practice** | Auto BP check, workspace BP separation & `xppbp.exe` timeout | **Off** / **On** / `45s` | Control automatic BP execution, separate local `xppbp.exe` warnings, and tune timeout (`5–300s`). |
| **X++ Parsing, Metadata & Best Practice** | Custom `PackagesLocalDirectory` override | *(auto)* | Optional folder override when not using `%SERVICEDRIVE%\AosService\PackagesLocalDirectory`. |
| **PR Review Experience** | Default layout / context lines / ignore whitespace / inline word diff | `Unified` / `3` / **Off** / **On** | Customize initial PR Review diff presentation preferences. |
| **PR Review Experience** | Sidebar grouping / hide unchanged / full-text search / keyboard shortcuts | **Off** / **Off** / **On** / **On** | Configure sidebar mode, unchanged filter (both also remembered from toolbar), search, and shortcuts. |
| **PR Review Experience** | Auto-collapse thresholds, scroll auto-expand & collapse on Viewed | `15` files / `350` lines / **On** / **On** | Keep large Shelvesets responsive while auto-expanding cards as you scroll to them. |
| **Performance & Caching** | Download/parse & BP concurrency, temp cache retention, progress dialog | `4` / `3` / `24h` / **On** | Tune parallel workers, stale temp folder cleanup, and cancellable VS progress dialog. |
| **External Diff Tool & Maintenance** | Use external TFVC diff tool, `tf.exe diff /configure` & cache cleanup | **On (`true`)** | Toggle external diff tool integration or clear cached BP and label indices. |
| **AI Code Review (Optional)** | Enable AI Review, provider, endpoint, model, credentials & prompt | **Off (`false`)** | Opt-in PR-level and per-file AI review (OpenAI Compatible / Azure OpenAI / Anthropic / Ollama). |
| **About & Feedback** | GitHub Repository & Report an Issue | — | Quick links to source code, documentation, releases, and structured issue templates. |

---

## Solution Structure

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — Official `SourceBuilder` runtime bridge, D365 XML detector, fallback X++ extractor, metadata flattener with XPath, AOT property resolver, label resolver & structured label diff engine, Myers unified/split diff engine, BP service, Markdown exporter, opt-in AI review engine, and trilingual localization.
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — 35+ unit tests covering official bridge signature fallback, X++ extraction & `<UnparsableSource>`, XPath metadata diffing, non-D365 XML passthrough, XXE protection, label resolution & missing translations, BP rules, AI providers, and EN/ZH/JA localization.
- `D365FO.SmartDiff.Shared` (`.shproj`) — Shared Visual Studio UI, Team Explorer sections, context menu interceptor, GitHub PR-style ToolWindow, DPAPI secret store, progress dialog helper, Unified Settings bridge, and classic Options pages.
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 VSIX package (`[17.0,18.0)`).
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 VSIX package (`[18.0,19.0)`) with native Unified Settings manifest & VSCT commands.

---

## Building, Packaging & Debugging (Tier 1 Windows Dev VM)

### Prerequisites
1. **Visual Studio 2022 (17.x)** or **Visual Studio 2026 (18.x)** with the **Visual Studio extension development (VSSDK)** workload installed.
2. **.NET Framework 4.8 Developer Pack** and **.NET 10.0 SDK (LTS)** (for running unit tests).
3. Standard Tier 1 environment variables `SERVICEDRIVE` and/or `DynamicsVSTools` configured. No official D365 DLLs are referenced at compile time.

### 1. Run Unit Tests
```powershell
dotnet test D365FO.SmartDiff.Core.Tests\D365FO.SmartDiff.Core.Tests.csproj -c Release
```

### 2. Build `.vsix` Packages
1. Open `D365FO.SmartDiff.sln` in Visual Studio 2022 or Visual Studio 2026.
2. Right-click the solution and select **Restore NuGet Packages**.
3. Switch configuration to **Release | Any CPU** and build:
   - VS 2022: `D365FO.SmartDiff.VS2022` → `D365FO.SmartDiff.VS2022\bin\Release\D365FO.SmartDiff.VS2022.vsix`
   - VS 2026: `D365FO.SmartDiff.VS2026` → `D365FO.SmartDiff.VS2026\bin\Release\D365FO.SmartDiff.VS2026.vsix`

Or build via **Developer Command Prompt for VS**:
```powershell
msbuild D365FO.SmartDiff.VS2022\D365FO.SmartDiff.VS2022.csproj /t:Restore;Build /p:Configuration=Release
```

### 3. Install & Debug
- **Marketplace (Recommended)**: Install directly via Visual Studio **Extensions -> Manage Extensions** or from the Visual Studio Marketplace ([VS 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) / [VS 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)).
- **Local `.vsix` Install**: Close all Visual Studio instances and double-click the matching `.vsix` file (each VSIX strictly targets its matching VS major version). Reopen Visual Studio to find **D365FO SmartDiff** inside Team Explorer (*Pending Changes*, *Changeset Details*, *Shelveset Details*, *Code Review Details*, and *Find Shelvesets*).
- **Debug (F5)**: Set `D365FO.SmartDiff.VS2022` (or `D365FO.SmartDiff.VS2026`) as the startup project and press **F5** to launch the Visual Studio Experimental Instance (`devenv.exe /rootsuffix Exp`).

---

## Acknowledgements & License

- Published by **黒川寧々** (`Kurokawa-Nene`) ([IShiraiKurokoI/D365FO.SmartDiff](https://github.com/IShiraiKurokoI/D365FO.SmartDiff)).
- Team Explorer host infrastructure, TFVC adapters, and external diff tool integration are derived from [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles) by **Daniel Schroeder** (MIT License).
- `D365FO.SmartDiff` uses independent VSIX identities, package/section/tool-window GUIDs, and signing keys, so it installs cleanly alongside or independently of `VS.DiffAllFiles`.
- Licensed under the [MIT License](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/blob/main/LICENSE).
