using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using EnvDTE;
using EnvDTE80;
using Microsoft.TeamFoundation.Controls;
using Microsoft.TeamFoundation.VersionControl.Client;
using Microsoft.VisualStudio.Threading;
using D365FO.SmartDiff.Adapters;
using D365FO.SmartDiff.Sections;
using D365FO.SmartDiff.Settings;
using D365FO.SmartDiff.StructuresAndEnums;
using D365FO.SmartDiff.TeamExplorerBaseClasses;
using ThreadHelper = Microsoft.VisualStudio.Shell.ThreadHelper;

namespace D365FO.SmartDiff.DiffAllFilesBaseClasses
{
	public abstract class DiffAllFilesSectionBase : TeamExplorerBaseSection, IDiffAllFilesSection
	{
		private sealed class TrackedVsDiffTabInfo
		{
			public string TempDirectory { get; set; }
			public bool DeleteTempDirectoryOnClose { get; set; }
		}

		private readonly D365DiffPreprocessor _d365Preprocessor = new D365DiffPreprocessor();
		private CancellationTokenSource _activeCompareCancellationTokenSource;
		private EnvDTE.WindowEvents _dteWindowEvents;
		private bool _windowEventsAttached;
		private readonly Dictionary<string, TrackedVsDiffTabInfo> _trackedVsDiffTabs = new Dictionary<string, TrackedVsDiffTabInfo>(StringComparer.Ordinal);
		private readonly AsyncManualResetEvent _vsDiffTabsInSetClosedEvent = new AsyncManualResetEvent(initialState: false, allowInliningAwaiters: false);
		private readonly AsyncManualResetEvent _nextSetOrCancelEvent = new AsyncManualResetEvent(initialState: false, allowInliningAwaiters: false);

		/// <summary>
		/// List of process IDs hosting any external diff tools that we launched and are still open.
		/// </summary>
		protected readonly ObservableCollection<int> ExternalDiffToolProcessIdsRunning = new ObservableCollection<int>();
		protected static readonly Object ExternalDiffToolProcessIdsRunningLock = new Object();

		/// <summary>
		/// List of Visual Studio window captions of windows hosting any VS diff tools that we launched and are still open.
		/// </summary>
		protected readonly ObservableCollection<string> VsDiffToolTabCaptionsStillOpen = new ObservableCollection<string>();
		protected static readonly Object VsDiffToolTabCaptionsStillOpenLock = new Object();

		/// <summary>
		/// List of process IDs hosting any external diff tools that we launched in the last set of compares and are still open.
		/// </summary>
		protected readonly ObservableCollection<int> ExternalDiffToolProcessIdsRunningInThisSet = new ObservableCollection<int>();

		/// <summary>
		/// List of Visual Studio window captions of windows hosting any VS diff tools that we launched in the last set of compares and are still open.
		/// </summary>
		protected readonly ObservableCollection<string> VsDiffToolTabCaptionsStillOpenInThisSet = new ObservableCollection<string>();

		/// <summary>
		/// Handle to the Pending Changes Extensibility service.
		/// </summary>
		protected IFileChangesService FileChangesService = null;

		/// <summary>
		/// Initializes a new instance of the <see cref="DiffAllFilesSectionBase"/> class.
		/// </summary>
		protected DiffAllFilesSectionBase() : base()
		{
			// Listen for changes to the Settings instance, and start watching property changes on the current one.
			DiffAllFilesSettings.CurrentSettingsChanged += DiffAllFilesSettings_CurrentSettingsChanged;
			DiffAllFilesSettings_CurrentSettingsChanged(null, System.EventArgs.Empty);

			// Listen for when we launch new diff tool windows, and when the user closes them.
			ExternalDiffToolProcessIdsRunning.CollectionChanged += DiffToolWindows_CollectionChanged;
			ExternalDiffToolProcessIdsRunningInThisSet.CollectionChanged += DiffToolWindows_CollectionChanged;
			VsDiffToolTabCaptionsStillOpen.CollectionChanged += DiffToolWindows_CollectionChanged;
			VsDiffToolTabCaptionsStillOpenInThisSet.CollectionChanged += DiffToolWindows_CollectionChanged;

			// Set the type of section that this is.
			var sectionType = SectionTypes.None;
			if (this is PendingChangesSection) sectionType = SectionTypes.PendingChanges;
			else if (this is ChangesetDetailsSection) sectionType = SectionTypes.ChangesetDetails;
			else if (this is ShelvesetDetailsSection) sectionType = SectionTypes.ShelvesetDetails;
			else if (this is CodeReviewDetailsSection) sectionType = SectionTypes.CodeReviewDetails;
			else if (this is FindShelvesetsSection) sectionType = SectionTypes.FindShelvesets;
			SectionType = sectionType;

			// Sync localization with Visual Studio's active UI language before instantiating WPF controls.
			UiStrings.SyncFromVisualStudioAsync().FireAndForget();

			// Set the section's properties.
			this.Title = "D365FO SmartDiff";
			this.IsExpanded = true;
			this.IsBusy = false;
			this.SectionContent = new DiffAllFilesSectionControl(this);
		}

		/// <summary>
		/// Dispose.
		/// </summary>
		public override void Dispose()
		{
			if (ExternalDiffToolProcessIdsRunning != null)
				ExternalDiffToolProcessIdsRunning.CollectionChanged -= DiffToolWindows_CollectionChanged;
			if (ExternalDiffToolProcessIdsRunningInThisSet != null)
				ExternalDiffToolProcessIdsRunningInThisSet.CollectionChanged -= DiffToolWindows_CollectionChanged;
			if (VsDiffToolTabCaptionsStillOpen != null)
				VsDiffToolTabCaptionsStillOpen.CollectionChanged -= DiffToolWindows_CollectionChanged;
			if (VsDiffToolTabCaptionsStillOpenInThisSet != null)
				VsDiffToolTabCaptionsStillOpenInThisSet.CollectionChanged -= DiffToolWindows_CollectionChanged;

			if (_windowEventsAttached && _dteWindowEvents != null)
			{
				var windowEventsToDetach = _dteWindowEvents;
				_dteWindowEvents = null;
				_windowEventsAttached = false;
				DetachWindowEventsAsync(windowEventsToDetach).FireAndForget();
			}

			base.Dispose();
		}

		private async Task DetachWindowEventsAsync(EnvDTE.WindowEvents windowEvents)
		{
			if (windowEvents == null)
			{
				return;
			}

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
			try
			{
				windowEvents.WindowClosing -= DteWindowEvents_WindowClosing;
			}
			catch
			{
			}
		}

		#region Event Handlers

		/// <summary>
		/// Handles the CollectionChanged event of one of the DiffToolWindows lists.
		/// </summary>
		/// <param name="sender">The source of the event.</param>
		/// <param name="e">The <see cref="System.Collections.Specialized.NotifyCollectionChangedEventArgs"/> instance containing the event data.</param>
		void DiffToolWindows_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
		{
			NotifyThatDiffToolWindowCollectionsHaveChanged();
		}

		/// <summary>
		/// Update the UI whenever one of the Diff Tool Window collections have changed.
		/// </summary>
		private void NotifyThatDiffToolWindowCollectionsHaveChanged()
		{
			NotifyPropertyChanged("NumberOfCompareWindowsStillOpen");
			NotifyPropertyChanged("HasOpenCompareWindows");
			NotifyPropertyChanged("CompareWindowsFromMultipleSetsOfFilesAreOpen");
			NotifyPropertyChanged("CloseLastSetOfFilesCommandLabel");
		}

		/// <summary>
		/// Handles the CurrentSettingsChanged event of the DiffAllFilesSettings control.
		/// </summary>
		/// <param name="sender">The source of the event.</param>
		/// <param name="e">The <see cref="System.EventArgs"/> instance containing the event data.</param>
		void DiffAllFilesSettings_CurrentSettingsChanged(object sender, System.EventArgs e)
		{
			// Listen for changes to this Settings instance's properties.
			if (Settings != null)
			{
				Settings.PropertyChanged += Settings_PropertyChanged;

				// Notify all of the properties to refresh, since the Settings source was refreshed.
				NotifyPropertyChanged("NextSetOfFilesCommandLabel");
				NotifyPropertyChanged("CompareVersionToUse");
				NotifyPropertyChanged("AllowUserToChooseWhichCompareModeToUse");
				NotifyPropertyChanged("UseCombinedCompareMode");
				NotifyPropertyChanged("ShowMainToolbar");
				NotifyPropertyChanged("ShowIndividualProgressToolbar");
				NotifyPropertyChanged("SmartDiffStatusText");
			}
		}

		/// <summary>
		/// Handles the PropertyChanged event of the Settings control.
		/// </summary>
		/// <param name="sender">The source of the event.</param>
		/// <param name="e">The <see cref="System.ComponentModel.PropertyChangedEventArgs"/> instance containing the event data.</param>
		protected virtual void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			switch (e.PropertyName)
			{
				case "NumberOfIndividualFilesToCompareAtATime": NotifyPropertyChanged("NextSetOfFilesCommandLabel"); break;

				case "PendingChangesCompareVersion":
				case "ChangesetDetailsCompareVersion":
				case "ShelvesetDetailsCompareVersion":
				case "CodeReviewDetailsCompareVersion":
				case "FindShelvesetsCompareVersion":
					NotifyPropertyChanged("CompareVersionToUse"); 
					break;

				case "CompareModesAvailable":
				case "CompareModeToUse":
					NotifyPropertyChanged("AllowUserToChooseWhichCompareModeToUse"); 
					NotifyPropertyChanged("UseCombinedCompareMode");
					NotifyPropertyChanged("ShowMainToolbar");
					NotifyPropertyChanged("ShowIndividualProgressToolbar");
					break;

				case "EnableD365SmartDiff":
				case "EnableD365BpCheck":
					NotifyPropertyChanged("SmartDiffStatusText");
					break;
			}
		}

		#endregion

		#region IDiffAllFilesSection Properties
		/// <summary>
		/// Gets if the Compare All Files command should be enabled.
		/// </summary>
		public abstract bool IsCompareAllFilesEnabled { get; }

		/// <summary>
		/// Gets if the Compare Selected Files command should be enabled.
		/// </summary>
		public abstract bool IsCompareSelectedFilesEnabled { get; }

		/// <summary>
		/// Gets if the Compare Included Files command should be enabled.
		/// </summary>
		public virtual bool IsCompareIncludedFilesEnabled
		{
			get { return false; }
		}

		/// <summary>
		/// Gets if the Compare Included Files command should be an option for the user to use.
		/// </summary>
		public virtual bool IsCompareIncludedFilesAvailable
		{
			get { return false; }
		}

		/// <summary>
		/// Gets if the Compare Excluded Files command should be enabled.
		/// </summary>
		public virtual bool IsCompareExcludedFilesEnabled
		{
			get { return false; }
		}

		/// <summary>
		/// Gets if the Compare Excluded Files command should be an option for the user to use.
		/// </summary>
		public virtual bool IsCompareExcludedFilesAvailable
		{
			get { return false; }
		}

		/// <summary>
		/// Gets if one of the commands to compare files is currently running.
		/// </summary>
		public bool IsRunningCompareFilesCommand
		{
			get { return _isRunningCompareFilesCommand; }
			protected set
			{
				_isRunningCompareFilesCommand = value;
				NotifyPropertyChanged("IsRunningCompareFilesCommand");
				NotifyPropertyChanged("IsNotRunningCompareFilesCommand");
				NotifyPropertyChanged("ShowMainToolbar");
				NotifyPropertyChanged("ShowIndividualProgressToolbar");

				// If we are running the Compare Files Command then that means we haven't cancelled it.
				if (_isRunningCompareFilesCommand)
					IsCompareOperationsCancelled = false;
			}
		}
		private bool _isRunningCompareFilesCommand = false;

		public bool IsNotRunningCompareFilesCommand { get { return !IsRunningCompareFilesCommand; } }
		public bool ShowMainToolbar { get { return !IsRunningCompareFilesCommand || UseCombinedCompareMode; } }
		public bool ShowIndividualProgressToolbar { get { return IsRunningCompareFilesCommand && !UseCombinedCompareMode; } }
		public bool HasOpenCompareWindows { get { return NumberOfCompareWindowsStillOpen > 0; } }
		public string SmartDiffStatusText
		{
			get
			{
				if (Settings == null || !Settings.EnableD365SmartDiff)
					return D365Localization.Get("StatusStandardDiff");
				return Settings.EnableD365BpCheck ? D365Localization.Get("StatusSmartDiffBp") : D365Localization.Get("StatusSmartDiff");
			}
		}

		/// <summary>
		/// Gets the total number of files that will be compared.
		/// </summary>
		public int NumberOfFilesToCompare
		{
			get { return _numberOfFilesToCompare; }
			set { _numberOfFilesToCompare = value; NotifyPropertyChanged("NumberOfFilesToCompare"); UpdateNumberOfFilesComparedMessages(); }
		}
		private int _numberOfFilesToCompare = 0;

		/// <summary>
		/// Gets the number of files that have been compared already (that have been launched in the diff tool).
		/// </summary>
		public int NumberOfFilesCompared
		{
			get { return _numberOfFilesCompared; }
			set { _numberOfFilesCompared = value; NotifyPropertyChanged("NumberOfFilesCompared"); UpdateNumberOfFilesComparedMessages(); }
		}
		private int _numberOfFilesCompared = 0;

		/// <summary>
		/// Gets the number of file comparisons skipped due to the current settings configuration.
		/// </summary>
		public int NumberOfFilesSkipped
		{
			get { return _numberOfFilesSkipped; }
			set { _numberOfFilesSkipped = value; NotifyPropertyChanged("NumberOfFilesSkipped"); UpdateNumberOfFilesComparedMessages(); }
		}
		private int _numberOfFilesSkipped = 0;

		/// <summary>
		/// Updates any messages that relate to the number of files compared.
		/// </summary>
		private void UpdateNumberOfFilesComparedMessages()
		{
			NotifyPropertyChanged("FileComparisonProgressMessage");
			NotifyPropertyChanged("NextSetOfFilesCommandLabel");
			NotifyPropertyChanged("CloseLastSetOfFilesCommandLabel");
		}

		/// <summary>
		/// Gets a user-friendly message describing how much progress has been made on comparing all of the files.
		/// </summary>
		public string FileComparisonProgressMessage
		{
			get
			{
				if (NumberOfFilesCompared == 0 && NumberOfFilesToCompare == 0)
					return D365Localization.Get("ProgressNoFilesYet");

				string message = D365Localization.Format(
					UseCombinedCompareMode ? "ProgressCombinedFormat" : "ProgressComparedFormat",
					NumberOfFilesCompared,
					NumberOfFilesToCompare);
				if (NumberOfFilesSkipped > 0)
					message += D365Localization.Format("ProgressSkippedFormat", NumberOfFilesSkipped);
				if (IsCompareOperationsCancelled)
					message += D365Localization.Get("ProgressCancelledSuffix");

				return message;
			}
		}

		/// <summary>
		/// Gets a user-friendly message that describes the File Comparison Progress Message and lists the files that were skipped and why.
		/// </summary>
		public string FileComparisonProgressMessageToolTip
		{
			get { return D365Localization.Get("ProgressTooltip"); }
		}

		/// <summary>
		/// Gets the text to use on the Included Files button.
		/// </summary>
		public virtual string IncludedFilesButtonLabel { get { return D365Localization.Get("BtnIncluded"); } }

		/// <summary>
		/// Gets the text to use for the Included Files button's tooltip.
		/// </summary>
		public string IncludedFilesButtonToolTip { get { return D365Localization.Get("BtnIncludedTooltip"); } }
		
		/// <summary>
		/// Gets the text to use on the Excluded Files button.
		/// </summary>
		public virtual string ExcludedFilesButtonLabel { get { return D365Localization.Get("BtnExcluded"); } }

		/// <summary>
		/// Gets the text to use for the Excluded Files button's tooltip.
		/// </summary>
		public string ExcludedFilesButtonToolTip { get { return D365Localization.Get("BtnExcludedTooltip"); } }

		/// <summary>
		/// Gets a user-friendly label to use for the command used to compare the next set of files.
		/// </summary>
		public string NextSetOfFilesCommandLabel
		{
			get
			{
				int numberOfFilesToCompareNextSet = Math.Min(Settings.NumberOfIndividualFilesToCompareAtATime, (NumberOfFilesToCompare - NumberOfFilesCompared));
				return (Settings != null && numberOfFilesToCompareNextSet > 1)
					? D365Localization.Format("BtnNextNFilesFormat", numberOfFilesToCompareNextSet)
					: D365Localization.Get("BtnNextFile");
			}
		}

		/// <summary>
		/// Gets a user-friendly label to use for the command used to close the last set of files.
		/// </summary>
		public string CloseLastSetOfFilesCommandLabel
		{
			get
			{
				int numberOfFilesStillOpenFromLastSet = ExternalDiffToolProcessIdsRunningInThisSet.Count + VsDiffToolTabCaptionsStillOpenInThisSet.Count;
				return (numberOfFilesStillOpenFromLastSet > 1)
					? D365Localization.Format("BtnCloseLastNFilesFormat", numberOfFilesStillOpenFromLastSet)
					: D365Localization.Get("BtnCloseLastFile");
			}
		}

		/// <summary>
		/// The possible file versions to compare against.
		/// </summary>
		public abstract IEnumerable<CompareVersion> CompareVersions { get; }

		/// <summary>
		/// The file version to compare against.
		/// </summary>
		public CompareVersion CompareVersionToUse
		{
			get
			{
				CompareVersion compareVersionToUse = CompareVersion.UnmodifiedVersion;
				if (SectionType == SectionTypes.PendingChanges) compareVersionToUse = Settings.PendingChangesCompareVersion;
				else if (SectionType == SectionTypes.ChangesetDetails) compareVersionToUse = Settings.ChangesetDetailsCompareVersion;
				else if (SectionType == SectionTypes.ShelvesetDetails) compareVersionToUse = Settings.ShelvesetDetailsCompareVersion;
				else if (SectionType == SectionTypes.CodeReviewDetails) compareVersionToUse = Settings.CodeReviewDetailsCompareVersion;
				else if (SectionType == SectionTypes.FindShelvesets) compareVersionToUse = Settings.FindShelvesetsCompareVersion;
				return compareVersionToUse;
			}

			set
			{
				CompareVersion compareVersionToUse = value;
				if (SectionType == SectionTypes.PendingChanges) Settings.PendingChangesCompareVersion = compareVersionToUse;
				else if (SectionType == SectionTypes.ChangesetDetails) Settings.ChangesetDetailsCompareVersion = compareVersionToUse;
				else if (SectionType == SectionTypes.ShelvesetDetails) Settings.ShelvesetDetailsCompareVersion = compareVersionToUse;
				else if (SectionType == SectionTypes.CodeReviewDetails) Settings.CodeReviewDetailsCompareVersion = compareVersionToUse;
				else if (SectionType == SectionTypes.FindShelvesets) Settings.FindShelvesetsCompareVersion = compareVersionToUse;
			}
		}

		/// <summary>
		/// Gets if the Version Control provider is available or not.
		/// <para>Commands should be disabled when version control is not available, as it is needed in order to compare files.</para>
		/// </summary>
		public bool IsVersionControlServiceAvailable
		{
			get { return _isVersionControlAvailable; }
			set { _isVersionControlAvailable = value; NotifyPropertyChanged("IsVersionControlServiceAvailable"); }
		}
		private bool _isVersionControlAvailable = false;

		/// <summary>
		/// Gets the Settings to use.
		/// </summary>
		public DiffAllFilesSettings Settings
		{
			get { return DiffAllFilesSettings.CurrentSettings; }
		}

		/// <summary>
		/// Refresh the section contents.
		/// </summary>
		public override void Refresh()
		{
			base.Refresh();
			RefreshAsync().FireAndForget();
		}

		private async Task RefreshAsync()
		{
			// Make sure we can still connect to the version control before refreshing any other child controls.
			IsVersionControlServiceAvailable = await GetIfVersionControlServiceIsAvailableAsync();

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

			// Refresh the commands common to all sections.
			NotifyPropertyChanged("IsCompareAllFilesEnabled");
			NotifyPropertyChanged("IsCompareSelectedFilesEnabled");
		}

		/// <summary>
		/// Gets if the version control service is available or not.
		/// </summary>
		protected abstract Task<bool> GetIfVersionControlServiceIsAvailableAsync();

		/// <summary>
		/// Optional hook allowing derived sections (e.g., Find Shelvesets, Code Review) to load shelved changes on demand before diffing.
		/// </summary>
		protected virtual Task PrepareItemsBeforeCompareAsync()
		{
			return Task.CompletedTask;
		}

		/// <summary>
		/// Cancel any running operations.
		/// </summary>
		public override void Cancel()
		{
			base.Cancel();
			IsCompareOperationsCancelled = true;
			_nextSetOrCancelEvent.Set();
			try
			{
				_activeCompareCancellationTokenSource?.Cancel();
			}
			catch
			{
			}
		}

		/// <summary>
		/// Gets or sets a value indicating whether the last compare operations were cancelled or not.
		/// </summary>
		public bool IsCompareOperationsCancelled
		{
			get { return _isCompareOperationsCancelled; }
			set { _isCompareOperationsCancelled = value; NotifyPropertyChanged("IsCompareOperationsCancelled"); NotifyPropertyChanged("FileComparisonProgressMessage"); }
		}
		bool _isCompareOperationsCancelled = false;

		/// <summary>
		/// Launches the diff tool to compare the next set of files in the currently running compare files set.
		/// </summary>
		public void CompareNextSetOfFiles()
		{
			_compareNextSetOfFiles = true;
			_nextSetOrCancelEvent.Set();
		}
		private bool _compareNextSetOfFiles = false;

		/// <summary>
		/// Closes any diff tool windows that are still open from the compare operations we launched.
		/// </summary>
		public void CloseAllOpenCompareWindows()
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			CloseAllOpenWindows(ExternalDiffToolProcessIdsRunning, VsDiffToolTabCaptionsStillOpen);
		}

		/// <summary>
		/// Closes any diff tool windows that are still open from the last set of compare operations we launched.
		/// </summary>
		public void CloseAllOpenCompareWindowsInThisSet()
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			CloseAllOpenWindows(ExternalDiffToolProcessIdsRunningInThisSet, VsDiffToolTabCaptionsStillOpenInThisSet);
		}

		private void CloseAllOpenWindows(IList<int> externalDiffToolProcessIds, IList<string> vsDiffToolTabCaptionsStillOpen)
		{
			// Close any open compare windows in the given lists. 
			// We don't need to remove the windows from the given lists here, as they will remove themselves from the list when they are closed.

			// Kill all processes hosting the external diff tools we launched.
			// Loop through a copy of the list, as the list will be modified as we close processes.
			var processes = externalDiffToolProcessIds.ToList();
			for (int processIndex = (processes.Count - 1); processIndex >= 0; processIndex--)
			{
				int processId = processes[processIndex];
				try
				{
					// Get a handle to the diff tool process.
					var diffToolProcess = System.Diagnostics.Process.GetProcessById(processId);
					diffToolProcess.CloseMainWindow();	// Use CloseMainWindow() instead of Kill() to give user a chance to save any changes before it closes.
				}
				// Eat any exceptions thrown when the process does not exist.
				catch (ArgumentException)
				{ }
			}

			// Close all windows that we opened using the built-in VS diff tool and are still open.
			// Loop through the list backwards as it will be modified while we loop through it as we close windows.
			// The windows Item list index starts at 1, not 0.
			ThreadHelper.ThrowIfNotOnUIThread();
			var windows = PackageHelper.DTE2.Windows;
			var vsDiffToolCaptionsToLookFor = vsDiffToolTabCaptionsStillOpen.ToList();	// Create a copy of the list so we can remove from it safely when a matching window is found; this avoids us removing too many windows when multiple have the same name.
			for (int windowIndex = windows.Count; windowIndex > 0; windowIndex--)
			{
				var window = windows.Item(windowIndex);
				if (vsDiffToolCaptionsToLookFor.Contains(window.Caption))
				{
					vsDiffToolCaptionsToLookFor.Remove(window.Caption);
					window.Close();
				}
			}
		}

		/// <summary>
		/// Gets the number of diff tool windows that we launched and are still open.
		/// </summary>
		public int NumberOfCompareWindowsStillOpen
		{
			get { return ExternalDiffToolProcessIdsRunning.Count + VsDiffToolTabCaptionsStillOpen.Count; }
		}

		/// <summary>
		/// Gets if there are diff tool windows from multiple file sets currently open.
		/// </summary>
		public bool CompareWindowsFromMultipleSetsOfFilesAreOpen
		{
			get
			{
				return (ExternalDiffToolProcessIdsRunningInThisSet.Count + VsDiffToolTabCaptionsStillOpenInThisSet.Count > 0) && 
					(ExternalDiffToolProcessIdsRunning.Count != ExternalDiffToolProcessIdsRunningInThisSet.Count ||
					VsDiffToolTabCaptionsStillOpen.Count != VsDiffToolTabCaptionsStillOpenInThisSet.Count);
			}
		}

		/// <summary>
		/// Returns the type of section this class is.
		/// </summary>
		protected internal SectionTypes SectionType { get; private set; }

		/// <summary>
		/// Get if the user should be able to choose which Compare Mode to use from the UI or not.
		/// </summary>
		public bool AllowUserToChooseWhichCompareModeToUse { get { return Settings.CompareModesAvailable == CompareModes.AllowUserToChoose; } }

		/// <summary>
		/// Gets or sets if the Combined Into Single File (PR Review) Compare Mode should be used or not.
		/// </summary>
		public bool UseCombinedCompareMode
		{
			get { return Settings.CompareModeToUse == CompareModes.CombinedIntoSingleFile; }
			set
			{
				Settings.CompareModeToUse = (value ? CompareModes.CombinedIntoSingleFile : CompareModes.IndividualFiles);
				NotifyPropertyChanged("UseCombinedCompareMode");
				NotifyPropertyChanged("ShowMainToolbar");
				NotifyPropertyChanged("ShowIndividualProgressToolbar");
				NotifyPropertyChanged("FileComparisonProgressMessage");
			}
		}

		#endregion

		#region Perform Difference Code

		/// <summary>
		/// Asynchronously launch the diff tools to compare the files.
		/// </summary>
		/// <param name="itemStatusTypesToCompare">The files that should be compared.</param>
		public async Task PerformItemDiffsAsync(ItemStatusTypesToCompare itemStatusTypesToCompare)
		{
			try
			{
				// Notify that we are running one of the compare commands.
				IsRunningCompareFilesCommand = true;
				this.IsBusy = true;

				// Compare all of the files.
				await CompareItemsAsync(itemStatusTypesToCompare);
			}
			catch (OperationCanceledException)
			{
				IsCompareOperationsCancelled = true;
			}
			catch (Exception ex)
			{
				var errors = DiffAllFilesHelper.FormatExceptionMessages(ex);
				ShowNotification(D365Localization.Format("NotifyUnexpectedErrorFormat", errors), NotificationType.Error);
			}
			finally
			{
				// Notify that we are done running one of the compare commands.
				IsRunningCompareFilesCommand = false;
				this.IsBusy = false;
			}
		}

		/// <summary>
		/// Entry point to diff a specific list of file changes with an explicit compare version and optional smart-diff mode override.
		/// </summary>
		public async Task PerformCustomItemDiffsAsync(
			List<IFileChange> itemsToCompare,
			CompareVersion overrideCompareVersion,
			bool forceIndividualMode = true,
			bool? smartDiffOverride = null)
		{
			try
			{
				IsRunningCompareFilesCommand = true;
				this.IsBusy = true;
				await PrepareItemsBeforeCompareAsync();
				await CompareItemsAsync(itemsToCompare, overrideCompareVersion, forceIndividualMode, smartDiffOverride);
			}
			catch (OperationCanceledException)
			{
				IsCompareOperationsCancelled = true;
			}
			catch (Exception ex)
			{
				var errors = DiffAllFilesHelper.FormatExceptionMessages(ex);
				ShowNotification(D365Localization.Format("NotifyUnexpectedErrorFormat", errors), NotificationType.Error);
			}
			finally
			{
				IsRunningCompareFilesCommand = false;
				this.IsBusy = false;
			}
		}

		/// <summary>
		/// Retrieves the File Change items and then compares them.
		/// </summary>
		/// <param name="itemStatusTypesToCompare">The item status types to compare.</param>
		/// <returns></returns>
		private async Task CompareItemsAsync(ItemStatusTypesToCompare itemStatusTypesToCompare)
		{
			await PrepareItemsBeforeCompareAsync();

			// If we don't have a handle to the File Changes Service, display an error and exit.
			if (FileChangesService == null)
			{
				ShowNotification("Could not get a handle to the Visual Studio extensibility service.", NotificationType.Error);
				return;
			}

			// Get the list of pending changes to compare.
			List<IFileChange> itemsToCompare = null;
			switch (itemStatusTypesToCompare)
			{
				case ItemStatusTypesToCompare.All:
					itemsToCompare = FileChangesService.IncludedChanges.Union(FileChangesService.ExcludedChanges).ToList();
					break;

				case ItemStatusTypesToCompare.Selected:
					itemsToCompare = FileChangesService.SelectedIncludedChanges.Union(FileChangesService.SelectedExcludedChanges).ToList();
					break;

				case ItemStatusTypesToCompare.Included:
					// If there are filtered included changes, only grab them, else grab all of the included changes.
					itemsToCompare = FileChangesService.IncludedChanges.ToList();
					break;

				case ItemStatusTypesToCompare.Excluded:
					// If there are filtered excluded changes, only grab them, else grab all of the excluded changes.
					itemsToCompare = FileChangesService.ExcludedChanges.ToList();
					break;
			}

			// Compare all of the files.
			await CompareItemsAsync(itemsToCompare, null, false, null, itemStatusTypesToCompare);
		}

		/// <summary>
		/// Downloads, runs D365 F&amp;O smart preprocessing, and compares the given list of items with native VS async progress &amp; cancellation.
		/// </summary>
		private async Task CompareItemsAsync(
			List<IFileChange> itemsToCompare,
			CompareVersion overrideCompareVersion = null,
			bool forceIndividualMode = false,
			bool? smartDiffOverride = null,
			ItemStatusTypesToCompare? refreshStatusKind = null)
		{
			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

			// If there are no files to diff, display a message about it and exit without doing anything.
			if (itemsToCompare == null || !itemsToCompare.Any())
			{
				ShowNotification(D365Localization.Get("NotifyNoFilesSelected"), NotificationType.Warning);
				return;
			}

			// Get a handle to the Automation Model that we can use to interact with the VS IDE.
			var dte2 = PackageHelper.DTE2;
			if (dte2 == null)
			{
				ShowNotification("Could not get a handle to the DTE2 (the Visual Studio IDE Automation Model).", NotificationType.Error);
				return;
			}

			// Get a handle to the settings to use.
			var settings = DiffAllFilesSettings.CurrentSettings;

			// Get all of the file types that are configured to use an external diff tool, if enabled in settings.
			List<FileExtensionDiffToolConfiguration> diffToolConfigurations = settings.UseExternalDiffTool
				? DiffAllFilesHelper.TfsDiffToolsConfigured
				: new List<FileExtensionDiffToolConfiguration>();

			var d365Options = settings.CreateD365DiffOptions();
			if (smartDiffOverride.HasValue)
			{
				d365Options.EnableSmartDiff = smartDiffOverride.Value;
			}

			// Save how many files were set to be compared before removing the ones that do not meet the settings requirements.
			int originalNumberOfFilesToCompare = itemsToCompare.Count;

			// Filter out directories, as we can only compare files (not sure how to detect directories only on the server without downloading them).
			itemsToCompare = itemsToCompare.Where(p => !Directory.Exists(p.LocalFilePath ?? string.Empty)).ToList();

			// Filter out added files if they should be skipped.
			if (!settings.CompareNewFiles)
				itemsToCompare = itemsToCompare.Where(p =>
				{
					// If the file is being added to source control, exclude it.
					if (p.IsAdd)
						return false;

					// If the file is not a TFS File Change, there is nothing else to check, so include it.
					var tfsFileChange = p as ITfsFileChange;
					if (tfsFileChange == null)
						return true;

					// This is a TFS File Change, so include it if it is not a Branch and not an Undelete, since those are technically both Adds.
					return !tfsFileChange.IsBranch && !tfsFileChange.IsUndelete;
				}).ToList();

			// Filter out deleted files if they should be skipped.
			if (!settings.CompareDeletedFiles)
				itemsToCompare = itemsToCompare.Where(p => !p.IsDelete).ToList();

			// Filter out files that are on the list of file extensions to ignore.
			itemsToCompare = itemsToCompare.Where(p =>
			{
				// Get the file's extension.
				var extension = System.IO.Path.GetExtension(p.LocalOrServerFilePath);
				if (string.IsNullOrWhiteSpace(extension)) return false;
				extension = extension.TrimStart('.');

				// Return false if the extension is on the list of file extensions to ignore.
				return !settings.FileExtensionsToIgnoreList.Contains(extension, StringComparer.OrdinalIgnoreCase);
			}).ToList();

			// Update the number of files compared, and the number of files to be compared.
			NumberOfFilesCompared = 0;
			NumberOfFilesToCompare = itemsToCompare.Count;
			NumberOfFilesSkipped = originalNumberOfFilesToCompare - NumberOfFilesToCompare;

			if (itemsToCompare.Count == 0)
			{
				ShowNotification(D365Localization.Get("NotifyAllFilesSkipped"), NotificationType.Warning);
				return;
			}

			// Get the version to compare the files against.
			CompareVersion compareVersion = overrideCompareVersion ?? CompareVersionToUse;
			bool useCombinedReviewMode = !forceIndividualMode && Settings.CompareModeToUse == CompareModes.CombinedIntoSingleFile;

			// Clear out any diff tool windows from a previous file Set that are still open, as we will be starting a new Set now.
			lock (ExternalDiffToolProcessIdsRunningLock)
			{ ExternalDiffToolProcessIdsRunningInThisSet.Clear(); }
			lock (VsDiffToolTabCaptionsStillOpenLock)
			{ VsDiffToolTabCaptionsStillOpenInThisSet.Clear(); }

			// Legacy text-combined fallback dictionary (only used if the custom Review ToolWindow cannot be created)
			var combinedDiffToolConfigurationsAndFilePaths = new Dictionary<DiffToolConfiguration, SourceAndTargetFilePathsAndLabels>();
			var reviewSessionTempDirs = new List<string>();
			bool reviewWindowOpened = false;

			_activeCompareCancellationTokenSource = new CancellationTokenSource();
			var compareToken = _activeCompareCancellationTokenSource.Token;
			VsProgressDialogHelper progressDialog = null;

			try
			{
				bool showProgressDialog = settings.ShowProgressDialog && (itemsToCompare.Count > 1 || d365Options.EnableBpCheck || useCombinedReviewMode);
				if (showProgressDialog)
				{
					await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(compareToken);
					progressDialog = new VsProgressDialogHelper(D365Localization.Get("ProgressDialogCaption"));
					progressDialog.Start(D365Localization.Format("ProgressInitialFormat", itemsToCompare.Count), itemsToCompare.Count);
				}

				if (useCombinedReviewMode)
				{
					// Pre-register any .label.txt files in the current change set into D365LabelResolver so newly added labels resolve immediately.
					if (d365Options.EnableLabelHints)
					{
						await Task.Run(() => PreloadSessionOverlayLabels(itemsToCompare), compareToken);
					}

					var orderedModels = new D365ReviewFileModel[itemsToCompare.Count];
					var tempDirsLock = new object();
					int completedCount = 0;
					int configuredConcurrency = Math.Max(1, Math.Min(16, settings.MaxDownloadAndParseConcurrency));
					int maxConcurrency = Math.Min(configuredConcurrency, Math.Max(1, itemsToCompare.Count));
					int initialContextLines = settings.DefaultPrContextLines;

					using (var throttler = ReentrantSemaphore.Create(
						initialCount: maxConcurrency,
						joinableTaskContext: ThreadHelper.JoinableTaskContext,
						mode: ReentrantSemaphore.ReentrancyMode.NotRecognized))
					{
						var workerTasks = new List<Task>(itemsToCompare.Count);
						for (int idx = 0; idx < itemsToCompare.Count; idx++)
						{
							int itemIndex = idx;
							IFileChange pendingChange = itemsToCompare[itemIndex];

							workerTasks.Add(Task.Run(() => throttler.ExecuteAsync(async () =>
							{
								string tempDiffFilesDirectory = string.Empty;
								try
								{
									if (IsCompareOperationsCancelled || compareToken.IsCancellationRequested)
									{
										return;
									}

									string currentFileName = Path.GetFileName(pendingChange.LocalOrServerFilePath ?? string.Empty);
									SourceAndTargetFilePathsAndLabels filePathsAndLabels;
									GetFilesToDiffAndTheirLabels(pendingChange, compareVersion, out filePathsAndLabels, out tempDiffFilesDirectory);

									if (IsCompareOperationsCancelled || compareToken.IsCancellationRequested)
									{
										if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
											ForceDeleteDirectory(tempDiffFilesDirectory);
										return;
									}

									string localWorkspacePath = (this.SectionType == SectionTypes.PendingChanges && !pendingChange.IsDelete)
										? pendingChange.LocalFilePath
										: null;

									if (filePathsAndLabels != null)
									{
										var preprocessRequest = new D365PreprocessRequest
										{
											SourceFilePath = filePathsAndLabels.SourceFilePathAndLabel.FilePath,
											TargetFilePath = filePathsAndLabels.TargetFilePathAndLabel.FilePath,
											OriginalLogicalPath = pendingChange.LocalOrServerFilePath,
											LocalWorkspaceFilePath = localWorkspacePath,
											OutputDirectory = tempDiffFilesDirectory,
											SourceLabel = filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString(),
											TargetLabel = filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString()
										};

										var reviewModel = await _d365Preprocessor.BuildReviewFileAsync(preprocessRequest, d365Options, initialContextLines, compareToken);
										if (reviewModel != null)
										{
											reviewModel.SourceLabelPrefix = filePathsAndLabels.SourceFilePathAndLabel.FileLabel.Prefix;
											reviewModel.SourceLabelDetail = filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToStringWithoutPrefix();
											reviewModel.TargetLabelPrefix = filePathsAndLabels.TargetFilePathAndLabel.FileLabel.Prefix;
											reviewModel.TargetLabelDetail = filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToStringWithoutPrefix();
											reviewModel.TempDirectory = tempDiffFilesDirectory;
											orderedModels[itemIndex] = reviewModel;

											if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory))
											{
												lock (tempDirsLock)
												{
													reviewSessionTempDirs.Add(tempDiffFilesDirectory);
												}
											}
										}
									}

									int done = Interlocked.Increment(ref completedCount);
									await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(compareToken);
									NumberOfFilesCompared = done;
									if (progressDialog != null)
									{
										bool canceled = progressDialog.Update(done, NumberOfFilesToCompare, currentFileName,
											D365Localization.Get(d365Options.EnableBpCheck ? "ProgressPhaseConcurrentPrBp" : "ProgressPhaseConcurrentPr"));
										if (canceled)
										{
											IsCompareOperationsCancelled = true;
											_activeCompareCancellationTokenSource.Cancel();
										}
									}
								}
								catch (OperationCanceledException)
								{
									IsCompareOperationsCancelled = true;
									if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
										ForceDeleteDirectory(tempDiffFilesDirectory);
								}
								catch (Exception ex)
								{
									if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
										ForceDeleteDirectory(tempDiffFilesDirectory);

									await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
									var errors = DiffAllFilesHelper.FormatExceptionMessages(ex);
									ShowNotification(D365Localization.Format("NotifyUnexpectedErrorFormat", errors), NotificationType.Error);
								}
							}, compareToken), compareToken));
						}

						try
						{
							await Task.WhenAll(workerTasks);
						}
						catch (OperationCanceledException)
						{
							IsCompareOperationsCancelled = true;
						}
					}

					if (progressDialog != null)
					{
						progressDialog.Dispose();
						progressDialog = null;
					}

					var reviewFileModels = orderedModels.Where(m => m != null).ToList();
					if (!IsCompareOperationsCancelled && reviewFileModels.Count > 0)
					{
						if (d365Options.EnableMissingLabelTranslationCheck)
						{
							await Task.Run(() => D365LabelDiffEngine.PopulateMissingTranslations(reviewFileModels), compareToken);
						}

						string sessionKey = BuildReviewSessionKey(itemsToCompare.FirstOrDefault(), compareVersion);
						string sessionTitle = BuildReviewSessionTitle(itemsToCompare.FirstOrDefault(), compareVersion, reviewFileModels.Count);
						var capturedItems = new List<IFileChange>(itemsToCompare);
						var capturedCompareVersion = compareVersion;
						var capturedSmartOverride = smartDiffOverride;
						var capturedStatusKind = refreshStatusKind;

						Func<Task> refreshSessionFunc = async () =>
						{
							if (IsRunningCompareFilesCommand)
							{
								return;
							}

							if (capturedStatusKind.HasValue)
							{
								await PerformItemDiffsAsync(capturedStatusKind.Value);
							}
							else
							{
								await PerformCustomItemDiffsAsync(capturedItems, capturedCompareVersion, forceIndividualMode: false, smartDiffOverride: capturedSmartOverride);
							}
						};

						reviewWindowOpened = await D365SmartDiffPackage.ShowReviewDiffWindowAsync(
							sessionKey,
							sessionTitle,
							reviewFileModels,
							reviewSessionTempDirs,
							OpenReviewModelInSingleFileDiff,
							compareToken,
							OpenReviewModelLocalFile,
							refreshSessionFunc);

						if (!reviewWindowOpened)
						{
							// Fallback to legacy text-combined VS Diff if the custom ToolWindow could not be sited.
							for (int i = 0; i < reviewFileModels.Count; i++)
							{
								var rm = reviewFileModels[i];
								var ext = Path.GetExtension(rm.DisplayFileName ?? string.Empty);
								var toolCfg = diffToolConfigurations.FirstOrDefault(d => d.FileExtension.Equals(ext, StringComparison.OrdinalIgnoreCase) || d.FileExtension.Equals(".*", StringComparison.OrdinalIgnoreCase));
								var pair = new SourceAndTargetFilePathsAndLabels(
									new FilePathAndLabel(rm.SourceFilePath, new FileLabel(rm.SourceLabelPrefix ?? string.Empty, rm.SourceLabelDetail ?? string.Empty, string.Empty)),
									new FilePathAndLabel(rm.TargetFilePath, new FileLabel(rm.TargetLabelPrefix ?? string.Empty, rm.TargetLabelDetail ?? string.Empty, string.Empty)));

								await AppendFilesContentsToCombinedFilesAsync(
									toolCfg,
									combinedDiffToolConfigurationsAndFilePaths,
									compareVersion,
									itemsToCompare[Math.Min(i, itemsToCompare.Count - 1)],
									pair,
									settings,
									rm.TempDirectory,
									rm.IsD365Object || d365Options.EnableSmartDiff);
							}

							await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
							OpenAllCombinedFilesInTheirRespectiveDiffTools(combinedDiffToolConfigurationsAndFilePaths, dte2);
							reviewWindowOpened = true;
						}
					}

					if (!reviewWindowOpened)
					{
						foreach (var dir in reviewSessionTempDirs)
						{
							if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
								ForceDeleteDirectory(dir);
						}
					}

					return;
				}

				// Individual-file mode (single file, right-click Smart/Raw XML override, or multi-window individual diff)
				foreach (var change in itemsToCompare)
				{
					// Copy the pending change to local variable to avoid problems with using it inside of tasks.
					IFileChange pendingChange = change;
					string currentFileName = Path.GetFileName(pendingChange.LocalOrServerFilePath ?? string.Empty);

					if (IsCompareOperationsCancelled || compareToken.IsCancellationRequested || (progressDialog != null && progressDialog.IsCanceled))
					{
						IsCompareOperationsCancelled = true;
						_activeCompareCancellationTokenSource.Cancel();
						break;
					}

					// Increment the number of items that we have compared.
					NumberOfFilesCompared++;

					if (progressDialog != null)
					{
						bool canceled = progressDialog.Update(NumberOfFilesCompared, NumberOfFilesToCompare, currentFileName, D365Localization.Get("ProgressPhaseDownloadXml"));
						if (canceled)
						{
							IsCompareOperationsCancelled = true;
							_activeCompareCancellationTokenSource.Cancel();
							break;
						}
					}

					// Get the source and target files to compare, and the labels to use for each of them.
					SourceAndTargetFilePathsAndLabels filePathsAndLabels = null;
					var tempDiffFilesDirectory = string.Empty;
					try
					{
						await Task.Run(() => GetFilesToDiffAndTheirLabels(pendingChange, compareVersion, out filePathsAndLabels, out tempDiffFilesDirectory), compareToken);

						if (progressDialog != null && progressDialog.IsCanceled)
						{
							IsCompareOperationsCancelled = true;
							_activeCompareCancellationTokenSource.Cancel();
							if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
								ForceDeleteDirectory(tempDiffFilesDirectory);
							break;
						}

						string localWorkspacePath = (this.SectionType == SectionTypes.PendingChanges && !pendingChange.IsDelete)
							? pendingChange.LocalFilePath
							: null;

						string rawSourceForToggle = filePathsAndLabels != null ? filePathsAndLabels.SourceFilePathAndLabel.FilePath : null;
						string rawTargetForToggle = filePathsAndLabels != null ? filePathsAndLabels.TargetFilePathAndLabel.FilePath : null;
						bool openedAsTransformedSmartDiff = false;
						string transformedElementType = null;
						string transformedElementName = null;

						if (d365Options.EnableSmartDiff && filePathsAndLabels != null)
						{
							if (progressDialog != null && d365Options.EnableBpCheck)
							{
								progressDialog.Update(NumberOfFilesCompared, NumberOfFilesToCompare, currentFileName, D365Localization.Get("ProgressPhaseBpAndXpp"));
							}

							var preprocessRequest = new D365PreprocessRequest
							{
								SourceFilePath = filePathsAndLabels.SourceFilePathAndLabel.FilePath,
								TargetFilePath = filePathsAndLabels.TargetFilePathAndLabel.FilePath,
								OriginalLogicalPath = pendingChange.LocalOrServerFilePath,
								LocalWorkspaceFilePath = localWorkspacePath,
								OutputDirectory = tempDiffFilesDirectory,
								SourceLabel = filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString(),
								TargetLabel = filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString()
							};

							var preprocessResult = await _d365Preprocessor.PreprocessAsync(preprocessRequest, d365Options, compareToken);
							if (preprocessResult != null && preprocessResult.WasTransformed)
							{
								openedAsTransformedSmartDiff = true;
								transformedElementType = preprocessResult.ObjectType;
								transformedElementName = preprocessResult.ObjectName;
								filePathsAndLabels = new SourceAndTargetFilePathsAndLabels(
									new FilePathAndLabel(preprocessResult.SourceFilePath, filePathsAndLabels.SourceFilePathAndLabel.FileLabel),
									new FilePathAndLabel(preprocessResult.TargetFilePath, filePathsAndLabels.TargetFilePathAndLabel.FileLabel));
							}
						}

						if (filePathsAndLabels != null)
						{
							if (openedAsTransformedSmartDiff)
							{
								D365DiffSessionCoordinator.RegisterSmartDiffPair(
									filePathsAndLabels.SourceFilePathAndLabel.FilePath,
									filePathsAndLabels.TargetFilePathAndLabel.FilePath,
									rawSourceForToggle,
									rawTargetForToggle,
									currentFileName,
									transformedElementType,
									transformedElementName,
									baseCaption: currentFileName,
									leftLabel: filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString(),
									rightLabel: filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString(),
									managedTempDirectory: tempDiffFilesDirectory);
							}
							else if (smartDiffOverride.HasValue && !smartDiffOverride.Value)
							{
								D365DiffSessionCoordinator.RegisterExplicitRawPair(
									filePathsAndLabels.SourceFilePathAndLabel.FilePath,
									filePathsAndLabels.TargetFilePathAndLabel.FilePath,
									currentFileName,
									null,
									null,
									baseCaption: currentFileName,
									leftLabel: filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString(),
									rightLabel: filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString(),
									managedTempDirectory: tempDiffFilesDirectory);
							}
						}
					}
					catch (OperationCanceledException)
					{
						IsCompareOperationsCancelled = true;
						if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
							ForceDeleteDirectory(tempDiffFilesDirectory);
						break;
					}
					// Catch any errors thrown when trying to get or parse the files.
					catch (Exception ex)
					{
						var errors = DiffAllFilesHelper.FormatExceptionMessages(ex);
						ShowNotification(D365Localization.Format("NotifyUnexpectedErrorFormat", errors), NotificationType.Error);

						// Move on to the next item to compare.
						continue;
					}

					var fileExtension = Path.GetExtension(pendingChange.LocalOrServerFilePath);
					var diffToolConfigurationAndExtension = diffToolConfigurations.FirstOrDefault(d => d.FileExtension.Equals(fileExtension, StringComparison.OrdinalIgnoreCase) || d.FileExtension.Equals(".*", StringComparison.OrdinalIgnoreCase));

					// If this file type is configured to use an external diff tool.
					if (diffToolConfigurationAndExtension != null)
					{
						// Perform the diff for this file in the configured external tool.
						OpenFileDiffInExternalDiffTool(diffToolConfigurationAndExtension.DiffToolConfiguration, filePathsAndLabels, tempDiffFilesDirectory);
					}
					// Else this file type is not explicitly configured, so use the default built-in Visual Studio diff tool.
					else
					{
						// Perform the diff for this file using the built-in Visual Studio diff tool.
						await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
						OpenFileDiffInVsDiffTool(filePathsAndLabels, tempDiffFilesDirectory, Path.GetFileName(pendingChange.LocalOrServerFilePath), dte2);
					}

					// Stop processing on the UI thread very briefly in order to check and process if the Cancel button was clicked, and to allow any UI updates to be shown.
					await Task.Delay(DiffAllFilesHelper.DEFAULT_UI_THREAD_AWAIT_TIME_TO_ALLOW_OTHER_UI_OPERATIONS_TO_PROCESS);

					// If we have reached the maximum number of diff tool instances to launch for this set AND there are still more to launch, OR the user cancelled the compare operations.
					if (((ExternalDiffToolProcessIdsRunningInThisSet.Count + VsDiffToolTabCaptionsStillOpenInThisSet.Count) % settings.NumberOfIndividualFilesToCompareAtATime == 0 &&
						NumberOfFilesCompared < NumberOfFilesToCompare) || IsCompareOperationsCancelled)
					{
						// Dismiss the progress dialog before waiting so it never blocks the user while reviewing opened diff windows.
						if (progressDialog != null)
						{
							progressDialog.Dispose();
							progressDialog = null;
						}

						await WaitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledAsync(dte2);

						if (!IsCompareOperationsCancelled && showProgressDialog && NumberOfFilesCompared < NumberOfFilesToCompare)
						{
							await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
							progressDialog = new VsProgressDialogHelper(D365Localization.Get("ProgressDialogCaption"));
							progressDialog.Start(D365Localization.Format("ProgressResumeFormat", NumberOfFilesCompared, NumberOfFilesToCompare), NumberOfFilesToCompare);
						}
					}

					// If the user wants to cancel comparing the rest of the files in this set, break out of the loop so we stop comparing more files.
					if (IsCompareOperationsCancelled)
						break;
				}
			}
			finally
			{
				if (progressDialog != null)
				{
					progressDialog.Dispose();
					progressDialog = null;
				}

				if (_activeCompareCancellationTokenSource != null)
				{
					_activeCompareCancellationTokenSource.Dispose();
					_activeCompareCancellationTokenSource = null;
				}
			}
		}

		private void PreloadSessionOverlayLabels(List<IFileChange> itemsToCompare)
		{
			D365LabelResolver.ClearSessionOverlay();
			if (itemsToCompare == null)
			{
				return;
			}

			foreach (var item in itemsToCompare)
			{
				string path = item.LocalOrServerFilePath ?? string.Empty;
				if (!path.EndsWith(".label.txt", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				try
				{
					if (!string.IsNullOrWhiteSpace(item.LocalFilePath) && File.Exists(item.LocalFilePath))
					{
						string content = File.ReadAllText(item.LocalFilePath, Encoding.UTF8);
						D365LabelResolver.RegisterSessionLabelFileContent(path, content);
					}
					else if (item is ITfsFileChange tfsChange && !item.IsDelete && !string.IsNullOrWhiteSpace(tfsChange.ShelvesetName))
					{
						string tempFile = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", "lbl_" + Path.GetRandomFileName() + ".label.txt");
						Directory.CreateDirectory(Path.GetDirectoryName(tempFile));
						try
						{
							tfsChange.DownloadShelvedFile(tempFile);
							if (File.Exists(tempFile))
							{
								D365LabelResolver.RegisterSessionLabelFileContent(path, File.ReadAllText(tempFile, Encoding.UTF8));
							}
						}
						finally
						{
							try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
						}
					}
				}
				catch
				{
				}
			}
		}

		private string BuildReviewSessionKey(IFileChange sampleChange, CompareVersion compareVersion)
		{
			var tfsChange = sampleChange as ITfsFileChange;
			switch (this.SectionType)
			{
				case SectionTypes.PendingChanges:
					return string.Format("PendingChanges|{0}", compareVersion.Value);
				case SectionTypes.ChangesetDetails:
					return string.Format("Changeset|{0}", tfsChange != null ? tfsChange.Version : 0);
				case SectionTypes.ShelvesetDetails:
				case SectionTypes.CodeReviewDetails:
				case SectionTypes.FindShelvesets:
					string shelveset = (tfsChange != null && !string.IsNullOrWhiteSpace(tfsChange.ShelvesetName)) ? tfsChange.ShelvesetName : "Shelveset";
					return string.Format("Shelveset|{0}", shelveset);
				default:
					return "Default";
			}
		}

		private string BuildReviewSessionTitle(IFileChange sampleChange, CompareVersion compareVersion, int fileCount)
		{
			var tfsChange = sampleChange as ITfsFileChange;
			switch (this.SectionType)
			{
				case SectionTypes.PendingChanges:
					return D365Localization.Format("ReviewTitlePendingChanges", fileCount);
				case SectionTypes.ChangesetDetails:
					return D365Localization.Format("ReviewTitleChangeset", tfsChange != null ? tfsChange.Version : 0, fileCount);
				case SectionTypes.ShelvesetDetails:
				case SectionTypes.CodeReviewDetails:
				case SectionTypes.FindShelvesets:
					string shelveset = (tfsChange != null && !string.IsNullOrWhiteSpace(tfsChange.ShelvesetName)) ? tfsChange.ShelvesetName : "Shelveset";
					return D365Localization.Format("ReviewTitleShelveset", shelveset, fileCount);
				default:
					return D365Localization.Get("ReviewDefaultTitle");
			}
		}

		/// <summary>
		/// Invoked when the user clicks "Open Diff" on any file card inside the GitHub PR-style Review window.
		/// Respects <paramref name="openRawXml"/> so each file can open EITHER its D365 Smart .xpp view OR its Native Raw XML diff!
		/// </summary>
		private void OpenReviewModelInSingleFileDiff(D365ReviewFileModel model, bool openRawXml)
		{
			if (model == null)
			{
				return;
			}

			OpenReviewModelInSingleFileDiffAsync(model, openRawXml).FireAndForget();
		}

		private void OpenReviewModelLocalFile(D365ReviewFileModel model)
		{
			if (model == null || string.IsNullOrWhiteSpace(model.LocalWorkspaceFilePath))
			{
				return;
			}

			OpenReviewModelLocalFileAsync(model.LocalWorkspaceFilePath).FireAndForget();
		}

		private async Task OpenReviewModelLocalFileAsync(string localFilePath)
		{
			if (string.IsNullOrWhiteSpace(localFilePath) || !File.Exists(localFilePath))
			{
				return;
			}

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
			var dte2 = PackageHelper.DTE2;
			if (dte2 == null)
			{
				return;
			}

			try
			{
				dte2.ItemOperations.OpenFile(localFilePath);
			}
			catch (Exception ex)
			{
				var errors = DiffAllFilesHelper.FormatExceptionMessages(ex);
				ShowNotification(D365Localization.Format("NotifyUnexpectedErrorFormat", errors), NotificationType.Warning);
			}
		}

		private async Task OpenReviewModelInSingleFileDiffAsync(D365ReviewFileModel model, bool openRawXml)
		{
			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

			var dte2 = PackageHelper.DTE2;
			if (dte2 == null)
			{
				ShowNotification("Could not get a handle to DTE2 to open single-file diff.", NotificationType.Error);
				return;
			}

			string srcPath = (openRawXml && !string.IsNullOrWhiteSpace(model.RawSourceFilePath)) ? model.RawSourceFilePath : model.SourceFilePath;
			string tgtPath = (openRawXml && !string.IsNullOrWhiteSpace(model.RawTargetFilePath)) ? model.RawTargetFilePath : model.TargetFilePath;

			if (string.IsNullOrWhiteSpace(srcPath) || !File.Exists(srcPath) ||
				string.IsNullOrWhiteSpace(tgtPath) || !File.Exists(tgtPath))
			{
				ShowNotification(D365Localization.Get("NotifyTempCacheCleared"), NotificationType.Warning);
				return;
			}

			string modeSuffix = openRawXml ? " [Raw XML]" : string.Empty;
			var sourceLabel = new FileLabel(model.SourceLabelPrefix ?? string.Empty, (model.SourceLabelDetail ?? model.DisplayFileName ?? string.Empty) + modeSuffix, string.Empty);
			var targetLabel = new FileLabel(model.TargetLabelPrefix ?? string.Empty, (model.TargetLabelDetail ?? model.DisplayFileName ?? string.Empty) + modeSuffix, string.Empty);
			var pathsAndLabels = new SourceAndTargetFilePathsAndLabels(
				new FilePathAndLabel(srcPath, sourceLabel),
				new FilePathAndLabel(tgtPath, targetLabel));

			var currentSettings = DiffAllFilesSettings.CurrentSettings;
			var diffToolConfigurations = (currentSettings == null || currentSettings.UseExternalDiffTool)
				? DiffAllFilesHelper.TfsDiffToolsConfigured
				: new List<FileExtensionDiffToolConfiguration>();
			var fileExtension = Path.GetExtension(model.LogicalPath ?? model.DisplayFileName ?? string.Empty);
			var diffToolConfigurationAndExtension = diffToolConfigurations.FirstOrDefault(
				d => d.FileExtension.Equals(fileExtension, StringComparison.OrdinalIgnoreCase) || d.FileExtension.Equals(".*", StringComparison.OrdinalIgnoreCase));

			if (diffToolConfigurationAndExtension != null)
			{
				OpenFileDiffInExternalDiffTool(
					diffToolConfigurationAndExtension.DiffToolConfiguration,
					pathsAndLabels,
					model.TempDirectory ?? string.Empty,
					deleteTempDirectoryOnClose: false);
			}
			else
			{
				if (model.IsD365Object)
				{
					if (openRawXml)
					{
						D365DiffSessionCoordinator.RegisterExplicitRawPair(
							srcPath,
							tgtPath,
							model.DisplayFileName,
							model.ObjectType,
							model.ObjectName,
							baseCaption: model.DisplayFileName,
							leftLabel: sourceLabel.ToString(),
							rightLabel: targetLabel.ToString(),
							managedTempDirectory: model.TempDirectory);
					}
					else if (!string.IsNullOrWhiteSpace(model.RawSourceFilePath) && !string.IsNullOrWhiteSpace(model.RawTargetFilePath))
					{
						D365DiffSessionCoordinator.RegisterSmartDiffPair(
							srcPath,
							tgtPath,
							model.RawSourceFilePath,
							model.RawTargetFilePath,
							model.DisplayFileName,
							model.ObjectType,
							model.ObjectName,
							baseCaption: model.DisplayFileName,
							leftLabel: sourceLabel.ToString(),
							rightLabel: targetLabel.ToString(),
							managedTempDirectory: model.TempDirectory);
					}
				}

				OpenFileDiffInVsDiffTool(
					pathsAndLabels,
					model.TempDirectory ?? string.Empty,
					model.DisplayFileName ?? string.Empty,
					dte2,
					deleteTempDirectoryOnClose: false);
			}
		}

		/// <summary>
		/// Opens all of the Combined files in their respective difference tools.
		/// </summary>
		/// <param name="combinedDiffToolConfigurationsAndFilePaths">The combined difference tool configurations and file paths.</param>
		/// <param name="dte2">The dte2.</param>
		private void OpenAllCombinedFilesInTheirRespectiveDiffTools(Dictionary<DiffToolConfiguration, SourceAndTargetFilePathsAndLabels> combinedDiffToolConfigurationsAndFilePaths, DTE2 dte2)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			// Loop through each diff tool to use and launch it.
			foreach (var combinedFileSet in combinedDiffToolConfigurationsAndFilePaths)
			{
				var diffToolConfiguration = combinedFileSet.Key;
				var filesAndLabels = combinedFileSet.Value;
				var tempFilesDirectory = Path.GetDirectoryName(filesAndLabels.SourceFilePathAndLabel.FilePath);

				// If this set should be compared in the default Visual Studio diff tool.
				if (diffToolConfiguration == DiffToolConfiguration.VsBuiltInDiffToolConfiguration)
				{
					// Perform the diff for this file using the built-in Visual Studio diff tool.
					OpenFileDiffInVsDiffTool(filesAndLabels, tempFilesDirectory, string.Empty, dte2);
				}
				else
				{
					// Perform the diff for this file in the configured external tool.
					OpenFileDiffInExternalDiffTool(diffToolConfiguration, filesAndLabels, tempFilesDirectory);
				}
			}

			// Since we compare all of the files at once we don't have separate "file sets", so clear our Set lists out.
			lock (ExternalDiffToolProcessIdsRunningLock)
			{
				ExternalDiffToolProcessIdsRunningInThisSet.Clear();
			}
			lock (VsDiffToolTabCaptionsStillOpenLock)
			{
				VsDiffToolTabCaptionsStillOpenInThisSet.Clear();
			}
		}

		/// <summary>
		/// Creates the Combined files required and appends the Source and Target files contents to them.
		/// </summary>
		private async Task AppendFilesContentsToCombinedFilesAsync(FileExtensionDiffToolConfiguration diffToolConfigurationAndExtension, Dictionary<DiffToolConfiguration, SourceAndTargetFilePathsAndLabels> combinedDiffToolConfigurationsAndFilePaths,
			CompareVersion compareVersion, IFileChange fileChange, SourceAndTargetFilePathsAndLabels filePathsAndLabels, DiffAllFilesSettings settings, string tempDiffFilesDirectory, bool useXppExtension)
		{
			// Get the Diff Tool Configuration that should be used to diff this file.
			var diffToolConfigKey = (diffToolConfigurationAndExtension == null)
				? DiffToolConfiguration.VsBuiltInDiffToolConfiguration
				: diffToolConfigurationAndExtension.DiffToolConfiguration;

			// If we haven't created the Combine files for this diff tool configuration yet, create them.
			if (!combinedDiffToolConfigurationsAndFilePaths.ContainsKey(diffToolConfigKey))
			{
				// Create the Combined files to hold all of their contents (use .xpp extension when D365 smart diff is active for X++ syntax highlighting).
				SourceAndTargetFilePathsAndLabels combinedFilePathsAndLabels;
				string combinedTempDiffFilesDirectory;
				string combinedFileName = useXppExtension ? "CombinedFiles.xpp" : "CombinedFiles";
				GetTemporarySourceAndTargetFilePaths(combinedFileName, out combinedFilePathsAndLabels, out combinedTempDiffFilesDirectory);

				// Create and apply the labels to use for the Combined files.
				string sourceVersionForLabel = compareVersion.ToString();
				string targetVersionForLabel = string.Empty;
				switch (this.SectionType)
				{
					case SectionTypes.PendingChanges:
						targetVersionForLabel = "Local Changes";
						break;
					case SectionTypes.ChangesetDetails:
						targetVersionForLabel = string.Format("Changeset {0}", (fileChange as ITfsFileChange).Version);
						break;
					case SectionTypes.ShelvesetDetails:
					case SectionTypes.CodeReviewDetails:
					case SectionTypes.FindShelvesets:
						targetVersionForLabel = string.Format("Shelveset '{0}'", (fileChange as ITfsFileChange).ShelvesetName);
						break;
				}
				combinedFilePathsAndLabels = combinedFilePathsAndLabels.GetCopyWithNewFileLabels(new FileLabel("Combined Files", string.Empty, sourceVersionForLabel),
					new FileLabel("Combined Files", string.Empty, targetVersionForLabel));

				// Add this diff tool configuration to our dictionary.
				combinedDiffToolConfigurationsAndFilePaths.Add(diffToolConfigKey, combinedFilePathsAndLabels);
			}

			// Get a shortcut handle to the Combined files to write to.
			var combinedFiles = combinedDiffToolConfigurationsAndFilePaths[diffToolConfigKey];

			// Create the labels to use for the header information.
			var sourceFileLabelString = filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString();
			var targetFileLabelString = filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString();
			// If the file headers for the Source and Target should match, use the same header for both.
			if (settings.UseSameHeadersForCombinedFiles)
			{
				var fileLabelStringToUseForBothFiles = string.Format("{0} vs. {1}", sourceFileLabelString, targetFileLabelString);

				// If the Prefix and FilePath for both labels match, just include them once and display the different versions.
				if (filePathsAndLabels.SourceFilePathAndLabel.FileLabel.Prefix.Equals(filePathsAndLabels.TargetFilePathAndLabel.FileLabel.Prefix) &&
					filePathsAndLabels.SourceFilePathAndLabel.FileLabel.FilePath.Equals(filePathsAndLabels.TargetFilePathAndLabel.FileLabel.FilePath))
				{
					fileLabelStringToUseForBothFiles = string.Format("{0} vs. {1}", sourceFileLabelString, filePathsAndLabels.TargetFilePathAndLabel.FileLabel.Version);
				}

				// Make both headers match and display both pieces of information.
				sourceFileLabelString = fileLabelStringToUseForBothFiles;
				targetFileLabelString = fileLabelStringToUseForBothFiles;
			}

			// Do heavy I/O operations asynchronously.
			await Task.Run(() =>
			{
				bool wasAbleToReadFileContents = true;

				// Get the original files' contents.
				string sourceFileContents = string.Empty;
				try
				{
					sourceFileContents = File.ReadAllText(filePathsAndLabels.SourceFilePathAndLabel.FilePath);
				}
				catch
				{
					ShowNotification(string.Format("Unable to access file path '{0}', so it will not be compared.", filePathsAndLabels.SourceFilePathAndLabel.FilePath), NotificationType.Warning);
					wasAbleToReadFileContents = false;
				}

				string targetFileContents = string.Empty;
				try
				{
					targetFileContents = File.ReadAllText(filePathsAndLabels.TargetFilePathAndLabel.FilePath);
				}
				catch
				{
					ShowNotification(string.Format("Unable to access file path '{0}', so it will not be compared.", filePathsAndLabels.TargetFilePathAndLabel.FilePath), NotificationType.Warning);
					wasAbleToReadFileContents = false;
				}

				// Now that we've read the original temp files contents in, delete them if they still exist.
				if (!string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
					ForceDeleteDirectory(tempDiffFilesDirectory);

				// If we were not able to get the file contents, just exit since we have nothing to append to the Combined files.
				if (!wasAbleToReadFileContents)
					return;

				// Append the source file's contents with identical anchor separator lines so edits at line 1 never bleed into headers.
				var combinedSourceFileContentsToAppend = new StringBuilder();
				combinedSourceFileContentsToAppend.AppendLine("// " + new string('=', 74));
				combinedSourceFileContentsToAppend.AppendLine("// FILE: " + sourceFileLabelString);
				combinedSourceFileContentsToAppend.AppendLine("// " + new string('=', 74));
				combinedSourceFileContentsToAppend.AppendLine("// --- BEGIN FILE CONTENT ---");
				combinedSourceFileContentsToAppend.AppendLine();
				combinedSourceFileContentsToAppend.AppendLine(sourceFileContents);
				combinedSourceFileContentsToAppend.AppendLine("// --- END FILE CONTENT ---");
				combinedSourceFileContentsToAppend.AppendLine();
				File.AppendAllText(combinedFiles.SourceFilePathAndLabel.FilePath, combinedSourceFileContentsToAppend.ToString());

				// Append the target file's contents with identical anchor separator lines so edits at line 1 never bleed into headers.
				var combinedTargetFileContentsToAppend = new StringBuilder();
				combinedTargetFileContentsToAppend.AppendLine("// " + new string('=', 74));
				combinedTargetFileContentsToAppend.AppendLine("// FILE: " + targetFileLabelString);
				combinedTargetFileContentsToAppend.AppendLine("// " + new string('=', 74));
				combinedTargetFileContentsToAppend.AppendLine("// --- BEGIN FILE CONTENT ---");
				combinedTargetFileContentsToAppend.AppendLine();
				combinedTargetFileContentsToAppend.AppendLine(targetFileContents);
				combinedTargetFileContentsToAppend.AppendLine("// --- END FILE CONTENT ---");
				combinedTargetFileContentsToAppend.AppendLine();
				File.AppendAllText(combinedFiles.TargetFilePathAndLabel.FilePath, combinedTargetFileContentsToAppend.ToString());
			});
		}

		/// <summary>
		/// Waits for all difference tool windows in this set of files to be closed, or for the user to cancel or request the next set of files to be compared.
		/// <para>Returns True if everything finished properly, and False if the user cancelled the operations.</para>
		/// </summary>
		/// <param name="dte2">The dte2.</param>
		private void EnsureWindowEventsAttached(DTE2 dte2)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			if (_windowEventsAttached || dte2 == null)
			{
				return;
			}

			try
			{
				_dteWindowEvents = dte2.Events.WindowEvents;
				if (_dteWindowEvents != null)
				{
					_dteWindowEvents.WindowClosing += DteWindowEvents_WindowClosing;
					_windowEventsAttached = true;
				}
			}
			catch
			{
				_windowEventsAttached = false;
			}
		}

		private void DteWindowEvents_WindowClosing(Window window)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			if (window == null)
			{
				return;
			}

			string closedCaption;
			try
			{
				closedCaption = window.Caption;
			}
			catch
			{
				return;
			}

			if (string.IsNullOrEmpty(closedCaption))
			{
				return;
			}

			TrackedVsDiffTabInfo tabInfo = null;
			bool setIsNowEmpty = false;

			lock (VsDiffToolTabCaptionsStillOpenLock)
			{
				if (VsDiffToolTabCaptionsStillOpen.Contains(closedCaption))
				{
					VsDiffToolTabCaptionsStillOpen.Remove(closedCaption);
				}

				if (VsDiffToolTabCaptionsStillOpenInThisSet.Contains(closedCaption))
				{
					VsDiffToolTabCaptionsStillOpenInThisSet.Remove(closedCaption);
					if (VsDiffToolTabCaptionsStillOpenInThisSet.Count == 0)
					{
						setIsNowEmpty = true;
					}
				}

				if (_trackedVsDiffTabs.TryGetValue(closedCaption, out tabInfo))
				{
					_trackedVsDiffTabs.Remove(closedCaption);
				}
			}

			if (setIsNowEmpty)
			{
				_vsDiffTabsInSetClosedEvent.Set();
			}

			if (tabInfo != null && tabInfo.DeleteTempDirectoryOnClose && !string.IsNullOrWhiteSpace(tabInfo.TempDirectory))
			{
				string dirToDelete = tabInfo.TempDirectory;
				Task.Run(async () =>
				{
					// Brief grace delay so Visual Studio releases open text-buffer handles before cleanup.
					await Task.Delay(500);
					if (Directory.Exists(dirToDelete))
					{
						ForceDeleteDirectory(dirToDelete);
					}
				}).FireAndForget();
			}
		}

		private async Task WaitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledAsync(DTE2 dte2)
		{
			var cancellationToken = _waitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledCancellationTokenSource.Token;

			// Event-driven AsyncManualResetEvent for Next Set / Cancel button signals
			_nextSetOrCancelEvent.Reset();
			if (_compareNextSetOfFiles || IsCompareOperationsCancelled)
			{
				_nextSetOrCancelEvent.Set();
			}

			// Wait for external diff tool processes to exit (event-driven Process.Exited where possible)
			var waitForAllExternalDiffToolProcessFromThisSetToCloseTasks = ExternalDiffToolProcessIdsRunningInThisSet.Select(processId => Task.Run(async () =>
			{
				try
				{
					using (var process = System.Diagnostics.Process.GetProcessById(processId))
					{
						if (process.HasExited) return;
						var exitedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						process.EnableRaisingEvents = true;
						process.Exited += (s, e) => exitedTcs.TrySetResult(true);
						if (process.HasExited) return;
						using (cancellationToken.Register(() => exitedTcs.TrySetResult(false)))
						{
							await exitedTcs.Task;
						}
					}
				}
				catch (ArgumentException)
				{ }
				catch (InvalidOperationException)
				{ }
			}, cancellationToken));

			// Event-driven wait for all VS Diff tabs in this set to close via DTE WindowEvents.WindowClosing
			Task waitForAllVsDiffToolTabsFromThisSetToCloseTask;
			if (_windowEventsAttached)
			{
				bool allTabsAlreadyClosed;
				lock (VsDiffToolTabCaptionsStillOpenLock)
				{
					_vsDiffTabsInSetClosedEvent.Reset();
					allTabsAlreadyClosed = VsDiffToolTabCaptionsStillOpenInThisSet.Count == 0;
				}

				if (allTabsAlreadyClosed)
				{
					_vsDiffTabsInSetClosedEvent.Set();
				}

				waitForAllVsDiffToolTabsFromThisSetToCloseTask = _vsDiffTabsInSetClosedEvent.WaitAsync(cancellationToken);
			}
			else
			{
				// Fallback only if DTE WindowEvents could not be attached
				waitForAllVsDiffToolTabsFromThisSetToCloseTask = Task.Run(async () =>
				{
					while (!cancellationToken.IsCancellationRequested && VsDiffToolTabCaptionsStillOpenInThisSet.Count > 0)
					{
						await Task.Delay(DiffAllFilesHelper.DEFAULT_THREAD_SLEEP_TIME, CancellationToken.None);
						await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
						var openWindowsInVs = dte2.Windows;
						for (int diffWindowIndex = (VsDiffToolTabCaptionsStillOpenInThisSet.Count - 1); diffWindowIndex >= 0; diffWindowIndex--)
						{
							if (diffWindowIndex > (VsDiffToolTabCaptionsStillOpenInThisSet.Count - 1)) break;
							string caption = VsDiffToolTabCaptionsStillOpenInThisSet[diffWindowIndex];
							try
							{
#pragma warning disable VSTHRD010
								bool isStillOpen = openWindowsInVs.Cast<Window>().Any(w => w.Caption.Equals(caption));
#pragma warning restore VSTHRD010
								if (!isStillOpen && diffWindowIndex < VsDiffToolTabCaptionsStillOpenInThisSet.Count)
									VsDiffToolTabCaptionsStillOpenInThisSet.RemoveAt(diffWindowIndex);
							}
							catch
							{
								break;
							}
						}
					}
				});
			}

			var waitForAllDiffToolWindowsFromThisSetToCloseTasks = new List<Task>(waitForAllExternalDiffToolProcessFromThisSetToCloseTasks);
			waitForAllDiffToolWindowsFromThisSetToCloseTasks.Add(waitForAllVsDiffToolTabsFromThisSetToCloseTask);

			this.IsBusy = false;
			await Task.WhenAny(Task.WhenAll(waitForAllDiffToolWindowsFromThisSetToCloseTasks), _nextSetOrCancelEvent.WaitAsync());
			this.IsBusy = true;

			_waitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledCancellationTokenSource.Cancel();
			_waitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledCancellationTokenSource = new CancellationTokenSource();
			_compareNextSetOfFiles = false;

			if (IsCompareOperationsCancelled)
				return;

			lock (ExternalDiffToolProcessIdsRunningLock)
			{
				ExternalDiffToolProcessIdsRunningInThisSet.Clear();
			}
			lock (VsDiffToolTabCaptionsStillOpenLock)
			{
				VsDiffToolTabCaptionsStillOpenInThisSet.Clear();
			}
		}
		private CancellationTokenSource _waitForAllDiffToolWindowsInThisSetOfFilesToBeClosedOrCancelledCancellationTokenSource = new CancellationTokenSource();

		/// <summary>
		/// Opens the file difference in built-in Visual Studio difference tool using event-driven window close tracking.
		/// </summary>
		private void OpenFileDiffInVsDiffTool(SourceAndTargetFilePathsAndLabels filePathsAndLabels, string tempDiffFilesDirectory, string fileName, DTE2 dte2, bool deleteTempDirectoryOnClose = true)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			EnsureWindowEventsAttached(dte2);

			// Get if the user should be able to edit the files to save changes back to them; only allow it if they are not temp files.
			bool sourceIsTemp = !string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && filePathsAndLabels.SourceFilePathAndLabel.FilePath.StartsWith(tempDiffFilesDirectory, StringComparison.OrdinalIgnoreCase);
			bool targetIsTemp = !string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && filePathsAndLabels.TargetFilePathAndLabel.FilePath.StartsWith(tempDiffFilesDirectory, StringComparison.OrdinalIgnoreCase);

			// Launch the VS diff tool to diff this file.
			Difference.VisualDiffFiles(filePathsAndLabels.SourceFilePathAndLabel.FilePath, filePathsAndLabels.TargetFilePathAndLabel.FilePath,
				filePathsAndLabels.SourceFilePathAndLabel.FileLabel.Prefix, filePathsAndLabels.TargetFilePathAndLabel.FileLabel.Prefix,
				filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToStringWithoutPrefix(), filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToStringWithoutPrefix(),
				sourceIsTemp, targetIsTemp);

			// Make sure multiple diff tabs do not replace each other in the Preview Tab.
			if (PackageHelper.IsCommandAvailable("Window.KeepTabOpen"))
				dte2.ExecuteCommand("Window.KeepTabOpen");

			string diffToolWindowCaption = dte2.ActiveWindow != null ? dte2.ActiveWindow.Caption : string.Empty;
			string baseNameWithoutExt = !string.IsNullOrWhiteSpace(fileName) ? Path.GetFileNameWithoutExtension(fileName) : string.Empty;
			if (!diffToolWindowCaption.Contains(fileName) &&
				(string.IsNullOrWhiteSpace(baseNameWithoutExt) || !diffToolWindowCaption.Contains(baseNameWithoutExt)) &&
				(!diffToolWindowCaption.Contains(filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToStringWithoutPrefix()) &&
				!diffToolWindowCaption.Contains(filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToStringWithoutPrefix())))
				return;

			lock (VsDiffToolTabCaptionsStillOpenLock)
			{
				VsDiffToolTabCaptionsStillOpen.Add(diffToolWindowCaption);
				VsDiffToolTabCaptionsStillOpenInThisSet.Add(diffToolWindowCaption);
				_trackedVsDiffTabs[diffToolWindowCaption] = new TrackedVsDiffTabInfo
				{
					TempDirectory = tempDiffFilesDirectory,
					DeleteTempDirectoryOnClose = deleteTempDirectoryOnClose
				};
			}

			// Only fall back to polling if DTE WindowEvents could not be attached
			if (!_windowEventsAttached)
			{
				Task.Run(async () =>
				{
					string vsDiffToolWindowStillOpenCaption = diffToolWindowCaption;
					var tempDirectory = tempDiffFilesDirectory;
					bool shouldDeleteTempDir = deleteTempDirectoryOnClose;
					bool windowIsStillOpen = true;

					do
					{
						await Task.Delay(DiffAllFilesHelper.DEFAULT_THREAD_SLEEP_TIME);
						try
						{
							await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
							var openWindowsInVS = dte2.Windows;
#pragma warning disable VSTHRD010
							windowIsStillOpen = openWindowsInVS.Cast<Window>().Any(window => window.Caption.Equals(vsDiffToolWindowStillOpenCaption));
#pragma warning restore VSTHRD010
						}
						catch
						{ }
					} while (windowIsStillOpen);

					lock (VsDiffToolTabCaptionsStillOpenLock)
					{
						if (VsDiffToolTabCaptionsStillOpen.Contains(vsDiffToolWindowStillOpenCaption))
							VsDiffToolTabCaptionsStillOpen.Remove(vsDiffToolWindowStillOpenCaption);
						if (VsDiffToolTabCaptionsStillOpenInThisSet.Contains(vsDiffToolWindowStillOpenCaption))
							VsDiffToolTabCaptionsStillOpenInThisSet.Remove(vsDiffToolWindowStillOpenCaption);
						_trackedVsDiffTabs.Remove(vsDiffToolWindowStillOpenCaption);
					}

					if (shouldDeleteTempDir && !string.IsNullOrWhiteSpace(tempDirectory) && Directory.Exists(tempDirectory))
						ForceDeleteDirectory(tempDirectory);
				}).FireAndForget();
			}
		}

		/// <summary>
		/// Opens the file difference in external difference tool.
		/// </summary>
		/// <param name="diffToolConfiguration">The difference tool configuration to use to diff the files.</param>
		/// <param name="filePathsAndLabels">The file paths and labels.</param>
		/// <param name="tempDiffFilesDirectory">The temporary difference files directory holding the temp files.</param>
		/// <param name="deleteTempDirectoryOnClose">Whether to delete the temp directory after the external diff process exits.</param>
		private void OpenFileDiffInExternalDiffTool(DiffToolConfiguration diffToolConfiguration, SourceAndTargetFilePathsAndLabels filePathsAndLabels, string tempDiffFilesDirectory, bool deleteTempDirectoryOnClose = true)
		{
			// Get if the user should be able to edit the files to save changes back to them; only allow it if they are not temp files.
			bool sourceIsTemp = !string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && filePathsAndLabels.SourceFilePathAndLabel.FilePath.StartsWith(tempDiffFilesDirectory, StringComparison.OrdinalIgnoreCase);
			bool targetIsTemp = !string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && filePathsAndLabels.TargetFilePathAndLabel.FilePath.StartsWith(tempDiffFilesDirectory, StringComparison.OrdinalIgnoreCase);
			if (sourceIsTemp)
				MakeFileReadOnly(filePathsAndLabels.SourceFilePathAndLabel.FilePath);
			if (targetIsTemp)
				MakeFileReadOnly(filePathsAndLabels.TargetFilePathAndLabel.FilePath);

			// Build the arguments to pass to the diff tool's executable using safe CommandLineToArgvW escaping.
			string diffToolArguments = diffToolConfiguration.ExecutableArgumentFormat;
			diffToolArguments = diffToolArguments.Replace("%1", DiffAllFilesHelper.EscapeCommandLineArgument(filePathsAndLabels.SourceFilePathAndLabel.FilePath));
			diffToolArguments = diffToolArguments.Replace("%2", DiffAllFilesHelper.EscapeCommandLineArgument(filePathsAndLabels.TargetFilePathAndLabel.FilePath));
			diffToolArguments = diffToolArguments.Replace("%6", DiffAllFilesHelper.EscapeCommandLineArgument(filePathsAndLabels.SourceFilePathAndLabel.FileLabel.ToString()));
			diffToolArguments = diffToolArguments.Replace("%7", DiffAllFilesHelper.EscapeCommandLineArgument(filePathsAndLabels.TargetFilePathAndLabel.FileLabel.ToString()));

			// Launch the configured diff tool to diff this file.
			var diffToolProcess = new System.Diagnostics.Process
			{
				StartInfo =
				{
					FileName = diffToolConfiguration.ExecutableFilePath,
					Arguments = diffToolArguments,
					CreateNoWindow = true,
					UseShellExecute = false
				}
			};

			try
			{
				diffToolProcess.Start();
			}
			catch (Exception ex)
			{
				throw new Exception(string.Format("It appears that your diff tool is not configured correctly. Most likely the path to the executable is not correct or is not the correct format (e.g. requires backslashes or double quotes to be escaped). We attempted to invoke the diff tool using the following command: '{0} {1}'.", diffToolConfiguration.ExecutableFilePath, diffToolArguments), ex);
			}

			// Add this process to our list of external diff tool processes currently running.
			int diffToolProcessId = diffToolProcess.Id;
			lock (ExternalDiffToolProcessIdsRunningLock)
			{
				ExternalDiffToolProcessIdsRunning.Add(diffToolProcessId);
				ExternalDiffToolProcessIdsRunningInThisSet.Add(diffToolProcessId);
			}

			// Start a new Task to monitor for when this external diff tool window is closed, and remove it from our list of running processes.
			Task.Run(async () =>
			{
				bool shouldDeleteTempDir = deleteTempDirectoryOnClose;
				try
				{
					// Loop until the diff tool window is closed.
					System.Diagnostics.Process process = null;
					do
					{
						await Task.Delay(DiffAllFilesHelper.DEFAULT_THREAD_SLEEP_TIME);
						process = System.Diagnostics.Process.GetProcessById(diffToolProcessId);
					} while (!process.HasExited);
				}
				// Catch and eat the exception thrown if the process no longer exists.
				catch (ArgumentException)
				{ }

				// Now that the diff tool window has been closed, remove it from our lists of running diff tool processes.
				lock (ExternalDiffToolProcessIdsRunningLock)
				{
					if (ExternalDiffToolProcessIdsRunning.Contains(diffToolProcessId))
						ExternalDiffToolProcessIdsRunning.Remove(diffToolProcessId);
					if (ExternalDiffToolProcessIdsRunningInThisSet.Contains(diffToolProcessId))
						ExternalDiffToolProcessIdsRunningInThisSet.Remove(diffToolProcessId);
				}

				// Delete the temp files if they still exist.
				if (shouldDeleteTempDir && !string.IsNullOrWhiteSpace(tempDiffFilesDirectory) && Directory.Exists(tempDiffFilesDirectory))
					ForceDeleteDirectory(tempDiffFilesDirectory);
			}).FireAndForget();
		}

		/// <summary>
		/// Sets the file's read-only attribute to true.
		/// </summary>
		/// <param name="filePath">The file path.</param>
		private void MakeFileReadOnly(string filePath)
		{
			if (File.Exists(filePath))
				File.SetAttributes(filePath, File.GetAttributes(filePath) | FileAttributes.ReadOnly);
		}

		/// <summary>
		/// Deletes the given Directory recursively, even if it contains read-only files. Best-effort to avoid crashing on locked temp files.
		/// </summary>
		/// <param name="directoryPath">The path.</param>
		private static void ForceDeleteDirectory(string directoryPath)
		{
			try
			{
				// If the directory doesn't exist, then we can't delete it, so just exit.
				if (!Directory.Exists(directoryPath))
					return;

				// Remove the read-only flag from the directory and any of its files before attempting to delete it so that we avoid Unauthorized Access Exceptions.
				var directoryInfo = new DirectoryInfo(directoryPath) { Attributes = FileAttributes.Normal };
				foreach (var info in directoryInfo.GetFileSystemInfos("*", SearchOption.AllDirectories))
				{
					info.Attributes = FileAttributes.Normal;
				}

				// Delete the directory recursively.
				directoryInfo.Delete(true);
			}
			catch
			{
				// Best-effort cleanup; stale directories will be swept on next VS launch.
			}
		}

		/// <summary>
		/// Downloads the files to diff and the labels that the diff tool should show.
		/// </summary>
		/// <param name="fileChange">The pending change.</param>
		/// <param name="compareVersion">The compare version.</param>
		/// <param name="filePathsAndLabels">The file paths and labels.</param>
		/// <param name="tempDiffFilesDirectory">The temporary difference files directory.</param>
		private void GetFilesToDiffAndTheirLabels(IFileChange fileChange, CompareVersion compareVersion, out SourceAndTargetFilePathsAndLabels filePathsAndLabels, out string tempDiffFilesDirectory)
		{
			// Get the file paths to save the files to.
			GetTemporarySourceAndTargetFilePaths(Path.GetFileName(fileChange.LocalOrServerFilePath), out filePathsAndLabels, out tempDiffFilesDirectory);

			// Create the files as blank files to make sure they exist.
			File.WriteAllText(filePathsAndLabels.SourceFilePathAndLabel.FilePath, string.Empty);
			File.WriteAllText(filePathsAndLabels.TargetFilePathAndLabel.FilePath, string.Empty);

			FileLabel sourceFileLabel = FileLabel.Empty;
			FileLabel targetFileLabel = FileLabel.Empty;

			// Get the source and target files to use in the compare.
			VersionSpec versionSpec;
			switch (this.SectionType)
			{
				case SectionTypes.PendingChanges:
					// We are going to need to perform TFS specific functionality here, so get the file change as a TFS file change.
					var pendingChange = fileChange as ITfsFileChange;
					if (pendingChange == null)
					{
						ShowNotification("Could not convert the File Change to a TFS Pending Change. This should never happen!", NotificationType.Error);
						return;
					}

					// If this file is being added to source control, there is no "source" file to retrieve, so set the label appropriately.
					if (pendingChange.IsAdd)
					{
						sourceFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NEW_FILE_LABEL_STRING);
					}
					else
					{
						// Get the source to compare against the file's local changes.
						switch (compareVersion.Value)
						{
							case CompareVersion.Values.WorkspaceVersion:
								pendingChange.DownloadBaseFile(filePathsAndLabels.SourceFilePathAndLabel.FilePath);
								sourceFileLabel = new FileLabel("Server", pendingChange.ServerFilePath, string.Format("C{0}", pendingChange.Version));
								break;

							case CompareVersion.Values.LatestVersion:
								versionSpec = VersionSpec.Latest;
								sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(pendingChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
									new FileLabel("Server", pendingChange.ServerFilePath, "T") :
									new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(pendingChange.ServerFilePath, versionSpec.DisplayString));
								break;
						}
					}

					// If the file is being deleted, there is no "target" file to retrieve, so set the label appropriately.
					if (pendingChange.IsDelete)
					{
						targetFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_DELETED_FILE_LABEL_STRING);
					}
					else
					{
						// Get the file's local changes, using the existing local file for the Target file.
						filePathsAndLabels = new SourceAndTargetFilePathsAndLabels(filePathsAndLabels.SourceFilePathAndLabel, new FilePathAndLabel(pendingChange.LocalFilePath));
						targetFileLabel = new FileLabel("Local", pendingChange.LocalFilePath, string.Empty);
					}
					break;

				case SectionTypes.ChangesetDetails:
					// We are going to need to perform TFS specific functionality here, so get the file change as a TFS file change.
					var changesetChange = fileChange as ITfsFileChange;
					if (changesetChange == null)
					{
						ShowNotification("Could not convert the File Change to a TFS Changeset Change. This should never happen!", NotificationType.Error);
						return;
					}

					// We are going to need to perform TFS specific functionality here, so get the file changes service as a TFS file changes service.
					var pendingChangesService = FileChangesService as ITfsPendingChangesService;
					if (pendingChangesService == null)
					{
						ShowNotification("Could not convert the File Changes Service to a TFS Pending Changes Service. This should never happen!", NotificationType.Error);
						return;
					}

					// If this file is being added to source control, there is no "source" file to retrieve, so set the label appropriately.
					if (changesetChange.IsAdd)
					{
						sourceFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NEW_FILE_LABEL_STRING);
					}
					else
					{
						// Get the source to compare against the Changeset's version.
						switch (compareVersion.Value)
						{
							case CompareVersion.Values.PreviousVersion:
								versionSpec = new ChangesetVersionSpec(changesetChange.Version - 1);
								sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(changesetChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
									new FileLabel("Server", changesetChange.ServerFilePath, string.Format("C{0}", changesetChange.Version - 1)) :
									new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(changesetChange.ServerFilePath, versionSpec.DisplayString));
								break;

							case CompareVersion.Values.WorkspaceVersion:
								if (pendingChangesService.Workspace == null)
								{
									sourceFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(changesetChange.ServerFilePath, "Workspace unavailable"));
								}
								else
								{
									versionSpec = new WorkspaceVersionSpec(pendingChangesService.Workspace);
									sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(changesetChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
										new FileLabel("Server", changesetChange.ServerFilePath, string.Format("W{0}", pendingChangesService.Workspace.DisplayName)) :
										new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(changesetChange.ServerFilePath, versionSpec.DisplayString));
								}
								break;

							case CompareVersion.Values.LatestVersion:
								versionSpec = VersionSpec.Latest;
								sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(changesetChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
									new FileLabel("Server", changesetChange.ServerFilePath, "T") :
									new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(changesetChange.ServerFilePath, versionSpec.DisplayString));
								break;
						}
					}

					// If the file is being deleted, there is no "target" file to retrieve, so set the label appropriately.
					if (changesetChange.IsDelete)
					{
						targetFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_DELETED_FILE_LABEL_STRING);
					}
					else
					{
						// Get the Changeset's version of the file.
						versionSpec = new ChangesetVersionSpec(changesetChange.Version);
						targetFileLabel = DownloadFileVersionIfItExistsInVersionControl(changesetChange, versionSpec, filePathsAndLabels.TargetFilePathAndLabel.FilePath) ?
							new FileLabel("Server", changesetChange.ServerFilePath, string.Format("C{0}", changesetChange.Version)) :
							new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(changesetChange.ServerFilePath, versionSpec.DisplayString));
					}
					break;

				case SectionTypes.ShelvesetDetails:
				case SectionTypes.CodeReviewDetails:
				case SectionTypes.FindShelvesets:
					// We are going to need to perform TFS specific functionality here, so get the file change as a TFS file change.
					var shelvesetChange = fileChange as ITfsFileChange;
					if (shelvesetChange == null)
					{
						ShowNotification("Could not convert the File Change to a TFS Shelveset Change. This should never happen!", NotificationType.Error);
						return;
					}

					// We are going to need to perform TFS specific functionality here, so get the file changes service as a TFS file changes service.
					var pendingChangesServiceForShelveset = FileChangesService as ITfsPendingChangesService;
					if (pendingChangesServiceForShelveset == null)
					{
						ShowNotification("Could not convert the File Changes Service to a TFS Pending Changes Service For Shelveset. This should never happen!", NotificationType.Error);
						return;
					}

					// If this file is being added to source control, there is no "source" file to retrieve, so set the label appropriately.
					if (shelvesetChange.IsAdd)
					{
						sourceFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NEW_FILE_LABEL_STRING);
					}
					else
					{
						// Get the source to compare against the Shelveset's version.
						switch (compareVersion.Value)
						{
							case CompareVersion.Values.UnmodifiedVersion:
								shelvesetChange.DownloadBaseFile(filePathsAndLabels.SourceFilePathAndLabel.FilePath);
								sourceFileLabel = new FileLabel("Server", shelvesetChange.ServerFilePath, string.Format("C{0}", shelvesetChange.Version));
								break;

							case CompareVersion.Values.WorkspaceVersion:
								if (pendingChangesServiceForShelveset.Workspace == null)
								{
									sourceFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(shelvesetChange.ServerFilePath, "Workspace unavailable"));
								}
								else
								{
									versionSpec = new WorkspaceVersionSpec(pendingChangesServiceForShelveset.Workspace);
									sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(shelvesetChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
										new FileLabel("Server", shelvesetChange.ServerFilePath, string.Format("W{0}", pendingChangesServiceForShelveset.Workspace.DisplayName)) :
										new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(shelvesetChange.ServerFilePath, versionSpec.DisplayString));
								}
								break;

							case CompareVersion.Values.LatestVersion:
								versionSpec = VersionSpec.Latest;
								sourceFileLabel = DownloadFileVersionIfItExistsInVersionControl(shelvesetChange, versionSpec, filePathsAndLabels.SourceFilePathAndLabel.FilePath) ?
									new FileLabel("Server", shelvesetChange.ServerFilePath, "T") :
									new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(shelvesetChange.ServerFilePath, versionSpec.DisplayString));
								break;
						}
					}

					// If the file is being deleted, there is no "target" file to retrieve, so set the label appropriately.
					if (shelvesetChange.IsDelete)
					{
						targetFileLabel = new FileLabel(DiffAllFilesHelper.NO_FILE_TO_COMPARE_DELETED_FILE_LABEL_STRING);
					}
					else
					{
						// Get the Shelveset's version of the file.
						shelvesetChange.DownloadShelvedFile(filePathsAndLabels.TargetFilePathAndLabel.FilePath);
						targetFileLabel = new FileLabel("Shelved Change", shelvesetChange.ServerFilePath, shelvesetChange.ShelvesetName);
					}
					break;
			}

			// Apply the Labels to use with the files.
			filePathsAndLabels = filePathsAndLabels.GetCopyWithNewFileLabels(sourceFileLabel, targetFileLabel);
		}

		/// <summary>
		/// Gets the temporary source and target file paths for the given file name.
		/// </summary>
		/// <param name="fileName">Name of the file.</param>
		/// <param name="filePaths">The file paths.</param>
		/// <param name="tempDiffFilesDirectory">The temporary difference files directory.</param>
		private static void GetTemporarySourceAndTargetFilePaths(string fileName, out SourceAndTargetFilePathsAndLabels filePaths, out string tempDiffFilesDirectory)
		{
			// Assume we will be downloading both the source and target files from version control into a temp directory, and generate the paths to download them to.
			tempDiffFilesDirectory = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", Path.GetRandomFileName());
			Directory.CreateDirectory(tempDiffFilesDirectory);
			string sourceFilePath = Path.Combine(tempDiffFilesDirectory, string.Format("source_{0}", fileName));
			string targetFilePath = Path.Combine(tempDiffFilesDirectory, string.Format("target_{0}", fileName));
			filePaths = new SourceAndTargetFilePathsAndLabels(sourceFilePath, targetFilePath);
		}

		/// <summary>
		/// Downloads the specific version of a file if it exists in version control.
		/// <para>Returns true if the file was downloaded successfully, false if it failed.</para>
		/// </summary>
		/// <param name="pendingChange">The pending change.</param>
		/// <param name="versionSpec">The version spec.</param>
		/// <param name="filePathToDownloadTo">The file path to download to.</param>
		private bool DownloadFileVersionIfItExistsInVersionControl(ITfsFileChange pendingChange, VersionSpec versionSpec, string filePathToDownloadTo)
		{
			bool fileDownloaded = true;

			// If the file exists, download it.
			if (pendingChange.VersionControlServer.ServerItemExists(pendingChange.ServerFilePath, versionSpec, DeletedState.NonDeleted, ItemType.File))
			{
				try
				{
					pendingChange.VersionControlServer.DownloadFile(pendingChange.ServerFilePath, pendingChange.DeletionId, versionSpec, filePathToDownloadTo);
				}
				catch (Microsoft.TeamFoundation.VersionControl.Client.VersionControlException)
				{
					fileDownloaded = false;
				}
			}
			// Else the file doesn't exist so update the file's label to specify that.
			else
			{
				fileDownloaded = false;
			}

			// Return if the file was downloaded or not.
			return fileDownloaded;
		}

		#endregion

	}
}
