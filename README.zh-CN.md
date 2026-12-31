# D365FO.SmartDiff

[English](README.md) | **简体中文** | [日本語](README.ja.md)

![在 Visual Studio 中查看 X++ 代码和 AOT 属性的差异](docs/images/SmartDiff-zh-CN.png)

D365FO.SmartDiff 是一款用于审阅 Dynamics 365 Finance & Operations 代码的 Visual Studio 扩展，支持 Visual Studio 2022 和 2026。

在 TFVC 中，X++ 方法和 AOT 属性往往保存在同一个 XML 文件里。SmartDiff 将两者分开对比，按方法显示代码差异，按 AOT 节点列出属性修改前后的值。需要核对源文件时，可以随时切换到原生 XML 视图。

## 查看变更集

1. 在团队资源管理器中打开变更集详细信息，展开 **D365FO SmartDiff**。
2. 将对比基准设为“上一版本”，开启“PR 汇总视图”，然后点击“全部文件”。
3. 从左侧列表选择文件查看差异。看完一个文件后，勾选“已审阅”即可折叠该文件。

---

## 核心特性

- **GitHub PR 风格全体对比评审视图**
  - **多会话独立标签页**：Pending Changes、Changeset、Shelveset 与 Code Review (`ViewCodeReview`) 各自打开独立 MDI 标签页，并行评审互不覆盖。
  - **按文件动态切换 (`D365 智能` | `原生 XML`)**：每个 D365 XML 文件卡片均可一键在智能视图与原生 XML 之间实时切换；点击 **「↗ 单独对比」** 时自动跟随该文件当前模式打开对应的 `.xpp` 或原生 `.xml` VS Diff。
  - **高效评审体验**：支持 **Unified / Split 分栏视图**、**忽略空白**、**行内词级差异高亮 + X++/XML 语法着色**、上下文行折叠（默认前后 3 行可点击展开）、**已审阅 (`Viewed`)** 勾选与进度统计、快捷筛选芯片（`全部` / `仅代码` / `仅属性` / `仅 BP` / `仅未审阅`）、一键复制代码/Diff/XPath，以及针对大型 Shelveset 的 WPF 虚拟化与自动折叠保护。
- **原生 TFVC 右键对比菜单接管**
  - 自动拦截 Team Explorer 中 **Included Changes / Excluded Changes / Changeset Details / Shelveset Details / Code Review Details / Find Shelvesets** 的原生右键对比菜单。
  - 右键 `.xml` 文件时直接注入 **「D365 智能解析对比 (X++ & 元数据)」** 与 **「原生 XML 对比 (原始 XML)」**，单文件随时动态切换。
- **对齐微软官方 D365 开发工具解析逻辑**
  - **X++ 源码提取**：完整支持 `<Declaration>`、`<UnparsableSource>`（语法错误未解析源码）、排序后的 `<Methods>`、Form 的 `<DataSources>` / `<Fields>` / `<DataControls>` / `<Members>/<Conflict>` / `DeltaMethods`，以及 `<AxMacroDictionary>`（`<Source>` / `<Macros>`）；还原 CDATA/XML 转义并仅展开行首缩进 Tab，完整保留 X++ 字符串字面量中的 `\t`。
  - **去噪元数据对比 + 完整 XPath 显示**：严格对齐微软 `Microsoft.Dynamics.AX.Metadata` `IKeyedObject` 复合键（如 `Name`、`DataField`、`MapField`+`MapFieldTo`、关系约束、EDT 引用），彻底过滤 XML 顺序噪音；完整保留安全权限 `<Methods>`（`AxSecurityDataEntityMethodPermission`）元数据差异；解析官方 AOT 属性显示名并在每个属性行与分组标题下清晰显示完整 **XML XPath**（支持右键 **复制 XPath**）；同时从当前变更 `.label.txt` 与 `%SERVICEDRIVE%\AosService\PackagesLocalDirectory` 自动内联翻译 `@Model:LabelId` / `@SYS12345`。
  - **严格 XML 过滤与安全防护**：仅转换白名单内的有效 D365 AOT XML，`.csproj`、`.rnrproj`、`App.config`、`AxLabelFile`、`AxResource` 及普通 XML 100% 原样透传；XML 解析强制禁用 DTD 与外部实体（防 XXE）。
- **一键按需异步 BP 检查**
  - 默认关闭 (`false`) 保证日常对比流畅；在 PR 评审窗口顶部点击 **「运行 BP 检查」** 即可异步并发检查（支持取消与缓存）。
  - 结合最新 `BPCheck.xml`、进程外异步 `xppbp.exe`（通过 `SERVICEDRIVE` / `DynamicsVSTools` 动态定位，零绝对路径硬编码）以及对称静态规则（`ttsbegin`/`ttscommit` 配对、`while select` 内嵌 `ttsbegin`、硬编码提示文本、缺失 XML 注释、Public Data Entity 命名、Table 索引/缓存检查）。
- **中 / 英 / 日三语自动本地化**
  - 启动时通过 Visual Studio 的 `IUIHostLocale` / `DTE2.LocaleID` 自动识别 VS 当前界面语言，全界面在 **中文 / English / 日本語** 之间自动切换，并优先按当前 VS 语言解析 D365 Label（缺失键自动回退至 `en-US`）。
- **高性能与防卡顿**
  - PR 视图采用 `SemaphoreSlim(4)` 并发下载解析 + `IVsThreadedWaitDialog2` 原生进度条与 Cancel 中断；Myers Diff 采用紧凑对角线切片；VS Diff 标签页清理改用 `WindowEvents.WindowClosing` 事件驱动。

---

## 设置与可配置选项

- **Visual Studio 2026**：已完整原生迁移至 **新设置 UI（Unified Settings）**（`工具 -> 选项 -> D365FO SmartDiff`），包含 5 个分类（`常规`、`D365 智能解析与 BP`、`PR 评审视图`、`性能与并行度`、`对比工具与维护`）及原生命令按钮（**配置 TFVC 外部对比工具...**、**清除 BP 与标签缓存**）。
- **Visual Studio 2022**：继续正常使用经典分标签页的 **工具 -> 选项 -> D365FO SmartDiff**（`General` / `Diff Tool`），支持全部同等配置项。

| 分类 | 选项 | 默认值 | 说明 |
| --- | --- | :---: | --- |
| **常规** | 多文件对比模式与默认模式 | 允许切换（PR 汇总视图） | 选择 PR 汇总视图、逐文件对比，或在 Team Explorer 切换及其默认状态。 |
| **常规** | 拦截 TFVC 右键比较菜单 | **开启 (`true`)** | 自动将 D365 AOT XML 的右键比较路由至智能对比。 |
| **常规** | 界面与标签解析语言 | **自动** | 跟随 Visual Studio 显示语言，或手动固定为英文 / 简体中文 / 日语。 |
| **常规** | 新增/删除文件与忽略扩展名 | **开启** / 常见二进制 | 控制新增、删除文件过滤及逗号分隔的忽略扩展名列表。 |
| **D365 智能解析与 BP** | 启用 D365 F&O 智能 XML 解析 | **开启 (`true`)** | 将白名单内的 D365 AOT XML 解析为纯 X++ 与扁平化元数据视图。 |
| **D365 智能解析与 BP** | 仅显示变动的元数据属性 | **开启 (`true`)** | 仅列出新增/删除/修改的属性，过滤 XML 节点顺序噪音。 |
| **D365 智能解析与 BP** | 显示 D365 行内标签提示 | **开启 (`true`)** | 在代码差异行与元数据变更中内联翻译 `@Model:Label` / `@SYS`。 |
| **D365 智能解析与 BP** | 自动 BP 检查与 `xppbp.exe` 超时 | **关闭** / `45 秒` | 控制是否自动执行 BP 检查及单对象超时时长（`5–300 秒`）。 |
| **D365 智能解析与 BP** | 自定义 `PackagesLocalDirectory` 路径 | *（自动检测）* | 可选目录覆写，留空时自动从 `%SERVICEDRIVE%` 检测。 |
| **PR 评审视图** | 默认布局 / 上下文行数 / 忽略空白 / 词级高亮 | `单栏` / `3 行` / **关** / **开** | 自定义 PR 评审窗口打开时的默认视图偏好。 |
| **PR 评审视图** | 自动折叠阈值与「已查看」自动折叠 | `15` 文件 / `350` 行 / **开启** | 自定义大批量 Shelveset 及大文件的自动折叠阈值与已查看收起行为。 |
| **性能与并行度** | 下载与 XML 解析最大并行数 | `4`（`1–16`） | 调整 PR 评审模式下 TFVC 下载与 XML/X++ 解析的并发工作数。 |
| **性能与并行度** | BP 检查最大并行数 | `3`（`1–8`） | 调整 PR 评审中按需运行 BP 检查的并发数。 |
| **性能与并行度** | 临时缓存保留时长与进度弹窗 | `24 小时`（`1–720`）/ **开启** | 调整遗留临时对比目录自动清理时长及原生进度取消弹窗。 |
| **对比工具与维护** | 优先使用外部 TFVC 对比工具与缓存清理 | **开启 (`true`)** | 切换是否使用 TFVC 外部工具，并支持一键打开外部工具配置或清理缓存。 |

---

## 解决方案结构

- `D365FO.SmartDiff.Core` (`netstandard2.0`) — 核心解析引擎（D365 XML 检测、X++ 提取、带 XPath 元数据扁平化、AOT 属性名解析、Label 翻译、Myers Diff、BP 服务、三语本地化）。
- `D365FO.SmartDiff.Core.Tests` (`net10.0`, xUnit) — 核心单元测试。
- `D365FO.SmartDiff.Shared` (`.shproj`) — 共享 VS 界面、Team Explorer 面板、右键拦截器、GitHub PR 风格 ToolWindow、原生进度条与选项页。
- `D365FO.SmartDiff.VS2022` (`.NET Framework 4.8`) — Visual Studio 2022 VSIX 安装包项目。
- `D365FO.SmartDiff.VS2026` (`.NET Framework 4.8`) — Visual Studio 2026 VSIX 安装包项目。

---

## 在 Tier 1 Windows 开发机上编译、打包与调试

### 前置条件
1. **Visual Studio 2022 (17.x)** 或 **Visual Studio 2026 (18.x)**，已安装 **Visual Studio 扩展开发（VSSDK）** 工作负载。
2. **.NET Framework 4.8 Developer Pack** 与 **.NET 10.0 SDK (LTS)**（用于运行单元测试）。
3. Tier 1 系统环境变量 `SERVICEDRIVE`（及可选 `DynamicsVSTools`）已配置。编译期零官方 D365 DLL 强绑定。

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
- **安装**：关闭所有 Visual Studio 窗口，双击生成的 `.vsix` 文件完成安装；重新打开 VS 后即可在 **Team Explorer**（*Pending Changes*、*Changeset Details*、*Shelveset Details*、*Code Review Details*、*Find Shelvesets*）中看到 **D365FO SmartDiff**。
- **F5 调试**：将 `D365FO.SmartDiff.VS2022`（或 `VS2026`）设为启动项目，按 **F5** 启动实验实例（`devenv.exe /rootsuffix Exp`）进行调试。

---

## 致谢与开源许可

- 发布者：**Kurokawa_Nene**。
- 本项目的 Team Explorer 面板宿主框架、TFVC 适配器及外部 Diff 工具调用机制衍生自 **Daniel Schroeder** 的开源项目 [deadlydog/VS.DiffAllFiles](https://github.com/deadlydog/VS.DiffAllFiles)（MIT License）。
- `D365FO.SmartDiff` 已全面独立分配 VSIX Identity、Package / Section / ToolWindow GUID 及强命名密钥，不会与原版 `VS.DiffAllFiles` 产生冲突或被自动更新覆盖。
- 本项目基于 [MIT License](LICENSE) 开源。
