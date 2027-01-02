using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core.AiReview;
using D365FO.SmartDiff.StructuresAndEnums;
using Microsoft.VisualStudio.Shell;
#if VS2026
using Microsoft.VisualStudio.Utilities.UnifiedSettings;
#endif

namespace D365FO.SmartDiff.Settings
{
	/// <summary>
	/// Bridges Visual Studio 2026's native Unified Settings UI (<c>UnifiedSettings\registration.json</c>)
	/// to <see cref="DiffAllFilesSettings.CurrentSettings"/> with live change subscriptions.
	/// On VS 2022 (or when VS 2026 runs in classic Options mode), this bridge is a safe no-op.
	/// </summary>
	internal static class UnifiedSettingsBridge
	{
#if VS2026
		// Standard VS 2026 service GUID for SVsUnifiedSettingsManager (marker type resides in internal VS interop).
		[Guid("e3684f31-344e-42ea-9047-b620fdc7ac25")]
		private interface SVsUnifiedSettingsManager
		{
		}

		private const string RootPrefix = "d365foSmartDiff.";
		private const string GeneralPrefix = RootPrefix + "general.";
		private const string SmartDiffPrefix = RootPrefix + "smartDiff.";
		private const string PrReviewPrefix = RootPrefix + "prReview.";
		private const string PerformancePrefix = RootPrefix + "performance.";
		private const string DiffToolPrefix = RootPrefix + "diffTool.";
		private const string AiReviewPrefix = RootPrefix + "aiReview.";

		// General
		private const string MonikerCompareModesAvailable = GeneralPrefix + "compareModesAvailable";
		private const string MonikerDefaultCompareMode = GeneralPrefix + "defaultCompareMode";
		private const string MonikerMaxIndividualFiles = GeneralPrefix + "numberOfIndividualFilesToCompareAtATime";
		private const string MonikerUseSameHeaders = GeneralPrefix + "useSameHeadersForCombinedFiles";
		private const string MonikerCompareNewFiles = GeneralPrefix + "compareNewFiles";
		private const string MonikerCompareDeletedFiles = GeneralPrefix + "compareDeletedFiles";
		private const string MonikerInterceptContextMenu = GeneralPrefix + "interceptContextMenuCompare";
		private const string MonikerUiLanguagePreference = GeneralPrefix + "uiLanguagePreference";
		private const string MonikerFileExtensionsToIgnore = GeneralPrefix + "fileExtensionsToIgnore";

		// Smart Diff & Best Practice
		private const string MonikerEnableD365SmartDiff = SmartDiffPrefix + "enableD365SmartDiff";
		private const string MonikerOnlyShowChangedMetadata = SmartDiffPrefix + "onlyShowChangedMetadataProperties";
		private const string MonikerEnableLabelHints = SmartDiffPrefix + "enableLabelHints";
		private const string MonikerEnableStructuredLabelDiff = SmartDiffPrefix + "enableStructuredLabelDiff";
		private const string MonikerEnableMissingLabelTranslation = SmartDiffPrefix + "enableMissingLabelTranslationCheck";
		private const string MonikerEnableD365BpCheck = SmartDiffPrefix + "enableD365BpCheck";
		private const string MonikerSeparateWorkspaceBp = SmartDiffPrefix + "separateWorkspaceBpDiagnostics";
		private const string MonikerBpCheckTimeoutSeconds = SmartDiffPrefix + "bpCheckTimeoutSeconds";
		private const string MonikerPackagesLocalDirOverride = SmartDiffPrefix + "packagesLocalDirectoryOverride";

		// PR Review Preferences
		private const string MonikerDefaultPrLayout = PrReviewPrefix + "defaultLayout";
		private const string MonikerDefaultPrContextLines = PrReviewPrefix + "defaultContextLines";
		private const string MonikerDefaultPrIgnoreWhitespace = PrReviewPrefix + "defaultIgnoreWhitespace";
		private const string MonikerEnableInlineWordDiff = PrReviewPrefix + "enableInlineWordDiff";
		private const string MonikerAutoCollapseFileThreshold = PrReviewPrefix + "autoCollapseFileThreshold";
		private const string MonikerAutoCollapseLineThreshold = PrReviewPrefix + "autoCollapseLineThreshold";
		private const string MonikerAutoExpandOnScroll = PrReviewPrefix + "autoExpandCardsOnScroll";
		private const string MonikerCollapseWhenViewed = PrReviewPrefix + "collapseCardWhenMarkedViewed";
		private const string MonikerDefaultPrGroupSidebar = PrReviewPrefix + "defaultGroupSidebarByType";
		private const string MonikerDefaultPrHideUnchanged = PrReviewPrefix + "defaultHideUnchangedFiles";
		private const string MonikerEnablePrFullTextSearch = PrReviewPrefix + "enableFullTextSearch";
		private const string MonikerEnablePrKeyboardShortcuts = PrReviewPrefix + "enableKeyboardShortcuts";

		// Performance & Parallelism
		private const string MonikerMaxDownloadParseConcurrency = PerformancePrefix + "maxDownloadAndParseConcurrency";
		private const string MonikerMaxBpConcurrency = PerformancePrefix + "maxBpCheckConcurrency";
		private const string MonikerTempCacheRetentionHours = PerformancePrefix + "tempCacheRetentionHours";
		private const string MonikerShowProgressDialog = PerformancePrefix + "showProgressDialog";

		// Diff Tool
		private const string MonikerUseExternalDiffTool = DiffToolPrefix + "useExternalDiffTool";

		// AI Code Review
		private const string MonikerEnableAiCodeReview = AiReviewPrefix + "enableAiCodeReview";
		private const string MonikerAiProvider = AiReviewPrefix + "provider";
		private const string MonikerAiEndpointUrl = AiReviewPrefix + "endpointUrl";
		private const string MonikerAiModelName = AiReviewPrefix + "modelName";
		private const string MonikerAiAzureDeployment = AiReviewPrefix + "azureDeploymentName";
		private const string MonikerAiAzureApiVersion = AiReviewPrefix + "azureApiVersion";
		private const string MonikerAiApiKeyEnvVar = AiReviewPrefix + "apiKeyEnvVar";
		private const string MonikerAiCustomPrompt = AiReviewPrefix + "customPrompt";
		private const string MonikerAiTimeoutSeconds = AiReviewPrefix + "timeoutSeconds";
		private const string MonikerAiMaxDiffChars = AiReviewPrefix + "maxDiffChars";

		private static readonly string[] SubscriptionPatterns = new[]
		{
			"d365foSmartDiff.*",
			"d365foSmartDiff.general.*",
			"d365foSmartDiff.smartDiff.*",
			"d365foSmartDiff.prReview.*",
			"d365foSmartDiff.performance.*",
			"d365foSmartDiff.diffTool.*",
			"d365foSmartDiff.aiReview.*"
		};

		private static readonly object SyncLock = new object();
		private static ISettingsManager _settingsManager;
		private static IDisposable _changeSubscription;
		private static bool _isDisposed;

		public static async Task InitializeAsync(AsyncPackage package, CancellationToken cancellationToken)
		{
			if (package == null)
			{
				return;
			}

			try
			{
				object rawService = await package.GetServiceAsync(typeof(SVsUnifiedSettingsManager));
				var settingsManager = rawService as ISettingsManager;
				if (settingsManager == null)
				{
					return;
				}

				ISettingsReader reader = settingsManager.GetReader();
				if (reader == null)
				{
					return;
				}

				await package.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
				ApplyAllFromReader(reader);

				IDisposable subscription = reader.SubscribeToChanges(
					update => OnUnifiedSettingsChanged(package, reader, update),
					SubscriptionPatterns);

				lock (SyncLock)
				{
					if (_isDisposed)
					{
						subscription?.Dispose();
						return;
					}

					_settingsManager = settingsManager;
					_changeSubscription?.Dispose();
					_changeSubscription = subscription;
				}
			}
			catch
			{
				// Gracefully fall back to classic DialogPage storage if Unified Settings service is unavailable.
			}
		}

		public static void PersistDefaultPrGroupSidebarByType(bool value)
		{
			PersistBoolSetting(MonikerDefaultPrGroupSidebar, value, "Update PR sidebar grouping preference");
		}

		public static void PersistDefaultPrHideUnchangedFiles(bool value)
		{
			PersistBoolSetting(MonikerDefaultPrHideUnchanged, value, "Update PR hide unchanged files preference");
		}

		public static void PersistAutoExpandCardsOnScroll(bool value)
		{
			PersistBoolSetting(MonikerAutoExpandOnScroll, value, "Update PR auto-expand cards on scroll preference");
		}

		private static void PersistBoolSetting(string moniker, bool value, string reason)
		{
			ISettingsManager manager;
			lock (SyncLock)
			{
				if (_isDisposed)
				{
					return;
				}
				manager = _settingsManager;
			}

			if (manager == null)
			{
				return;
			}

			try
			{
				ISettingsWriter writer = manager.GetWriter("D365FO SmartDiff");
				if (writer != null)
				{
					writer.EnqueueChange(moniker, value);
					writer.RequestCommit(reason);
				}
			}
			catch
			{
				// Best-effort write-back; classic DialogPage storage remains updated as fallback.
			}
		}

		public static void Dispose()
		{
			IDisposable toDispose;
			lock (SyncLock)
			{
				_isDisposed = true;
				_settingsManager = null;
				toDispose = _changeSubscription;
				_changeSubscription = null;
			}

			try
			{
				toDispose?.Dispose();
			}
			catch
			{
			}
		}

		private static void OnUnifiedSettingsChanged(AsyncPackage package, ISettingsReader reader, SettingsUpdate update)
		{
			if (package == null || reader == null)
			{
				return;
			}

			ApplyChangesOnUiThreadAsync(package, reader).FireAndForget();
		}

		private static async Task ApplyChangesOnUiThreadAsync(AsyncPackage package, ISettingsReader reader)
		{
			try
			{
				await package.JoinableTaskFactory.SwitchToMainThreadAsync();
				ApplyAllFromReader(reader);
			}
			catch
			{
			}
		}

		private static void ApplyAllFromReader(ISettingsReader reader)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			var target = DiffAllFilesSettings.CurrentSettings;
			if (reader == null || target == null)
			{
				return;
			}

			// General
			if (TryReadValue(reader, MonikerCompareModesAvailable, out string compareModeStr))
			{
				target.CompareModesAvailable = ParseCompareMode(compareModeStr);
			}

			if (TryReadValue(reader, MonikerDefaultCompareMode, out string defaultModeStr))
			{
				target.CompareModeToUse = ParseDefaultCompareMode(defaultModeStr);
			}

			if (TryReadValue(reader, MonikerMaxIndividualFiles, out int maxFiles))
			{
				if (maxFiles < 1) maxFiles = 1;
				if (maxFiles > 9999) maxFiles = 9999;
				target.NumberOfIndividualFilesToCompareAtATime = maxFiles;
			}

			if (TryReadValue(reader, MonikerUseSameHeaders, out bool sameHeaders))
			{
				target.UseSameHeadersForCombinedFiles = sameHeaders;
			}

			if (TryReadValue(reader, MonikerCompareNewFiles, out bool compareNew))
			{
				target.CompareNewFiles = compareNew;
			}

			if (TryReadValue(reader, MonikerCompareDeletedFiles, out bool compareDeleted))
			{
				target.CompareDeletedFiles = compareDeleted;
			}

			if (TryReadValue(reader, MonikerInterceptContextMenu, out bool interceptContextMenu))
			{
				target.InterceptContextMenuCompare = interceptContextMenu;
			}

			if (TryReadValue(reader, MonikerUiLanguagePreference, out string uiLangStr))
			{
				target.UiLanguagePreference = ParseUiLanguagePreference(uiLangStr);
			}

			if (TryReadValue(reader, MonikerFileExtensionsToIgnore, out string ignoredExtensions))
			{
				target.FileExtensionsToIgnore = ignoredExtensions ?? string.Empty;
			}

			// D365 Smart Diff & Best Practice
			if (TryReadValue(reader, MonikerEnableD365SmartDiff, out bool enableSmartDiff))
			{
				target.EnableD365SmartDiff = enableSmartDiff;
			}

			if (TryReadValue(reader, MonikerOnlyShowChangedMetadata, out bool onlyChangedMeta))
			{
				target.OnlyShowChangedMetadataProperties = onlyChangedMeta;
			}

			if (TryReadValue(reader, MonikerEnableLabelHints, out bool enableLabelHints))
			{
				target.EnableLabelHints = enableLabelHints;
			}

			if (TryReadValue(reader, MonikerEnableStructuredLabelDiff, out bool enableStructuredLabelDiff))
			{
				target.EnableStructuredLabelDiff = enableStructuredLabelDiff;
			}

			if (TryReadValue(reader, MonikerEnableMissingLabelTranslation, out bool enableMissingLabelTranslation))
			{
				target.EnableMissingLabelTranslationCheck = enableMissingLabelTranslation;
			}

			if (TryReadValue(reader, MonikerEnableD365BpCheck, out bool enableBp))
			{
				target.EnableD365BpCheck = enableBp;
			}

			if (TryReadValue(reader, MonikerSeparateWorkspaceBp, out bool separateWorkspaceBp))
			{
				target.SeparateWorkspaceBpDiagnostics = separateWorkspaceBp;
			}

			if (TryReadValue(reader, MonikerBpCheckTimeoutSeconds, out int bpTimeout))
			{
				target.BpCheckTimeoutSeconds = bpTimeout;
			}

			if (TryReadValue(reader, MonikerPackagesLocalDirOverride, out string packagesDirOverride))
			{
				target.PackagesLocalDirectoryOverride = packagesDirOverride ?? string.Empty;
			}

			// PR Review Preferences
			if (TryReadValue(reader, MonikerDefaultPrLayout, out string defaultLayoutStr))
			{
				target.DefaultPrDiffLayout = ParsePrLayout(defaultLayoutStr);
			}

			if (TryReadValue(reader, MonikerDefaultPrContextLines, out string defaultContextStr))
			{
				target.DefaultPrContextLines = ParsePrContextLines(defaultContextStr);
			}

			if (TryReadValue(reader, MonikerDefaultPrIgnoreWhitespace, out bool defaultIgnoreWs))
			{
				target.DefaultPrIgnoreWhitespace = defaultIgnoreWs;
			}

			if (TryReadValue(reader, MonikerEnableInlineWordDiff, out bool enableInlineWordDiff))
			{
				target.EnableInlineWordDiff = enableInlineWordDiff;
			}

			if (TryReadValue(reader, MonikerAutoCollapseFileThreshold, out int autoCollapseFiles))
			{
				target.AutoCollapseFileThreshold = autoCollapseFiles;
			}

			if (TryReadValue(reader, MonikerAutoCollapseLineThreshold, out int autoCollapseLines))
			{
				target.AutoCollapseLineThreshold = autoCollapseLines;
			}

			if (TryReadValue(reader, MonikerAutoExpandOnScroll, out bool autoExpandOnScroll))
			{
				target.AutoExpandCardsOnScroll = autoExpandOnScroll;
			}

			if (TryReadValue(reader, MonikerCollapseWhenViewed, out bool collapseWhenViewed))
			{
				target.CollapseCardWhenMarkedViewed = collapseWhenViewed;
			}

			if (TryReadValue(reader, MonikerDefaultPrGroupSidebar, out bool defaultGroupSidebar))
			{
				target.DefaultPrGroupSidebarByType = defaultGroupSidebar;
			}

			if (TryReadValue(reader, MonikerDefaultPrHideUnchanged, out bool defaultHideUnchanged))
			{
				target.DefaultPrHideUnchangedFiles = defaultHideUnchanged;
			}

			if (TryReadValue(reader, MonikerEnablePrFullTextSearch, out bool enablePrFullTextSearch))
			{
				target.EnablePrFullTextSearch = enablePrFullTextSearch;
			}

			if (TryReadValue(reader, MonikerEnablePrKeyboardShortcuts, out bool enablePrKeyboardShortcuts))
			{
				target.EnablePrKeyboardShortcuts = enablePrKeyboardShortcuts;
			}

			// Performance & Parallelism
			if (TryReadValue(reader, MonikerMaxDownloadParseConcurrency, out int maxDownloadConcurrency))
			{
				target.MaxDownloadAndParseConcurrency = maxDownloadConcurrency;
			}

			if (TryReadValue(reader, MonikerMaxBpConcurrency, out int maxBpConcurrency))
			{
				target.MaxBpCheckConcurrency = maxBpConcurrency;
			}

			if (TryReadValue(reader, MonikerTempCacheRetentionHours, out int retentionHours))
			{
				target.TempCacheRetentionHours = retentionHours;
			}

			if (TryReadValue(reader, MonikerShowProgressDialog, out bool showProgressDialog))
			{
				target.ShowProgressDialog = showProgressDialog;
			}

			// Diff Tool
			if (TryReadValue(reader, MonikerUseExternalDiffTool, out bool useExternalDiffTool))
			{
				target.UseExternalDiffTool = useExternalDiffTool;
			}

			// AI Code Review
			if (TryReadValue(reader, MonikerEnableAiCodeReview, out bool enableAiReview))
			{
				target.EnableAiCodeReview = enableAiReview;
			}

			if (TryReadValue(reader, MonikerAiProvider, out string aiProviderStr))
			{
				target.AiReviewProvider = ParseAiProvider(aiProviderStr);
			}

			if (TryReadValue(reader, MonikerAiEndpointUrl, out string aiEndpointUrl))
			{
				target.AiEndpointUrl = aiEndpointUrl ?? string.Empty;
			}

			if (TryReadValue(reader, MonikerAiModelName, out string aiModelName))
			{
				target.AiModelName = aiModelName ?? string.Empty;
			}

			if (TryReadValue(reader, MonikerAiAzureDeployment, out string aiAzureDeployment))
			{
				target.AiAzureDeploymentName = aiAzureDeployment ?? string.Empty;
			}

			if (TryReadValue(reader, MonikerAiAzureApiVersion, out string aiAzureApiVersion))
			{
				target.AiAzureApiVersion = aiAzureApiVersion ?? "2024-10-21";
			}

			if (TryReadValue(reader, MonikerAiApiKeyEnvVar, out string aiApiKeyEnvVar))
			{
				target.AiApiKeyEnvVar = aiApiKeyEnvVar ?? string.Empty;
			}

			if (TryReadValue(reader, MonikerAiCustomPrompt, out string aiCustomPrompt))
			{
				target.AiCustomPrompt = aiCustomPrompt ?? string.Empty;
			}

			if (TryReadValue(reader, MonikerAiTimeoutSeconds, out int aiTimeoutSeconds))
			{
				target.AiReviewTimeoutSeconds = aiTimeoutSeconds;
			}

			if (TryReadValue(reader, MonikerAiMaxDiffChars, out int aiMaxDiffChars))
			{
				target.AiMaxDiffChars = aiMaxDiffChars;
			}

			target.ApplyRuntimeSideEffects();
		}

		private static AiReviewProviderKind ParseAiProvider(string value)
		{
			if (string.Equals(value, "openAiCompatible", StringComparison.OrdinalIgnoreCase))
			{
				return AiReviewProviderKind.OpenAiCompatible;
			}
			if (string.Equals(value, "azureOpenAi", StringComparison.OrdinalIgnoreCase))
			{
				return AiReviewProviderKind.AzureOpenAi;
			}
			if (string.Equals(value, "anthropic", StringComparison.OrdinalIgnoreCase))
			{
				return AiReviewProviderKind.Anthropic;
			}
			if (string.Equals(value, "ollama", StringComparison.OrdinalIgnoreCase))
			{
				return AiReviewProviderKind.Ollama;
			}
			return AiReviewProviderKind.None;
		}

		private static bool TryReadValue<T>(ISettingsReader reader, string moniker, out T value)
		{
			try
			{
				SettingRetrieval<T> retrieval = reader.GetValue<T>(moniker, SettingReadOptions.RequireRegistration);
				if (retrieval.Outcome == SettingRetrievalOutcome.Success)
				{
					value = retrieval.Value;
					return true;
				}
			}
			catch
			{
			}

			value = default(T);
			return false;
		}

		private static CompareModes ParseCompareMode(string value)
		{
			if (string.Equals(value, "individualFiles", StringComparison.OrdinalIgnoreCase))
			{
				return CompareModes.IndividualFiles;
			}

			if (string.Equals(value, "combinedIntoSingleFile", StringComparison.OrdinalIgnoreCase))
			{
				return CompareModes.CombinedIntoSingleFile;
			}

			return CompareModes.AllowUserToChoose;
		}

		private static CompareModes ParseDefaultCompareMode(string value)
		{
			if (string.Equals(value, "individualFiles", StringComparison.OrdinalIgnoreCase))
			{
				return CompareModes.IndividualFiles;
			}

			return CompareModes.CombinedIntoSingleFile;
		}

		private static UiLanguagePreference ParseUiLanguagePreference(string value)
		{
			if (string.Equals(value, "english", StringComparison.OrdinalIgnoreCase))
			{
				return UiLanguagePreference.English;
			}

			if (string.Equals(value, "chinese", StringComparison.OrdinalIgnoreCase))
			{
				return UiLanguagePreference.Chinese;
			}

			if (string.Equals(value, "japanese", StringComparison.OrdinalIgnoreCase))
			{
				return UiLanguagePreference.Japanese;
			}

			return UiLanguagePreference.Auto;
		}

		private static PrDiffLayoutMode ParsePrLayout(string value)
		{
			if (string.Equals(value, "split", StringComparison.OrdinalIgnoreCase))
			{
				return PrDiffLayoutMode.Split;
			}

			return PrDiffLayoutMode.Unified;
		}

		private static int ParsePrContextLines(string value)
		{
			if (string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
			{
				return -1;
			}

			if (int.TryParse(value, out int parsed))
			{
				return DiffAllFilesSettings.NormalizeContextLines(parsed);
			}

			return 3;
		}
#else
		public static Task InitializeAsync(AsyncPackage package, CancellationToken cancellationToken)
		{
			return Task.CompletedTask;
		}

		public static void PersistDefaultPrGroupSidebarByType(bool value)
		{
		}

		public static void PersistDefaultPrHideUnchangedFiles(bool value)
		{
		}

		public static void PersistAutoExpandCardsOnScroll(bool value)
		{
		}

		public static void Dispose()
		{
		}
#endif
	}
}
