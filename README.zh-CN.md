# Dynamics 365 FnO Smart Diff (`D365FO.SmartDiff`)

[English](README.md) | **简体中文** | [日本語](README.ja.md)

[![CI/CD](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml/badge.svg?branch=main&event=push)](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/actions/workflows/build-and-release.yml)
[![VS 2022 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2022 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2022?label=VS%202022%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022)
[![VS 2026 Version](https://img.shields.io/visual-studio-marketplace/v/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
[![VS 2026 Installs](https://img.shields.io/visual-studio-marketplace/i/Kurokawa-Nene.D365FO-SmartDiff-VS2026?label=VS%202026%20installs)](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)

![在 Visual Studio 中查看 X++ 代码和 AOT 属性的差异](https://raw.githubusercontent.com/IShiraiKurokoI/D365FO.SmartDiff/main/docs/images/SmartDiff-zh-CN.png)

**Dynamics 365 FnO Smart Diff**（`D365FO.SmartDiff`）是一款专为 Dynamics 365 Finance & Operations TFVC 代码评审打造的 Visual Studio 扩展，支持 **Visual Studio 2022 (17.x)** 与 **Visual Studio 2026 (18.x)**。

在 TFVC 中，D365 AOT 的 X++ 代码与元数据属性往往保存在同一个 XML 文件中。Smart Diff 会将 X++ 源码与元数据差异清晰分离：代码部分直接调用微软官方 X++ 源码构建引擎，与在 VS 中按 F7 看到的结构完全一致；元数据部分按 AOT 节点分组展示官方属性名与完整 XML XPath，过滤顺序噪音。需要核对源文件时，可按文件一键切换回 **原生 XML**。

- **从 Visual Studio Marketplace 安装**：[Visual Studio 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) | [Visual Studio 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)
- **问题反馈与功能建议**：[GitHub Issues](https://github.com/IShiraiKurokoI/D365FO.SmartDiff/issues/new/choose)

## 快速上手：审阅变更集或搁置集

1. 在团队资源管理器（Team Explorer）中打开 **Pending Changes**、**Changeset Details**、**Shelveset Details** 或 **Code Review Details**，展开 **D365FO SmartDiff**。
2. 选择对比基准（如「上一版本」或「未修改版本」），开启 **PR 汇总视图**，点击 **全部文件**（或 **包含 / 排除 / 选中**）。
3. 从左侧文件树点击任意文件跳转（支持在界面一键切换 **平铺 | 按类型分组** 并自动记忆）；向下滚动到未展开的卡片时会自动展开，看完后勾选 **已查看** 即可自动折叠。

---

## 核心特性

- **GitHub PR 风格全体对比评审视图**
  - **多会话独立标签页**：Pending Changes、Changeset、Shelveset 与 Code Review（`ViewCodeReview`）各自打开独立 MDI 标签页，并行审阅互不覆盖。
  - **响应式自适应工具栏**：窄屏或停靠窗口下工具栏按钮自动换行，绝不裁切或挤压标题。
  - **按文件动态切换（`D365 智能` | `原生 XML`，以及标签文件 `标签表` | `原始文本`）**：每个卡片随时按文件切换模式；点击 **单独对比** 自动沿用当前模式打开 VS Diff，点击 **编辑** 直接在 VS 编辑器中打开本地工作区源文件。
  - **高效评审体验**：
    - 支持 **单栏统一 (Unified) / 双栏并排 (Split)**、**忽略空白**、**行内词级差异高亮 + X++/XML 语法着色**，并支持**鼠标拖拽选中与直接复制代码**。
    - **滚动自动展开**：大批量评审自动折叠保护 + 向下滚动到达卡片时自动展开（工具栏与设置均可开关），支持 **全部展开 / 全部折叠**。
    - **快捷偏好记忆**：侧边栏 **平铺 | 按类型分组** 与工具栏 **隐藏无变化** 均可一键切换并自动保存偏好。
    - **全文检索与快捷导航**：支持按文件名及 **搜索代码/属性内容**，快捷筛选芯片（`全部` / `仅代码` / `仅属性` / `仅 BP` / `仅未审阅`）、**已查看 (Viewed)** 进度统计、**上一个/下一个未审阅**，以及单键快捷键（`J`/`K`、`N`/`P`、`V`、`Ctrl+F`）。
    - **导出、刷新与二进制保护**：支持 **复制 MD** 一键导出 Markdown 评审摘要、**刷新** 原地重载当前会话，自动识别并跳过二进制文件防止乱码卡顿。
- **全 VS 对比窗口自动智能解析 + 顶部一键切换栏（100% 官方 MEF API）**
  - 自动识别从 **Visual Studio 任意入口** 打开的 D365 AOT XML 对比窗口——涵盖 Team Explorer（**Included Changes / Excluded Changes / Changeset Details / Shelveset Details / Code Review Details** 右键与双击）、**Source Control Explorer**、**View History**、**Solution Explorer** 乃至 **Git Changes**——无需任何内部类 Hook，即刻自动切换为 D365 智能对比。
  - 在 D365 单文件对比窗口顶部原生集成轻量切换栏，随时一键在 **D365 智能对比** 与 **原生 XML** 之间来回切换；非 D365 文件 100% 透传，零额外 UI 干扰。
- **直调微软官方 D365 运行时组件（多版本兼容 + 自动回退）**
  - **官方 X++ `SourceBuilder` 直调桥接**：在 Tier 1 VS 运行时，通过 `D365OfficialSourceBridge` 优先复用 VS 进程内已加载的官方 `Microsoft.Dynamics.AX.Metadata.dll` 与 `Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.GetCompleteSource(...)`（或按 `%DynamicsVSTools%` / `%SERVICEDRIVE%\AosService\PackagesLocalDirectory\bin` 动态加载，**零编译期强版本锁定、零 CopyLocal、零硬编码路径**）。完整还原类大括号、方法缩进、Form 嵌套 `[DataSource]`/`[DataField]`/`[Control]` 以及 `<UnparsableSource>` 草稿，与 VS 按 F7 看到的源码完全一致；当本机无官方 DLL 或未来版本发生破坏性方法签名变化时，自动无缝回退至与官方 IL 对齐的 `D365XppExtractor`。
  - **去噪元数据对比 + 完整 XPath 显示**：基于官方 `IKeyedObject` 复合键彻底消除 XML 顺序噪音；运行时反射 VS 已加载的 `Microsoft.Dynamics.Framework.Tools.AutomationObjects*` / `AX.Metadata` 解析官方 AOT 属性显示名；在每条属性与分组标题下同时保留精确 **XML XPath**（支持右键 **复制 XPath**），并自动内联翻译 `@Model:LabelId` / `@SYS12345`。
  - **结构化 `.label.txt` 对比与可选缺失翻译提醒**：以表格形式展示新增/修改/删除的标签键值（可随时切换原始文本），并提供默认关闭的多语言缺失翻译提醒开关。
  - **严格 XML 范围过滤与安全防护**：仅转换白名单内的 D365 AOT XML，`.csproj`、`.rnrproj`、`App.config`、`AxLabelFile`、`AxResource` 及普通 XML 100% 原样透传；XML 解析强制禁用 DTD 与外部实体（防 XXE）。
- **一键按需异步 Best Practice (BP) 检查**
  - 默认关闭 (`false`) 保证日常对比流畅；随时在 PR 评审顶部点击 **运行 BP 检查** 异步并发执行（支持取消与缓存）。
  - 结合最新 `BPCheck.xml`、进程外官方 `xppbp.exe`（经 `SERVICEDRIVE` / `DynamicsVSTools` 动态定位）与对称静态规则，并区分当前工作区 `xppbp.exe` 诊断与基线增量问题。
- **可选一键 AI 代码审阅（默认关闭 · 未启用时零网络外联）**
  - 严格按需启用：**未在设置中开启并配置 Provider 时不产生任何网络请求**。
  - **隐私说明**：主动运行 AI 审阅时，扩展会将所选代码和元数据差异、文件名及相关审阅上下文发送到所配置的端点。使用远程服务时，数据处理和保留遵循服务商的政策。
  - 内置 **OpenAI 兼容接口**、**Azure OpenAI**、**Anthropic (Claude)** 与本地 **Ollama**，同时预留可扩展的 `IAiCodeReviewProvider` 接口。
  - API Key 支持从环境变量读取或通过 **Windows DPAPI** 本机加密存储（绝不明文落盘）。
  - 支持在 PR 评审视图中一键执行整单 PR 审阅或单文件审阅，点击 AI 发现项可直接定位到对应文件卡片。
- **中 / 英 / 日三语自动本地化**
  - 自动检测 Visual Studio 当前显示语言（`IUIHostLocale` / `DTE2.LocaleID`），全界面（Team Explorer、右键菜单、PR 评审、进度条、选项页与 VS 2026 Unified Settings）及 D365 标签解析优先语言自动切换，也支持在设置中手动固定语言。

---

## 设置与可配置选项

- **Visual Studio 2026**：完整支持原生 **新设置 UI（Unified Settings）**（`工具 -> 选项 -> Dynamics 365 FnO Smart Diff`），分为 7 个清晰分类：
  1. **常规与对比模式**
  2. **X++ 解析、元数据与 BP 检查**
  3. **PR 评审视图体验**
  4. **性能与缓存**
  5. **外部对比工具与维护**（含原生 **配置 TFVC 外部对比工具...** 与 **清除 BP 与标签缓存** 按钮）
  6. **AI 代码审阅（可选）**
  7. **关于与反馈**（含原生 **打开 GitHub 项目仓库** 与 **提交 Issue / 问题反馈** 按钮）
- **Visual Studio 2022**：使用经典 **工具 -> 选项 -> Dynamics 365 FnO Smart Diff**（`General` 与 `External Diff Tool & Maintenance`），完整覆盖全部配置项，并在底部直接提供 **GitHub 仓库** 与 **提交 Issue** 快捷按钮。

| 分类 | 选项 | 默认值 | 说明 |
| --- | --- | :---: | --- |
| **常规与对比模式** | 多文件对比模式与默认模式 | 允许切换（PR 汇总视图） | 选择 PR 汇总视图、逐文件对比，或在 Team Explorer 切换及其默认状态。 |
| **常规与对比模式** | 拦截 TFVC 右键比较菜单 | **开启 (`true`)** | 自动将 D365 AOT XML 的右键比较路由至智能对比。 |
| **常规与对比模式** | 界面与标签解析语言 | **自动** | 跟随 Visual Studio 显示语言，或手动固定为英文 / 简体中文 / 日语。 |
| **常规与对比模式** | 新增/删除文件与忽略扩展名 | **开启** / 常见二进制 | 控制新增、删除文件过滤及逗号分隔的忽略扩展名列表。 |
| **X++ 解析、元数据与 BP 检查** | 启用 D365 F&O 智能 XML 解析 | **开启 (`true`)** | 通过官方 `SourceBuilder`（及自动回退）解析 X++ 并提取去噪元数据。 |
| **X++ 解析、元数据与 BP 检查** | 仅显示变动的元数据属性 | **开启 (`true`)** | 仅列出新增/删除/修改的属性并展示精确 XPath。 |
| **X++ 解析、元数据与 BP 检查** | 行内标签提示与结构化 `.label.txt` 对比 | **开启 (`true`)** | 内联翻译 `@Model:Label` / `@SYS`，并将 `.label.txt` 以结构化表格展示。 |
| **X++ 解析、元数据与 BP 检查** | 多语言标签缺失翻译提醒 | **关闭 (`false`)** | 可选检查同一评审中某语言新增标签是否在其它语言文件缺失。 |
| **X++ 解析、元数据与 BP 检查** | 自动 BP 检查、工作区诊断分离与 `xppbp.exe` 超时 | **关闭** / **开启** / `45 秒` | 控制自动 BP 检查、区分本地 `xppbp.exe` 与静态增量诊断、调整超时（`5–300 秒`）。 |
| **X++ 解析、元数据与 BP 检查** | 自定义 `PackagesLocalDirectory` 路径 | *（自动检测）* | 可选目录覆写，留空时自动从 `%SERVICEDRIVE%\AosService\PackagesLocalDirectory` 检测。 |
| **PR 评审视图体验** | 默认布局 / 上下文行数 / 忽略空白 / 词级高亮 | `单栏` / `3 行` / **关** / **开** | 自定义 PR 评审窗口打开时的默认展示偏好。 |
| **PR 评审视图体验** | 侧边栏分组 / 隐藏无变化 / 全文搜索 / 快捷键 | **关** / **关** / **开** / **开** | 控制侧边栏分组、无变化过滤（均可从界面即时切换并记忆）、全文检索与快捷键。 |
| **PR 评审视图体验** | 自动折叠阈值、滚动自动展开与「已查看」折叠 | `15` 文件 / `350` 行 / **开** / **开** | 大型 Shelveset 流畅保护，并支持向下滚动到折叠卡片时自动展开。 |
| **性能与缓存** | 下载解析/BP 并行数、缓存保留时长与进度弹窗 | `4` / `3` / `24 小时` / **开** | 调整并发工作数、遗留临时目录清理时长与原生可取消进度弹窗。 |
| **外部对比工具与维护** | 优先使用外部 TFVC 对比工具与缓存清理 | **开启 (`true`)** | 切换外部工具集成，支持一键打开 `tf.exe diff /configure` 或清理缓存。 |
| **AI 代码审阅（可选）** | 启用开关、Provider、Endpoint、模型、密钥与提示词 | **关闭 (`false`)** | 按需配置 OpenAI 兼容 / Azure OpenAI / Anthropic / Ollama，支持整单与单文件审阅。 |
| **关于与反馈** | GitHub 仓库与提交 Issue | — | 一键直达项目主页、文档、版本发布页及结构化 Issue 反馈模板。 |

---

## 解决方案结构

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — 官方 `SourceBuilder` 运行时桥接、D365 XML 检测、回退 X++ 提取、带 XPath 元数据扁平化、AOT 属性名解析、Label 翻译与结构化对比引擎、Myers Diff、BP 服务、Markdown 导出、可选 AI 审阅引擎与三语本地化。
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — 35+ 项单元测试，覆盖官方桥接签名回退、X++ 与 `<UnparsableSource>`、XPath 元数据对比、非 D365 XML 透传、XXE 防护、标签与缺失翻译、BP 规则、AI Provider 及三语本地化。
- `D365FO.SmartDiff.Shared` (`.shproj`) — 共享 VS 界面、Team Explorer 面板、右键拦截器、GitHub PR 风格 ToolWindow、DPAPI 密钥存储、原生进度条、Unified Settings 桥接与选项页。
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 VSIX 安装包项目（仅限 `[17.0,18.0)`）。
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 VSIX 安装包项目（仅限 `[18.0,19.0)`，内置原生 Unified Settings 清单与 VSCT 命令）。

---

## 在 Tier 1 Windows 开发机上编译、打包与调试

### 前置条件
1. **Visual Studio 2022 (17.x)** 或 **Visual Studio 2026 (18.x)**，已安装 **Visual Studio 扩展开发（VSSDK）** 工作负载。
2. **.NET Framework 4.8 Developer Pack** 与 **.NET 10.0 SDK (LTS)**（用于运行单元测试）。
3. Tier 1 系统环境变量 `SERVICEDRIVE` 与/或 `DynamicsVSTools` 已配置。编译期零官方 D365 DLL 引用。

### 1. 运行单元测试
```powershell
dotnet test D365FO.SmartDiff.Core.Tests\D365FO.SmartDiff.Core.Tests.csproj -c Release
```

### 2. 编译生成 `.vsix`
1. 使用 Visual Studio 2022 或 VS 2026 打开 `D365FO.SmartDiff.sln`。
2. 右键解决方案选择 **Restore NuGet Packages**。
3. 切换配置为 **Release | Any CPU**，分别生成：
   - VS 2022：`D365FO.SmartDiff.VS2022` → `D365FO.SmartDiff.VS2022\bin\Release\D365FO.SmartDiff.VS2022.vsix`
   - VS 2026：`D365FO.SmartDiff.VS2026` → `D365FO.SmartDiff.VS2026\bin\Release\D365FO.SmartDiff.VS2026.vsix`

或使用 **Developer Command Prompt for VS** 命令行构建：
```powershell
msbuild D365FO.SmartDiff.VS2022\D365FO.SmartDiff.VS2022.csproj /t:Restore;Build /p:Configuration=Release
```

### 3. 安装与 F5 调试
- **Marketplace 安装（推荐）**：直接在 Visual Studio **扩展 -> 管理扩展** 中搜索安装，或访问 Visual Studio Marketplace（[VS 2022](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2022) / [VS 2026](https://marketplace.visualstudio.com/items?itemName=Kurokawa-Nene.D365FO-SmartDiff-VS2026)）。
- **本地 `.vsix` 安装**：关闭所有 Visual Studio 窗口，双击对应版本的 `.vsix` 文件完成安装；重新打开 VS 后即可在 **Team Explorer**（*Pending Changes*、*Changeset Details*、*Shelveset Details*、*Code Review Details*、*Find Shelvesets*）中看到 **D365FO SmartDiff**。
- **F5 调试**：将 `D365FO.SmartDiff.VS2022`（或 `VS2026`）设为启动项目，按 **F5** 启动实验实例（`devenv.exe /rootsuffix Exp`）进行调试。

---

## 致谢与开源许可

- 发布者：**黒川寧々**（`Kurokawa-Nene`）· [IShiraiKurokoI/D365FO.SmartDiff](https://github.com/IShiraiKurokoI/D365FO.SmartDiff)。
- 本项目的 Team Explorer 面板宿主框架、TFVC 适配器及外部 Diff 工具调用机制衍生自 **Daniel Schroeder** 的开源项目 [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles)（MIT License）。
- `D365FO.SmartDiff` 已全面独立分配 VSIX Identity、Package / Section / ToolWindow GUID 及强命名密钥，不会与原版 `VS.DiffAllFiles` 产生冲突。
- 本项目基于 [MIT License](LICENSE) 开源。
