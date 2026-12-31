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
	}
}
