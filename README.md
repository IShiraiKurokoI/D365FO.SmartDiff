# D365FO.SmartDiff

**English** | [简体中文](README.zh-CN.md) | [日本語](README.ja.md)

![X++ code and AOT property changes in Visual Studio](docs/images/SmartDiff-en.png)

D365FO.SmartDiff is a Visual Studio extension for reviewing Dynamics 365 Finance & Operations changes in TFVC. It supports Visual Studio 2022 and 2026.

A single AOT XML file can contain both X++ methods and metadata. SmartDiff shows code changes by method and groups property changes by AOT element, with the old and new values side by side. You can switch any file back to **Raw XML** to check the source.

## Review a changeset

1. Open **Changeset Details** in Team Explorer and expand **D365FO SmartDiff**.
2. Set **Baseline** to **Previous Version**, enable **PR Review View**, and select **All Files**.
3. Choose a file from the list on the left. When you're done reviewing it, check **Viewed** to collapse it.

---

## Key Features

- **GitHub PR-Style Multi-File Review Window**
  - **Multi-session document tabs**: Pending Changes, Changesets, Shelvesets, and Code Reviews (`ViewCodeReview`) open in separate MDI tabs without overwriting one another.
  - **Per-file dynamic mode toggle (`D365 Smart` | `Raw XML`)**: Switch any D365 XML card between smart X++/metadata diff and native raw XML diff on the fly; clicking **Open Diff** automatically opens the single-file Visual Studio diff tab in that file's active mode.
  - **Rich code review ergonomics**: Unified and Split (side-by-side) diff views, Ignore Whitespace, intra-line word-level highlighting, X++/XML syntax coloring, expandable context folding (default 3 lines), `Viewed` checkboxes with progress counter, quick filter chips (`All`, `Code Changes`, `Metadata`, `BP Issues`, `Unviewed`), one-click hunk/line copy, and WPF virtualization with auto-collapse for large Shelvesets.
- **Native TFVC Right-Click Context Menu Override**
  - Automatically intercepts native Team Explorer compare menus across **Included Changes**, **Excluded Changes**, **Changeset Details**, **Shelveset Details**, **Code Review Details**, and **Find Shelvesets**.
  - Adds **D365 Smart Diff (X++ & Metadata)** and **Native XML Diff (Raw XML)** items directly onto `.xml` right-click menus for instant per-file mode switching.
- **Microsoft Official Schema-Aligned Parsing**
  - **X++ extraction**: Extracts `<Declaration>`, `<UnparsableSource>`, sorted `<Methods>`, Form `<DataSources>` / `<Fields>` / `<DataControls>` / `<Members>/<Conflict>` / `DeltaMethods`, and `<AxMacroDictionary>` (`<Source>` / `<Macros>`), normalizing CDATA/XML entities and leading indentation while preserving literal tabs inside string literals.
  - **Order-independent metadata diff with exact XPath**: Uses official Microsoft `IKeyedObject` composite keys (e.g. `Name`, `DataField`, `MapField`+`MapFieldTo`, relation constraints, EDT references) to eliminate XML reordering noise, preserves security permission `<Methods>` metadata, resolves official D365 AOT Designer property names, displays the exact XML **XPath** on every property row & group header (with right-click **Copy XPath**), and translates `@Model:LabelId` / `@SYS12345` labels inline from both in-session `.label.txt` edits and `%SERVICEDRIVE%\AosService\PackagesLocalDirectory`.
  - **Strict XML scope & security**: Only whitelisted active D365 AOT XML root types are transformed. `.csproj`, `.rnrproj`, `App.config`, `AxLabelFile`, `AxResource`, and generic XML pass through 100% untouched. XML parsing strictly prohibits DTDs and external entities (XXE-safe).
- **On-Demand Asynchronous Best Practice (BP) Checks**
  - Disabled by default (`false`) for instant everyday diffs; trigger asynchronously at any time via the **Run BP Check** button in the PR Review toolbar (cancellable, concurrent, cached).
  - Combines fresh `BPCheck.xml` logs, out-of-process `xppbp.exe` (dynamically discovered via `SERVICEDRIVE` / `DynamicsVSTools` with zero hardcoded paths), and symmetric static X++/metadata rules (`ttsbegin`/`ttscommit` mismatch, `ttsbegin` inside `while select`, hardcoded infolog strings, missing XML docs, public Data Entity naming, table index/cache checks).
- **Automatic Trilingual Localization (English / 中文 / 日本語)**
  - Automatically detects Visual Studio's active UI language (`IUIHostLocale` / `DTE2.LocaleID`) at startup across all Team Explorer panels, context menus, PR Review UI, progress dialogs, notifications, Options pages, and D365 Label resolution (with per-key fallback to `en-US`).
- **Performance & Non-Blocking UX**
  - Concurrent `SemaphoreSlim(4)` PR download/parsing with native `IVsThreadedWaitDialog2` progress & Cancel support, compact O(D²/2) Myers diff, and event-driven `WindowEvents.WindowClosing` tab cleanup.

---

## Settings & Configurable Options

- **Visual Studio 2026**: Fully migrated to the native **Unified Settings UI** (`Tools -> Options -> D365FO SmartDiff`) with 5 dedicated categories (`General`, `D365 Smart Diff & BP`, `PR Review View`, `Performance & Parallelism`, `Diff Tool & Maintenance`) and native action buttons (**Configure TFVC Diff Tool...**, **Clear BP & Label Caches**).
- **Visual Studio 2022**: Uses the classic tabbed **Tools -> Options -> D365FO SmartDiff** pages (`General` and `Diff Tool`) with full parity across all configurable options.

| Category | Option | Default | Description |
| --- | --- | :---: | --- |
| **General** | Comparison mode & default mode | Allow switching (`PR Review`) | Choose PR Review mode, Individual mode, or Team Explorer toggle + initial state. |
| **General** | Intercept TFVC right-click Compare menus | **On (`true`)** | Route Team Explorer right-click Compare commands for D365 XML through Smart Diff. |
| **General** | UI & label resolution language | **Auto** | Follow Visual Studio's UI language or pin English / Chinese / Japanese. |
| **General** | Compare new / deleted files & ignored extensions | **On** / binaries | Control file inclusion and comma-separated extension filters. |
| **D365 Smart Diff & BP** | Enable D365 F&O smart XML parsing | **On (`true`)** | Transform whitelisted D365 AOT XML into X++ and flattened metadata views. |
| **D365 Smart Diff & BP** | Only show changed metadata properties | **On (`true`)** | Display only added, removed, or modified metadata properties. |
| **D365 Smart Diff & BP** | Show inline D365 label hints | **On (`true`)** | Resolve `@Model:Label` / `@SYS` references inline on code and metadata diffs. |
| **D365 Smart Diff & BP** | Auto BP check & `xppbp.exe` timeout | **Off** / `45s` | Enable automatic BP checks and tune per-object timeout (`5–300s`). |
| **D365 Smart Diff & BP** | Custom `PackagesLocalDirectory` override | *(auto)* | Optional folder path override when not using `%SERVICEDRIVE%`. |
| **PR Review View** | Default layout / context lines / ignore whitespace / inline word diff | `Unified` / `3` / **Off** / **On** | Customize initial PR Review window view preferences. |
| **PR Review View** | Auto-collapse thresholds & collapse on Viewed | `15` files / `350` lines / **On** | Tune automatic card collapsing for large Shelvesets and Viewed items. |
| **Performance** | Max download & parse concurrency | `4` (`1–16`) | Tune parallel TFVC download and XML/X++ preprocessing workers. |
| **Performance** | Max BP check concurrency | `3` (`1–8`) | Tune parallel on-demand BP check workers in PR Review. |
| **Performance** | Temp cache retention & progress dialog | `24h` (`1–720h`) / **On** | Configure stale temp folder cleanup retention and VS progress dialog. |
| **Diff Tool** | Use external TFVC diff tool & cache cleanup | **On (`true`)** | Toggle TFVC external diff tools, launch `tf.exe diff /configure`, or clear BP/Label caches. |

---

## Solution Structure

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — Core D365 XML detector, X++ extractor, metadata flattener with XPath, AOT property resolver, label resolver, Myers unified/split diff engine, BP service, and trilingual localization.
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — Unit tests covering X++ extraction, XPath metadata diffing, non-D365 XML passthrough, XXE protection, label resolution, BP rules, and EN/ZH/JA localization.
- `D365FO.SmartDiff.Shared` (`.shproj`) — Shared Visual Studio UI, Team Explorer sections, context menu interceptor, GitHub PR-style ToolWindow, progress dialog helper, and Options pages.
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 VSIX package (`D365FO.SmartDiff.VS2022.vsix`).
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 VSIX package (`D365FO.SmartDiff.VS2026.vsix`).

---

## Building, Packaging & Debugging (Tier 1 Windows Dev VM)

### Prerequisites
1. **Visual Studio 2022 (17.x)** or **Visual Studio 2026 (18.x)** with the **Visual Studio extension development (VSSDK)** workload installed.
2. **.NET Framework 4.8 Developer Pack** and **.NET 10.0 SDK (LTS)** (for running unit tests).
3. Standard Tier 1 environment variables `SERVICEDRIVE` (and optionally `DynamicsVSTools`) configured. No official D365 DLLs are hard-bound at compile time.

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
- **Install**: Close all Visual Studio instances and double-click the generated `.vsix` file. Reopen Visual Studio to find **D365FO SmartDiff** inside Team Explorer (*Pending Changes*, *Changeset Details*, *Shelveset Details*, *Code Review Details*, and *Find Shelvesets*).
- **Debug (F5)**: Set `D365FO.SmartDiff.VS2022` (or `D365FO.SmartDiff.VS2026`) as the startup project and press **F5** to launch the Visual Studio Experimental Instance (`devenv.exe /rootsuffix Exp`).

---

## Acknowledgements & License

- Published by **Kurokawa_Nene**.
- Team Explorer host infrastructure, TFVC adapters, and external diff tool integration are derived from [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles) by **Daniel Schroeder** (MIT License).
- `D365FO.SmartDiff` uses independent VSIX identities, package/section/tool-window GUIDs, and signing keys, so it installs cleanly alongside or independently of `VS.DiffAllFiles`.
- Licensed under the [MIT License](LICENSE).
