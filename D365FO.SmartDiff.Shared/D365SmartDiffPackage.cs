using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;
using D365FO.SmartDiff.ReviewWindow;
using D365FO.SmartDiff.Settings;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff
{
	/// <summary>
	/// This is the class that implements the package exposed by this assembly.
	///
	/// The minimum requirement for a class to be considered a valid package for Visual Studio
	/// is to implement the IVsPackage interface and register itself with the shell.
	/// This package uses the helper classes defined inside the Managed Package Framework (MPF)
	/// to do it: it derives from the Package class that provides the implementation of the 
	/// IVsPackage interface and uses the registration attributes defined in the framework to 
	/// register itself and its components with the shell.
	/// </summary>
	// This attribute is used to register the information needed to show this package in the Help/About dialog of Visual Studio.
	[InstalledProductRegistration("#110", "#112", "1.0", IconResourceID = 400)]
	// Register the GitHub PR-style Multi-File D365 F&O Code Review window as a multi-instance MDI document-tab ToolWindow.
	[ProvideToolWindow(typeof(D365ReviewDiffToolWindow), Style = VsDockStyle.MDI, Transient = true, MultiInstances = true)]
	// Include other assemblies in the same directory as this package that this package depends on (e.g. WPF Extended Toolkit, QuickConverter, etc.).
	[ProvideBindingPath]
	// Async Package info: https://docs.microsoft.com/en-us/visualstudio/extensibility/how-to-use-asyncpackage-to-load-vspackages-in-the-background?view=vs-2019
	[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
	[ProvideAutoLoad(Microsoft.VisualStudio.Shell.Interop.UIContextGuids.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
	public abstract class D365SmartDiffPackage : AsyncPackage
	{
		private static readonly object ReviewWindowSlotLock = new object();
		private static readonly Dictionary<string, int> SessionKeyToWindowId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		private static int _nextReviewWindowId = 0;

		/// <summary>
		/// Active singleton instance of the loaded VS package.
		/// </summary>
		public static D365SmartDiffPackage Instance { get; private set; }

        /// <summary>
        /// Default constructor of the package.
        /// Inside this method you can place any initialization code that does not require 
        /// any Visual Studio service because at this point the package object is created but 
        /// not sited yet inside Visual Studio environment. The place to do all the other 
        /// initialization is the Initialize method.
        /// </summary>
        protected D365SmartDiffPackage()
        {
            Debug.WriteLine(string.Format(CultureInfo.CurrentCulture, "Entering constructor for: {0}", this.ToString()));

			// Setup Quick Converter.
			// Add the System namespace so we can use primitive types (i.e. int, etc.).
			QuickConverter.EquationTokenizer.AddNamespace(typeof(object));
			// Add the System.Windows namespace so we can use Visibility.Collapsed, etc.
			QuickConverter.EquationTokenizer.AddNamespace(typeof(System.Windows.Visibility));
			// Add the Diff All Files Base Classes so we can use our custom enums.
	        QuickConverter.EquationTokenizer.AddNamespace(typeof(CompareModes));
        }

		/// <summary>
		/// Initialization of the package; this method is called right after the package is sited, so this is the place
		/// where you can put all the initialization code that rely on services provided by VisualStudio.
		/// </summary>
		protected override async Task InitializeAsync(CancellationToken cancellationToken, System.IProgress<ServiceProgressData> progress)
		{
			Instance = this;

			await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
			await UiStrings.SyncFromVisualStudioAsync();
			InitializeSettings();
			await UnifiedSettingsBridge.InitializeAsync(this, cancellationToken);

			int retentionHours = DiffAllFilesSettings.CurrentSettings != null
				? DiffAllFilesSettings.CurrentSettings.TempCacheRetentionHours
				: 24;

			JoinableTaskFactory.RunAsync(async () =>
			{
				await TaskScheduler.Default;
				DiffAllFilesHelper.CleanupStaleTempDirectories(retentionHours);
			}).FireAndForget();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				UnifiedSettingsBridge.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeSettings()
		{
			// Load the current settings for this package and save a handle to them.
			var previouslySavedSettings = GetDialogPage(typeof(DiffAllFilesSettings)) as DiffAllFilesSettings;
			if (previouslySavedSettings != null)
			{
				previouslySavedSettings.ApplyRuntimeSideEffects();
				DiffAllFilesSettings.CurrentSettings = previouslySavedSettings;
			}
		}

		/// <summary>
		/// Opens (or activates) a multi-instance GitHub PR-style D365 F&amp;O Code Review tab keyed by <paramref name="sessionKey"/>
		/// so distinct Shelvesets / Changesets / Pending Changes sessions can stay open side-by-side without overwriting each other.
		/// </summary>
		public static async Task<bool> ShowReviewDiffWindowAsync(
			string sessionKey,
			string title,
			IEnumerable<D365ReviewFileModel> files,
			List<string> sessionTempDirectories,
			Action<D365ReviewFileModel, bool> openSingleFileDiffAction,
			CancellationToken cancellationToken,
			Action<D365ReviewFileModel> openLocalFileAction = null,
			Func<Task> refreshSessionFunc = null)
		{
			var pkg = await EnsurePackageLoadedAsync(cancellationToken);
			if (pkg == null)
			{
				return false;
			}

			int windowId = GetOrAllocateReviewWindowId(sessionKey);
			var window = await pkg.FindToolWindowAsync(typeof(D365ReviewDiffToolWindow), windowId, true, cancellationToken) as D365ReviewDiffToolWindow;
			if (window == null || window.Frame == null)
			{
				return false;
			}

			await pkg.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
			window.LoadReviewSession(sessionKey, title, files, sessionTempDirectories, openSingleFileDiffAction, openLocalFileAction, refreshSessionFunc);

			var frame = window.Frame as IVsWindowFrame;
			if (frame != null)
			{
				ErrorHandler.ThrowOnFailure(frame.Show());
				return true;
			}

			return false;
		}

		private static int GetOrAllocateReviewWindowId(string sessionKey)
		{
			string normalizedKey = string.IsNullOrWhiteSpace(sessionKey) ? "Default" : sessionKey.Trim();
			lock (ReviewWindowSlotLock)
			{
				int existingId;
				if (SessionKeyToWindowId.TryGetValue(normalizedKey, out existingId))
				{
					return existingId;
				}

				int allocatedId = _nextReviewWindowId++;
				SessionKeyToWindowId[normalizedKey] = allocatedId;
				return allocatedId;
			}
		}

		internal static async Task<D365SmartDiffPackage> EnsurePackageLoadedAsync(CancellationToken cancellationToken)
		{
			if (Instance != null)
			{
				return Instance;
			}

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
			if (Instance != null)
			{
				return Instance;
			}

			try
			{
				var shell = Package.GetGlobalService(typeof(SVsShell)) as IVsShell;
				if (shell != null)
				{
					string[] packageGuidStrings = new[]
					{
						Guids.VS2022PackageGuidString,
						Guids.VS2026PackageGuidString
					};

					foreach (var guidStr in packageGuidStrings)
					{
						Guid pkgGuid = new Guid(guidStr);
						IVsPackage loadedPkg;
						if (ErrorHandler.Succeeded(shell.LoadPackage(ref pkgGuid, out loadedPkg)) && loadedPkg is D365SmartDiffPackage typedPkg)
						{
							Instance = typedPkg;
							return typedPkg;
						}
					}
				}
			}
			catch
			{
			}

			return Instance;
		}
	}
}
