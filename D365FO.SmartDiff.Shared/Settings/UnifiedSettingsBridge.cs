using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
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

		private const string CategoryPrefix = "d365foSmartDiff.general.";
		private const string MonikerEnableD365SmartDiff = CategoryPrefix + "enableD365SmartDiff";
		private const string MonikerOnlyShowChangedMetadata = CategoryPrefix + "onlyShowChangedMetadataProperties";
		private const string MonikerEnableD365BpCheck = CategoryPrefix + "enableD365BpCheck";
		private const string MonikerCompareModesAvailable = CategoryPrefix + "compareModesAvailable";
		private const string MonikerMaxIndividualFiles = CategoryPrefix + "numberOfIndividualFilesToCompareAtATime";
		private const string MonikerUseSameHeaders = CategoryPrefix + "useSameHeadersForCombinedFiles";
		private const string MonikerCompareNewFiles = CategoryPrefix + "compareNewFiles";
		private const string MonikerCompareDeletedFiles = CategoryPrefix + "compareDeletedFiles";
		private const string MonikerFileExtensionsToIgnore = CategoryPrefix + "fileExtensionsToIgnore";

		private static readonly object SyncLock = new object();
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
					new[] { "d365foSmartDiff.*" });

				lock (SyncLock)
				{
					if (_isDisposed)
					{
						subscription?.Dispose();
						return;
					}

					_changeSubscription?.Dispose();
					_changeSubscription = subscription;
				}
			}
			catch
			{
				// Gracefully fall back to classic DialogPage storage if Unified Settings service is unavailable.
			}
		}

		public static void Dispose()
		{
			IDisposable toDispose;
			lock (SyncLock)
			{
				_isDisposed = true;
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

			if (TryReadValue(reader, MonikerEnableD365SmartDiff, out bool enableSmartDiff))
			{
				target.EnableD365SmartDiff = enableSmartDiff;
			}

			if (TryReadValue(reader, MonikerOnlyShowChangedMetadata, out bool onlyChangedMeta))
			{
				target.OnlyShowChangedMetadataProperties = onlyChangedMeta;
			}

			if (TryReadValue(reader, MonikerEnableD365BpCheck, out bool enableBp))
			{
				target.EnableD365BpCheck = enableBp;
			}

			if (TryReadValue(reader, MonikerCompareModesAvailable, out string compareModeStr))
			{
				target.CompareModesAvailable = ParseCompareMode(compareModeStr);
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

			if (TryReadValue(reader, MonikerFileExtensionsToIgnore, out string ignoredExtensions))
			{
				target.FileExtensionsToIgnore = ignoredExtensions ?? string.Empty;
			}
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
#else
		public static Task InitializeAsync(AsyncPackage package, CancellationToken cancellationToken)
		{
			return Task.CompletedTask;
		}

		public static void Dispose()
		{
		}
#endif
	}
}
