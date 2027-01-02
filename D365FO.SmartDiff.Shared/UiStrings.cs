using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.StructuresAndEnums;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace D365FO.SmartDiff
{
	/// <summary>
	/// WPF-bindable localization proxy backed by <see cref="D365Localization"/> (English, Chinese, Japanese).
	/// Automatically syncs with Visual Studio's active UI language via IUIHostLocale / DTE2.LocaleID / CurrentUICulture,
	/// or honors an explicit <see cref="UiLanguagePreference"/> override from settings.
	/// </summary>
	public sealed class UiStrings : INotifyPropertyChanged
	{
		private static bool _vsLocaleSynced;
		private static D365UiLanguage _detectedVsLanguage = D365Localization.CurrentLanguage;
		private static UiLanguagePreference _languagePreference = UiLanguagePreference.Auto;

		public static readonly UiStrings Instance = new UiStrings();

		public event PropertyChangedEventHandler PropertyChanged;

		private UiStrings()
		{
			D365Localization.LanguageChanged += (s, e) =>
			{
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
			};
		}

		/// <summary>
		/// Applies the user's configured language preference (Auto follows Visual Studio's UI language).
		/// </summary>
		public static void ApplyLanguagePreference(UiLanguagePreference preference)
		{
			_languagePreference = preference;
			switch (preference)
			{
				case UiLanguagePreference.English:
					D365Localization.SetLanguage(D365UiLanguage.English);
					break;
				case UiLanguagePreference.Chinese:
					D365Localization.SetLanguage(D365UiLanguage.Chinese);
					break;
				case UiLanguagePreference.Japanese:
					D365Localization.SetLanguage(D365UiLanguage.Japanese);
					break;
				default:
					if (_vsLocaleSynced)
					{
						D365Localization.SetLanguage(_detectedVsLanguage);
					}
					else
					{
						D365Localization.ResetToAutoDetect();
					}
					break;
			}
		}

		/// <summary>
		/// Detects Visual Studio's active UI language (Tools -> Options -> International Settings) and activates
		/// English, Chinese, or Japanese accordingly (unless overridden by <see cref="UiLanguagePreference"/>).
		/// Must be called on the UI thread.
		/// </summary>
		public static void SyncFromVisualStudio()
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			if (_vsLocaleSynced)
			{
				ApplyLanguagePreference(_languagePreference);
				return;
			}

			try
			{
				// 1. Primary: Visual Studio's SUIHostLocale service
				var hostLocale = Package.GetGlobalService(typeof(SUIHostLocale)) as IUIHostLocale;
				if (hostLocale != null && ErrorHandler.Succeeded(hostLocale.GetUILocale(out uint vsLcid)) && vsLcid > 0)
				{
					_detectedVsLanguage = D365Localization.DetectLanguageFromLcid((int)vsLcid);
					_vsLocaleSynced = true;
					ApplyLanguagePreference(_languagePreference);
					return;
				}

				// 2. Secondary: DTE2.LocaleID
				var dte2 = PackageHelper.DTE2;
				if (dte2 != null && dte2.LocaleID > 0)
				{
					_detectedVsLanguage = D365Localization.DetectLanguageFromLcid(dte2.LocaleID);
					_vsLocaleSynced = true;
					ApplyLanguagePreference(_languagePreference);
					return;
				}
			}
			catch
			{
			}

			// 3. Fallback: current thread UI culture
			_detectedVsLanguage = D365Localization.DetectLanguageFromCulture(CultureInfo.CurrentUICulture);
			ApplyLanguagePreference(_languagePreference);
		}

		/// <summary>
		/// Thread-safe async wrapper for syncing Visual Studio's active UI language.
		/// Completes synchronously inline when already invoked on the UI thread.
		/// </summary>
		public static async Task SyncFromVisualStudioAsync()
		{
			if (_vsLocaleSynced)
			{
				return;
			}

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
			SyncFromVisualStudio();
		}

		// Team Explorer Section Control
		public string BtnAllFiles { get { return D365Localization.Get("BtnAllFiles"); } }
		public string BtnAllFilesTooltip { get { return D365Localization.Get("BtnAllFilesTooltip"); } }
		public string BtnSelected { get { return D365Localization.Get("BtnSelected"); } }
		public string BtnSelectedTooltip { get { return D365Localization.Get("BtnSelectedTooltip"); } }
		public string BtnCloseAll { get { return D365Localization.Get("BtnCloseAll"); } }
		public string BtnCloseAllTooltip { get { return D365Localization.Get("BtnCloseAllTooltip"); } }
		public string BtnCloseLastTooltip { get { return D365Localization.Get("BtnCloseLastTooltip"); } }
		public string BtnCancel { get { return D365Localization.Get("BtnCancel"); } }
		public string BtnCancelTooltip { get { return D365Localization.Get("BtnCancelTooltip"); } }
		public string BtnNextFilesTooltip { get { return D365Localization.Get("BtnNextFilesTooltip"); } }
		public string LabelCompareBaseline { get { return D365Localization.Get("LabelCompareBaseline"); } }
		public string ComboCompareBaselineTooltip { get { return D365Localization.Get("ComboCompareBaselineTooltip"); } }
		public string TogglePrReviewMode { get { return D365Localization.Get("TogglePrReviewMode"); } }
		public string TogglePrReviewModeTooltip { get { return D365Localization.Get("TogglePrReviewModeTooltip"); } }

		// PR Review Window
		public string ViewModeUnified { get { return D365Localization.Get("ViewModeUnified"); } }
		public string ViewModeUnifiedTooltip { get { return D365Localization.Get("ViewModeUnifiedTooltip"); } }
		public string ViewModeSplit { get { return D365Localization.Get("ViewModeSplit"); } }
		public string ViewModeSplitTooltip { get { return D365Localization.Get("ViewModeSplitTooltip"); } }
		public string ChkIgnoreWhitespace { get { return D365Localization.Get("ChkIgnoreWhitespace"); } }
		public string ChkIgnoreWhitespaceTooltip { get { return D365Localization.Get("ChkIgnoreWhitespaceTooltip"); } }
		public string LabelContextLines { get { return D365Localization.Get("LabelContextLines"); } }
		public string ComboContextLinesTooltip { get { return D365Localization.Get("ComboContextLinesTooltip"); } }
		public string Context3Default { get { return D365Localization.Get("Context3Default"); } }
		public string Context5 { get { return D365Localization.Get("Context5"); } }
		public string Context10 { get { return D365Localization.Get("Context10"); } }
		public string ContextAll { get { return D365Localization.Get("ContextAll"); } }
		public string BtnRunBpCheckTooltip { get { return D365Localization.Get("BtnRunBpCheckTooltip"); } }
		public string BtnExpandAll { get { return D365Localization.Get("BtnExpandAll"); } }
		public string BtnCollapseAll { get { return D365Localization.Get("BtnCollapseAll"); } }
		public string FilterPlaceholder { get { return D365Localization.Get("FilterPlaceholder"); } }
		public string FilterTooltip { get { return D365Localization.Get("FilterTooltip"); } }
		public string ChipFilterAll { get { return D365Localization.Get("ChipFilterAll"); } }
		public string ChipFilterCode { get { return D365Localization.Get("ChipFilterCode"); } }
		public string ChipFilterMetadata { get { return D365Localization.Get("ChipFilterMetadata"); } }
		public string ChipFilterBp { get { return D365Localization.Get("ChipFilterBp"); } }
		public string ChipFilterUnviewed { get { return D365Localization.Get("ChipFilterUnviewed"); } }
		public string SidebarHeader { get { return D365Localization.Get("SidebarHeader"); } }
		public string TooltipToggleCard { get { return D365Localization.Get("TooltipToggleCard"); } }
		public string BadgeAutoCollapsed { get { return D365Localization.Get("BadgeAutoCollapsed"); } }
		public string TooltipPerFileModeToggle { get { return D365Localization.Get("TooltipPerFileModeToggle"); } }
		public string ToggleD365Smart { get { return D365Localization.Get("ToggleD365Smart"); } }
		public string ToggleRawXml { get { return D365Localization.Get("ToggleRawXml"); } }
		public string ChkViewed { get { return D365Localization.Get("ChkViewed"); } }
		public string ChkViewedTooltip { get { return D365Localization.Get("ChkViewedTooltip"); } }
		public string TooltipOpenSingleDiff { get { return D365Localization.Get("TooltipOpenSingleDiff"); } }
		public string SectionHeaderBp { get { return D365Localization.Get("SectionHeaderBp"); } }
		public string SectionHeaderMetadata { get { return D365Localization.Get("SectionHeaderMetadata"); } }
		public string BtnCopyNewCode { get { return D365Localization.Get("BtnCopyNewCode"); } }
		public string BtnCopyNewCodeTooltip { get { return D365Localization.Get("BtnCopyNewCodeTooltip"); } }
		public string BtnCopyDiff { get { return D365Localization.Get("BtnCopyDiff"); } }
		public string BtnCopyDiffTooltip { get { return D365Localization.Get("BtnCopyDiffTooltip"); } }
		public string MenuCopySelection { get { return D365Localization.Get("MenuCopySelection"); } }
		public string MenuSelectAllHunk { get { return D365Localization.Get("MenuSelectAllHunk"); } }
		public string MenuCopyLine { get { return D365Localization.Get("MenuCopyLine"); } }
		public string MenuCopyLineWithPrefix { get { return D365Localization.Get("MenuCopyLineWithPrefix"); } }
		public string MenuCopyLeftLine { get { return D365Localization.Get("MenuCopyLeftLine"); } }
		public string MenuCopyRightLine { get { return D365Localization.Get("MenuCopyRightLine"); } }
		public string MenuCopyXPath { get { return D365Localization.Get("MenuCopyXPath"); } }
		public string NoCodeChangesNotice { get { return D365Localization.Get("NoCodeChangesNotice"); } }

		// Options Pages
		public string OptGroupGeneral { get { return D365Localization.Get("OptGroupGeneral"); } }
		public string OptCompareNewFiles { get { return D365Localization.Get("OptCompareNewFiles"); } }
		public string OptCompareNewFilesTooltip { get { return D365Localization.Get("OptCompareNewFilesTooltip"); } }
		public string OptCompareDeletedFiles { get { return D365Localization.Get("OptCompareDeletedFiles"); } }
		public string OptCompareDeletedFilesTooltip { get { return D365Localization.Get("OptCompareDeletedFilesTooltip"); } }
		public string OptExtensionsToIgnore { get { return D365Localization.Get("OptExtensionsToIgnore"); } }
		public string OptExtensionsToIgnoreTooltip { get { return D365Localization.Get("OptExtensionsToIgnoreTooltip"); } }
		public string OptGroupCompareMode { get { return D365Localization.Get("OptGroupCompareMode"); } }
		public string OptModeIndependent { get { return D365Localization.Get("OptModeIndependent"); } }
		public string OptModeIndependentTooltip { get { return D365Localization.Get("OptModeIndependentTooltip"); } }
		public string OptMaxFilesAtATime { get { return D365Localization.Get("OptMaxFilesAtATime"); } }
		public string OptMaxFilesAtATimeTooltip { get { return D365Localization.Get("OptMaxFilesAtATimeTooltip"); } }
		public string OptModeCombined { get { return D365Localization.Get("OptModeCombined"); } }
		public string OptModeCombinedTooltip { get { return D365Localization.Get("OptModeCombinedTooltip"); } }
		public string OptSameCombinedHeaders { get { return D365Localization.Get("OptSameCombinedHeaders"); } }
		public string OptSameCombinedHeadersTooltip { get { return D365Localization.Get("OptSameCombinedHeadersTooltip"); } }
		public string OptModeAllowUser { get { return D365Localization.Get("OptModeAllowUser"); } }
		public string OptModeAllowUserTooltip { get { return D365Localization.Get("OptModeAllowUserTooltip"); } }
		public string OptGroupD365Smart { get { return D365Localization.Get("OptGroupD365Smart"); } }
		public string OptEnableD365SmartDiff { get { return D365Localization.Get("OptEnableD365SmartDiff"); } }
		public string OptEnableD365SmartDiffTooltip { get { return D365Localization.Get("OptEnableD365SmartDiffTooltip"); } }
		public string OptOnlyChangedMetadata { get { return D365Localization.Get("OptOnlyChangedMetadata"); } }
		public string OptOnlyChangedMetadataTooltip { get { return D365Localization.Get("OptOnlyChangedMetadataTooltip"); } }
		public string OptEnableBpCheck { get { return D365Localization.Get("OptEnableBpCheck"); } }
		public string OptEnableBpCheckTooltip { get { return D365Localization.Get("OptEnableBpCheckTooltip"); } }
		public string OptTabGeneral { get { return D365Localization.Get("OptTabGeneral"); } }
		public string OptTabSmartDiff { get { return D365Localization.Get("OptTabSmartDiff"); } }
		public string OptTabPrReview { get { return D365Localization.Get("OptTabPrReview"); } }
		public string OptTabPerformance { get { return D365Localization.Get("OptTabPerformance"); } }
		public string OptDefaultCompareMode { get { return D365Localization.Get("OptDefaultCompareMode"); } }
		public string OptDefaultCompareModeTooltip { get { return D365Localization.Get("OptDefaultCompareModeTooltip"); } }
		public string OptDefaultModeIndividual { get { return D365Localization.Get("OptDefaultModeIndividual"); } }
		public string OptDefaultModeCombined { get { return D365Localization.Get("OptDefaultModeCombined"); } }
		public string OptInterceptContextMenu { get { return D365Localization.Get("OptInterceptContextMenu"); } }
		public string OptInterceptContextMenuTooltip { get { return D365Localization.Get("OptInterceptContextMenuTooltip"); } }
		public string OptUiLanguage { get { return D365Localization.Get("OptUiLanguage"); } }
		public string OptUiLanguageTooltip { get { return D365Localization.Get("OptUiLanguageTooltip"); } }
		public string OptLangAuto { get { return D365Localization.Get("OptLangAuto"); } }
		public string OptLangEn { get { return D365Localization.Get("OptLangEn"); } }
		public string OptLangZh { get { return D365Localization.Get("OptLangZh"); } }
		public string OptLangJa { get { return D365Localization.Get("OptLangJa"); } }
		public string OptEnableLabelHints { get { return D365Localization.Get("OptEnableLabelHints"); } }
		public string OptEnableLabelHintsTooltip { get { return D365Localization.Get("OptEnableLabelHintsTooltip"); } }
		public string OptBpCheckTimeout { get { return D365Localization.Get("OptBpCheckTimeout"); } }
		public string OptBpCheckTimeoutTooltip { get { return D365Localization.Get("OptBpCheckTimeoutTooltip"); } }
		public string OptPackagesLocalDirOverride { get { return D365Localization.Get("OptPackagesLocalDirOverride"); } }
		public string OptPackagesLocalDirOverrideTooltip { get { return D365Localization.Get("OptPackagesLocalDirOverrideTooltip"); } }
		public string OptBrowseFolder { get { return D365Localization.Get("OptBrowseFolder"); } }
		public string OptGroupPrDefaults { get { return D365Localization.Get("OptGroupPrDefaults"); } }
		public string OptDefaultPrLayout { get { return D365Localization.Get("OptDefaultPrLayout"); } }
		public string OptDefaultPrLayoutTooltip { get { return D365Localization.Get("OptDefaultPrLayoutTooltip"); } }
		public string OptDefaultPrContextLines { get { return D365Localization.Get("OptDefaultPrContextLines"); } }
		public string OptDefaultPrContextLinesTooltip { get { return D365Localization.Get("OptDefaultPrContextLinesTooltip"); } }
		public string OptDefaultPrIgnoreWhitespace { get { return D365Localization.Get("OptDefaultPrIgnoreWhitespace"); } }
		public string OptDefaultPrIgnoreWhitespaceTooltip { get { return D365Localization.Get("OptDefaultPrIgnoreWhitespaceTooltip"); } }
		public string OptEnableInlineWordDiff { get { return D365Localization.Get("OptEnableInlineWordDiff"); } }
		public string OptEnableInlineWordDiffTooltip { get { return D365Localization.Get("OptEnableInlineWordDiffTooltip"); } }
		public string OptGroupPrAutoCollapse { get { return D365Localization.Get("OptGroupPrAutoCollapse"); } }
		public string OptAutoCollapseFileThreshold { get { return D365Localization.Get("OptAutoCollapseFileThreshold"); } }
		public string OptAutoCollapseFileThresholdTooltip { get { return D365Localization.Get("OptAutoCollapseFileThresholdTooltip"); } }
		public string OptAutoCollapseLineThreshold { get { return D365Localization.Get("OptAutoCollapseLineThreshold"); } }
		public string OptAutoCollapseLineThresholdTooltip { get { return D365Localization.Get("OptAutoCollapseLineThresholdTooltip"); } }
		public string OptCollapseWhenViewed { get { return D365Localization.Get("OptCollapseWhenViewed"); } }
		public string OptCollapseWhenViewedTooltip { get { return D365Localization.Get("OptCollapseWhenViewedTooltip"); } }
		public string OptGroupParallelism { get { return D365Localization.Get("OptGroupParallelism"); } }
		public string OptMaxDownloadParseConcurrency { get { return D365Localization.Get("OptMaxDownloadParseConcurrency"); } }
		public string OptMaxDownloadParseConcurrencyTooltip { get { return D365Localization.Get("OptMaxDownloadParseConcurrencyTooltip"); } }
		public string OptMaxBpConcurrency { get { return D365Localization.Get("OptMaxBpConcurrency"); } }
		public string OptMaxBpConcurrencyTooltip { get { return D365Localization.Get("OptMaxBpConcurrencyTooltip"); } }
		public string OptTempCacheRetentionHours { get { return D365Localization.Get("OptTempCacheRetentionHours"); } }
		public string OptTempCacheRetentionHoursTooltip { get { return D365Localization.Get("OptTempCacheRetentionHoursTooltip"); } }
		public string OptShowProgressDialog { get { return D365Localization.Get("OptShowProgressDialog"); } }
		public string OptShowProgressDialogTooltip { get { return D365Localization.Get("OptShowProgressDialogTooltip"); } }
		public string OptUseExternalDiffTool { get { return D365Localization.Get("OptUseExternalDiffTool"); } }
		public string OptUseExternalDiffToolTooltip { get { return D365Localization.Get("OptUseExternalDiffToolTooltip"); } }
		public string OptGroupMaintenance { get { return D365Localization.Get("OptGroupMaintenance"); } }
		public string OptClearCaches { get { return D365Localization.Get("OptClearCaches"); } }
		public string OptClearCachesTooltip { get { return D365Localization.Get("OptClearCachesTooltip"); } }
		public string OptRestoreDefaults { get { return D365Localization.Get("OptRestoreDefaults"); } }
		public string OptGroupTfvcDiffTool { get { return D365Localization.Get("OptGroupTfvcDiffTool"); } }
		public string OptConfigureTfvcDiffTool { get { return D365Localization.Get("OptConfigureTfvcDiffTool"); } }
		public string OptConfigureTfvcDiffToolTooltip { get { return D365Localization.Get("OptConfigureTfvcDiffToolTooltip"); } }
		public string OptViewCommonDiffConfigs { get { return D365Localization.Get("OptViewCommonDiffConfigs"); } }

		// Structured Labels, BP Workspace & PR Review Enhancements
		public string SectionHeaderLabels { get { return D365Localization.Get("SectionHeaderLabels"); } }
		public string MissingTranslationBannerHeader { get { return D365Localization.Get("MissingTranslationBannerHeader"); } }
		public string ToggleStructuredLabel { get { return D365Localization.Get("ToggleStructuredLabel"); } }
		public string ToggleRawText { get { return D365Localization.Get("ToggleRawText"); } }
		public string LabelColId { get { return D365Localization.Get("LabelColId"); } }
		public string LabelColOld { get { return D365Localization.Get("LabelColOld"); } }
		public string LabelColNew { get { return D365Localization.Get("LabelColNew"); } }
		public string LabelColChange { get { return D365Localization.Get("LabelColChange"); } }
		public string BtnRefreshSession { get { return D365Localization.Get("BtnRefreshSession"); } }
		public string BtnRefreshSessionTooltip { get { return D365Localization.Get("BtnRefreshSessionTooltip"); } }
		public string BtnCopyMarkdownTooltip { get { return D365Localization.Get("BtnCopyMarkdownTooltip"); } }
		public string BtnPrevUnviewed { get { return D365Localization.Get("BtnPrevUnviewed"); } }
		public string BtnPrevUnviewedTooltip { get { return D365Localization.Get("BtnPrevUnviewedTooltip"); } }
		public string BtnNextUnviewed { get { return D365Localization.Get("BtnNextUnviewed"); } }
		public string BtnNextUnviewedTooltip { get { return D365Localization.Get("BtnNextUnviewedTooltip"); } }
		public string ChkHideUnchanged { get { return D365Localization.Get("ChkHideUnchanged"); } }
		public string ChkHideUnchangedTooltip { get { return D365Localization.Get("ChkHideUnchangedTooltip"); } }
		public string ChkSearchInContent { get { return D365Localization.Get("ChkSearchInContent"); } }
		public string ChkSearchInContentTooltip { get { return D365Localization.Get("ChkSearchInContentTooltip"); } }
		public string ToggleSidebarFlat { get { return D365Localization.Get("ToggleSidebarFlat"); } }
		public string ToggleSidebarGrouped { get { return D365Localization.Get("ToggleSidebarGrouped"); } }
		public string TooltipSidebarGrouping { get { return D365Localization.Get("TooltipSidebarGrouping"); } }
		public string BtnOpenLocalFile { get { return D365Localization.Get("BtnOpenLocalFile"); } }
		public string BtnOpenLocalFileTooltip { get { return D365Localization.Get("BtnOpenLocalFileTooltip"); } }
		public string ShortcutsHintTooltip { get { return D365Localization.Get("ShortcutsHintTooltip"); } }

		// New Options Settings
		public string OptEnableStructuredLabelDiff { get { return D365Localization.Get("OptEnableStructuredLabelDiff"); } }
		public string OptEnableStructuredLabelDiffTooltip { get { return D365Localization.Get("OptEnableStructuredLabelDiffTooltip"); } }
		public string OptEnableMissingLabelTranslation { get { return D365Localization.Get("OptEnableMissingLabelTranslation"); } }
		public string OptEnableMissingLabelTranslationTooltip { get { return D365Localization.Get("OptEnableMissingLabelTranslationTooltip"); } }
		public string OptSeparateWorkspaceBp { get { return D365Localization.Get("OptSeparateWorkspaceBp"); } }
		public string OptSeparateWorkspaceBpTooltip { get { return D365Localization.Get("OptSeparateWorkspaceBpTooltip"); } }
		public string OptAutoExpandOnScroll { get { return D365Localization.Get("OptAutoExpandOnScroll"); } }
		public string OptAutoExpandOnScrollTooltip { get { return D365Localization.Get("OptAutoExpandOnScrollTooltip"); } }
		public string OptDefaultPrGroupSidebar { get { return D365Localization.Get("OptDefaultPrGroupSidebar"); } }
		public string OptDefaultPrGroupSidebarTooltip { get { return D365Localization.Get("OptDefaultPrGroupSidebarTooltip"); } }
		public string OptDefaultPrHideUnchanged { get { return D365Localization.Get("OptDefaultPrHideUnchanged"); } }
		public string OptDefaultPrHideUnchangedTooltip { get { return D365Localization.Get("OptDefaultPrHideUnchangedTooltip"); } }
		public string OptEnablePrFullTextSearch { get { return D365Localization.Get("OptEnablePrFullTextSearch"); } }
		public string OptEnablePrFullTextSearchTooltip { get { return D365Localization.Get("OptEnablePrFullTextSearchTooltip"); } }
		public string OptEnablePrKeyboardShortcuts { get { return D365Localization.Get("OptEnablePrKeyboardShortcuts"); } }
		public string OptEnablePrKeyboardShortcutsTooltip { get { return D365Localization.Get("OptEnablePrKeyboardShortcutsTooltip"); } }

		// AI Code Review & Toolbar Polish
		public string BtnAiReview { get { return D365Localization.Get("BtnAiReview"); } }
		public string BtnAiReviewTooltip { get { return D365Localization.Get("BtnAiReviewTooltip"); } }
		public string BtnAiReviewFile { get { return D365Localization.Get("BtnAiReviewFile"); } }
		public string BtnAiReviewFileTooltip { get { return D365Localization.Get("BtnAiReviewFileTooltip"); } }
		public string AiReviewPanelHeader { get { return D365Localization.Get("AiReviewPanelHeader"); } }
		public string AiReviewFilePanelHeader { get { return D365Localization.Get("AiReviewFilePanelHeader"); } }
		public string AiReviewDismissTooltip { get { return D365Localization.Get("AiReviewDismissTooltip"); } }
		public string AiReviewTruncatedNotice { get { return D365Localization.Get("AiReviewTruncatedNotice"); } }
		public string AiReviewNoFindings { get { return D365Localization.Get("AiReviewNoFindings"); } }
		public string BtnAutoExpandScroll { get { return D365Localization.Get("BtnAutoExpandScroll"); } }
		public string BtnAutoExpandScrollTooltip { get { return D365Localization.Get("BtnAutoExpandScrollTooltip"); } }
		public string TooltipClearFilter { get { return D365Localization.Get("TooltipClearFilter"); } }

		// AI Options Tab
		public string OptTabAiReview { get { return D365Localization.Get("OptTabAiReview"); } }
		public string OptGroupAiProvider { get { return D365Localization.Get("OptGroupAiProvider"); } }
		public string OptEnableAiReview { get { return D365Localization.Get("OptEnableAiReview"); } }
		public string OptEnableAiReviewTooltip { get { return D365Localization.Get("OptEnableAiReviewTooltip"); } }
		public string OptAiProvider { get { return D365Localization.Get("OptAiProvider"); } }
		public string OptAiProviderTooltip { get { return D365Localization.Get("OptAiProviderTooltip"); } }
		public string OptAiProviderNone { get { return D365Localization.Get("OptAiProviderNone"); } }
		public string OptAiProviderOpenAi { get { return D365Localization.Get("OptAiProviderOpenAi"); } }
		public string OptAiProviderAzure { get { return D365Localization.Get("OptAiProviderAzure"); } }
		public string OptAiProviderAnthropic { get { return D365Localization.Get("OptAiProviderAnthropic"); } }
		public string OptAiProviderOllama { get { return D365Localization.Get("OptAiProviderOllama"); } }
		public string OptAiEndpointUrl { get { return D365Localization.Get("OptAiEndpointUrl"); } }
		public string OptAiEndpointUrlTooltip { get { return D365Localization.Get("OptAiEndpointUrlTooltip"); } }
		public string OptAiModelName { get { return D365Localization.Get("OptAiModelName"); } }
		public string OptAiModelNameTooltip { get { return D365Localization.Get("OptAiModelNameTooltip"); } }
		public string OptAiAzureDeployment { get { return D365Localization.Get("OptAiAzureDeployment"); } }
		public string OptAiAzureDeploymentTooltip { get { return D365Localization.Get("OptAiAzureDeploymentTooltip"); } }
		public string OptAiAzureApiVersion { get { return D365Localization.Get("OptAiAzureApiVersion"); } }
		public string OptAiAzureApiVersionTooltip { get { return D365Localization.Get("OptAiAzureApiVersionTooltip"); } }
		public string OptGroupAiCredentials { get { return D365Localization.Get("OptGroupAiCredentials"); } }
		public string OptAiApiKeyEnvVar { get { return D365Localization.Get("OptAiApiKeyEnvVar"); } }
		public string OptAiApiKeyEnvVarTooltip { get { return D365Localization.Get("OptAiApiKeyEnvVarTooltip"); } }
		public string OptAiDpapiKey { get { return D365Localization.Get("OptAiDpapiKey"); } }
		public string OptAiDpapiKeyTooltip { get { return D365Localization.Get("OptAiDpapiKeyTooltip"); } }
		public string OptAiSaveKey { get { return D365Localization.Get("OptAiSaveKey"); } }
		public string OptAiClearKey { get { return D365Localization.Get("OptAiClearKey"); } }
		public string OptGroupAiPrompt { get { return D365Localization.Get("OptGroupAiPrompt"); } }
		public string OptAiCustomPrompt { get { return D365Localization.Get("OptAiCustomPrompt"); } }
		public string OptAiCustomPromptTooltip { get { return D365Localization.Get("OptAiCustomPromptTooltip"); } }
		public string OptAiTimeoutSeconds { get { return D365Localization.Get("OptAiTimeoutSeconds"); } }
		public string OptAiTimeoutSecondsTooltip { get { return D365Localization.Get("OptAiTimeoutSecondsTooltip"); } }
		public string OptAiMaxDiffChars { get { return D365Localization.Get("OptAiMaxDiffChars"); } }
		public string OptAiMaxDiffCharsTooltip { get { return D365Localization.Get("OptAiMaxDiffCharsTooltip"); } }

		// About, Feedback & Sub-group Options Strings
		public string OptGroupD365BpEnv { get { return D365Localization.Get("OptGroupD365BpEnv"); } }
		public string OptGroupAboutFeedback { get { return D365Localization.Get("OptGroupAboutFeedback"); } }
		public string OptBtnGitHubRepo { get { return D365Localization.Get("OptBtnGitHubRepo"); } }
		public string OptBtnGitHubRepoTooltip { get { return D365Localization.Get("OptBtnGitHubRepoTooltip"); } }
		public string OptBtnReportIssue { get { return D365Localization.Get("OptBtnReportIssue"); } }
		public string OptBtnReportIssueTooltip { get { return D365Localization.Get("OptBtnReportIssueTooltip"); } }
	}
}
