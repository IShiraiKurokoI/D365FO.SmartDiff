using System;
using System.Collections.Generic;
using System.Globalization;

namespace D365FO.SmartDiff.Core
{
    public enum D365UiLanguage
    {
        English = 0,
        Chinese = 1,
        Japanese = 2
    }

    /// <summary>
    /// Centralized trilingual localization (English, Chinese, Japanese) for both D365FO.SmartDiff.Core and the Visual Studio extension UI.
    /// Automatically detects Visual Studio's active UI language via LCID (DTE2.LocaleID / IUIHostLocale2) or CultureInfo.CurrentUICulture.
    /// </summary>
    public static class D365Localization
    {
        private static readonly object SyncLock = new object();
        private static D365UiLanguage _currentLanguage = DetectLanguageFromCulture(CultureInfo.CurrentUICulture);
        private static bool _explicitlyConfigured;

        /// <summary>
        /// Raised whenever the active UI language changes so WPF bindings refresh immediately.
        /// </summary>
        public static event EventHandler LanguageChanged;

        /// <summary>
        /// Gets the active UI language (English, Chinese, or Japanese).
        /// </summary>
        public static D365UiLanguage CurrentLanguage
        {
            get
            {
                lock (SyncLock)
                {
                    if (!_explicitlyConfigured)
                    {
                        _currentLanguage = DetectLanguageFromCulture(CultureInfo.CurrentUICulture);
                    }
                    return _currentLanguage;
                }
            }
        }

        /// <summary>
        /// Sets the active UI language explicitly (used by VS package initialization and unit tests).
        /// </summary>
        public static void SetLanguage(D365UiLanguage language)
        {
            bool changed;
            lock (SyncLock)
            {
                changed = !_explicitlyConfigured || _currentLanguage != language;
                _currentLanguage = language;
                _explicitlyConfigured = true;
            }

            if (changed)
            {
                LanguageChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Sets the active UI language from a Windows/Visual Studio LCID (e.g. 1033=en-US, 2052=zh-CN, 1028=zh-TW, 1041=ja-JP).
        /// </summary>
        public static void SetLanguageFromLcid(int lcid)
        {
            SetLanguage(DetectLanguageFromLcid(lcid));
        }

        /// <summary>
        /// Sets the active UI language from a <see cref="CultureInfo"/>.
        /// </summary>
        public static void SetLanguageFromCulture(CultureInfo culture)
        {
            SetLanguage(DetectLanguageFromCulture(culture));
        }

        /// <summary>
        /// Resets back to automatic CultureInfo.CurrentUICulture detection.
        /// </summary>
        public static void ResetToAutoDetect()
        {
            lock (SyncLock)
            {
                _explicitlyConfigured = false;
                _currentLanguage = DetectLanguageFromCulture(CultureInfo.CurrentUICulture);
            }
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        public static D365UiLanguage DetectLanguageFromLcid(int lcid)
        {
            // Primary language ID is lower 10 bits of LCID (0x04 = Chinese, 0x11 = Japanese)
            int primaryLangId = lcid & 0x3FF;
            if (primaryLangId == 0x04)
            {
                return D365UiLanguage.Chinese;
            }
            if (primaryLangId == 0x11)
            {
                return D365UiLanguage.Japanese;
            }

            try
            {
                if (lcid > 0)
                {
                    return DetectLanguageFromCulture(CultureInfo.GetCultureInfo(lcid));
                }
            }
            catch
            {
            }

            return D365UiLanguage.English;
        }

        public static D365UiLanguage DetectLanguageFromCulture(CultureInfo culture)
        {
            if (culture == null)
            {
                return D365UiLanguage.English;
            }

            string name = culture.Name ?? string.Empty;
            string twoLetter = culture.TwoLetterISOLanguageName ?? string.Empty;

            if (twoLetter.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                return D365UiLanguage.Chinese;
            }

            if (twoLetter.Equals("ja", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            {
                return D365UiLanguage.Japanese;
            }

            return D365UiLanguage.English;
        }

        /// <summary>
        /// Gets the preferred D365 label culture order matching the active VS UI language, falling back to en-US.
        /// </summary>
        public static string[] GetPreferredLabelCultures()
        {
            switch (CurrentLanguage)
            {
                case D365UiLanguage.Chinese:
                    return new[] { "zh-Hans", "zh-CN", "en-US", "ja", "ja-JP" };
                case D365UiLanguage.Japanese:
                    return new[] { "ja", "ja-JP", "en-US", "zh-Hans", "zh-CN" };
                default:
                    return new[] { "en-US", "zh-Hans", "zh-CN", "ja", "ja-JP" };
            }
        }

        /// <summary>
        /// Looks up a localized string by key for the active UI language, with English fallback.
        /// </summary>
        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            Dictionary<string, string> table = GetActiveTable();
            if (table.TryGetValue(key, out string val))
            {
                return val;
            }

            if (EnStrings.TryGetValue(key, out string fallback))
            {
                return fallback;
            }

            return key;
        }

        /// <summary>
        /// Formats a localized string by key for the active UI language.
        /// </summary>
        public static string Format(string key, params object[] args)
        {
            string pattern = Get(key);
            if (args == null || args.Length == 0)
            {
                return pattern;
            }

            try
            {
                return string.Format(CultureInfo.CurrentUICulture, pattern, args);
            }
            catch
            {
                return pattern;
            }
        }

        private static Dictionary<string, string> GetActiveTable()
        {
            switch (CurrentLanguage)
            {
                case D365UiLanguage.Chinese:
                    return ZhStrings;
                case D365UiLanguage.Japanese:
                    return JaStrings;
                default:
                    return EnStrings;
            }
        }

        private static readonly Dictionary<string, string> EnStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Core Diff & Metadata
            { "CollapsedGapFormat", "Expand {0} hidden unchanged lines (L{1}–L{2})" },
            { "SemanticExtensionPosition", "Extension element position adjusted" },
            { "SemanticSecurityPermission", "Security permission level changed" },
            { "ChangeKindAdded", "Added" },
            { "ChangeKindRemoved", "Removed" },
            { "ChangeKindModified", "Modified" },
            { "BpBadgeAdded", "+ New BP" },
            { "BpBadgeRemoved", "- Fixed BP" },
            { "MetadataBadgeFormat", "Props {0}" },
            { "GroupAddedNodeFormat", "+ Added node ({0} props)" },
            { "GroupRemovedNodeFormat", "- Removed node ({0} props)" },
            { "RawXmlLabel", "Raw XML" },
            { "OpenSingleDiffSmart", "↗ Open Diff" },
            { "OpenSingleDiffRawXml", "↗ Open Raw XML Diff" },

            // Team Explorer Section UI
            { "BtnAllFiles", "All Files" },
            { "BtnAllFilesTooltip", "Compare all changed files in the current list" },
            { "BtnSelected", "Selected" },
            { "BtnSelectedTooltip", "Compare only the currently selected file(s)" },
            { "BtnIncluded", "Included" },
            { "BtnIncludedTooltip", "Compare only included files" },
            { "BtnExcluded", "Excluded" },
            { "BtnExcludedTooltip", "Compare only excluded files" },
            { "BtnCloseAll", "Close All" },
            { "BtnCloseAllTooltip", "Close all open diff windows launched by this extension" },
            { "BtnCloseLastTooltip", "Close open diff windows from the previous batch" },
            { "BtnCancel", "Cancel" },
            { "BtnCancelTooltip", "Cancel the current comparison operation" },
            { "BtnNextFile", "Next File" },
            { "BtnNextNFilesFormat", "Next {0} Files" },
            { "BtnNextFilesTooltip", "Open the next batch of files to compare" },
            { "BtnCloseLastFile", "Close Last File" },
            { "BtnCloseLastNFilesFormat", "Close Last {0} Files" },
            { "LabelCompareBaseline", "Baseline" },
            { "ComboCompareBaselineTooltip", "Select the TFVC baseline version to compare against" },
            { "TogglePrReviewMode", "PR Review View (GitHub-style)" },
            { "TogglePrReviewModeTooltip", "Review all files, D365 property changes, and folded code hunks in one GitHub-style tab with per-file Raw XML switching; turn off to open individual VS Diff tabs" },
            { "StatusStandardDiff", "Standard Diff" },
            { "StatusSmartDiff", "D365 Smart Diff" },
            { "StatusSmartDiffBp", "D365 Smart Diff + BP" },
            { "ProgressNoFilesYet", "No files compared yet." },
            { "ProgressComparedFormat", "Compared {0} of {1} files." },
            { "ProgressCombinedFormat", "Reviewed {0} of {1} files." },
            { "ProgressSkippedFormat", " Skipped {0}." },
            { "ProgressCancelledSuffix", " Cancelled." },
            { "ProgressTooltip", "Number of files processed in the current compare session.\nSome files may be skipped based on extension or filter settings." },

            // Context Menu Overrides
            { "CtxMenuSmartDiff", "D365 Smart Diff (X++ & Metadata)" },
            { "CtxMenuRawXmlDiff", "Native XML Diff (Raw XML)" },

            // Progress Dialog & Notifications
            { "ProgressDialogCaption", "D365 F&O Smart Diff" },
            { "ProgressInitialFormat", "Parsing & comparing (0/{0})..." },
            { "ProgressResumeFormat", "Parsing & comparing ({0}/{1})..." },
            { "ProgressStepFormat", "Parsing & comparing ({0}/{1}): {2}" },
            { "ProgressPhaseDownloadXml", "Downloading & parsing XML..." },
            { "ProgressPhaseBpAndXpp", "Parsing X++ / metadata & running BP check..." },
            { "ProgressPhaseConcurrentPr", "Parsing concurrently & building PR view..." },
            { "ProgressPhaseConcurrentPrBp", "Parsing X++ / metadata & running BP check..." },
            { "NotifyTempCacheCleared", "Temporary diff files for this card were cleaned up. Please re-run Compare to refresh." },
            { "NotifyNoFilesSelected", "No files were selected for diffing." },
            { "NotifyAllFilesSkipped", "All selected files were skipped based on current filter settings." },
            { "NotifyUnexpectedErrorFormat", "Unexpected error occurred:\n{0}" },
            { "NotifyTfNotFound", "Could not locate TF.exe on your computer." },
            { "NotifyTfNotFoundTitle", "Cannot Open TF Diff Tool Configuration" },

            // PR Review Window UI
            { "ReviewDefaultTitle", "D365 F&O Code Review" },
            { "ReviewTitlePendingChanges", "PR Review - Pending Changes ({0} files)" },
            { "ReviewTitleChangeset", "PR Review - Changeset C{0} ({1} files)" },
            { "ReviewTitleShelveset", "PR Review - {0} ({1} files)" },
            { "ReviewSummaryFormat", "{0} files  ·  Viewed {1}/{0}  ·  {2} metadata changes" },
            { "ViewModeUnified", "Unified" },
            { "ViewModeUnifiedTooltip", "Single-column unified diff view" },
            { "ViewModeSplit", "Split" },
            { "ViewModeSplitTooltip", "Side-by-side split diff view" },
            { "ChkIgnoreWhitespace", "Ignore Whitespace" },
            { "ChkIgnoreWhitespaceTooltip", "Ignore indentation and extra whitespace changes" },
            { "LabelContextLines", "Context:" },
            { "ComboContextLinesTooltip", "Number of unchanged context lines around each diff hunk" },
            { "Context3Default", "3 lines (Default)" },
            { "Context5", "5 lines" },
            { "Context10", "10 lines" },
            { "ContextAll", "Show all" },
            { "BtnRunBpCheck", "Run BP Check" },
            { "BtnRunBpCheckTooltip", "Run asynchronous BP check on all D365 objects in this view and update badges (click again to cancel)" },
            { "BtnCancelBpProgressFormat", "Cancel BP ({0}/{1})" },
            { "BtnRerunBpCheck", "✓ Re-run BP Check" },
            { "BtnRetryBpCheck", "Retry BP Check" },
            { "BtnNoD365Objects", "No D365 Objects" },
            { "BtnExpandAll", "Expand All" },
            { "BtnCollapseAll", "Collapse All" },
            { "FilterPlaceholder", "Filter filename / D365 object..." },
            { "FilterTooltip", "Filter by filename, D365 object type, or path" },
            { "ChipFilterAll", "All" },
            { "ChipFilterCode", "Code Changes" },
            { "ChipFilterMetadata", "Metadata" },
            { "ChipFilterBp", "BP Issues" },
            { "ChipFilterUnviewed", "Unviewed" },
            { "SidebarHeader", "Changed Files (click to jump)" },
            { "TooltipToggleCard", "Expand / collapse this file" },
            { "BadgeAutoCollapsed", "Auto-collapsed (click arrow to expand)" },
            { "TooltipPerFileModeToggle", "Dynamically switch this file between D365 Smart Diff and Native Raw XML Diff" },
            { "ToggleD365Smart", "D365 Smart" },
            { "ToggleRawXml", "Raw XML" },
            { "ChkViewed", "Viewed" },
            { "ChkViewedTooltip", "Mark as viewed (automatically collapses this card)" },
            { "TooltipOpenSingleDiff", "Open ONLY this file in a dedicated Visual Studio Diff tab (follows this card's D365 Smart / Raw XML mode)" },
            { "SectionHeaderBp", "Best Practice (BP) Changes" },
            { "SectionHeaderMetadata", "D365 Metadata / Property Changes (Grouped by Element)" },
            { "BtnCopyNewCode", "Copy New Code" },
            { "BtnCopyNewCodeTooltip", "Copy the updated code in this hunk (excluding removed lines)" },
            { "BtnCopyDiff", "Copy Diff" },
            { "BtnCopyDiffTooltip", "Copy the full unified diff text for this hunk" },
            { "MenuCopySelection", "Copy Selected Code" },
            { "MenuSelectAllHunk", "Select All in Hunk" },
            { "MenuCopyLine", "Copy Line" },
            { "MenuCopyLineWithPrefix", "Copy Line (with +/-)" },
            { "MenuCopyLeftLine", "Copy Left Line" },
            { "MenuCopyRightLine", "Copy Right Line" },
            { "MenuCopyXPath", "Copy XPath" },
            { "NoCodeChangesNotice", "No text line changes in this view (check metadata changes above, switch to Raw XML, or click Open Diff)." },
            { "BinaryFileNoticeFormat", "Binary file ({0}) — text diff is omitted to avoid unreadable output. Click \"Open Diff\" to compare with Visual Studio or your configured external diff tool." },
            { "BinaryFileNoticeSimple", "Binary file — text diff is omitted to avoid unreadable output. Click \"Open Diff\" to compare with Visual Studio or your configured external diff tool." },

            // Options Pages
            { "OptGroupGeneral", "General Settings" },
            { "OptCompareNewFiles", "Compare new files" },
            { "OptCompareNewFilesTooltip", "Include newly added files when comparing." },
            { "OptCompareDeletedFiles", "Compare deleted files" },
            { "OptCompareDeletedFilesTooltip", "Include deleted files when comparing." },
            { "OptExtensionsToIgnore", "File Extensions To Ignore (e.g. exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "Comma-separated list of file extensions to skip." },
            { "OptGroupCompareMode", "How To Compare Files" },
            { "OptModeIndependent", "Always compare each file independently" },
            { "OptModeIndependentTooltip", "Open each file in its own dedicated diff window." },
            { "OptMaxFilesAtATime", "Maximum number of files to compare at a time" },
            { "OptMaxFilesAtATimeTooltip", "Maximum number of individual diff windows opened per batch." },
            { "OptModeCombined", "Always open all files in the GitHub-style PR Review view" },
            { "OptModeCombinedTooltip", "Display all changed files together in a single GitHub PR-style review tab." },
            { "OptSameCombinedHeaders", "Use identical file headers in legacy text-combined fallback" },
            { "OptSameCombinedHeadersTooltip", "Keep source and target section headers identical when falling back to combined text diff." },
            { "OptModeAllowUser", "Allow me to switch modes on the Team Explorer UI" },
            { "OptModeAllowUserTooltip", "Show the PR Review View toggle switch on the Team Explorer section." },
            { "OptGroupD365Smart", "D365 F&O Smart Diff" },
            { "OptEnableD365SmartDiff", "Enable D365 F&O smart XML parsing (X++ & metadata diff)" },
            { "OptEnableD365SmartDiffTooltip", "Parse D365 F&O AOT XML objects (AxClass, AxTable, AxForm, etc.) into clean X++ and flattened metadata views. Non-D365 XML files pass through untouched. (Default: On)" },
            { "OptOnlyChangedMetadata", "Only show changed metadata properties" },
            { "OptOnlyChangedMetadataTooltip", "Show only added, removed, or modified metadata properties, filtering out XML ordering noise. (Default: On)" },
            { "OptEnableBpCheck", "Enable Best Practice (BP) check automatically (slower on large diffs)" },
            { "OptEnableBpCheckTooltip", "Automatically run async cached BP checks (BPCheck.xml / xppbp.exe + static rules). Disabled by default; you can also run BP on demand inside the PR Review window. (Default: Off)" },
            { "OptTabGeneral", "General" },
            { "OptTabSmartDiff", "D365 Smart Diff" },
            { "OptTabPrReview", "PR Review" },
            { "OptTabPerformance", "Performance" },
            { "OptDefaultCompareMode", "Default mode when switching is enabled:" },
            { "OptDefaultCompareModeTooltip", "Initial state of the Team Explorer PR Review toggle switch." },
            { "OptDefaultModeIndividual", "Individual files" },
            { "OptDefaultModeCombined", "GitHub-style PR Review view" },
            { "OptInterceptContextMenu", "Intercept TFVC right-click Compare menus for D365 XML files" },
            { "OptInterceptContextMenuTooltip", "Automatically route Team Explorer right-click Compare commands through D365 Smart Diff for AOT XML files. (Default: On)" },
            { "OptUiLanguage", "UI & label resolution language:" },
            { "OptUiLanguageTooltip", "Choose whether to follow Visual Studio's UI language automatically or pin English, Chinese, or Japanese." },
            { "OptLangAuto", "Auto (Follow Visual Studio)" },
            { "OptLangEn", "English" },
            { "OptLangZh", "简体中文 (Chinese)" },
            { "OptLangJa", "日本語 (Japanese)" },
            { "OptEnableLabelHints", "Resolve and show inline D365 label hints (@Model:Label / @SYS)" },
            { "OptEnableLabelHintsTooltip", "Display resolved label text inline on code diff lines and metadata changes. (Default: On)" },
            { "OptBpCheckTimeout", "xppbp.exe timeout (seconds):" },
            { "OptBpCheckTimeoutTooltip", "Maximum time in seconds to wait for out-of-process xppbp.exe per object (5–300, default: 45)." },
            { "OptPackagesLocalDirOverride", "Custom PackagesLocalDirectory path (optional):" },
            { "OptPackagesLocalDirOverrideTooltip", "Leave empty to auto-detect from %SERVICEDRIVE%\\AosService\\PackagesLocalDirectory." },
            { "OptBrowseFolder", "Browse..." },
            { "OptGroupPrDefaults", "Default PR Review View Preferences" },
            { "OptDefaultPrLayout", "Default diff layout:" },
            { "OptDefaultPrLayoutTooltip", "Initial layout when opening the PR Review window." },
            { "OptDefaultPrContextLines", "Default context lines:" },
            { "OptDefaultPrContextLinesTooltip", "Default number of unchanged lines shown around each diff hunk." },
            { "OptDefaultPrIgnoreWhitespace", "Ignore whitespace changes by default" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "Ignore indentation and extra whitespace changes when opening PR Review." },
            { "OptEnableInlineWordDiff", "Highlight intra-line word/token changes" },
            { "OptEnableInlineWordDiffTooltip", "Highlight exact changed tokens inside modified code lines. (Default: On)" },
            { "OptGroupPrAutoCollapse", "Auto-Collapse & Review Behavior" },
            { "OptAutoCollapseFileThreshold", "Auto-collapse cards when file count exceeds:" },
            { "OptAutoCollapseFileThresholdTooltip", "When a review session has more than this many files, extra cards start collapsed to keep scrolling fast (1–500, default: 15)." },
            { "OptAutoCollapseLineThreshold", "Auto-collapse a file when changed lines exceed:" },
            { "OptAutoCollapseLineThresholdTooltip", "Files whose added + removed lines exceed this threshold start collapsed (50–10000, default: 350)." },
            { "OptCollapseWhenViewed", "Automatically collapse file card when marked as Viewed" },
            { "OptCollapseWhenViewedTooltip", "Collapse a file card as soon as you check its Viewed checkbox. (Default: On)" },
            { "OptGroupParallelism", "Parallelism & Caching" },
            { "OptMaxDownloadParseConcurrency", "Max parallel download & XML parse workers:" },
            { "OptMaxDownloadParseConcurrencyTooltip", "Maximum concurrent TFVC downloads and XML/X++ preprocessing workers in PR Review mode (1–16, default: 4)." },
            { "OptMaxBpConcurrency", "Max parallel Best Practice (BP) check workers:" },
            { "OptMaxBpConcurrencyTooltip", "Maximum concurrent BP checks when running on-demand BP check in PR Review (1–8, default: 3)." },
            { "OptTempCacheRetentionHours", "Temporary diff cache retention (hours):" },
            { "OptTempCacheRetentionHoursTooltip", "Orphaned temp diff directories older than this many hours are cleaned up on startup (1–720, default: 24)." },
            { "OptShowProgressDialog", "Show native Visual Studio progress/cancel dialog during comparisons" },
            { "OptShowProgressDialogTooltip", "Display a progress dialog with a Cancel button during multi-file downloads and preprocessing. (Default: On)" },
            { "OptUseExternalDiffTool", "Use TFVC-configured external diff tool when available" },
            { "OptUseExternalDiffToolTooltip", "When disabled, always use Visual Studio's built-in Diff viewer even if TFVC has an external diff tool registered. (Default: On)" },
            { "OptGroupMaintenance", "Cache Maintenance" },
            { "OptClearCaches", "Clear BP & Label Caches" },
            { "OptClearCachesTooltip", "Clear cached Best Practice reports and D365 label file indices so they reload freshly." },
            { "NotifyCachesCleared", "D365FO SmartDiff Best Practice and Label caches have been cleared." },
            { "NotifyCachesClearedTitle", "D365FO SmartDiff" },
            { "OptRestoreDefaults", "Restore Default Settings" },
            { "OptGroupTfvcDiffTool", "Team Foundation Version Control (TFVC)" },
            { "OptConfigureTfvcDiffTool", "Configure TFVC Diff Tool..." },
            { "OptConfigureTfvcDiffToolTooltip", "Configure external diff tools for specific file extensions in TFVC." },
            { "OptViewCommonDiffConfigs", "View common diff tool configurations" },

            // Compare Versions
            { "CompareVerUnmodified", "Unmodified Version" },
            { "CompareVerPrevious", "Previous Version" },
            { "CompareVerWorkspace", "Workspace Version" },
            { "CompareVerLatest", "Latest Version" }
        };

        private static readonly Dictionary<string, string> ZhStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Core Diff & Metadata
            { "CollapsedGapFormat", "展开省略的 {0} 行未变更代码 (L{1}–L{2})" },
            { "SemanticExtensionPosition", "扩展节点相对位置调整" },
            { "SemanticSecurityPermission", "安全权限级别变更" },
            { "ChangeKindAdded", "新增" },
            { "ChangeKindRemoved", "删除" },
            { "ChangeKindModified", "修改" },
            { "BpBadgeAdded", "+ 新增 BP" },
            { "BpBadgeRemoved", "- 消除 BP" },
            { "MetadataBadgeFormat", "属性 {0}" },
            { "GroupAddedNodeFormat", "+ 新增节点 ({0} 项属性)" },
            { "GroupRemovedNodeFormat", "- 删除节点 ({0} 项属性)" },
            { "RawXmlLabel", "原生 XML" },
            { "OpenSingleDiffSmart", "↗ 单独对比" },
            { "OpenSingleDiffRawXml", "↗ 原生 XML 单独对比" },

            // Team Explorer Section UI
            { "BtnAllFiles", "全部文件" },
            { "BtnAllFilesTooltip", "对比当前列表中的全部变更文件" },
            { "BtnSelected", "选中文件" },
            { "BtnSelectedTooltip", "仅对比当前选中的文件" },
            { "BtnIncluded", "包含的变更" },
            { "BtnIncludedTooltip", "仅对比包含的变更文件" },
            { "BtnExcluded", "排除的变更" },
            { "BtnExcludedTooltip", "仅对比排除的变更文件" },
            { "BtnCloseAll", "全部关闭" },
            { "BtnCloseAllTooltip", "关闭所有由本插件打开的对比窗口" },
            { "BtnCloseLastTooltip", "关闭上一批次打开的对比窗口" },
            { "BtnCancel", "取消" },
            { "BtnCancelTooltip", "取消当前对比操作" },
            { "BtnNextFile", "下一个文件" },
            { "BtnNextNFilesFormat", "下 {0} 个文件" },
            { "BtnNextFilesTooltip", "打开下一组待对比文件" },
            { "BtnCloseLastFile", "关闭上个文件" },
            { "BtnCloseLastNFilesFormat", "关闭上 {0} 个文件" },
            { "LabelCompareBaseline", "对比基准" },
            { "ComboCompareBaselineTooltip", "选择要对比的 TFVC 基准版本" },
            { "TogglePrReviewMode", "PR 汇总视图 (GitHub 风格单页)" },
            { "TogglePrReviewModeTooltip", "开启后在自定义 GitHub PR 视图中集中展示所有变更文件、D365 属性变更与折叠代码差异，并支持按文件切换原生 XML 或单独打开；关闭则逐文件打开 VS Diff 窗口" },
            { "StatusStandardDiff", "标准文本对比" },
            { "StatusSmartDiff", "D365 智能解析" },
            { "StatusSmartDiffBp", "D365 智能解析 + BP" },
            { "ProgressNoFilesYet", "尚未执行对比。" },
            { "ProgressComparedFormat", "已对比 {0} / {1} 个文件。" },
            { "ProgressCombinedFormat", "已汇总 {0} / {1} 个文件。" },
            { "ProgressSkippedFormat", " 已跳过 {0} 个。" },
            { "ProgressCancelledSuffix", " 已取消。" },
            { "ProgressTooltip", "当前对比会话已处理的文件数。\n部分文件可能因扩展名过滤设置而被跳过。" },

            // Context Menu Overrides
            { "CtxMenuSmartDiff", "D365 智能解析对比 (Smart Diff)" },
            { "CtxMenuRawXmlDiff", "原生 XML 对比 (Raw XML Diff)" },

            // Progress Dialog & Notifications
            { "ProgressDialogCaption", "D365 F&O 智能对比" },
            { "ProgressInitialFormat", "正在解析与对比 (0/{0})..." },
            { "ProgressResumeFormat", "正在解析与对比 ({0}/{1})..." },
            { "ProgressStepFormat", "正在解析与对比 ({0}/{1}): {2}" },
            { "ProgressPhaseDownloadXml", "下载与解析 XML..." },
            { "ProgressPhaseBpAndXpp", "正在解析 X++ / 元数据与 BP 检查..." },
            { "ProgressPhaseConcurrentPr", "并发解析与构建 PR 视图..." },
            { "ProgressPhaseConcurrentPrBp", "并发解析 X++ / 元数据与 BP 检查..." },
            { "NotifyTempCacheCleared", "该文件的临时对比缓存已清理，请重新点击对比按钮刷新。" },
            { "NotifyNoFilesSelected", "当前没有可供对比的文件。" },
            { "NotifyAllFilesSkipped", "所有选中的文件均已被当前过滤规则跳过。" },
            { "NotifyUnexpectedErrorFormat", "发生意外错误：\n{0}" },
            { "NotifyTfNotFound", "未能在本机找到 TF.exe。" },
            { "NotifyTfNotFoundTitle", "无法打开 TF 差异工具配置" },

            // PR Review Window UI
            { "ReviewDefaultTitle", "D365 F&O 代码评审" },
            { "ReviewTitlePendingChanges", "PR 评审 - 挂起的更改 ({0} 个文件)" },
            { "ReviewTitleChangeset", "PR 评审 - 变更集 C{0} ({1} 个文件)" },
            { "ReviewTitleShelveset", "PR 评审 - {0} ({1} 个文件)" },
            { "ReviewSummaryFormat", "共 {0} 个文件  ·  已审阅 {1}/{0}  ·  属性变更 {2} 处" },
            { "ViewModeUnified", "Unified" },
            { "ViewModeUnifiedTooltip", "单栏上下合并差异视图" },
            { "ViewModeSplit", "Split 分栏" },
            { "ViewModeSplitTooltip", "左右分栏对比视图" },
            { "ChkIgnoreWhitespace", "忽略空白" },
            { "ChkIgnoreWhitespaceTooltip", "忽略行首缩进和多余空格变更" },
            { "LabelContextLines", "上下文:" },
            { "ComboContextLinesTooltip", "未变更代码默认保留的上下文行数，超出部分自动折叠省略" },
            { "Context3Default", "3 行 (默认)" },
            { "Context5", "5 行" },
            { "Context10", "10 行" },
            { "ContextAll", "全部显示" },
            { "BtnRunBpCheck", "运行 BP 检查" },
            { "BtnRunBpCheckTooltip", "按需后台异步对当前所有 D365 对象执行 BP 检查并刷新徽章（运行中再次点击可取消）" },
            { "BtnCancelBpProgressFormat", "取消 BP ({0}/{1})" },
            { "BtnRerunBpCheck", "✓ 重跑 BP 检查" },
            { "BtnRetryBpCheck", "重试 BP 检查" },
            { "BtnNoD365Objects", "无 D365 对象" },
            { "BtnExpandAll", "全部展开" },
            { "BtnCollapseAll", "全部折叠" },
            { "FilterPlaceholder", "筛选文件名 / D365 对象..." },
            { "FilterTooltip", "按文件名、D365 对象类型或路径筛选" },
            { "ChipFilterAll", "全部" },
            { "ChipFilterCode", "仅代码变更" },
            { "ChipFilterMetadata", "仅属性变更" },
            { "ChipFilterBp", "仅 BP 变更" },
            { "ChipFilterUnviewed", "仅未审阅" },
            { "SidebarHeader", "变更文件列表 (点击快速跳转)" },
            { "TooltipToggleCard", "展开 / 折叠此文件" },
            { "BadgeAutoCollapsed", "已自动折叠 (点击左侧箭头展开)" },
            { "TooltipPerFileModeToggle", "按当前文件动态切换「D365 智能解析」与「原生 XML 对比」" },
            { "ToggleD365Smart", "D365 智能" },
            { "ToggleRawXml", "原生 XML" },
            { "ChkViewed", "已审阅" },
            { "ChkViewedTooltip", "标记为已审阅（勾选后自动折叠此卡片）" },
            { "TooltipOpenSingleDiff", "在独立的 Visual Studio Diff 标签页中仅对比此文件（跟随当前选定的 D365 智能 / 原生 XML 模式）" },
            { "SectionHeaderBp", "Best Practice (BP) 变更" },
            { "SectionHeaderMetadata", "D365 元数据 / 属性变更 (按节点归组)" },
            { "BtnCopyNewCode", "复制新代码" },
            { "BtnCopyNewCodeTooltip", "复制此变更块的新版本代码（不含删除行）" },
            { "BtnCopyDiff", "复制 Diff" },
            { "BtnCopyDiffTooltip", "复制此变更块的完整 Unified Diff 文本" },
            { "MenuCopySelection", "复制选中代码" },
            { "MenuSelectAllHunk", "全选此代码块" },
            { "MenuCopyLine", "复制此行代码" },
            { "MenuCopyLineWithPrefix", "复制此行 (带 +/- 符号)" },
            { "MenuCopyLeftLine", "复制左侧行代码" },
            { "MenuCopyRightLine", "复制右侧行代码" },
            { "MenuCopyXPath", "复制 XPath" },
            { "NoCodeChangesNotice", "当前视图下无文本行变更（可查看上方元数据属性变更、切换「原生 XML」或点击右上角单独对比）" },
            { "BinaryFileNoticeFormat", "二进制文件（{0}）—— 已跳过文本差异对比以避免乱码，可点击右上角「单独对比」调用 Visual Studio 或外部工具对比。" },
            { "BinaryFileNoticeSimple", "二进制文件 —— 已跳过文本差异对比以避免乱码，可点击右上角「单独对比」调用 Visual Studio 或外部工具对比。" },

            // Options Pages
            { "OptGroupGeneral", "常规设置" },
            { "OptCompareNewFiles", "对比新增文件" },
            { "OptCompareNewFilesTooltip", "在多文件对比中包含新添加到源码管理的文件。" },
            { "OptCompareDeletedFiles", "对比已删除文件" },
            { "OptCompareDeletedFilesTooltip", "在多文件对比中包含已从源码管理删除的文件。" },
            { "OptExtensionsToIgnore", "忽略的文件扩展名 (例如: exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "对比时跳过的文件扩展名（逗号分隔）。" },
            { "OptGroupCompareMode", "对比模式" },
            { "OptModeIndependent", "始终逐个文件独立对比" },
            { "OptModeIndependentTooltip", "每个文件在各自独立的对比窗口中打开。" },
            { "OptMaxFilesAtATime", "每批次最多同时打开的文件数" },
            { "OptMaxFilesAtATimeTooltip", "逐个对比模式下每批次同时打开的对比窗口数量。" },
            { "OptModeCombined", "始终在 GitHub 风格 PR 汇总视图中打开全部文件" },
            { "OptModeCombinedTooltip", "将全部变更文件集中在一个自定义 PR 视图标签页中评审。" },
            { "OptSameCombinedHeaders", "传统文本合并回退模式下两侧使用相同文件头" },
            { "OptSameCombinedHeadersTooltip", "仅在回退到传统合并文本 Diff 时生效，避免文件头产生差异高亮。" },
            { "OptModeAllowUser", "在 Team Explorer 界面显示开关由我随时切换" },
            { "OptModeAllowUserTooltip", "在 Team Explorer 面板中显示「PR 汇总视图」开关。" },
            { "OptGroupD365Smart", "D365 F&O 智能对比" },
            { "OptEnableD365SmartDiff", "启用 D365 F&O 智能 XML 解析（X++ 源码与元数据对比）" },
            { "OptEnableD365SmartDiffTooltip", "自动解析 D365 AOT XML（AxClass、AxTable、AxForm 等）为纯净 X++ 与扁平化元数据视图；非 D365 XML 原样透传。（默认：开启）" },
            { "OptOnlyChangedMetadata", "仅显示发生变动的元数据属性" },
            { "OptOnlyChangedMetadataTooltip", "仅展示左右两侧新增、删除或修改的元数据属性，过滤未变动内容与 XML 节点顺序噪音。（默认：开启）" },
            { "OptEnableBpCheck", "自动启用 Best Practice (BP) 检查（大量文件对比时较慢）" },
            { "OptEnableBpCheckTooltip", "对比时自动异步执行 BP 检查（BPCheck.xml / xppbp.exe + 静态规则）。默认关闭；也可在 PR 评审视图中按需一键触发。（默认：关闭）" },
            { "OptTabGeneral", "常规" },
            { "OptTabSmartDiff", "D365 智能解析" },
            { "OptTabPrReview", "PR 评审视图" },
            { "OptTabPerformance", "性能与并行" },
            { "OptDefaultCompareMode", "允许切换时的默认模式：" },
            { "OptDefaultCompareModeTooltip", "Team Explorer 面板中「PR 汇总视图」开关的默认状态。" },
            { "OptDefaultModeIndividual", "逐个文件独立对比" },
            { "OptDefaultModeCombined", "GitHub 风格 PR 汇总视图" },
            { "OptInterceptContextMenu", "拦截 Team Explorer 右键比较菜单并自动走 D365 智能对比" },
            { "OptInterceptContextMenuTooltip", "对 D365 AOT XML 文件的右键比较命令自动启用 X++ 与元数据智能解析。（默认：开启）" },
            { "OptUiLanguage", "界面与标签解析语言：" },
            { "OptUiLanguageTooltip", "选择自动跟随 Visual Studio 界面语言，或固定使用英文、简体中文或日语。" },
            { "OptLangAuto", "自动（跟随 Visual Studio）" },
            { "OptLangEn", "English" },
            { "OptLangZh", "简体中文" },
            { "OptLangJa", "日本語" },
            { "OptEnableLabelHints", "解析并显示 D365 行内标签提示（@Model:Label / @SYS）" },
            { "OptEnableLabelHintsTooltip", "在代码差异行与元数据变更中直接显示标签对应的文本内容。（默认：开启）" },
            { "OptBpCheckTimeout", "xppbp.exe 检查超时时间（秒）：" },
            { "OptBpCheckTimeoutTooltip", "单个对象调用外部 xppbp.exe 的最大等待秒数（5–300，默认：45）。" },
            { "OptPackagesLocalDirOverride", "自定义 PackagesLocalDirectory 路径（可选）：" },
            { "OptPackagesLocalDirOverrideTooltip", "留空则自动通过 %SERVICEDRIVE%\\AosService\\PackagesLocalDirectory 定位。" },
            { "OptBrowseFolder", "浏览..." },
            { "OptGroupPrDefaults", "PR 评审视图默认偏好" },
            { "OptDefaultPrLayout", "默认差异布局：" },
            { "OptDefaultPrLayoutTooltip", "打开 PR 评审窗口时的初始布局（单栏统一或双栏并排）。" },
            { "OptDefaultPrContextLines", "默认上下文行数：" },
            { "OptDefaultPrContextLinesTooltip", "每个差异块前后默认保留的未变更代码行数。" },
            { "OptDefaultPrIgnoreWhitespace", "默认忽略空白与缩进变更" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "打开 PR 评审窗口时默认勾选「忽略空白」。" },
            { "OptEnableInlineWordDiff", "启用行内词级差异高亮" },
            { "OptEnableInlineWordDiffTooltip", "在修改的代码行内部精确高亮发生变动的词元。（默认：开启）" },
            { "OptGroupPrAutoCollapse", "自动折叠与评审行为" },
            { "OptAutoCollapseFileThreshold", "文件数超过以下阈值时自动折叠后续卡片：" },
            { "OptAutoCollapseFileThresholdTooltip", "评审文件总数超过该值时，超出部分默认折叠以保持流畅滚动（1–500，默认：15）。" },
            { "OptAutoCollapseLineThreshold", "单文件改动行数超过以下阈值时自动折叠：" },
            { "OptAutoCollapseLineThresholdTooltip", "单个文件新增与删除总行数超过该值时默认折叠（50–10000，默认：350）。" },
            { "OptCollapseWhenViewed", "勾选「已查看」时自动折叠文件卡片" },
            { "OptCollapseWhenViewedTooltip", "在 PR 评审中勾选文件的「已查看」后自动收起该卡片。（默认：开启）" },
            { "OptGroupParallelism", "并行度与缓存" },
            { "OptMaxDownloadParseConcurrency", "下载与 XML 解析最大并行数：" },
            { "OptMaxDownloadParseConcurrencyTooltip", "PR 评审模式下同时下载 TFVC 文件并解析 XML/X++ 的最大并发工作数（1–16，默认：4）。" },
            { "OptMaxBpConcurrency", "Best Practice (BP) 检查最大并行数：" },
            { "OptMaxBpConcurrencyTooltip", "在 PR 评审中按需运行 BP 检查时的最大并发数（1–8，默认：3）。" },
            { "OptTempCacheRetentionHours", "临时对比缓存保留时长（小时）：" },
            { "OptTempCacheRetentionHoursTooltip", "启动 Visual Studio 时自动清理超过此时长的遗留临时对比目录（1–720，默认：24）。" },
            { "OptShowProgressDialog", "多文件对比时显示原生 Visual Studio 进度与取消弹窗" },
            { "OptShowProgressDialogTooltip", "在批量下载和解析期间显示可取消的原生进度对话框。（默认：开启）" },
            { "OptUseExternalDiffTool", "已配置外部 TFVC 对比工具时优先使用外部工具" },
            { "OptUseExternalDiffToolTooltip", "取消勾选后，即使 TFVC 配置了外部工具，也将始终使用 Visual Studio 内置对比窗口。（默认：开启）" },
            { "OptGroupMaintenance", "缓存维护" },
            { "OptClearCaches", "清除 BP 与标签缓存" },
            { "OptClearCachesTooltip", "清空内存中的 Best Practice 检查结果与 D365 标签索引缓存，下次对比时重新加载。" },
            { "NotifyCachesCleared", "已清除 D365FO SmartDiff 的 Best Practice 与标签缓存。" },
            { "NotifyCachesClearedTitle", "D365FO SmartDiff" },
            { "OptRestoreDefaults", "恢复默认设置" },
            { "OptGroupTfvcDiffTool", "Team Foundation 版本控制 (TFVC)" },
            { "OptConfigureTfvcDiffTool", "配置 TFVC 外部对比工具..." },
            { "OptConfigureTfvcDiffToolTooltip", "为不同文件扩展名配置外部 Diff 工具。" },
            { "OptViewCommonDiffConfigs", "查看常见外部对比工具配置说明" },

            // Compare Versions
            { "CompareVerUnmodified", "未修改版本" },
            { "CompareVerPrevious", "上一版本" },
            { "CompareVerWorkspace", "工作区版本" },
            { "CompareVerLatest", "最新版本" }
        };

        private static readonly Dictionary<string, string> JaStrings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Core Diff & Metadata
            { "CollapsedGapFormat", "省略された未変更コード {0} 行を展開 (L{1}–L{2})" },
            { "SemanticExtensionPosition", "拡張要素の相対位置を変更" },
            { "SemanticSecurityPermission", "セキュリティ権限レベルを変更" },
            { "ChangeKindAdded", "追加" },
            { "ChangeKindRemoved", "削除" },
            { "ChangeKindModified", "変更" },
            { "BpBadgeAdded", "+ 新規 BP" },
            { "BpBadgeRemoved", "- 解消 BP" },
            { "MetadataBadgeFormat", "プロパティ {0}" },
            { "GroupAddedNodeFormat", "+ ノード追加 ({0} 項目)" },
            { "GroupRemovedNodeFormat", "- ノード削除 ({0} 項目)" },
            { "RawXmlLabel", "生 XML" },
            { "OpenSingleDiffSmart", "↗ 個別比較" },
            { "OpenSingleDiffRawXml", "↗ 生 XML 個別比較" },

            // Team Explorer Section UI
            { "BtnAllFiles", "すべてのファイル" },
            { "BtnAllFilesTooltip", "一覧のすべての変更ファイルを比較します" },
            { "BtnSelected", "選択項目" },
            { "BtnSelectedTooltip", "選択中のファイルのみを比較します" },
            { "BtnIncluded", "含まれる変更" },
            { "BtnIncludedTooltip", "含まれる変更ファイルのみを比較します" },
            { "BtnExcluded", "除外された変更" },
            { "BtnExcludedTooltip", "除外された変更ファイルのみを比較します" },
            { "BtnCloseAll", "すべて閉じる" },
            { "BtnCloseAllTooltip", "この拡張機能で開いたすべての比較ウィンドウを閉じます" },
            { "BtnCloseLastTooltip", "直前のバッチで開いた比較ウィンドウを閉じます" },
            { "BtnCancel", "キャンセル" },
            { "BtnCancelTooltip", "現在の比較処理をキャンセルします" },
            { "BtnNextFile", "次のファイル" },
            { "BtnNextNFilesFormat", "次の {0} ファイル" },
            { "BtnNextFilesTooltip", "次の比較対象バッチを開きます" },
            { "BtnCloseLastFile", "前のファイルを閉じる" },
            { "BtnCloseLastNFilesFormat", "前の {0} ファイルを閉じる" },
            { "LabelCompareBaseline", "比較対象" },
            { "ComboCompareBaselineTooltip", "比較元となる TFVC バージョンを選択します" },
            { "TogglePrReviewMode", "PR レビュー表示 (GitHub 風)" },
            { "TogglePrReviewModeTooltip", "オンにすると GitHub PR 風の画面で全ファイル・D365 プロパティ変更・折りたたみコード差分を一括表示し、ファイル単位で生 XML 比較へ切替できます" },
            { "StatusStandardDiff", "標準テキスト比較" },
            { "StatusSmartDiff", "D365 スマート解析" },
            { "StatusSmartDiffBp", "D365 スマート解析 + BP" },
            { "ProgressNoFilesYet", "まだ比較を実行していません。" },
            { "ProgressComparedFormat", "{0} / {1} ファイルを比較しました。" },
            { "ProgressCombinedFormat", "{0} / {1} ファイルを集約しました。" },
            { "ProgressSkippedFormat", " {0} 件スキップ。" },
            { "ProgressCancelledSuffix", " キャンセルされました。" },
            { "ProgressTooltip", "現在の比較セッションで処理されたファイル数です。\n拡張子フィルター設定により一部ファイルがスキップされる場合があります。" },

            // Context Menu Overrides
            { "CtxMenuSmartDiff", "D365 スマート比較 (X++ / メタデータ)" },
            { "CtxMenuRawXmlDiff", "ネイティブ XML 比較 (生 XML)" },

            // Progress Dialog & Notifications
            { "ProgressDialogCaption", "D365 F&O スマート比較" },
            { "ProgressInitialFormat", "解析と比較を実行中 (0/{0})..." },
            { "ProgressResumeFormat", "解析と比較を実行中 ({0}/{1})..." },
            { "ProgressStepFormat", "解析と比較を実行中 ({0}/{1}): {2}" },
            { "ProgressPhaseDownloadXml", "XML をダウンロードして解析中..." },
            { "ProgressPhaseBpAndXpp", "X++ / メタデータ解析と BP チェックを実行中..." },
            { "ProgressPhaseConcurrentPr", "並列解析と PR ビューを構築中..." },
            { "ProgressPhaseConcurrentPrBp", "X++ / メタデータ解析と BP チェックを実行中..." },
            { "NotifyTempCacheCleared", "一時比較ファイルはクリーンアップ済みです。もう一度比較を実行して更新してください。" },
            { "NotifyNoFilesSelected", "比較対象のファイルが選択されていません。" },
            { "NotifyAllFilesSkipped", "選択されたファイルは現在のフィルター設定によりすべてスキップされました。" },
            { "NotifyUnexpectedErrorFormat", "予期しないエラーが発生しました：\n{0}" },
            { "NotifyTfNotFound", "このコンピューター上で TF.exe が見つかりませんでした。" },
            { "NotifyTfNotFoundTitle", "TF 差分ツール設定を開けません" },

            // PR Review Window UI
            { "ReviewDefaultTitle", "D365 F&O コードレビュー" },
            { "ReviewTitlePendingChanges", "PR レビュー - 保留中の変更 ({0} 件)" },
            { "ReviewTitleChangeset", "PR レビュー - 変更セット C{0} ({1} 件)" },
            { "ReviewTitleShelveset", "PR レビュー - {0} ({1} 件)" },
            { "ReviewSummaryFormat", "全 {0} ファイル  ·  確認済み {1}/{0}  ·  プロパティ変更 {2} 件" },
            { "ViewModeUnified", "Unified" },
            { "ViewModeUnifiedTooltip", "1 列の統合差分表示" },
            { "ViewModeSplit", "Split 分割" },
            { "ViewModeSplitTooltip", "左右並列の分割差分表示" },
            { "ChkIgnoreWhitespace", "空白を無視" },
            { "ChkIgnoreWhitespaceTooltip", "インデントや余分な空白の変更を無視します" },
            { "LabelContextLines", "前後行:" },
            { "ComboContextLinesTooltip", "変更箇所の前後に表示する未変更行数（超過分は折りたたみ）" },
            { "Context3Default", "3 行 (既定)" },
            { "Context5", "5 行" },
            { "Context10", "10 行" },
            { "ContextAll", "すべて表示" },
            { "BtnRunBpCheck", "BP チェック実行" },
            { "BtnRunBpCheckTooltip", "この画面の全 D365 オブジェクトに対して非同期で BP チェックを実行します（実行中に再クリックでキャンセル）" },
            { "BtnCancelBpProgressFormat", "BP キャンセル ({0}/{1})" },
            { "BtnRerunBpCheck", "✓ BP チェック再実行" },
            { "BtnRetryBpCheck", "BP チェック再試行" },
            { "BtnNoD365Objects", "D365 対象なし" },
            { "BtnExpandAll", "すべて展開" },
            { "BtnCollapseAll", "すべて折りたたむ" },
            { "FilterPlaceholder", "ファイル名 / D365 オブジェクトで絞り込み..." },
            { "FilterTooltip", "ファイル名、D365 オブジェクト種別、またはパスで絞り込みます" },
            { "ChipFilterAll", "すべて" },
            { "ChipFilterCode", "コード変更のみ" },
            { "ChipFilterMetadata", "プロパティのみ" },
            { "ChipFilterBp", "BP 変更のみ" },
            { "ChipFilterUnviewed", "未確認のみ" },
            { "SidebarHeader", "変更ファイル一覧 (クリックで移動)" },
            { "TooltipToggleCard", "このファイルを展開 / 折りたたむ" },
            { "BadgeAutoCollapsed", "自動折りたたみ済み (左の矢印で展開)" },
            { "TooltipPerFileModeToggle", "このファイルの表示を「D365 スマート」と「生 XML」で動的に切り替えます" },
            { "ToggleD365Smart", "D365 スマート" },
            { "ToggleRawXml", "生 XML" },
            { "ChkViewed", "確認済み" },
            { "ChkViewedTooltip", "確認済みとしてマークします（チェックすると自動的に折りたたまれます）" },
            { "TooltipOpenSingleDiff", "このファイルのみを独立した Visual Studio 比較タブで開きます（現在の D365 スマート / 生 XML モードに従います）" },
            { "SectionHeaderBp", "ベスト プラクティス (BP) の変更" },
            { "SectionHeaderMetadata", "D365 メタデータ / プロパティ変更 (要素別グループ)" },
            { "BtnCopyNewCode", "変更後コードコピー" },
            { "BtnCopyNewCodeTooltip", "このハンクの変更後コード（削除行を除く）をコピーします" },
            { "BtnCopyDiff", "Diff コピー" },
            { "BtnCopyDiffTooltip", "このハンクの Unified Diff テキスト全体をコピーします" },
            { "MenuCopySelection", "選択したコードをコピー" },
            { "MenuSelectAllHunk", "このハンクをすべて選択" },
            { "MenuCopyLine", "この行をコピー" },
            { "MenuCopyLineWithPrefix", "この行をコピー (+/- 付き)" },
            { "MenuCopyLeftLine", "左側の行をコピー" },
            { "MenuCopyRightLine", "右側の行をコピー" },
            { "MenuCopyXPath", "XPath をコピー" },
            { "NoCodeChangesNotice", "この表示ではテキスト行の変更はありません（上のメタデータ変更を確認するか、「生 XML」切替または「個別比較」をご利用ください）。" },
            { "BinaryFileNoticeFormat", "バイナリ ファイル（{0}）— 文字化けを防ぐためテキスト差分を省略しました。右上の「個別比較」から Visual Studio または外部ツールで比較できます。" },
            { "BinaryFileNoticeSimple", "バイナリ ファイル — 文字化けを防ぐためテキスト差分を省略しました。右上の「個別比較」から Visual Studio または外部ツールで比較できます。" },

            // Options Pages
            { "OptGroupGeneral", "全般設定" },
            { "OptCompareNewFiles", "新規追加ファイルを比較する" },
            { "OptCompareNewFilesTooltip", "ソース管理に新規追加されたファイルを比較対象に含めます。" },
            { "OptCompareDeletedFiles", "削除されたファイルを比較する" },
            { "OptCompareDeletedFilesTooltip", "ソース管理から削除されたファイルを比較対象に含めます。" },
            { "OptExtensionsToIgnore", "無視するファイル拡張子 (例: exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "比較から除外する拡張子（カンマ区切り）。" },
            { "OptGroupCompareMode", "比較モード" },
            { "OptModeIndependent", "常にファイルを個別に比較する" },
            { "OptModeIndependentTooltip", "各ファイルを個別の比較ウィンドウで開きます。" },
            { "OptMaxFilesAtATime", "一度に比較する最大ファイル数" },
            { "OptMaxFilesAtATimeTooltip", "個別比較モードで 1 バッチあたりに同時に開く比較ウィンドウ数です。" },
            { "OptModeCombined", "常に GitHub 風 PR レビュー表示で一括比較する" },
            { "OptModeCombinedTooltip", "すべての変更ファイルを 1 つの PR レビュータブにまとめて表示します。" },
            { "OptSameCombinedHeaders", "レガシー結合テキスト比較時に左右で同一ヘッダーを使用" },
            { "OptSameCombinedHeadersTooltip", "結合テキスト比較へフォールバックした場合のみ、左右のヘッダーを同一にします。" },
            { "OptModeAllowUser", "Team Explorer の UI で切り替えできるようにする" },
            { "OptModeAllowUserTooltip", "Team Explorer に「PR レビュー表示」トグルスイッチを表示します。" },
            { "OptGroupD365Smart", "D365 F&O スマート比較" },
            { "OptEnableD365SmartDiff", "D365 F&O スマート XML 解析を有効にする (X++ / メタデータ比較)" },
            { "OptEnableD365SmartDiffTooltip", "D365 AOT XML（AxClass、AxTable、AxForm 等）を X++ コードとフラット化されたメタデータに解析します。非 D365 XML はそのまま通過します。（既定: オン）" },
            { "OptOnlyChangedMetadata", "変更されたメタデータ プロパティのみ表示する" },
            { "OptOnlyChangedMetadataTooltip", "左右で追加・削除・変更されたプロパティのみを表示し、XML 順序ノイズを除外します。（既定: オン）" },
            { "OptEnableBpCheck", "ベスト プラクティス (BP) チェックを自動実行する（大量ファイル時は低速）" },
            { "OptEnableBpCheckTooltip", "非同期キャッシュ付き BP チェック（BPCheck.xml / xppbp.exe + 静的ルール）を自動実行します。既定はオフで、PR 画面からオンデマンド実行も可能です。（既定: オフ）" },
            { "OptTabGeneral", "全般" },
            { "OptTabSmartDiff", "D365 スマート解析" },
            { "OptTabPrReview", "PR レビュー" },
            { "OptTabPerformance", "パフォーマンス" },
            { "OptDefaultCompareMode", "切り替え有効時の既定モード:" },
            { "OptDefaultCompareModeTooltip", "Team Explorer の「PR レビュー表示」トグルスイッチの初期状態です。" },
            { "OptDefaultModeIndividual", "ファイルを個別に比較" },
            { "OptDefaultModeCombined", "GitHub 風 PR レビュー表示" },
            { "OptInterceptContextMenu", "Team Explorer の右クリック比較メニューを D365 スマート比較に自動ルーティング" },
            { "OptInterceptContextMenuTooltip", "D365 AOT XML ファイルに対する右クリック比較コマンドを自動的にスマート解析経由で実行します。（既定: オン）" },
            { "OptUiLanguage", "UI およびラベル解決の言語:" },
            { "OptUiLanguageTooltip", "Visual Studio の表示言語に自動追従するか、英語・中国語・日本語に固定します。" },
            { "OptLangAuto", "自動 (Visual Studio に合わせる)" },
            { "OptLangEn", "English" },
            { "OptLangZh", "简体中文" },
            { "OptLangJa", "日本語" },
            { "OptEnableLabelHints", "D365 ラベルのインライン ヒントを解決・表示する (@Model:Label / @SYS)" },
            { "OptEnableLabelHintsTooltip", "コード差分行やメタデータ変更にラベル文字列をインライン表示します。（既定: オン）" },
            { "OptBpCheckTimeout", "xppbp.exe タイムアウト (秒):" },
            { "OptBpCheckTimeoutTooltip", "外部 xppbp.exe 実行の 1 オブジェクトあたり最大待機秒数 (5–300、既定: 45)。" },
            { "OptPackagesLocalDirOverride", "カスタム PackagesLocalDirectory パス (任意):" },
            { "OptPackagesLocalDirOverrideTooltip", "空欄の場合は %SERVICEDRIVE%\\AosService\\PackagesLocalDirectory から自動検出します。" },
            { "OptBrowseFolder", "参照..." },
            { "OptGroupPrDefaults", "PR レビュー表示の既定設定" },
            { "OptDefaultPrLayout", "既定の差分レイアウト:" },
            { "OptDefaultPrLayoutTooltip", "PR レビュー画面を開いたときの初期レイアウト（統合 / 左右分割）。" },
            { "OptDefaultPrContextLines", "既定の前後コンテキスト行数:" },
            { "OptDefaultPrContextLinesTooltip", "各差分ハンクの前後に表示する未変更行数の既定値です。" },
            { "OptDefaultPrIgnoreWhitespace", "既定で空白・インデントの変更を無視する" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "PR レビュー画面を開いたときに「空白を無視」を初期オンにします。" },
            { "OptEnableInlineWordDiff", "行内の単語/トークン単位の差分ハイライトを有効にする" },
            { "OptEnableInlineWordDiffTooltip", "変更された行の中で実際に変化したトークンをハイライト表示します。（既定: オン）" },
            { "OptGroupPrAutoCollapse", "自動折りたたみとレビュー動作" },
            { "OptAutoCollapseFileThreshold", "このファイル数を超えると後続カードを自動折りたたみ:" },
            { "OptAutoCollapseFileThresholdTooltip", "レビュー対象がこの数を超える場合、スクロールを軽快に保つため超過分を折りたたみ状態で開きます (1–500、既定: 15)。" },
            { "OptAutoCollapseLineThreshold", "変更行数がこの値を超えるファイルを自動折りたたみ:" },
            { "OptAutoCollapseLineThresholdTooltip", "追加＋削除行数がこの値を超えるファイルを折りたたみ状態で開きます (50–10000、既定: 350)。" },
            { "OptCollapseWhenViewed", "「確認済み」にチェックしたらカードを自動で折りたたむ" },
            { "OptCollapseWhenViewedTooltip", "PR レビューでファイルの「確認済み」をオンにすると自動的にカードを閉じます。（既定: オン）" },
            { "OptGroupParallelism", "並列処理とキャッシュ" },
            { "OptMaxDownloadParseConcurrency", "ダウンロード・XML 解析の最大並列数:" },
            { "OptMaxDownloadParseConcurrencyTooltip", "PR レビューモードで TFVC ダウンロードおよび XML/X++ 前処理を同時実行する最大ワーカー数 (1–16、既定: 4)。" },
            { "OptMaxBpConcurrency", "ベスト プラクティス (BP) チェックの最大並列数:" },
            { "OptMaxBpConcurrencyTooltip", "PR レビュー画面でオンデマンド BP チェックを同時実行する最大ワーカー数 (1–8、既定: 3)。" },
            { "OptTempCacheRetentionHours", "一時比較キャッシュの保持期間 (時間):" },
            { "OptTempCacheRetentionHoursTooltip", "起動時にこの時間を過ぎた一時比較フォルダーを自動削除します (1–720、既定: 24)。" },
            { "OptShowProgressDialog", "複数ファイル比較時に Visual Studio の進行状況・キャンセル ダイアログを表示" },
            { "OptShowProgressDialogTooltip", "ダウンロードおよび解析処理中にキャンセル可能な進行状況ダイアログを表示します。（既定: オン）" },
            { "OptUseExternalDiffTool", "TFVC に外部比較ツールが構成されている場合は使用する" },
            { "OptUseExternalDiffToolTooltip", "オフにすると TFVC に外部ツールが登録されていても Visual Studio 標準の比較ビューアを使用します。（既定: オン）" },
            { "OptGroupMaintenance", "キャッシュ管理" },
            { "OptClearCaches", "BP・ラベル キャッシュをクリア" },
            { "OptClearCachesTooltip", "メモリ内の BP 結果キャッシュおよび D365 ラベル インデックスをクリアします。" },
            { "NotifyCachesCleared", "D365FO SmartDiff の Best Practice およびラベル キャッシュをクリアしました。" },
            { "NotifyCachesClearedTitle", "D365FO SmartDiff" },
            { "OptRestoreDefaults", "既定の設定に戻す" },
            { "OptGroupTfvcDiffTool", "Team Foundation バージョン管理 (TFVC)" },
            { "OptConfigureTfvcDiffTool", "TFVC 外部比較ツールの構成..." },
            { "OptConfigureTfvcDiffToolTooltip", "TFVC でファイル拡張子ごとの外部比較ツールを構成します。" },
            { "OptViewCommonDiffConfigs", "代表的な比較ツールの設定例を表示" },

            // Compare Versions
            { "CompareVerUnmodified", "未変更バージョン" },
            { "CompareVerPrevious", "前のバージョン" },
            { "CompareVerWorkspace", "ワークスペース バージョン" },
            { "CompareVerLatest", "最新バージョン" }
        };
    }
}
