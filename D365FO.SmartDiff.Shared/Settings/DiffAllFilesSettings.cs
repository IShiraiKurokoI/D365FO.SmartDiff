using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Core.AiReview;
using D365FO.SmartDiff.DiffAllFilesBaseClasses;
using Microsoft.VisualStudio.Shell;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff.Settings
{
	[ClassInterface(ClassInterfaceType.AutoDual)]
	[Guid("21AC86A3-2BAD-4364-B967-AD3EF09F8179")]
	public class DiffAllFilesSettings : UIElementDialogPage, INotifyPropertyChanged
	{
		#region Notify Property Changed
		/// <summary>
		/// Inherited event from INotifyPropertyChanged.
		/// </summary>
		public event PropertyChangedEventHandler PropertyChanged;

		/// <summary>
		/// Fires the PropertyChanged event of INotifyPropertyChanged with the given property name.
		/// </summary>
		/// <param name="propertyName">The name of the property to fire the event against</param>
		public void NotifyPropertyChanged(string propertyName)
		{
			if (PropertyChanged != null)
				PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
		}
		#endregion

		/// <summary>
		/// Gets or sets the Current Settings of the package.
		/// </summary>
		public static DiffAllFilesSettings CurrentSettings { get { return _currentSettings; } set { _currentSettings = value; CurrentSettingsChanged(null, System.EventArgs.Empty); } }
		private static DiffAllFilesSettings _currentSettings = new DiffAllFilesSettings();

		/// <summary>
		/// Fires when the Current Settings instance is changed.
		/// </summary>
		public static event System.EventHandler CurrentSettingsChanged = delegate { }; 

		/// <summary>
		/// Initializes a new instance of the <see cref="DiffAllFilesSettings"/> class.
		/// </summary>
		public DiffAllFilesSettings()
		{
			// Initialize Global Settings.
			ResetGlobalSettings();

			// Initialize default Per-Window Settings.
			PendingChangesCompareVersionValue = CompareVersion.WorkspaceVersion.Value;
			ChangesetDetailsCompareVersionValue = CompareVersion.PreviousVersion.Value;
			ShelvesetDetailsCompareVersionValue = CompareVersion.UnmodifiedVersion.Value;
			CodeReviewDetailsCompareVersionValue = CompareVersion.UnmodifiedVersion.Value;
			FindShelvesetsCompareVersionValue = CompareVersion.UnmodifiedVersion.Value;

			// Mark that the class has been initialized, so any changes made from here on can be saved.
			_isInitialized = true;
		}
		private bool _isInitialized = false;

		#region Global Extension Settings

		/// <summary>
		/// Resets all of the extensions Global settings to their default values.
		/// </summary>
		private void ResetGlobalSettings()
		{
			// Specify the default values for all of the properties.
			FileExtensionsToIgnoreList = new List<string>() 
				{ 
					"dll", "exe", "pdb", "pfx", "snk",								// Common binary code formats.
					"bmp", "gif", "jpg", "jpeg", "png", "raw", "tif", "tiff",		// Common image formats.
					"7z", "bin", "cab", "gz", "img", "iso", "jar", "nupkg", "rar", "tar", "zip"	// Common archive formats.
				};
			CompareFilesNotChanged = true;
			CompareNewFiles = true;
			CompareDeletedFiles = true;
			NumberOfIndividualFilesToCompareAtATime = 1;
			CompareModesAvailable = CompareModes.AllowUserToChoose;
			CompareModeToUse = CompareModes.CombinedIntoSingleFile;
			UseSameHeadersForCombinedFiles = false;
			InterceptContextMenuCompare = true;
			UiLanguagePreference = UiLanguagePreference.Auto;

			// D365 F&O Smart Diff defaults
			EnableD365SmartDiff = true;
			OnlyShowChangedMetadataProperties = true;
			EnableLabelHints = true;
			EnableStructuredLabelDiff = true;
			EnableMissingLabelTranslationCheck = false;
			EnableD365BpCheck = false;
			SeparateWorkspaceBpDiagnostics = true;
			BpCheckTimeoutSeconds = 45;
			PackagesLocalDirectoryOverride = string.Empty;

			// PR Review window defaults
			DefaultPrDiffLayout = PrDiffLayoutMode.Unified;
			DefaultPrContextLines = 3;
			DefaultPrIgnoreWhitespace = false;
			EnableInlineWordDiff = true;
			AutoCollapseFileThreshold = 15;
			AutoCollapseLineThreshold = 350;
			AutoExpandCardsOnScroll = true;
			CollapseCardWhenMarkedViewed = true;
			DefaultPrGroupSidebarByType = false;
			DefaultPrHideUnchangedFiles = false;
			EnablePrFullTextSearch = true;
			EnablePrKeyboardShortcuts = true;

			// Performance & parallelism defaults
			MaxDownloadAndParseConcurrency = 4;
			MaxBpCheckConcurrency = 3;
			TempCacheRetentionHours = 24;
			ShowProgressDialog = true;

			// External diff tool default
			UseExternalDiffTool = true;

			// AI Code Review defaults (strictly opt-in; zero outbound requests unless enabled & configured)
			EnableAiCodeReview = false;
			AiReviewProvider = AiReviewProviderKind.None;
			AiEndpointUrl = string.Empty;
			AiModelName = string.Empty;
			AiAzureDeploymentName = string.Empty;
			AiAzureApiVersion = "2024-10-21";
			AiApiKeyEnvVar = string.Empty;
			AiCustomPrompt = string.Empty;
			AiReviewTimeoutSeconds = 90;
			AiMaxDiffChars = 48000;
		}

		/// <summary>
		/// Enable D365 F&amp;O smart XML parsing (X++ extraction &amp; metadata diff). Default: true.
		/// </summary>
		public bool EnableD365SmartDiff
		{
			get { return _enableD365SmartDiff; }
			set { _enableD365SmartDiff = value; NotifyPropertyChanged(nameof(EnableD365SmartDiff)); }
		}
		private bool _enableD365SmartDiff = true;

		/// <summary>
		/// Only show metadata properties that differ between source and target. Default: true.
		/// </summary>
		public bool OnlyShowChangedMetadataProperties
		{
			get { return _onlyShowChangedMetadataProperties; }
			set { _onlyShowChangedMetadataProperties = value; NotifyPropertyChanged(nameof(OnlyShowChangedMetadataProperties)); }
		}
		private bool _onlyShowChangedMetadataProperties = true;

		/// <summary>
		/// Resolve and display inline D365 label hints (@Model:LabelId / @SYS12345). Default: true.
		/// </summary>
		public bool EnableLabelHints
		{
			get { return _enableLabelHints; }
			set { _enableLabelHints = value; NotifyPropertyChanged(nameof(EnableLabelHints)); }
		}
		private bool _enableLabelHints = true;

		/// <summary>
		/// Enable Best Practice (BP) checks during diff preprocessing. Default: false.
		/// </summary>
		public bool EnableD365BpCheck
		{
			get { return _enableD365BpCheck; }
			set { _enableD365BpCheck = value; NotifyPropertyChanged(nameof(EnableD365BpCheck)); }
		}
		private bool _enableD365BpCheck = false;

		/// <summary>
		/// Timeout in seconds when invoking out-of-process xppbp.exe (5-300). Default: 45.
		/// </summary>
		public int BpCheckTimeoutSeconds
		{
			get { return _bpCheckTimeoutSeconds; }
			set
			{
				_bpCheckTimeoutSeconds = Clamp(value, 5, 300);
				NotifyPropertyChanged(nameof(BpCheckTimeoutSeconds));
			}
		}
		private int _bpCheckTimeoutSeconds = 45;

		/// <summary>
		/// Optional custom PackagesLocalDirectory path override. Leave blank to auto-detect via SERVICEDRIVE.
		/// </summary>
		public string PackagesLocalDirectoryOverride
		{
			get { return _packagesLocalDirectoryOverride; }
			set
			{
				string normalized = (value ?? string.Empty).Trim();
				if (!string.Equals(_packagesLocalDirectoryOverride, normalized, StringComparison.Ordinal))
				{
					_packagesLocalDirectoryOverride = normalized;
					NotifyPropertyChanged(nameof(PackagesLocalDirectoryOverride));
					if (_isInitialized)
					{
						ApplyPackagesLocalDirectoryOverride();
					}
				}
			}
		}
		private string _packagesLocalDirectoryOverride = string.Empty;

		/// <summary>
		/// Intercept Team Explorer TFVC right-click Compare menus for D365 XML files. Default: true.
		/// </summary>
		public bool InterceptContextMenuCompare
		{
			get { return _interceptContextMenuCompare; }
			set { _interceptContextMenuCompare = value; NotifyPropertyChanged(nameof(InterceptContextMenuCompare)); }
		}
		private bool _interceptContextMenuCompare = true;

		/// <summary>
		/// Preferred UI &amp; D365 label resolution language. Default: Auto (follow Visual Studio).
		/// </summary>
		public UiLanguagePreference UiLanguagePreference
		{
			get { return _uiLanguagePreference; }
			set
			{
				if (_uiLanguagePreference != value)
				{
					_uiLanguagePreference = value;
					NotifyPropertyChanged(nameof(UiLanguagePreference));
					if (_isInitialized)
					{
						UiStrings.ApplyLanguagePreference(_uiLanguagePreference);
					}
				}
			}
		}
		private UiLanguagePreference _uiLanguagePreference = UiLanguagePreference.Auto;

		/// <summary>
		/// Default layout (Unified or Split) when opening the PR Review window. Default: Unified.
		/// </summary>
		public PrDiffLayoutMode DefaultPrDiffLayout
		{
			get { return _defaultPrDiffLayout; }
			set { _defaultPrDiffLayout = value; NotifyPropertyChanged(nameof(DefaultPrDiffLayout)); }
		}
		private PrDiffLayoutMode _defaultPrDiffLayout = PrDiffLayoutMode.Unified;

		/// <summary>
		/// Default number of unchanged context lines around each diff hunk in PR Review (3, 5, 10, or -1 for all). Default: 3.
		/// </summary>
		public int DefaultPrContextLines
		{
			get { return _defaultPrContextLines; }
			set
			{
				_defaultPrContextLines = NormalizeContextLines(value);
				NotifyPropertyChanged(nameof(DefaultPrContextLines));
			}
		}
		private int _defaultPrContextLines = 3;

		/// <summary>
		/// Ignore indentation and extra whitespace changes by default in PR Review. Default: false.
		/// </summary>
		public bool DefaultPrIgnoreWhitespace
		{
			get { return _defaultPrIgnoreWhitespace; }
			set { _defaultPrIgnoreWhitespace = value; NotifyPropertyChanged(nameof(DefaultPrIgnoreWhitespace)); }
		}
		private bool _defaultPrIgnoreWhitespace = false;

		/// <summary>
		/// Highlight intra-line word/token changes inside modified code lines. Default: true.
		/// </summary>
		public bool EnableInlineWordDiff
		{
			get { return _enableInlineWordDiff; }
			set { _enableInlineWordDiff = value; NotifyPropertyChanged(nameof(EnableInlineWordDiff)); }
		}
		private bool _enableInlineWordDiff = true;

		/// <summary>
		/// When a PR Review session has more than this many files, auto-collapse extra file cards (1-500). Default: 15.
		/// </summary>
		public int AutoCollapseFileThreshold
		{
			get { return _autoCollapseFileThreshold; }
			set
			{
				_autoCollapseFileThreshold = Clamp(value, 1, 500);
				NotifyPropertyChanged(nameof(AutoCollapseFileThreshold));
			}
		}
		private int _autoCollapseFileThreshold = 15;

		/// <summary>
		/// Auto-collapse an individual file card in PR Review when its added + removed lines exceed this threshold (50-10000). Default: 350.
		/// </summary>
		public int AutoCollapseLineThreshold
		{
			get { return _autoCollapseLineThreshold; }
			set
			{
				_autoCollapseLineThreshold = Clamp(value, 50, 10000);
				NotifyPropertyChanged(nameof(AutoCollapseLineThreshold));
			}
		}
		private int _autoCollapseLineThreshold = 350;

		/// <summary>
		/// Automatically collapse a file card in PR Review when checked as Viewed. Default: true.
		/// </summary>
		public bool CollapseCardWhenMarkedViewed
		{
			get { return _collapseCardWhenMarkedViewed; }
			set { _collapseCardWhenMarkedViewed = value; NotifyPropertyChanged(nameof(CollapseCardWhenMarkedViewed)); }
		}
		private bool _collapseCardWhenMarkedViewed = true;

		/// <summary>
		/// Maximum parallel workers for TFVC file download and XML/X++ preprocessing in PR Review mode (1-16). Default: 4.
		/// </summary>
		public int MaxDownloadAndParseConcurrency
		{
			get { return _maxDownloadAndParseConcurrency; }
			set
			{
				_maxDownloadAndParseConcurrency = Clamp(value, 1, 16);
				NotifyPropertyChanged(nameof(MaxDownloadAndParseConcurrency));
			}
		}
		private int _maxDownloadAndParseConcurrency = 4;

		/// <summary>
		/// Maximum parallel workers for on-demand Best Practice (BP) checks in PR Review (1-8). Default: 3.
		/// </summary>
		public int MaxBpCheckConcurrency
		{
			get { return _maxBpCheckConcurrency; }
			set
			{
				_maxBpCheckConcurrency = Clamp(value, 1, 8);
				NotifyPropertyChanged(nameof(MaxBpCheckConcurrency));
			}
		}
		private int _maxBpCheckConcurrency = 3;

		/// <summary>
		/// Hours to retain orphaned temporary diff cache folders before startup cleanup (1-720). Default: 24.
		/// </summary>
		public int TempCacheRetentionHours
		{
			get { return _tempCacheRetentionHours; }
			set
			{
				_tempCacheRetentionHours = Clamp(value, 1, 720);
				NotifyPropertyChanged(nameof(TempCacheRetentionHours));
			}
		}
		private int _tempCacheRetentionHours = 24;

		/// <summary>
		/// Show native Visual Studio progress/cancel dialog during multi-file comparisons. Default: true.
		/// </summary>
		public bool ShowProgressDialog
		{
			get { return _showProgressDialog; }
			set { _showProgressDialog = value; NotifyPropertyChanged(nameof(ShowProgressDialog)); }
		}
		private bool _showProgressDialog = true;

		/// <summary>
		/// Use TFVC-configured external diff tools when available; if false, always use Visual Studio's built-in diff viewer. Default: true.
		/// </summary>
		public bool UseExternalDiffTool
		{
			get { return _useExternalDiffTool; }
			set { _useExternalDiffTool = value; NotifyPropertyChanged(nameof(UseExternalDiffTool)); }
		}
		private bool _useExternalDiffTool = true;

		/// <summary>
		/// Parse D365 .label.txt files into a key-aligned structured diff table. Default: true.
		/// </summary>
		public bool EnableStructuredLabelDiff
		{
			get { return _enableStructuredLabelDiff; }
			set { _enableStructuredLabelDiff = value; NotifyPropertyChanged(nameof(EnableStructuredLabelDiff)); }
		}
		private bool _enableStructuredLabelDiff = true;

		/// <summary>
		/// Warn when an added or modified label ID is missing in sibling culture .label.txt files. Default: false.
		/// </summary>
		public bool EnableMissingLabelTranslationCheck
		{
			get { return _enableMissingLabelTranslationCheck; }
			set { _enableMissingLabelTranslationCheck = value; NotifyPropertyChanged(nameof(EnableMissingLabelTranslationCheck)); }
		}
		private bool _enableMissingLabelTranslationCheck = false;

		/// <summary>
		/// Separate symmetric StaticBP delta (+ New / - Fixed) from local xppbp.exe workspace diagnostics. Default: true.
		/// </summary>
		public bool SeparateWorkspaceBpDiagnostics
		{
			get { return _separateWorkspaceBpDiagnostics; }
			set { _separateWorkspaceBpDiagnostics = value; NotifyPropertyChanged(nameof(SeparateWorkspaceBpDiagnostics)); }
		}
		private bool _separateWorkspaceBpDiagnostics = true;

		/// <summary>
		/// Automatically expand auto-collapsed file cards when the user scrolls down to them. Default: true.
		/// </summary>
		public bool AutoExpandCardsOnScroll
		{
			get { return _autoExpandCardsOnScroll; }
			set { _autoExpandCardsOnScroll = value; NotifyPropertyChanged(nameof(AutoExpandCardsOnScroll)); }
		}
		private bool _autoExpandCardsOnScroll = true;

		/// <summary>
		/// Group PR Review sidebar files by D365 object type by default. Default: false.
		/// </summary>
		public bool DefaultPrGroupSidebarByType
		{
			get { return _defaultPrGroupSidebarByType; }
			set { _defaultPrGroupSidebarByType = value; NotifyPropertyChanged(nameof(DefaultPrGroupSidebarByType)); }
		}
		private bool _defaultPrGroupSidebarByType = false;

		/// <summary>
		/// Hide files with no effective changes by default in PR Review. Default: false.
		/// </summary>
		public bool DefaultPrHideUnchangedFiles
		{
			get { return _defaultPrHideUnchangedFiles; }
			set { _defaultPrHideUnchangedFiles = value; NotifyPropertyChanged(nameof(DefaultPrHideUnchangedFiles)); }
		}
		private bool _defaultPrHideUnchangedFiles = false;

		/// <summary>
		/// Updates and persists <see cref="DefaultPrGroupSidebarByType"/> immediately when toggled from the PR Review UI.
		/// Syncs to both classic DialogPage storage (VS 2022 / VS 2026) and VS 2026 Unified Settings.
		/// </summary>
		public void SetAndPersistPrGroupSidebarByType(bool value)
		{
			if (_defaultPrGroupSidebarByType == value)
			{
				return;
			}

			DefaultPrGroupSidebarByType = value;
			try
			{
				SaveSettingsToStorage();
			}
			catch
			{
			}
			UnifiedSettingsBridge.PersistDefaultPrGroupSidebarByType(value);
		}

		/// <summary>
		/// Updates and persists <see cref="DefaultPrHideUnchangedFiles"/> immediately when toggled from the PR Review UI.
		/// Syncs to both classic DialogPage storage (VS 2022 / VS 2026) and VS 2026 Unified Settings.
		/// </summary>
		public void SetAndPersistPrHideUnchangedFiles(bool value)
		{
			if (_defaultPrHideUnchangedFiles == value)
			{
				return;
			}

			DefaultPrHideUnchangedFiles = value;
			try
			{
				SaveSettingsToStorage();
			}
			catch
			{
			}
			UnifiedSettingsBridge.PersistDefaultPrHideUnchangedFiles(value);
		}

		/// <summary>
		/// Include changed code lines, metadata values, XPaths, and label entries in PR Review search by default. Default: true.
		/// </summary>
		public bool EnablePrFullTextSearch
		{
			get { return _enablePrFullTextSearch; }
			set { _enablePrFullTextSearch = value; NotifyPropertyChanged(nameof(EnablePrFullTextSearch)); }
		}
		private bool _enablePrFullTextSearch = true;

		/// <summary>
		/// Enable PR Review single-key navigation shortcuts (J/K, N/P, V, Ctrl+F). Default: true.
		/// </summary>
		public bool EnablePrKeyboardShortcuts
		{
			get { return _enablePrKeyboardShortcuts; }
			set { _enablePrKeyboardShortcuts = value; NotifyPropertyChanged(nameof(EnablePrKeyboardShortcuts)); }
		}
		private bool _enablePrKeyboardShortcuts = true;

		/// <summary>
		/// Updates and persists <see cref="AutoExpandCardsOnScroll"/> immediately when toggled from the PR Review UI.
		/// Syncs to both classic DialogPage storage (VS 2022 / VS 2026) and VS 2026 Unified Settings.
		/// </summary>
		public void SetAndPersistAutoExpandCardsOnScroll(bool value)
		{
			if (_autoExpandCardsOnScroll == value)
			{
				return;
			}

			AutoExpandCardsOnScroll = value;
			try
			{
				SaveSettingsToStorage();
			}
			catch
			{
			}
			UnifiedSettingsBridge.PersistAutoExpandCardsOnScroll(value);
		}

		/// <summary>
		/// Opt-in switch for one-click AI Code Review inside the PR Review window. Default: false (zero outbound calls).
		/// </summary>
		public bool EnableAiCodeReview
		{
			get { return _enableAiCodeReview; }
			set
			{
				_enableAiCodeReview = value;
				NotifyPropertyChanged(nameof(EnableAiCodeReview));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private bool _enableAiCodeReview = false;

		/// <summary>
		/// Selected AI Code Review provider backend. Default: None.
		/// </summary>
		public AiReviewProviderKind AiReviewProvider
		{
			get { return _aiReviewProvider; }
			set
			{
				_aiReviewProvider = value;
				NotifyPropertyChanged(nameof(AiReviewProvider));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private AiReviewProviderKind _aiReviewProvider = AiReviewProviderKind.None;

		/// <summary>
		/// Base endpoint URL for the configured AI provider.
		/// </summary>
		public string AiEndpointUrl
		{
			get { return _aiEndpointUrl; }
			set
			{
				_aiEndpointUrl = value ?? string.Empty;
				NotifyPropertyChanged(nameof(AiEndpointUrl));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private string _aiEndpointUrl = string.Empty;

		/// <summary>
		/// Model name (e.g. gpt-4o, claude-sonnet-4-20250514, qwen2.5-coder:14b).
		/// </summary>
		public string AiModelName
		{
			get { return _aiModelName; }
			set
			{
				_aiModelName = value ?? string.Empty;
				NotifyPropertyChanged(nameof(AiModelName));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private string _aiModelName = string.Empty;

		/// <summary>
		/// Azure OpenAI deployment name (used when <see cref="AiReviewProvider"/> is <see cref="AiReviewProviderKind.AzureOpenAi"/>).
		/// </summary>
		public string AiAzureDeploymentName
		{
			get { return _aiAzureDeploymentName; }
			set
			{
				_aiAzureDeploymentName = value ?? string.Empty;
				NotifyPropertyChanged(nameof(AiAzureDeploymentName));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private string _aiAzureDeploymentName = string.Empty;

		/// <summary>
		/// Azure OpenAI api-version query parameter. Default: 2024-10-21.
		/// </summary>
		public string AiAzureApiVersion
		{
			get { return _aiAzureApiVersion; }
			set
			{
				_aiAzureApiVersion = string.IsNullOrWhiteSpace(value) ? "2024-10-21" : value.Trim();
				NotifyPropertyChanged(nameof(AiAzureApiVersion));
			}
		}
		private string _aiAzureApiVersion = "2024-10-21";

		/// <summary>
		/// Name of an environment variable storing the AI API key (checked first before local DPAPI store).
		/// </summary>
		public string AiApiKeyEnvVar
		{
			get { return _aiApiKeyEnvVar; }
			set
			{
				_aiApiKeyEnvVar = value ?? string.Empty;
				NotifyPropertyChanged(nameof(AiApiKeyEnvVar));
				NotifyPropertyChanged(nameof(IsAiReviewReady));
			}
		}
		private string _aiApiKeyEnvVar = string.Empty;

		/// <summary>
		/// Optional team-specific review instructions appended to the AI system prompt.
		/// </summary>
		public string AiCustomPrompt
		{
			get { return _aiCustomPrompt; }
			set
			{
				_aiCustomPrompt = value ?? string.Empty;
				NotifyPropertyChanged(nameof(AiCustomPrompt));
			}
		}
		private string _aiCustomPrompt = string.Empty;

		/// <summary>
		/// HTTP request timeout in seconds for AI code review (15-300, default: 90).
		/// </summary>
		public int AiReviewTimeoutSeconds
		{
			get { return _aiReviewTimeoutSeconds; }
			set
			{
				_aiReviewTimeoutSeconds = Clamp(value, 15, 300);
				NotifyPropertyChanged(nameof(AiReviewTimeoutSeconds));
			}
		}
		private int _aiReviewTimeoutSeconds = 90;

		/// <summary>
		/// Maximum diff characters sent per AI review request (4000-200000, default: 48000).
		/// </summary>
		public int AiMaxDiffChars
		{
			get { return _aiMaxDiffChars; }
			set
			{
				_aiMaxDiffChars = Clamp(value, 4000, 200000);
				NotifyPropertyChanged(nameof(AiMaxDiffChars));
			}
		}
		private int _aiMaxDiffChars = 48000;

		/// <summary>
		/// True only when AI Code Review is explicitly enabled and all required provider fields + credentials are ready.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public bool IsAiReviewReady
		{
			get { return CreateAiReviewConfiguration().IsConfigured(); }
		}

		public void NotifyAiReviewConfigurationChanged()
		{
			NotifyPropertyChanged(nameof(IsAiReviewReady));
		}

		public AiReviewConfiguration CreateAiReviewConfiguration()
		{
			return new AiReviewConfiguration
			{
				Enabled = this.EnableAiCodeReview,
				Provider = this.AiReviewProvider,
				EndpointUrl = this.AiEndpointUrl,
				ModelName = this.AiModelName,
				AzureDeploymentName = this.AiAzureDeploymentName,
				AzureApiVersion = this.AiAzureApiVersion,
				ApiKey = AiSecretStore.ResolveEffectiveApiKey(this.AiApiKeyEnvVar),
				CustomSystemPrompt = this.AiCustomPrompt,
				TimeoutSeconds = this.AiReviewTimeoutSeconds,
				MaxDiffChars = this.AiMaxDiffChars
			};
		}

		/// <summary>
		/// Creates an immutable snapshot of D365 smart diff options for the preprocessing pipeline.
		/// </summary>
		public D365DiffOptions CreateD365DiffOptions()
		{
			return new D365DiffOptions
			{
				EnableSmartDiff = this.EnableD365SmartDiff,
				OnlyShowChangedMetadataProperties = this.OnlyShowChangedMetadataProperties,
				EnableLabelHints = this.EnableLabelHints,
				EnableStructuredLabelDiff = this.EnableStructuredLabelDiff,
				EnableMissingLabelTranslationCheck = this.EnableMissingLabelTranslationCheck,
				EnableBpCheck = this.EnableD365BpCheck,
				SeparateWorkspaceBpDiagnostics = this.SeparateWorkspaceBpDiagnostics,
				BpCheckTimeoutSeconds = this.BpCheckTimeoutSeconds,
				IgnoreWhitespace = this.DefaultPrIgnoreWhitespace,
				EnableInlineWordDiff = this.EnableInlineWordDiff,
				PackagesLocalDirectoryOverride = this.PackagesLocalDirectoryOverride
			};
		}

		/// <summary>
		/// Applies runtime side effects (custom PackagesLocalDirectory &amp; UI language preference) immediately.
		/// </summary>
		public void ApplyRuntimeSideEffects()
		{
			ApplyPackagesLocalDirectoryOverride();
			UiStrings.ApplyLanguagePreference(this.UiLanguagePreference);
		}

		private void ApplyPackagesLocalDirectoryOverride()
		{
			string previous = D365EnvironmentLocator.CustomPackagesLocalDirectory;
			string next = (_packagesLocalDirectoryOverride ?? string.Empty).Trim().Trim('"');
			if (!string.Equals(previous, next, StringComparison.OrdinalIgnoreCase))
			{
				D365EnvironmentLocator.CustomPackagesLocalDirectory = next;
				D365LabelResolver.ClearAllCaches();
			}
		}

		internal static int NormalizeContextLines(int value)
		{
			if (value <= 0)
			{
				return -1;
			}
			if (value <= 4)
			{
				return 3;
			}
			if (value <= 7)
			{
				return 5;
			}
			return 10;
		}

		private static int Clamp(int value, int min, int max)
		{
			if (value < min) return min;
			if (value > max) return max;
			return value;
		}

		/// <summary>
		/// Get / Set if new files being added to source control should be compared.
		/// </summary>
		public bool CompareNewFiles { get { return _compareNewFiles; } set { _compareNewFiles = value; NotifyPropertyChanged(nameof(CompareNewFiles)); } }
		private bool _compareNewFiles = false;

		/// <summary>
		/// Get / Set if files being deleted from source control should be compared.
		/// </summary>
		public bool CompareDeletedFiles { get { return _compareDeletedFiles; } set { _compareDeletedFiles = value; NotifyPropertyChanged(nameof(CompareDeletedFiles)); } }
		private bool _compareDeletedFiles = false;

		/// <summary>
		/// Get / Set if files whose contents have not been changed should be compared.
		/// </summary>
		public bool CompareFilesNotChanged { get { return _compareFilesNotChanged; } set { _compareFilesNotChanged = value; NotifyPropertyChanged(nameof(CompareFilesNotChanged)); } }
		private bool _compareFilesNotChanged = false;

		/// <summary>
		/// Get / Set the number of files to compare at a time when using Individual File Compare Mode.
		/// </summary>
		public int NumberOfIndividualFilesToCompareAtATime
		{
			get { return _numberOfIndividualFilesToCompareAtATime; }
			set
			{
				_numberOfIndividualFilesToCompareAtATime = value;
				NotifyPropertyChanged(nameof(NumberOfIndividualFilesToCompareAtATime));
			}
		}
		private int _numberOfIndividualFilesToCompareAtATime = 1;

		/// <summary>
		/// Get / Set the list of file extensions to not compare.
		/// </summary>
		public List<string> FileExtensionsToIgnoreList
		{
			get { return _fileExtensionsToIgnoreList; }
			set
			{
				_fileExtensionsToIgnoreList = value;
				NotifyPropertyChanged(nameof(FileExtensionsToIgnoreList));
				NotifyPropertyChanged(nameof(FileExtensionsToIgnore));
			}
		}
		private List<string> _fileExtensionsToIgnoreList = new List<string>();

		/// <summary>
		/// Get / Set the list of file extensions to ignore as a comma separated string.
		/// </summary>
		public string FileExtensionsToIgnore
		{
			get { return string.Join(",", FileExtensionsToIgnoreList.ToArray()); }
			set
			{
				// Set the values in the list to the given values, separating them by comma, trimming whitespace, and removing duplicates.
				FileExtensionsToIgnoreList.Clear();
				if (value != null)
					FileExtensionsToIgnoreList = value.Split(',').Select(s => s.Trim()).Distinct().ToList();

				// Remove any empty entries (i.e. the string ended with a comma).
				FileExtensionsToIgnoreList.RemoveAll(string.IsNullOrWhiteSpace);
			}
		}

		/// <summary>
		/// Get / Set the available Compare Modes that may be used compare files.
		/// <para>This should not be used to decide which compare mode to use; instead use the CompareModeToUse property.</para>
		/// </summary>
		public CompareModes CompareModesAvailable
		{
			get { return _compareModesAvailable; }
			set
			{
				_compareModesAvailable = value;
				NotifyPropertyChanged(nameof(CompareModesAvailable));
				NotifyPropertyChanged(nameof(CompareModeToUse));
			}
		}
		private CompareModes _compareModesAvailable = CompareModes.AllowUserToChoose;

		/// <summary>
		/// Get / Set the Compare Mode to use to compare files, based on which ones are Available and which one was used last time.
		/// </summary>
		public CompareModes CompareModeToUse
		{
			get
			{
				if (CompareModesAvailable == CompareModes.AllowUserToChoose) return _compareModeToUse;
				else return CompareModesAvailable;
			}
			set { _compareModeToUse = value; NotifyPropertyChanged(nameof(CompareModeToUse)); }
		}
		private CompareModes _compareModeToUse = CompareModes.CombinedIntoSingleFile;

		/// <summary>
		/// If true, the file headers placed in the Combined files will be the same when in the CombinedIntoSingleFile Compare Mode.
		/// </summary>
		public bool UseSameHeadersForCombinedFiles { get { return _useSameHeadersForCombinedFiles; } set { _useSameHeadersForCombinedFiles = value; NotifyPropertyChanged(nameof(UseSameHeadersForCombinedFiles)); } }
		private bool _useSameHeadersForCombinedFiles = false;

		#endregion

		#region Per-Window Settings

		// Any time a change is made to a Per-Window setting we save the changes immediately, so that we can always restore these settings with the values they had last.
		// This should work properly since the Tools -> Options window is modal, so Global and Per-Window settings cannot be modified at the same time.

		// We have to use CompareVersion.Values because CompareVersion is a class, which the DialogPage does not know how to save, so we save the int enum value instead.

		/// <summary>
		/// The version to compare against when in the Pending Changes window.
		/// </summary>
		public CompareVersion.Values PendingChangesCompareVersionValue
		{
			get { return _pendingChangesCompareVersionValue; }
			set { _pendingChangesCompareVersionValue = value; NotifyPropertyChanged(nameof(PendingChangesCompareVersionValue)); NotifyPropertyChanged(nameof(PendingChangesCompareVersion)); }
		}
		private CompareVersion.Values _pendingChangesCompareVersionValue = CompareVersion.Values.WorkspaceVersion;
		
		public CompareVersion PendingChangesCompareVersion
		{
			get { return CompareVersion.GetCompareVersionFromValue(PendingChangesCompareVersionValue); }
			set { PendingChangesCompareVersionValue = value.Value; SaveSettingsToStorage(); }
		}

		/// <summary>
		/// The version to compare against when in the Changeset Details window.
		/// </summary>
		public CompareVersion.Values ChangesetDetailsCompareVersionValue
		{
			get { return _changesetDetailsCompareVersionValue; }
			set { _changesetDetailsCompareVersionValue = value; NotifyPropertyChanged(nameof(ChangesetDetailsCompareVersionValue)); NotifyPropertyChanged(nameof(ChangesetDetailsCompareVersion)); }
		}
		private CompareVersion.Values _changesetDetailsCompareVersionValue = CompareVersion.Values.PreviousVersion;

		public CompareVersion ChangesetDetailsCompareVersion
		{
			get { return CompareVersion.GetCompareVersionFromValue(ChangesetDetailsCompareVersionValue); }
			set { ChangesetDetailsCompareVersionValue = value.Value; SaveSettingsToStorage(); }
		}

		/// <summary>
		/// The version to compare against when in the Shelveset Details window.
		/// </summary>
		public CompareVersion.Values ShelvesetDetailsCompareVersionValue
		{
			get { return _shelvesetDetailsCompareVersionValue; }
			set { _shelvesetDetailsCompareVersionValue = value; NotifyPropertyChanged(nameof(ShelvesetDetailsCompareVersionValue)); NotifyPropertyChanged(nameof(ShelvesetDetailsCompareVersion)); }
		}
		private CompareVersion.Values _shelvesetDetailsCompareVersionValue = CompareVersion.Values.UnmodifiedVersion;

		public CompareVersion ShelvesetDetailsCompareVersion
		{
			get { return CompareVersion.GetCompareVersionFromValue(ShelvesetDetailsCompareVersionValue); }
			set { ShelvesetDetailsCompareVersionValue = value.Value; SaveSettingsToStorage(); }
		}

		/// <summary>
		/// The version to compare against when in the Code Review Details window.
		/// </summary>
		public CompareVersion.Values CodeReviewDetailsCompareVersionValue
		{
			get { return _codeReviewDetailsCompareVersionValue; }
			set { _codeReviewDetailsCompareVersionValue = value; NotifyPropertyChanged(nameof(CodeReviewDetailsCompareVersionValue)); NotifyPropertyChanged(nameof(CodeReviewDetailsCompareVersion)); }
		}
		private CompareVersion.Values _codeReviewDetailsCompareVersionValue = CompareVersion.Values.UnmodifiedVersion;

		public CompareVersion CodeReviewDetailsCompareVersion
		{
			get { return CompareVersion.GetCompareVersionFromValue(CodeReviewDetailsCompareVersionValue); }
			set { CodeReviewDetailsCompareVersionValue = value.Value; SaveSettingsToStorage(); }
		}

		/// <summary>
		/// The version to compare against when in the Find Shelvesets window.
		/// </summary>
		public CompareVersion.Values FindShelvesetsCompareVersionValue
		{
			get { return _findShelvesetsCompareVersionValue; }
			set { _findShelvesetsCompareVersionValue = value; NotifyPropertyChanged(nameof(FindShelvesetsCompareVersionValue)); NotifyPropertyChanged(nameof(FindShelvesetsCompareVersion)); }
		}
		private CompareVersion.Values _findShelvesetsCompareVersionValue = CompareVersion.Values.UnmodifiedVersion;

		public CompareVersion FindShelvesetsCompareVersion
		{
			get { return CompareVersion.GetCompareVersionFromValue(FindShelvesetsCompareVersionValue); }
			set { FindShelvesetsCompareVersionValue = value.Value; SaveSettingsToStorage(); }
		}

		#endregion

		#region Overridden Functions

		/// <summary>
		/// Gets the Windows Presentation Foundation (WPF) child element to be hosted inside the Options dialog page.
		/// </summary>
		/// <returns>The WPF child element.</returns>
		protected override System.Windows.UIElement Child
		{
			get { return new DiffAllFilesSettingsPageControl(this); }
		}

		/// <summary>
		/// Should be overridden to reset settings to their default values.
		/// </summary>
		public override void ResetSettings()
		{
			ResetGlobalSettings();
			base.ResetSettings();
			ApplyRuntimeSideEffects();
		}

		public override void LoadSettingsFromStorage()
		{
			base.LoadSettingsFromStorage();
			ApplyRuntimeSideEffects();
		}

		public override void SaveSettingsToStorage()
		{
			// If the settings are still being initialized (i.e. properties are being set to their default values), don't save changes being made to the settings.
			if (!_isInitialized)
				return;

			base.SaveSettingsToStorage();
			ApplyRuntimeSideEffects();
		}

		#endregion
	}
}
