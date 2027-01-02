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
            { "OpenSingleDiffSmart", "Open Diff" },
            { "OpenSingleDiffRawXml", "Open Raw XML Diff" },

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
            { "OptGroupGeneral", "General & Language" },
            { "OptCompareNewFiles", "Compare new files" },
            { "OptCompareNewFilesTooltip", "Include newly added files when comparing." },
            { "OptCompareDeletedFiles", "Compare deleted files" },
            { "OptCompareDeletedFilesTooltip", "Include deleted files when comparing." },
            { "OptExtensionsToIgnore", "File Extensions To Ignore (e.g. exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "Comma-separated list of file extensions to skip." },
            { "OptGroupCompareMode", "Compare Mode & Scope" },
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
            { "OptGroupD365Smart", "X++ Parsing, Metadata & Labels" },
            { "OptGroupD365BpEnv", "Best Practice (BP) & Environment Paths" },
            { "OptEnableD365SmartDiff", "Enable D365 F&O smart XML parsing (X++ & metadata diff)" },
            { "OptEnableD365SmartDiffTooltip", "Parse D365 F&O AOT XML objects (AxClass, AxTable, AxForm, etc.) into clean X++ and flattened metadata views. Non-D365 XML files pass through untouched. (Default: On)" },
            { "OptOnlyChangedMetadata", "Only show changed metadata properties" },
            { "OptOnlyChangedMetadataTooltip", "Show only added, removed, or modified metadata properties, filtering out XML ordering noise. (Default: On)" },
            { "OptEnableBpCheck", "Enable Best Practice (BP) check automatically (slower on large diffs)" },
            { "OptEnableBpCheckTooltip", "Automatically run async cached BP checks (BPCheck.xml / xppbp.exe + static rules). Disabled by default; you can also run BP on demand inside the PR Review window. (Default: Off)" },
            { "OptTabGeneral", "General" },
            { "OptTabSmartDiff", "X++ & Metadata" },
            { "OptTabPrReview", "PR Review" },
            { "OptTabPerformance", "Performance" },
            { "OptDefaultCompareMode", "Default mode when switching is enabled:" },
            { "OptDefaultCompareModeTooltip", "Initial state of the Team Explorer PR Review toggle switch." },
            { "OptDefaultModeIndividual", "Individual files" },
            { "OptDefaultModeCombined", "GitHub-style PR Review view" },
            { "OptInterceptContextMenu", "Auto-switch VS Diff windows for D365 XML to Smart Diff" },
            { "OptInterceptContextMenuTooltip", "Automatically convert Visual Studio Diff windows for D365 AOT XML files (from right-click Compare, double-click, History, Source Control Explorer, or Git) to D365 Smart Diff with a top Raw XML toggle bar. (Default: On)" },
            { "DiffBarSmartBadge", "D365 Smart Diff" },
            { "DiffBarRawXmlBadge", "Raw XML" },
            { "DiffBarSwitchToRawXml", "Switch to Raw XML" },
            { "DiffBarSwitchToSmartDiff", "Switch to D365 Smart Diff" },
            { "DiffBarSwitching", "Switching..." },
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
            { "OptGroupPrDefaults", "Diff Display & Navigation" },
            { "OptDefaultPrLayout", "Default diff layout:" },
            { "OptDefaultPrLayoutTooltip", "Initial layout when opening the PR Review window." },
            { "OptDefaultPrContextLines", "Default context lines:" },
            { "OptDefaultPrContextLinesTooltip", "Default number of unchanged lines shown around each diff hunk." },
            { "OptDefaultPrIgnoreWhitespace", "Ignore whitespace changes by default" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "Ignore indentation and extra whitespace changes when opening PR Review." },
            { "OptEnableInlineWordDiff", "Highlight intra-line word/token changes" },
            { "OptEnableInlineWordDiffTooltip", "Highlight exact changed tokens inside modified code lines. (Default: On)" },
            { "OptGroupPrAutoCollapse", "Auto-Collapse & Viewed Behavior" },
            { "OptAutoCollapseFileThreshold", "Auto-collapse cards when file count exceeds:" },
            { "OptAutoCollapseFileThresholdTooltip", "When a review session has more than this many files, extra cards start collapsed to keep scrolling fast (1–500, default: 15)." },
            { "OptAutoCollapseLineThreshold", "Auto-collapse a file when changed lines exceed:" },
            { "OptAutoCollapseLineThresholdTooltip", "Files whose added + removed lines exceed this threshold start collapsed (50–10000, default: 350)." },
            { "OptCollapseWhenViewed", "Automatically collapse file card when marked as Viewed" },
            { "OptCollapseWhenViewedTooltip", "Collapse a file card as soon as you check its Viewed checkbox. (Default: On)" },
            { "OptGroupParallelism", "Concurrency & Progress" },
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
            { "NotifyCachesCleared", "Dynamics 365 FnO Smart Diff Best Practice and Label caches have been cleared." },
            { "NotifyCachesClearedTitle", "Dynamics 365 FnO Smart Diff" },
            { "OptRestoreDefaults", "Restore Default Settings" },
            { "OptGroupTfvcDiffTool", "Team Foundation Version Control (TFVC)" },
            { "OptConfigureTfvcDiffTool", "Configure TFVC Diff Tool..." },
            { "OptConfigureTfvcDiffToolTooltip", "Configure external diff tools for specific file extensions in TFVC." },
            { "OptViewCommonDiffConfigs", "View common diff tool configurations" },
            { "OptGroupAboutFeedback", "About & Feedback" },
            { "OptBtnGitHubRepo", "GitHub Repository" },
            { "OptBtnGitHubRepoTooltip", "Open the Dynamics 365 FnO Smart Diff GitHub repository (documentation, source code, and releases)." },
            { "OptBtnReportIssue", "Report an Issue" },
            { "OptBtnReportIssueTooltip", "Report a bug, X++/XML parsing discrepancy, or feature request on GitHub Issues." },

            // Compare Versions
            { "CompareVerUnmodified", "Unmodified Version" },
            { "CompareVerPrevious", "Previous Version" },
            { "CompareVerWorkspace", "Workspace Version" },
            { "CompareVerLatest", "Latest Version" },

            // BP Workspace, Structured Label Diff & Missing Translations
            { "BpBadgeWorkspace", "Current BP (xppbp)" },
            { "LabelBadgeFormat", "Labels {0}" },
            { "SectionHeaderLabels", "D365 Label Entries (Key-Aligned)" },
            { "MissingTranslationBannerHeader", "Missing Cross-Language Label Translations" },
            { "MissingTranslationBadge", "Missing in" },
            { "MissingTranslationItemFormat", "{0} ({1}) is missing in: {2}" },
            { "ToggleStructuredLabel", "Labels" },
            { "ToggleRawText", "Raw Text" },
            { "LabelColId", "Label ID" },
            { "LabelColOld", "Old Value" },
            { "LabelColNew", "New Value" },
            { "LabelColChange", "Change" },

            // PR Review Enhancements (Refresh, Export, Open Local, Grouping, Search, Unviewed Nav, Hide Unchanged)
            { "BtnRefreshSession", "Refresh" },
            { "BtnRefreshSessionTooltip", "Re-fetch and re-parse the current comparison in place while preserving Viewed checkmarks" },
            { "BtnCopyMarkdown", "Copy MD" },
            { "BtnCopyMarkdownTooltip", "Copy a Markdown Code Review summary (files, metadata changes, label changes, BP diagnostics) to the clipboard" },
            { "BtnCopiedMarkdown", "✓ Copied MD" },
            { "BtnPrevUnviewed", "◀ Unviewed" },
            { "BtnPrevUnviewedTooltip", "Jump to the previous unviewed file (Shortcut: P)" },
            { "BtnNextUnviewed", "Unviewed ▶" },
            { "BtnNextUnviewedTooltip", "Jump to the next unviewed file (Shortcut: N)" },
            { "ChkHideUnchanged", "Hide Unchanged" },
            { "ChkHideUnchangedTooltip", "Hide files with no effective code, metadata, label, or BP changes (for example whitespace-only or XML-order-only files). Remembered automatically." },
            { "ChkSearchInContent", "In Code/Props" },
            { "ChkSearchInContentTooltip", "Also search inside changed code lines, metadata property values, XPaths, and label entries" },
            { "ToggleSidebarFlat", "Flat" },
            { "ToggleSidebarGrouped", "Group" },
            { "TooltipSidebarGrouping", "Toggle sidebar between a flat list and grouping by D365 object type (remembered automatically)" },
            { "BtnOpenLocalFile", "Edit" },
            { "BtnOpenLocalFileTooltip", "Open the local workspace file directly in the Visual Studio editor" },
            { "ShortcutsHintTooltip", "Keyboard shortcuts: J/K next/prev file · N/P next/prev unviewed · V mark Viewed · Ctrl+F search" },
            { "ExportMdOverviewFormat", "**Summary:** {0} files · `+{1} -{2}` lines · {3} metadata changes · {4} label changes · BP `+{5} / -{6}` (workspace xppbp: {7})" },
            { "ExportMdSectionFiles", "Changed Files" },
            { "ExportMdSectionMetadata", "D365 Metadata / Property Changes" },
            { "ExportMdSectionLabels", "D365 Label Changes" },
            { "ExportMdSectionBp", "Best Practice (BP) Diagnostics" },

            // New Options Settings
            { "OptEnableStructuredLabelDiff", "Parse D365 .label.txt files into a key-aligned structured table" },
            { "OptEnableStructuredLabelDiffTooltip", "Align .label.txt entries by Label ID to display Added/Modified/Removed labels cleanly without line-order noise. (Default: On)" },
            { "OptEnableMissingLabelTranslation", "Warn on missing cross-language label translations" },
            { "OptEnableMissingLabelTranslationTooltip", "Check sibling culture .label.txt files (e.g. en-US vs zh-Hans / ja) for missing translations of added or modified label IDs. (Default: Off)" },
            { "OptSeparateWorkspaceBp", "Separate local xppbp.exe diagnostics from StaticBP delta" },
            { "OptSeparateWorkspaceBpTooltip", "Show symmetric StaticBP changes as + New / - Fixed while displaying local xppbp.exe results separately as Current BP so pre-existing compiler warnings are not mislabeled as newly added. (Default: On)" },
            { "OptAutoExpandOnScroll", "Auto-expand auto-collapsed cards when scrolling down to them" },
            { "OptAutoExpandOnScrollTooltip", "Automatically expand cards that were auto-collapsed due to large-session thresholds as you scroll down to them. Never re-expands Viewed or manually collapsed cards. (Default: On)" },
            { "OptDefaultPrGroupSidebar", "Group PR sidebar files by D365 object type by default" },
            { "OptDefaultPrGroupSidebarTooltip", "Start the PR Review sidebar grouped by object type (AxClass, AxTable, AxForm, AxLabel, etc.). (Default: Off)" },
            { "OptDefaultPrHideUnchanged", "Hide files with no effective changes by default" },
            { "OptDefaultPrHideUnchangedTooltip", "Hide files with +0/-0 lines and no metadata, label, or BP changes when opening PR Review. (Default: Off)" },
            { "OptEnablePrFullTextSearch", "Search inside changed code and metadata values by default" },
            { "OptEnablePrFullTextSearchTooltip", "Allow the PR Review filter box to match changed code lines, metadata property values, and label entries in addition to file names. (Default: On)" },
            { "OptEnablePrKeyboardShortcuts", "Enable PR Review keyboard shortcuts (J/K, N/P, V, Ctrl+F)" },
            { "OptEnablePrKeyboardShortcutsTooltip", "Enable single-key review navigation shortcuts inside the PR Review window when not typing in a text box. (Default: On)" },

            // AI Code Review & Toolbar Polish
            { "AiReviewDisabled", "AI Code Review is disabled. Enable and configure an AI provider in Settings first." },
            { "AiReviewNotConfigured", "AI Code Review provider is not fully configured. Check Endpoint, Model/Deployment, and API Key in Settings." },
            { "AiReviewInvalidEndpoint", "Invalid AI provider endpoint URL. Must start with https:// or http://." },
            { "AiReviewTimeoutFormat", "AI Code Review timed out after {0}s." },
            { "BtnAiReview", "AI Review" },
            { "BtnAiReviewTooltip", "Run one-click AI Code Review across all files in this PR using your configured provider" },
            { "BtnAiReviewRunning", "Cancel AI..." },
            { "BtnAiReviewFile", "AI" },
            { "BtnAiReviewFileTooltip", "Run AI Code Review on this file only" },
            { "AiReviewPanelHeader", "AI Code Review" },
            { "AiReviewFilePanelHeader", "AI File Review" },
            { "AiReviewCopyBtn", "Copy AI" },
            { "AiReviewCopiedBtn", "Copied" },
            { "AiReviewDismissTooltip", "Dismiss AI review results" },
            { "AiReviewTruncatedNotice", "Note: Diff content exceeded Max Diff Chars and was truncated before sending to the AI provider." },
            { "AiReviewNoFindings", "No issues flagged by AI review." },
            { "AiReviewFindingSuggestionPrefix", "Suggestion: " },
            { "AiSeverityCritical", "CRITICAL" },
            { "AiSeverityWarning", "WARNING" },
            { "AiSeveritySuggestion", "SUGGESTION" },
            { "AiSeverityInfo", "INFO" },
            { "BtnAutoExpandScroll", "Auto-Expand" },
            { "BtnAutoExpandScrollTooltip", "Auto-expand auto-collapsed cards when scrolling down to them (remembered automatically)" },
            { "TooltipClearFilter", "Clear filter" },

            // AI Options Tab
            { "OptTabAiReview", "AI Review" },
            { "OptGroupAiProvider", "AI Provider (Opt-In · Zero Network When Disabled)" },
            { "OptEnableAiReview", "Enable one-click AI Code Review in PR Review window" },
            { "OptEnableAiReviewTooltip", "Opt-in feature (Default: Off). When disabled, the extension never makes any AI network requests and hides AI buttons." },
            { "OptAiProvider", "AI Provider:" },
            { "OptAiProviderTooltip", "Select the AI backend: OpenAI Compatible, Azure OpenAI, Anthropic Claude, or local Ollama." },
            { "OptAiProviderNone", "None (Disabled)" },
            { "OptAiProviderOpenAi", "OpenAI Compatible" },
            { "OptAiProviderAzure", "Azure OpenAI" },
            { "OptAiProviderAnthropic", "Anthropic Claude" },
            { "OptAiProviderOllama", "Ollama (Local)" },
            { "OptAiEndpointUrl", "Endpoint URL:" },
            { "OptAiEndpointUrlTooltip", "Base endpoint URL (e.g. https://api.openai.com/v1, https://<res>.openai.azure.com, https://api.anthropic.com, or http://localhost:11434)." },
            { "OptAiModelName", "Model Name:" },
            { "OptAiModelNameTooltip", "Model identifier (e.g. gpt-4o, claude-sonnet-4-20250514, qwen2.5-coder:14b)." },
            { "OptAiAzureDeployment", "Azure Deployment Name:" },
            { "OptAiAzureDeploymentTooltip", "Azure OpenAI deployment name (used only when Provider is Azure OpenAI)." },
            { "OptAiAzureApiVersion", "Azure API Version:" },
            { "OptAiAzureApiVersionTooltip", "Azure OpenAI api-version query parameter (default: 2024-10-21)." },
            { "OptGroupAiCredentials", "API Key (Environment Variable or Windows DPAPI Encrypted Store)" },
            { "OptAiApiKeyEnvVar", "API Key Environment Variable (Recommended):" },
            { "OptAiApiKeyEnvVarTooltip", "Name of an environment variable holding your API key (e.g. OPENAI_API_KEY). Checked first so secrets never touch disk." },
            { "OptAiDpapiKey", "Or Store Encrypted Key Locally (DPAPI):" },
            { "OptAiDpapiKeyTooltip", "Encrypted with Windows DPAPI (CurrentUser scope) under %LOCALAPPDATA%\\D365FO.SmartDiff. Never written to plaintext settings." },
            { "OptAiSaveKey", "Save Key" },
            { "OptAiClearKey", "Clear Key" },
            { "OptAiKeyStatusSaved", "Local DPAPI key saved" },
            { "OptAiKeyStatusNotSet", "No local DPAPI key stored" },
            { "OptGroupAiPrompt", "Review Behavior & Prompt" },
            { "OptAiCustomPrompt", "Additional Custom Review Instructions (Optional):" },
            { "OptAiCustomPromptTooltip", "Optional team-specific D365 F&O conventions appended to the system prompt." },
            { "OptAiTimeoutSeconds", "Request Timeout (seconds):" },
            { "OptAiTimeoutSecondsTooltip", "HTTP timeout for AI review requests (15–300 seconds, default: 90)." },
            { "OptAiMaxDiffChars", "Max Diff Characters Sent:" },
            { "OptAiMaxDiffCharsTooltip", "Maximum characters of diff context included in an AI review prompt (4000–200000, default: 48000)." }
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
            { "OpenSingleDiffSmart", "单独对比" },
            { "OpenSingleDiffRawXml", "原生 XML 单独对比" },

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
            { "OptGroupGeneral", "常规与语言" },
            { "OptCompareNewFiles", "对比新增文件" },
            { "OptCompareNewFilesTooltip", "在多文件对比中包含新添加到源码管理的文件。" },
            { "OptCompareDeletedFiles", "对比已删除文件" },
            { "OptCompareDeletedFilesTooltip", "在多文件对比中包含已从源码管理删除的文件。" },
            { "OptExtensionsToIgnore", "忽略的文件扩展名 (例如: exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "对比时跳过的文件扩展名（逗号分隔）。" },
            { "OptGroupCompareMode", "对比模式与范围" },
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
            { "OptGroupD365Smart", "X++ 解析、元数据与标签" },
            { "OptGroupD365BpEnv", "Best Practice (BP) 与环境路径" },
            { "OptEnableD365SmartDiff", "启用 D365 F&O 智能 XML 解析（X++ 源码与元数据对比）" },
            { "OptEnableD365SmartDiffTooltip", "自动解析 D365 AOT XML（AxClass、AxTable、AxForm 等）为纯净 X++ 与扁平化元数据视图；非 D365 XML 原样透传。（默认：开启）" },
            { "OptOnlyChangedMetadata", "仅显示发生变动的元数据属性" },
            { "OptOnlyChangedMetadataTooltip", "仅展示左右两侧新增、删除或修改的元数据属性，过滤未变动内容与 XML 节点顺序噪音。（默认：开启）" },
            { "OptEnableBpCheck", "自动启用 Best Practice (BP) 检查（大量文件对比时较慢）" },
            { "OptEnableBpCheckTooltip", "对比时自动异步执行 BP 检查（BPCheck.xml / xppbp.exe + 静态规则）。默认关闭；也可在 PR 评审视图中按需一键触发。（默认：关闭）" },
            { "OptTabGeneral", "常规" },
            { "OptTabSmartDiff", "X++ 与元数据" },
            { "OptTabPrReview", "PR 评审" },
            { "OptTabPerformance", "性能与缓存" },
            { "OptDefaultCompareMode", "允许切换时的默认模式：" },
            { "OptDefaultCompareModeTooltip", "Team Explorer 面板中「PR 汇总视图」开关的默认状态。" },
            { "OptDefaultModeIndividual", "逐个文件独立对比" },
            { "OptDefaultModeCombined", "GitHub 风格 PR 汇总视图" },
            { "OptInterceptContextMenu", "自动将 D365 XML 的 VS 对比窗口切换为智能对比" },
            { "OptInterceptContextMenuTooltip", "自动将从右键比较、双击、历史记录、源码管理资源管理器或 Git 打开的 D365 AOT XML 对比窗口切换为 D365 智能对比，并在顶部显示「原生 XML」一键切换栏。（默认：开启）" },
            { "DiffBarSmartBadge", "D365 智能对比" },
            { "DiffBarRawXmlBadge", "原生 XML" },
            { "DiffBarSwitchToRawXml", "切换为原生 XML" },
            { "DiffBarSwitchToSmartDiff", "切换为 D365 智能对比" },
            { "DiffBarSwitching", "正在切换..." },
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
            { "OptGroupPrDefaults", "差异展示与导航" },
            { "OptDefaultPrLayout", "默认差异布局：" },
            { "OptDefaultPrLayoutTooltip", "打开 PR 评审窗口时的初始布局（单栏统一或双栏并排）。" },
            { "OptDefaultPrContextLines", "默认上下文行数：" },
            { "OptDefaultPrContextLinesTooltip", "每个差异块前后默认保留的未变更代码行数。" },
            { "OptDefaultPrIgnoreWhitespace", "默认忽略空白与缩进变更" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "打开 PR 评审窗口时默认勾选「忽略空白」。" },
            { "OptEnableInlineWordDiff", "启用行内词级差异高亮" },
            { "OptEnableInlineWordDiffTooltip", "在修改的代码行内部精确高亮发生变动的词元。（默认：开启）" },
            { "OptGroupPrAutoCollapse", "自动折叠与已查看行为" },
            { "OptAutoCollapseFileThreshold", "文件数超过以下阈值时自动折叠后续卡片：" },
            { "OptAutoCollapseFileThresholdTooltip", "评审文件总数超过该值时，超出部分默认折叠以保持流畅滚动（1–500，默认：15）。" },
            { "OptAutoCollapseLineThreshold", "单文件改动行数超过以下阈值时自动折叠：" },
            { "OptAutoCollapseLineThresholdTooltip", "单个文件新增与删除总行数超过该值时默认折叠（50–10000，默认：350）。" },
            { "OptCollapseWhenViewed", "勾选「已查看」时自动折叠文件卡片" },
            { "OptCollapseWhenViewedTooltip", "在 PR 评审中勾选文件的「已查看」后自动收起该卡片。（默认：开启）" },
            { "OptGroupParallelism", "并行度与进度提示" },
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
            { "OptGroupMaintenance", "缓存清理与维护" },
            { "OptClearCaches", "清除 BP 与标签缓存" },
            { "OptClearCachesTooltip", "清空内存中的 Best Practice 检查结果与 D365 标签索引缓存，下次对比时重新加载。" },
            { "NotifyCachesCleared", "已清除 Dynamics 365 FnO Smart Diff 的 Best Practice 与标签缓存。" },
            { "NotifyCachesClearedTitle", "Dynamics 365 FnO Smart Diff" },
            { "OptRestoreDefaults", "恢复默认设置" },
            { "OptGroupTfvcDiffTool", "Team Foundation 版本控制 (TFVC)" },
            { "OptConfigureTfvcDiffTool", "配置 TFVC 外部对比工具..." },
            { "OptConfigureTfvcDiffToolTooltip", "为不同文件扩展名配置外部 Diff 工具。" },
            { "OptViewCommonDiffConfigs", "查看常见外部对比工具配置说明" },
            { "OptGroupAboutFeedback", "关于与反馈" },
            { "OptBtnGitHubRepo", "GitHub 仓库" },
            { "OptBtnGitHubRepoTooltip", "打开 Dynamics 365 FnO Smart Diff 的 GitHub 项目主页（文档、源码与版本发布）。" },
            { "OptBtnReportIssue", "提交 Issue" },
            { "OptBtnReportIssueTooltip", "前往 GitHub Issues 反馈 Bug、X++/XML 解析差异或提交新功能建议。" },

            // Compare Versions
            { "CompareVerUnmodified", "未修改版本" },
            { "CompareVerPrevious", "上一版本" },
            { "CompareVerWorkspace", "工作区版本" },
            { "CompareVerLatest", "最新版本" },

            // BP Workspace, Structured Label Diff & Missing Translations
            { "BpBadgeWorkspace", "当前 BP (xppbp)" },
            { "LabelBadgeFormat", "标签 {0}" },
            { "SectionHeaderLabels", "D365 标签条目变更 (按 Label ID 对齐)" },
            { "MissingTranslationBannerHeader", "跨语言标签缺失翻译提醒" },
            { "MissingTranslationBadge", "缺少翻译" },
            { "MissingTranslationItemFormat", "{0} ({1}) 在以下语言中缺少翻译：{2}" },
            { "ToggleStructuredLabel", "标签表格" },
            { "ToggleRawText", "原始文本" },
            { "LabelColId", "标签 ID" },
            { "LabelColOld", "旧值" },
            { "LabelColNew", "新值" },
            { "LabelColChange", "变更" },

            // PR Review Enhancements (Refresh, Export, Open Local, Grouping, Search, Unviewed Nav, Hide Unchanged)
            { "BtnRefreshSession", "刷新" },
            { "BtnRefreshSessionTooltip", "原地重新拉取并解析当前对比内容，同时保留已勾选的「已查看」状态" },
            { "BtnCopyMarkdown", "复制 MD" },
            { "BtnCopyMarkdownTooltip", "一键复制 Markdown 格式的 Code Review 摘要（文件列表、元数据变更、标签变更与 BP 诊断）到剪贴板" },
            { "BtnCopiedMarkdown", "✓ 已复制 MD" },
            { "BtnPrevUnviewed", "◀ 上个未看" },
            { "BtnPrevUnviewedTooltip", "跳转到上一个未审阅文件（快捷键：P）" },
            { "BtnNextUnviewed", "下个未看 ▶" },
            { "BtnNextUnviewedTooltip", "跳转到下一个未审阅文件（快捷键：N）" },
            { "ChkHideUnchanged", "隐藏无变更" },
            { "ChkHideUnchangedTooltip", "隐藏没有实质代码、元数据、标签或 BP 变更的文件（例如仅空白或 XML 顺序重排的文件），切换后自动记忆" },
            { "ChkSearchInContent", "搜代码/属性" },
            { "ChkSearchInContentTooltip", "同时在变更代码行、元数据属性值、XPath 与标签内容中全文检索" },
            { "ToggleSidebarFlat", "平铺" },
            { "ToggleSidebarGrouped", "分组" },
            { "TooltipSidebarGrouping", "在平铺文件列表与按 D365 对象类型分组之间切换（切换后自动记忆）" },
            { "BtnOpenLocalFile", "编辑" },
            { "BtnOpenLocalFileTooltip", "直接在 Visual Studio 编辑器中打开本地工作区源文件" },
            { "ShortcutsHintTooltip", "快捷键：J/K 切换文件 · N/P 跳转未审阅 · V 标记已审阅 · Ctrl+F 搜索" },
            { "ExportMdOverviewFormat", "**摘要：** 共 {0} 个文件 · 代码 `+{1} -{2}` 行 · 元数据变更 {3} 处 · 标签变更 {4} 处 · BP `+{5} / -{6}`（本地 xppbp：{7}）" },
            { "ExportMdSectionFiles", "变更文件列表" },
            { "ExportMdSectionMetadata", "D365 元数据 / 属性变更" },
            { "ExportMdSectionLabels", "D365 标签变更" },
            { "ExportMdSectionBp", "Best Practice (BP) 诊断" },

            // New Options Settings
            { "OptEnableStructuredLabelDiff", "将 D365 .label.txt 标签文件解析为按 ID 对齐的结构化表格" },
            { "OptEnableStructuredLabelDiffTooltip", "按 Label ID 键值对齐展示新增、修改与删除的标签及注释，过滤行序重排噪音。（默认：开启）" },
            { "OptEnableMissingLabelTranslation", "启用跨语言标签缺失翻译提醒" },
            { "OptEnableMissingLabelTranslationTooltip", "检测新增或修改的标签 ID 是否在同模型其他语言（如 en-US / zh-Hans / ja）的 .label.txt 中缺失翻译。（默认：关闭）" },
            { "OptSeparateWorkspaceBp", "区分本地 xppbp.exe 存量警告与 StaticBP 增量变化" },
            { "OptSeparateWorkspaceBpTooltip", "将双侧对称的 StaticBP 展示为「+ 新增 / - 消除」，将本地 xppbp.exe 结果单独标为「当前 BP」，避免把历史编译警告误报为新增。（默认：开启）" },
            { "OptAutoExpandOnScroll", "向下滚动到自动折叠的文件卡片时自动展开" },
            { "OptAutoExpandOnScrollTooltip", "在 PR 评审视图中向下滚动经过因大文件数阈值而自动折叠的卡片时自动展开；不会自动展开已勾选「已审阅」或手动折叠的卡片。（默认：开启）" },
            { "OptDefaultPrGroupSidebar", "PR 侧边栏默认按 D365 对象类型分组" },
            { "OptDefaultPrGroupSidebarTooltip", "打开 PR 评审窗口时，左侧文件导航默认按对象类型（AxClass、AxTable、AxForm、AxLabel 等）分组显示。（默认：关闭）" },
            { "OptDefaultPrHideUnchanged", "PR 评审默认隐藏无实质变更的文件" },
            { "OptDefaultPrHideUnchangedTooltip", "打开 PR 评审窗口时默认隐藏 +0/-0 且无元数据、标签或 BP 变更的文件。（默认：关闭）" },
            { "OptEnablePrFullTextSearch", "PR 筛选框默认支持搜索代码内容与元数据属性值" },
            { "OptEnablePrFullTextSearchTooltip", "允许 PR 筛选框除文件名与路径外，同时匹配变更代码行、元数据属性值与标签条目。（默认：开启）" },
            { "OptEnablePrKeyboardShortcuts", "启用 PR 评审快捷键（J/K、N/P、V、Ctrl+F）" },
            { "OptEnablePrKeyboardShortcutsTooltip", "在 PR 评审窗口未聚焦文本框时启用单键快速审阅导航快捷键。（默认：开启）" },

            // AI Code Review & Toolbar Polish
            { "AiReviewDisabled", "AI 代码审阅尚未启用，请先在设置中启用并配置 AI Provider。" },
            { "AiReviewNotConfigured", "AI 代码审阅配置不完整，请在设置中检查 Endpoint、模型/部署名称及 API Key。" },
            { "AiReviewInvalidEndpoint", "无效的 AI Endpoint URL，必须以 https:// 或 http:// 开头。" },
            { "AiReviewTimeoutFormat", "AI 代码审阅请求超时（超过 {0} 秒）。" },
            { "BtnAiReview", "AI 审阅" },
            { "BtnAiReviewTooltip", "使用已配置的 AI Provider 对当前 PR 全部变更进行一键 D365 F&O 代码审阅" },
            { "BtnAiReviewRunning", "取消 AI..." },
            { "BtnAiReviewFile", "AI" },
            { "BtnAiReviewFileTooltip", "仅对当前文件运行 AI 代码审阅" },
            { "AiReviewPanelHeader", "AI 代码审阅结果" },
            { "AiReviewFilePanelHeader", "AI 单文件审阅" },
            { "AiReviewCopyBtn", "复制 AI" },
            { "AiReviewCopiedBtn", "已复制" },
            { "AiReviewDismissTooltip", "关闭 AI 审阅结果" },
            { "AiReviewTruncatedNotice", "提示：本次差异内容超过最大发送字符限制，已在发送给 AI 前按上限截断。" },
            { "AiReviewNoFindings", "AI 审阅未发现明显风险问题。" },
            { "AiReviewFindingSuggestionPrefix", "建议：" },
            { "AiSeverityCritical", "严重" },
            { "AiSeverityWarning", "警告" },
            { "AiSeveritySuggestion", "建议" },
            { "AiSeverityInfo", "提示" },
            { "BtnAutoExpandScroll", "滚动展开" },
            { "BtnAutoExpandScrollTooltip", "向下滚动到自动折叠的文件卡片时自动展开（切换后自动记忆）" },
            { "TooltipClearFilter", "清空筛选" },

            // AI Options Tab
            { "OptTabAiReview", "AI 审阅" },
            { "OptGroupAiProvider", "AI Provider（默认关闭 · 未启用时零网络外联）" },
            { "OptEnableAiReview", "在 PR 评审窗口中启用一键 AI 代码审阅" },
            { "OptEnableAiReviewTooltip", "按需开启功能（默认：关闭）。关闭时插件不会发起任何 AI 外联，也不会显示 AI 审阅按钮。" },
            { "OptAiProvider", "AI Provider：" },
            { "OptAiProviderTooltip", "选择 AI 后端：OpenAI Compatible、Azure OpenAI、Anthropic Claude 或本地 Ollama。" },
            { "OptAiProviderNone", "无（禁用）" },
            { "OptAiProviderOpenAi", "OpenAI Compatible" },
            { "OptAiProviderAzure", "Azure OpenAI" },
            { "OptAiProviderAnthropic", "Anthropic Claude" },
            { "OptAiProviderOllama", "Ollama（本地模型）" },
            { "OptAiEndpointUrl", "Endpoint URL：" },
            { "OptAiEndpointUrlTooltip", "服务端点地址（如 https://api.openai.com/v1、https://<资源>.openai.azure.com、https://api.anthropic.com 或 http://localhost:11434）。" },
            { "OptAiModelName", "模型名称：" },
            { "OptAiModelNameTooltip", "模型标识（如 gpt-4o、claude-sonnet-4-20250514、qwen2.5-coder:14b）。" },
            { "OptAiAzureDeployment", "Azure 部署名称：" },
            { "OptAiAzureDeploymentTooltip", "Azure OpenAI Deployment Name（仅在选择 Azure OpenAI 时使用）。" },
            { "OptAiAzureApiVersion", "Azure API 版本：" },
            { "OptAiAzureApiVersionTooltip", "Azure OpenAI api-version 参数（默认：2024-10-21）。" },
            { "OptGroupAiCredentials", "API Key（环境变量或 Windows DPAPI 本机加密存储）" },
            { "OptAiApiKeyEnvVar", "API Key 环境变量名（推荐）：" },
            { "OptAiApiKeyEnvVarTooltip", "保存 API Key 的环境变量名称（例如 OPENAI_API_KEY），优先读取，密钥不落盘。" },
            { "OptAiDpapiKey", "或使用本机加密存储（DPAPI）：" },
            { "OptAiDpapiKeyTooltip", "使用 Windows DPAPI（当前用户作用域）加密保存于 %LOCALAPPDATA%\\D365FO.SmartDiff，绝不写入明文设置。" },
            { "OptAiSaveKey", "保存密钥" },
            { "OptAiClearKey", "清除密钥" },
            { "OptAiKeyStatusSaved", "已保存本机 DPAPI 加密密钥" },
            { "OptAiKeyStatusNotSet", "未存储本机 DPAPI 密钥" },
            { "OptGroupAiPrompt", "审阅行为与提示词" },
            { "OptAiCustomPrompt", "附加自定义审阅规范（可选）：" },
            { "OptAiCustomPromptTooltip", "可选的团队 D365 F&O 编码规范，将附加到系统提示词中。" },
            { "OptAiTimeoutSeconds", "请求超时（秒）：" },
            { "OptAiTimeoutSecondsTooltip", "AI 审阅 HTTP 请求超时时间（15–300 秒，默认：90）。" },
            { "OptAiMaxDiffChars", "单次发送最大字符数：" },
            { "OptAiMaxDiffCharsTooltip", "单次发送给 AI 的差异上下文最大字符上限（4000–200000，默认：48000）。" }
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
            { "OpenSingleDiffSmart", "個別比較" },
            { "OpenSingleDiffRawXml", "生 XML 個別比較" },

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
            { "OptGroupGeneral", "全般と言語" },
            { "OptCompareNewFiles", "新規追加ファイルを比較する" },
            { "OptCompareNewFilesTooltip", "ソース管理に新規追加されたファイルを比較対象に含めます。" },
            { "OptCompareDeletedFiles", "削除されたファイルを比較する" },
            { "OptCompareDeletedFilesTooltip", "ソース管理から削除されたファイルを比較対象に含めます。" },
            { "OptExtensionsToIgnore", "無視するファイル拡張子 (例: exe, bmp, png)" },
            { "OptExtensionsToIgnoreTooltip", "比較から除外する拡張子（カンマ区切り）。" },
            { "OptGroupCompareMode", "比較モードと対象" },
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
            { "OptGroupD365Smart", "X++ 解析・メタデータ・ラベル" },
            { "OptGroupD365BpEnv", "ベストプラクティス (BP) と環境パス" },
            { "OptEnableD365SmartDiff", "D365 F&O スマート XML 解析を有効にする (X++ / メタデータ比較)" },
            { "OptEnableD365SmartDiffTooltip", "D365 AOT XML（AxClass、AxTable、AxForm 等）を X++ コードとフラット化されたメタデータに解析します。非 D365 XML はそのまま通過します。（既定: オン）" },
            { "OptOnlyChangedMetadata", "変更されたメタデータ プロパティのみ表示する" },
            { "OptOnlyChangedMetadataTooltip", "左右で追加・削除・変更されたプロパティのみを表示し、XML 順序ノイズを除外します。（既定: オン）" },
            { "OptEnableBpCheck", "ベスト プラクティス (BP) チェックを自動実行する（大量ファイル時は低速）" },
            { "OptEnableBpCheckTooltip", "非同期キャッシュ付き BP チェック（BPCheck.xml / xppbp.exe + 静的ルール）を自動実行します。既定はオフで、PR 画面からオンデマンド実行も可能です。（既定: オフ）" },
            { "OptTabGeneral", "全般" },
            { "OptTabSmartDiff", "X++ とメタデータ" },
            { "OptTabPrReview", "PR レビュー" },
            { "OptTabPerformance", "パフォーマンス" },
            { "OptDefaultCompareMode", "切り替え有効時の既定モード:" },
            { "OptDefaultCompareModeTooltip", "Team Explorer の「PR レビュー表示」トグルスイッチの初期状態です。" },
            { "OptDefaultModeIndividual", "ファイルを個別に比較" },
            { "OptDefaultModeCombined", "GitHub 風 PR レビュー表示" },
            { "OptInterceptContextMenu", "D365 XML の VS 差分ウィンドウを自動でスマート比較へ切替" },
            { "OptInterceptContextMenuTooltip", "右クリック比較・ダブルクリック・履歴・ソース管理エクスプローラー・Git 等から開いた D365 AOT XML の差分ウィンドウを自動でスマート比較へ切替え、上部に生 XML 切替バーを表示します。（既定: オン）" },
            { "DiffBarSmartBadge", "D365 スマート比較" },
            { "DiffBarRawXmlBadge", "生 XML" },
            { "DiffBarSwitchToRawXml", "生 XML に切替" },
            { "DiffBarSwitchToSmartDiff", "D365 スマート比較に切替" },
            { "DiffBarSwitching", "切替中..." },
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
            { "OptGroupPrDefaults", "差分表示とナビゲーション" },
            { "OptDefaultPrLayout", "既定の差分レイアウト:" },
            { "OptDefaultPrLayoutTooltip", "PR レビュー画面を開いたときの初期レイアウト（統合 / 左右分割）。" },
            { "OptDefaultPrContextLines", "既定の前後コンテキスト行数:" },
            { "OptDefaultPrContextLinesTooltip", "各差分ハンクの前後に表示する未変更行数の既定値です。" },
            { "OptDefaultPrIgnoreWhitespace", "既定で空白・インデントの変更を無視する" },
            { "OptDefaultPrIgnoreWhitespaceTooltip", "PR レビュー画面を開いたときに「空白を無視」を初期オンにします。" },
            { "OptEnableInlineWordDiff", "行内の単語/トークン単位の差分ハイライトを有効にする" },
            { "OptEnableInlineWordDiffTooltip", "変更された行の中で実際に変化したトークンをハイライト表示します。（既定: オン）" },
            { "OptGroupPrAutoCollapse", "自動折りたたみと確認済み動作" },
            { "OptAutoCollapseFileThreshold", "このファイル数を超えると後続カードを自動折りたたみ:" },
            { "OptAutoCollapseFileThresholdTooltip", "レビュー対象がこの数を超える場合、スクロールを軽快に保つため超過分を折りたたみ状態で開きます (1–500、既定: 15)。" },
            { "OptAutoCollapseLineThreshold", "変更行数がこの値を超えるファイルを自動折りたたみ:" },
            { "OptAutoCollapseLineThresholdTooltip", "追加＋削除行数がこの値を超えるファイルを折りたたみ状態で開きます (50–10000、既定: 350)。" },
            { "OptCollapseWhenViewed", "「確認済み」にチェックしたらカードを自動で折りたたむ" },
            { "OptCollapseWhenViewedTooltip", "PR レビューでファイルの「確認済み」をオンにすると自動的にカードを閉じます。（既定: オン）" },
            { "OptGroupParallelism", "並列処理と進捗表示" },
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
            { "NotifyCachesCleared", "Dynamics 365 FnO Smart Diff の Best Practice およびラベル キャッシュをクリアしました。" },
            { "NotifyCachesClearedTitle", "Dynamics 365 FnO Smart Diff" },
            { "OptRestoreDefaults", "既定の設定に戻す" },
            { "OptGroupTfvcDiffTool", "Team Foundation バージョン管理 (TFVC)" },
            { "OptConfigureTfvcDiffTool", "TFVC 外部比較ツールの構成..." },
            { "OptConfigureTfvcDiffToolTooltip", "TFVC でファイル拡張子ごとの外部比較ツールを構成します。" },
            { "OptViewCommonDiffConfigs", "代表的な比較ツールの設定例を表示" },
            { "OptGroupAboutFeedback", "概要とフィードバック" },
            { "OptBtnGitHubRepo", "GitHub リポジトリ" },
            { "OptBtnGitHubRepoTooltip", "Dynamics 365 FnO Smart Diff の GitHub リポジトリ（ドキュメント・ソースコード・リリース）を開きます。" },
            { "OptBtnReportIssue", "Issue を報告" },
            { "OptBtnReportIssueTooltip", "GitHub Issues でバグ報告、X++/XML 解析の不具合、機能要望を送信します。" },

            // Compare Versions
            { "CompareVerUnmodified", "未変更バージョン" },
            { "CompareVerPrevious", "前のバージョン" },
            { "CompareVerWorkspace", "ワークスペース バージョン" },
            { "CompareVerLatest", "最新バージョン" },

            // BP Workspace, Structured Label Diff & Missing Translations
            { "BpBadgeWorkspace", "現行 BP (xppbp)" },
            { "LabelBadgeFormat", "ラベル {0}" },
            { "SectionHeaderLabels", "D365 ラベル項目の変更 (Label ID 別)" },
            { "MissingTranslationBannerHeader", "他言語ラベルの未翻訳警告" },
            { "MissingTranslationBadge", "未翻訳" },
            { "MissingTranslationItemFormat", "{0} ({1}) は次の言語に翻訳がありません: {2}" },
            { "ToggleStructuredLabel", "ラベル表" },
            { "ToggleRawText", "生テキスト" },
            { "LabelColId", "ラベル ID" },
            { "LabelColOld", "変更前" },
            { "LabelColNew", "変更後" },
            { "LabelColChange", "種別" },

            // PR Review Enhancements (Refresh, Export, Open Local, Grouping, Search, Unviewed Nav, Hide Unchanged)
            { "BtnRefreshSession", "更新" },
            { "BtnRefreshSessionTooltip", "確認済みチェックを保持したまま現在の比較内容を再取得・再解析します" },
            { "BtnCopyMarkdown", "MD コピー" },
            { "BtnCopyMarkdownTooltip", "Markdown 形式のコードレビュー要約（ファイル一覧・メタデータ変更・ラベル変更・BP 診断）をコピーします" },
            { "BtnCopiedMarkdown", "✓ コピー済み" },
            { "BtnPrevUnviewed", "◀ 前の未確認" },
            { "BtnPrevUnviewedTooltip", "前の未確認ファイルへ移動（ショートカット: P）" },
            { "BtnNextUnviewed", "次の未確認 ▶" },
            { "BtnNextUnviewedTooltip", "次の未確認ファイルへ移動（ショートカット: N）" },
            { "ChkHideUnchanged", "変更なしを隠す" },
            { "ChkHideUnchangedTooltip", "実質的なコード・メタデータ・ラベル・BP 変更がないファイル（空白や XML 順序のみの変更）を非表示にします（自動記憶）" },
            { "ChkSearchInContent", "コード/値も検索" },
            { "ChkSearchInContentTooltip", "ファイル名に加えて変更コード行・メタデータ値・XPath・ラベル内容も全文検索します" },
            { "ToggleSidebarFlat", "一覧" },
            { "ToggleSidebarGrouped", "グループ" },
            { "TooltipSidebarGrouping", "サイドバーをフラット一覧と D365 オブジェクト種別グループ表示で切り替えます（自動記憶）" },
            { "BtnOpenLocalFile", "編集" },
            { "BtnOpenLocalFileTooltip", "ローカル ワークスペースのソースファイルを Visual Studio エディターで開きます" },
            { "ShortcutsHintTooltip", "ショートカット: J/K ファイル移動 · N/P 未確認移動 · V 確認済み切替 · Ctrl+F 検索" },
            { "ExportMdOverviewFormat", "**概要:** 全 {0} ファイル · コード `+{1} -{2}` 行 · メタデータ変更 {3} 件 · ラベル変更 {4} 件 · BP `+{5} / -{6}`（ローカル xppbp: {7}）" },
            { "ExportMdSectionFiles", "変更ファイル一覧" },
            { "ExportMdSectionMetadata", "D365 メタデータ / プロパティ変更" },
            { "ExportMdSectionLabels", "D365 ラベル変更" },
            { "ExportMdSectionBp", "ベスト プラクティス (BP) 診断" },

            // New Options Settings
            { "OptEnableStructuredLabelDiff", "D365 .label.txt を Label ID ごとの構造化テーブルで比較する" },
            { "OptEnableStructuredLabelDiffTooltip", "Label ID 単位で追加・変更・削除されたラベルとコメントを表示し、行順序ノイズを除外します。（既定: オン）" },
            { "OptEnableMissingLabelTranslation", "多言語ラベルの未翻訳リマインダーを有効にする" },
            { "OptEnableMissingLabelTranslationTooltip", "追加・変更されたラベル ID が同一モデルの他言語 .label.txt（例: en-US / zh-Hans / ja）に欠落している場合に警告します。（既定: オフ）" },
            { "OptSeparateWorkspaceBp", "ローカル xppbp.exe の警告と StaticBP の差分を分離表示する" },
            { "OptSeparateWorkspaceBpTooltip", "左右対称の StaticBP 差分を + 新規 / - 解消 として表示し、ローカル xppbp.exe の診断は「現行 BP」として分けて表示します。（既定: オン）" },
            { "OptAutoExpandOnScroll", "自動折りたたみされたカードへスクロール到達したら自動展開する" },
            { "OptAutoExpandOnScrollTooltip", "大量ファイル閾値で自動折りたたみされたカードまで下スクロールすると自動で展開します。確認済みまたは手動で閉じたカードは再展開しません。（既定: オン）" },
            { "OptDefaultPrGroupSidebar", "PR サイドバーを既定で D365 オブジェクト種別ごとにグループ化する" },
            { "OptDefaultPrGroupSidebarTooltip", "PR レビュー画面を開いたとき、左側のファイル一覧をオブジェクト種別（AxClass、AxTable、AxForm、AxLabel 等）でグループ表示します。（既定: オフ）" },
            { "OptDefaultPrHideUnchanged", "PR レビューで既定で実質変更のないファイルを非表示にする" },
            { "OptDefaultPrHideUnchangedTooltip", "+0/-0 行かつメタデータ・ラベル・BP 変更のないファイルを既定で非表示にします。（既定: オフ）" },
            { "OptEnablePrFullTextSearch", "PR フィルターで変更コード・メタデータ値の全文検索を既定で有効にする" },
            { "OptEnablePrFullTextSearchTooltip", "PR 検索ボックスでファイル名に加えて変更コード行・プロパティ値・ラベル内容も検索対象に含めます。（既定: オン）" },
            { "OptEnablePrKeyboardShortcuts", "PR レビューのキーボード ショートカットを有効にする (J/K, N/P, V, Ctrl+F)" },
            { "OptEnablePrKeyboardShortcutsTooltip", "テキスト入力中でないときに PR レビュー内の単キー ナビゲーション ショートカットを有効にします。（既定: オン）" },

            // AI Code Review & Toolbar Polish
            { "AiReviewDisabled", "AI コード レビューは無効です。先に設定で AI プロバイダーを有効化・構成してください。" },
            { "AiReviewNotConfigured", "AI コード レビューの構成が不完全です。設定で Endpoint、モデル/デプロイ名、API Key を確認してください。" },
            { "AiReviewInvalidEndpoint", "無効な AI Endpoint URL です。https:// または http:// で始まる必要があります。" },
            { "AiReviewTimeoutFormat", "AI コード レビューが {0} 秒でタイムアウトしました。" },
            { "BtnAiReview", "AI レビュー" },
            { "BtnAiReviewTooltip", "構成済みの AI プロバイダーで現在の PR 変更全体をワンクリックで D365 F&O コード レビューします" },
            { "BtnAiReviewRunning", "AI キャンセル..." },
            { "BtnAiReviewFile", "AI" },
            { "BtnAiReviewFileTooltip", "このファイルのみ AI コード レビューを実行します" },
            { "AiReviewPanelHeader", "AI コード レビュー結果" },
            { "AiReviewFilePanelHeader", "AI ファイル レビュー" },
            { "AiReviewCopyBtn", "AI コピー" },
            { "AiReviewCopiedBtn", "コピー済" },
            { "AiReviewDismissTooltip", "AI レビュー結果を閉じる" },
            { "AiReviewTruncatedNotice", "注意: 差分テキストが最大文字数上限を超えたため、AI 送信前に切り詰められました。" },
            { "AiReviewNoFindings", "AI レビューで重大な指摘は見つかりませんでした。" },
            { "AiReviewFindingSuggestionPrefix", "提案: " },
            { "AiSeverityCritical", "重大" },
            { "AiSeverityWarning", "警告" },
            { "AiSeveritySuggestion", "提案" },
            { "AiSeverityInfo", "情報" },
            { "BtnAutoExpandScroll", "自動展開" },
            { "BtnAutoExpandScrollTooltip", "自動折りたたみされたカードまで下スクロールすると自動で展開します（自動記憶）" },
            { "TooltipClearFilter", "フィルターをクリア" },

            // AI Options Tab
            { "OptTabAiReview", "AI レビュー" },
            { "OptGroupAiProvider", "AI プロバイダー（既定オフ · 無効時は外部通信ゼロ）" },
            { "OptEnableAiReview", "PR レビュー画面でワンクリック AI コード レビューを有効にする" },
            { "OptEnableAiReviewTooltip", "オプトイン機能（既定: オフ）。無効時は AI 通信を一切行わず、AI ボタンも非表示になります。" },
            { "OptAiProvider", "AI プロバイダー:" },
            { "OptAiProviderTooltip", "OpenAI Compatible、Azure OpenAI、Anthropic Claude、またはローカル Ollama を選択します。" },
            { "OptAiProviderNone", "なし（無効）" },
            { "OptAiProviderOpenAi", "OpenAI Compatible" },
            { "OptAiProviderAzure", "Azure OpenAI" },
            { "OptAiProviderAnthropic", "Anthropic Claude" },
            { "OptAiProviderOllama", "Ollama（ローカル）" },
            { "OptAiEndpointUrl", "Endpoint URL:" },
            { "OptAiEndpointUrlTooltip", "API エンドポイント URL（例: https://api.openai.com/v1, https://<res>.openai.azure.com, https://api.anthropic.com, http://localhost:11434）。" },
            { "OptAiModelName", "モデル名:" },
            { "OptAiModelNameTooltip", "モデル識別子（例: gpt-4o, claude-sonnet-4-20250514, qwen2.5-coder:14b）。" },
            { "OptAiAzureDeployment", "Azure デプロイ名:" },
            { "OptAiAzureDeploymentTooltip", "Azure OpenAI のデプロイ名（Azure OpenAI 選択時のみ使用）。" },
            { "OptAiAzureApiVersion", "Azure API バージョン:" },
            { "OptAiAzureApiVersionTooltip", "Azure OpenAI の api-version パラメーター（既定: 2024-10-21）。" },
            { "OptGroupAiCredentials", "API Key（環境変数または Windows DPAPI ローカル暗号化保存）" },
            { "OptAiApiKeyEnvVar", "API Key 環境変数名（推奨）:" },
            { "OptAiApiKeyEnvVarTooltip", "API Key を保持する環境変数名（例: OPENAI_API_KEY）。最優先で読み取られディスクに保存されません。" },
            { "OptAiDpapiKey", "またはローカル暗号化保存（DPAPI）:" },
            { "OptAiDpapiKeyTooltip", "Windows DPAPI（CurrentUser スコープ）で %LOCALAPPDATA%\\D365FO.SmartDiff に暗号化保存します。平文設定には書き込みません。" },
            { "OptAiSaveKey", "キー保存" },
            { "OptAiClearKey", "キー削除" },
            { "OptAiKeyStatusSaved", "ローカル DPAPI キー保存済み" },
            { "OptAiKeyStatusNotSet", "ローカル DPAPI キー未保存" },
            { "OptGroupAiPrompt", "レビュー動作とプロンプト" },
            { "OptAiCustomPrompt", "追加カスタム レビュー規約（任意）:" },
            { "OptAiCustomPromptTooltip", "システム プロンプト末尾に追加するチーム固有の D365 F&O 規約。" },
            { "OptAiTimeoutSeconds", "タイムアウト（秒）:" },
            { "OptAiTimeoutSecondsTooltip", "AI レビュー HTTP リクエストのタイムアウト（15–300 秒、既定: 90）。" },
            { "OptAiMaxDiffChars", "送信最大文字数:" },
            { "OptAiMaxDiffCharsTooltip", "AI プロンプトに含める差分コンテキストの最大文字数（4000–200000、既定: 48000）。" }
        };
    }
}
