using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Differencing;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Projection;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Settings;

namespace D365FO.SmartDiff
{
	/// <summary>
	/// Holds metadata about a Visual Studio Diff tab comparing a Dynamics 365 F&amp;O AOT XML file,
	/// enabling seamless one-click switching between D365 Smart Diff (.xpp) and Native Raw XML views.
	/// </summary>
	internal sealed class D365DiffTabSession
	{
		public bool IsSmartDiff { get; set; }
		public bool IsExplicitRawMode { get; set; }
		public string DisplayFileName { get; set; }
		public string ObjectType { get; set; }
		public string ObjectName { get; set; }

		public string RegisteredLeftPath { get; set; }
		public string RegisteredRightPath { get; set; }
		public string RawLeftPath { get; set; }
		public string RawRightPath { get; set; }
		public string RawLeftSnapshotPath { get; set; }
		public string RawRightSnapshotPath { get; set; }
		public bool OriginalRightIsLocalWorkspaceFile { get; set; }

		public string BaseCaption { get; set; }
		public string Tooltip { get; set; }
		public string LeftLabel { get; set; }
		public string RightLabel { get; set; }
		public string InlineLabel { get; set; }

		public string ManagedTempDirectory { get; set; }
		public DateTime RegisteredUtc { get; set; } = DateTime.UtcNow;

		public int HandlingScheduled;
		public int ToggleInProgress;
		public int InfoBarAttached;
	}

	/// <summary>
	/// Coordinates official VS MEF Diff Viewer detection, automatic Smart Diff switching, and per-tab
	/// Smart Diff &lt;-&gt; Raw XML toggling via native Visual Studio window InfoBars across ALL Visual Studio
	/// diff entry points (TFVC Pending Changes right-click &amp; double-click, Changeset Details, Shelveset Details,
	/// Code Review, Source Control Explorer, View History, Solution Explorer, and Git Changes).
	/// </summary>
	internal static class D365DiffSessionCoordinator
	{
		private static readonly object SessionPropertyKey = new object();
		private static readonly TimeSpan RegistryEntryTtl = TimeSpan.FromMinutes(2);

		private static readonly ConcurrentDictionary<string, D365DiffTabSession> SmartDiffRegistry =
			new ConcurrentDictionary<string, D365DiffTabSession>(StringComparer.OrdinalIgnoreCase);

		private static readonly ConcurrentDictionary<string, D365DiffTabSession> ExplicitRawRegistry =
			new ConcurrentDictionary<string, D365DiffTabSession>(StringComparer.OrdinalIgnoreCase);

		private static readonly D365DiffPreprocessor SharedPreprocessor = new D365DiffPreprocessor();

		private static string BuildPairKey(string leftPath, string rightPath)
		{
			return NormalizePath(leftPath) + "|" + NormalizePath(rightPath);
		}

		private static string NormalizePath(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				return string.Empty;
			}

			try
			{
				return Path.GetFullPath(path).Trim();
			}
			catch
			{
				return path.Trim();
			}
		}

		private static void PruneExpiredEntries(ConcurrentDictionary<string, D365DiffTabSession> registry)
		{
			DateTime cutoff = DateTime.UtcNow - RegistryEntryTtl;
			foreach (var kvp in registry)
			{
				if (kvp.Value == null || kvp.Value.RegisteredUtc < cutoff)
				{
					registry.TryRemove(kvp.Key, out _);
				}
			}
		}

		private static bool TryTakeRegisteredSession(
			ConcurrentDictionary<string, D365DiffTabSession> registry,
			string leftPath,
			string rightPath,
			out D365DiffTabSession session)
		{
			string exactKey = BuildPairKey(leftPath, rightPath);
			if (registry.TryRemove(exactKey, out session) && session != null)
			{
				return true;
			}

			// Fallback: if VS copied one of the files (e.g., an already-open document in RDT) to its own temp copy,
			// match against our unique D365FOSmartDiffTemp path on the other side.
			string normLeft = NormalizePath(leftPath);
			string normRight = NormalizePath(rightPath);
			string matchedKey = null;

			foreach (var kvp in registry)
			{
				var candidate = kvp.Value;
				if (candidate == null)
				{
					continue;
				}

				bool leftMatchesTemp = !string.IsNullOrWhiteSpace(normLeft) &&
				                       IsSmartDiffTempPath(normLeft) &&
				                       string.Equals(normLeft, candidate.RegisteredLeftPath, StringComparison.OrdinalIgnoreCase);
				bool rightMatchesTemp = !string.IsNullOrWhiteSpace(normRight) &&
				                        IsSmartDiffTempPath(normRight) &&
				                        string.Equals(normRight, candidate.RegisteredRightPath, StringComparison.OrdinalIgnoreCase);

				if (leftMatchesTemp || rightMatchesTemp)
				{
					matchedKey = kvp.Key;
					break;
				}
			}

			if (matchedKey != null && registry.TryRemove(matchedKey, out session) && session != null)
			{
				return true;
			}

			session = null;
			return false;
		}

		private static bool IsSmartDiffTempPath(string normalizedPath)
		{
			return !string.IsNullOrWhiteSpace(normalizedPath) &&
			       normalizedPath.IndexOf("D365FOSmartDiffTemp", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>
		/// Registers a Smart Diff (.xpp) pair about to be opened in Visual Studio so the resulting
		/// Diff tab displays the native full-width "Switch to Raw XML" InfoBar.
		/// </summary>
		public static void RegisterSmartDiffPair(
			string smartLeftPath,
			string smartRightPath,
			string rawLeftPath,
			string rawRightPath,
			string displayFileName,
			string objectType,
			string objectName = null,
			string baseCaption = null,
			string tooltip = null,
			string leftLabel = null,
			string rightLabel = null,
			string inlineLabel = null,
			string managedTempDirectory = null,
			string rawLeftSnapshotPath = null,
			string rawRightSnapshotPath = null,
			bool? originalRightIsLocalWorkspaceFile = null)
		{
			if (string.IsNullOrWhiteSpace(smartLeftPath) && string.IsNullOrWhiteSpace(smartRightPath))
			{
				return;
			}

			PruneExpiredEntries(SmartDiffRegistry);

			bool rightIsLocal = originalRightIsLocalWorkspaceFile.HasValue
				? originalRightIsLocalWorkspaceFile.Value
				: IsLikelyLocalWorkspaceFile(rawRightPath);

			var session = new D365DiffTabSession
			{
				IsSmartDiff = true,
				IsExplicitRawMode = false,
				DisplayFileName = !string.IsNullOrWhiteSpace(displayFileName) ? displayFileName : SafeFileName(rawRightPath ?? rawLeftPath),
				ObjectType = objectType ?? string.Empty,
				ObjectName = objectName ?? string.Empty,
				RegisteredLeftPath = NormalizePath(smartLeftPath),
				RegisteredRightPath = NormalizePath(smartRightPath),
				RawLeftPath = rawLeftPath,
				RawRightPath = rawRightPath,
				RawLeftSnapshotPath = rawLeftSnapshotPath,
				RawRightSnapshotPath = rawRightSnapshotPath,
				OriginalRightIsLocalWorkspaceFile = rightIsLocal,
				BaseCaption = StripModeSuffix(baseCaption),
				Tooltip = tooltip,
				LeftLabel = StripModeSuffix(leftLabel),
				RightLabel = StripModeSuffix(rightLabel),
				InlineLabel = StripModeSuffix(inlineLabel),
				ManagedTempDirectory = managedTempDirectory,
				RegisteredUtc = DateTime.UtcNow
			};

			SmartDiffRegistry[BuildPairKey(smartLeftPath, smartRightPath)] = session;
		}

		/// <summary>
		/// Registers a Raw XML pair explicitly requested by the user (via "Switch to Raw XML" or
		/// PR Review "Open Diff" in Raw XML mode) so MEF auto-interception will NOT hijack it back
		/// to Smart Diff while still displaying the native full-width "Switch to D365 Smart Diff" InfoBar.
		/// </summary>
		public static void RegisterExplicitRawPair(
			string rawLeftPath,
			string rawRightPath,
			string displayFileName,
			string objectType,
			string objectName = null,
			string baseCaption = null,
			string tooltip = null,
			string leftLabel = null,
			string rightLabel = null,
			string inlineLabel = null,
			string managedTempDirectory = null,
			string rawLeftSnapshotPath = null,
			string rawRightSnapshotPath = null,
			bool? originalRightIsLocalWorkspaceFile = null)
		{
			if (string.IsNullOrWhiteSpace(rawLeftPath) && string.IsNullOrWhiteSpace(rawRightPath))
			{
				return;
			}

			PruneExpiredEntries(ExplicitRawRegistry);

			bool rightIsLocal = originalRightIsLocalWorkspaceFile.HasValue
				? originalRightIsLocalWorkspaceFile.Value
				: IsLikelyLocalWorkspaceFile(rawRightPath);

			var session = new D365DiffTabSession
			{
				IsSmartDiff = false,
				IsExplicitRawMode = true,
				DisplayFileName = !string.IsNullOrWhiteSpace(displayFileName) ? displayFileName : SafeFileName(rawRightPath ?? rawLeftPath),
				ObjectType = objectType ?? string.Empty,
				ObjectName = objectName ?? string.Empty,
				RegisteredLeftPath = NormalizePath(rawLeftPath),
				RegisteredRightPath = NormalizePath(rawRightPath),
				RawLeftPath = rawLeftPath,
				RawRightPath = rawRightPath,
				RawLeftSnapshotPath = rawLeftSnapshotPath,
				RawRightSnapshotPath = rawRightSnapshotPath,
				OriginalRightIsLocalWorkspaceFile = rightIsLocal,
				BaseCaption = StripModeSuffix(baseCaption),
				Tooltip = tooltip,
				LeftLabel = StripModeSuffix(leftLabel),
				RightLabel = StripModeSuffix(rightLabel),
				InlineLabel = StripModeSuffix(inlineLabel),
				ManagedTempDirectory = managedTempDirectory,
				RegisteredUtc = DateTime.UtcNow
			};

			ExplicitRawRegistry[BuildPairKey(rawLeftPath, rawRightPath)] = session;
		}

		/// <summary>
		/// Inspects an <see cref="IWpfDifferenceViewer"/> once and returns its attached <see cref="D365DiffTabSession"/>
		/// if it represents either a D365 Smart Diff tab or a D365 F&amp;O Raw XML diff tab; returns null for all non-D365 diffs.
		/// </summary>
		public static D365DiffTabSession GetOrAttachSession(
			IWpfDifferenceViewer diffViewer,
			ITextDocumentFactoryService textDocumentFactoryService,
			out bool isNewlyAttached)
		{
			isNewlyAttached = false;
			if (diffViewer == null || diffViewer.DifferenceBuffer == null)
			{
				return null;
			}

			D365DiffTabSession existing;
			if (diffViewer.Properties.TryGetProperty(SessionPropertyKey, out existing))
			{
				return existing;
			}

			string leftPath = TryGetBufferFilePath(diffViewer.DifferenceBuffer.LeftBuffer, textDocumentFactoryService);
			string rightPath = TryGetBufferFilePath(diffViewer.DifferenceBuffer.RightBuffer, textDocumentFactoryService);

			D365DiffTabSession session = null;
			if (TryTakeRegisteredSession(SmartDiffRegistry, leftPath, rightPath, out D365DiffTabSession registeredSmart))
			{
				session = registeredSmart;
			}
			else if (TryTakeRegisteredSession(ExplicitRawRegistry, leftPath, rightPath, out D365DiffTabSession registeredRaw))
			{
				if (string.IsNullOrWhiteSpace(registeredRaw.ObjectType))
				{
					// Verify this explicit raw pair is actually a D365 XML file before showing a D365 InfoBar.
					if (TryDetectD365FromBuffers(diffViewer.DifferenceBuffer, out string detectedType, out string detectedName))
					{
						registeredRaw.ObjectType = detectedType ?? string.Empty;
						if (string.IsNullOrWhiteSpace(registeredRaw.ObjectName))
						{
							registeredRaw.ObjectName = detectedName ?? string.Empty;
						}
						session = registeredRaw;
					}
				}
				else
				{
					session = registeredRaw;
				}
			}
			else
			{
				// Fast path: skip non-.xml files immediately with zero XML parsing overhead.
				bool eligiblePath = D365XmlDetector.IsEligibleFilePath(leftPath) || D365XmlDetector.IsEligibleFilePath(rightPath);
				if (eligiblePath && TryDetectD365FromBuffers(diffViewer.DifferenceBuffer, out string objectType, out string objectName))
				{
					string displayName = !string.IsNullOrWhiteSpace(objectName)
						? objectName + ".xml"
						: SafeFileName(!string.IsNullOrWhiteSpace(rightPath) ? rightPath : leftPath);

					session = new D365DiffTabSession
					{
						IsSmartDiff = false,
						IsExplicitRawMode = false,
						DisplayFileName = displayName,
						ObjectType = objectType ?? string.Empty,
						ObjectName = objectName ?? string.Empty,
						RawLeftPath = leftPath,
						RawRightPath = rightPath,
						OriginalRightIsLocalWorkspaceFile = IsLikelyLocalWorkspaceFile(rightPath)
					};
				}
			}

			// Cache even null results on diffViewer.Properties so subsequent view creations (Left/Right/Inline)
			// on non-D365 diff tabs never re-parse XML.
			diffViewer.Properties.AddProperty(SessionPropertyKey, session);
			isNewlyAttached = session != null;
			return session;
		}

		private static bool TryDetectD365FromBuffers(IDifferenceBuffer diffBuffer, out string objectType, out string objectName)
		{
			objectType = null;
			objectName = null;
			if (diffBuffer == null)
			{
				return false;
			}

			string rightText = TryGetBufferText(diffBuffer.RightBuffer);
			if (!string.IsNullOrWhiteSpace(rightText))
			{
				var rightDoc = D365XmlDetector.TryParseXmlSafe(rightText);
				if (D365XmlDetector.IsD365SourceXml(rightDoc, out objectType, out objectName))
				{
					return true;
				}
			}

			string leftText = TryGetBufferText(diffBuffer.LeftBuffer);
			if (!string.IsNullOrWhiteSpace(leftText))
			{
				var leftDoc = D365XmlDetector.TryParseXmlSafe(leftText);
				if (D365XmlDetector.IsD365SourceXml(leftDoc, out objectType, out objectName))
				{
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Schedules post-creation handling for a D365 diff tab once per <see cref="IWpfDifferenceViewer"/>:
		/// either automatically redirects native Raw XML comparisons to D365 Smart Diff (when enabled in Options),
		/// or attaches a native full-width Visual Studio InfoBar to switch between Smart Diff and Raw XML.
		/// </summary>
		public static void ScheduleSessionHandling(IWpfDifferenceViewer diffViewer, D365DiffTabSession session)
		{
			if (diffViewer == null || session == null)
			{
				return;
			}

			if (Interlocked.Exchange(ref session.HandlingScheduled, 1) != 0)
			{
				return;
			}

			HandleDiffViewerAfterSitedAsync(diffViewer, session).FireAndForget();
		}

		/// <summary>
		/// Toggles an active D365 diff tab between Smart Diff and Raw XML in place (opening the target mode
		/// via IVsDifferenceService and cleanly closing the current diff frame).
		/// </summary>
		public static async Task ToggleDiffModeAsync(IWpfDifferenceViewer diffViewer, D365DiffTabSession session)
		{
			if (diffViewer == null || session == null)
			{
				return;
			}

			if (Interlocked.Exchange(ref session.ToggleInProgress, 1) != 0)
			{
				return;
			}

			try
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				await EnsureSettingsLoadedAsync();

				if (session.IsSmartDiff)
				{
					SwitchSmartDiffToRawXml(diffViewer, session);
				}
				else
				{
					IVsWindowFrame existingFrame;
					IVsDifferenceCodeWindow existingCodeWindow;
					TryFindHostingWindowFrame(diffViewer, out existingFrame, out existingCodeWindow);
					await SwitchRawXmlToSmartDiffAsync(diffViewer, session, existingFrame, existingCodeWindow, isAutoRedirect: false);
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("[D365FO.SmartDiff] ToggleDiffModeAsync failed: " + ex);
			}
			finally
			{
				Interlocked.Exchange(ref session.ToggleInProgress, 0);
			}
		}

		private static async Task HandleDiffViewerAfterSitedAsync(
			IWpfDifferenceViewer diffViewer,
			D365DiffTabSession session)
		{
			try
			{
				// Wait until Visual Studio's synchronous OpenComparisonWindow2 / JoinableTaskFactory.Run call stack
				// unwinds and the IVsWindowFrame is sited in the shell before inspecting labels, redirecting, or
				// attaching the native InfoBar.
				IVsWindowFrame hostFrame;
				IVsDifferenceCodeWindow hostCodeWindow;
				bool foundFrame = await WaitForHostingWindowFrameAsync(diffViewer);

				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				if (diffViewer.IsClosed)
				{
					return;
				}

				TryFindHostingWindowFrame(diffViewer, out hostFrame, out hostCodeWindow);
				await EnsureSettingsLoadedAsync();

				if (diffViewer.IsClosed)
				{
					return;
				}

				if (!session.IsSmartDiff && !session.IsExplicitRawMode)
				{
					var settings = DiffAllFilesSettings.CurrentSettings;
					bool enableSmartDiff = settings == null || settings.EnableD365SmartDiff;
					bool autoIntercept = settings == null || settings.InterceptContextMenuCompare;

					if (enableSmartDiff && autoIntercept)
					{
						if (Interlocked.Exchange(ref session.ToggleInProgress, 1) == 0)
						{
							bool redirected = false;
							try
							{
								redirected = await SwitchRawXmlToSmartDiffAsync(
									diffViewer,
									session,
									hostFrame,
									hostCodeWindow,
									isAutoRedirect: true);
							}
							finally
							{
								Interlocked.Exchange(ref session.ToggleInProgress, 0);
							}

							if (redirected)
							{
								return;
							}
						}
					}
				}

				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				if (diffViewer.IsClosed)
				{
					return;
				}

				if (hostFrame == null && !foundFrame)
				{
					TryFindHostingWindowFrame(diffViewer, out hostFrame, out hostCodeWindow);
				}

				if (hostFrame != null)
				{
					D365DiffInfoBarController.TryAttach(hostFrame, diffViewer, session);
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("[D365FO.SmartDiff] HandleDiffViewerAfterSitedAsync failed: " + ex);
			}
		}

		private static async Task<bool> WaitForHostingWindowFrameAsync(IWpfDifferenceViewer diffViewer)
		{
			// Yield off the UI thread briefly so Visual Studio finishes unwinding OpenComparisonWindow2
			// and siting the IVsWindowFrame into the document frame table.
			await Task.Delay(30).ConfigureAwait(false);

			const int maxAttempts = 20;
			for (int attempt = 0; attempt < maxAttempts; attempt++)
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				if (diffViewer == null || diffViewer.IsClosed)
				{
					return false;
				}

				IVsWindowFrame frame;
				IVsDifferenceCodeWindow codeWindow;
				TryFindHostingWindowFrame(diffViewer, out frame, out codeWindow);
				if (frame != null)
				{
					return true;
				}

				await Task.Delay(50).ConfigureAwait(false);
			}

			return false;
		}

		private static async Task EnsureSettingsLoadedAsync()
		{
			if (D365SmartDiffPackage.Instance == null)
			{
				await D365SmartDiffPackage.EnsurePackageLoadedAsync(CancellationToken.None);
			}

			await UiStrings.SyncFromVisualStudioAsync();
		}

		private static async Task<bool> SwitchRawXmlToSmartDiffAsync(
			IWpfDifferenceViewer diffViewer,
			D365DiffTabSession session,
			IVsWindowFrame existingFrame,
			IVsDifferenceCodeWindow existingCodeWindow,
			bool isAutoRedirect)
		{
			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

			if (diffViewer == null || diffViewer.IsClosed || diffViewer.DifferenceBuffer == null)
			{
				return false;
			}

			if (existingFrame == null || existingCodeWindow == null)
			{
				TryFindHostingWindowFrame(diffViewer, out existingFrame, out existingCodeWindow);
			}
			CaptureLabelsFromCodeWindow(existingCodeWindow, session);

			// Read live buffer snapshots on the UI thread (handles TFVC/Git temp files AND unsaved local edits!).
			string leftXml = TryGetBufferText(diffViewer.DifferenceBuffer.LeftBuffer) ?? string.Empty;
			string rightXml = TryGetBufferText(diffViewer.DifferenceBuffer.RightBuffer) ?? string.Empty;

			var settings = DiffAllFilesSettings.CurrentSettings;
			var d365Options = settings != null ? settings.CreateD365DiffOptions() : new D365DiffOptions();
			if (!isAutoRedirect)
			{
				// Explicit user click on "Switch to D365 Smart Diff" always enables smart diff for this view.
				d365Options.EnableSmartDiff = true;
			}

			string displayFileName = !string.IsNullOrWhiteSpace(session.DisplayFileName)
				? session.DisplayFileName
				: SafeFileName(!string.IsNullOrWhiteSpace(session.RawRightPath) ? session.RawRightPath : session.RawLeftPath);
			string logicalPath = !string.IsNullOrWhiteSpace(session.RawRightPath) ? session.RawRightPath : session.RawLeftPath;
			string localWorkspacePath = session.OriginalRightIsLocalWorkspaceFile ? session.RawRightPath : null;
			string managedTempDir = session.ManagedTempDirectory;

			D365PreprocessResult preprocessResult = null;
			string rawLeftSnapshot = session.RawLeftSnapshotPath;
			string rawRightSnapshot = session.RawRightSnapshotPath;

			await TaskScheduler.Default;

			if (string.IsNullOrWhiteSpace(managedTempDir) || !Directory.Exists(managedTempDir))
			{
				managedTempDir = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", Path.GetRandomFileName());
				Directory.CreateDirectory(managedTempDir);
			}

			string safeXmlName = SanitizeFileName(displayFileName, "Object.xml");
			if (!safeXmlName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
			{
				safeXmlName += ".xml";
			}

			// Always persist raw snapshots in our managed temp folder BEFORE closing VS's native diff frame
			// (closing a TFVC/Git diff frame deletes VS's own temp baseline file!).
			rawLeftSnapshot = Path.Combine(managedTempDir, "raw_left_" + safeXmlName);
			rawRightSnapshot = Path.Combine(managedTempDir, "raw_right_" + safeXmlName);
			File.WriteAllText(rawLeftSnapshot, leftXml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			File.WriteAllText(rawRightSnapshot, rightXml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

			var request = new D365PreprocessRequest
			{
				SourceFilePath = rawLeftSnapshot,
				TargetFilePath = rawRightSnapshot,
				OriginalLogicalPath = !string.IsNullOrWhiteSpace(logicalPath) ? logicalPath : safeXmlName,
				LocalWorkspaceFilePath = localWorkspacePath,
				OutputDirectory = managedTempDir,
				SourceLabel = session.LeftLabel,
				TargetLabel = session.RightLabel
			};

			preprocessResult = await SharedPreprocessor.PreprocessAsync(request, d365Options, CancellationToken.None).ConfigureAwait(false);

			if (preprocessResult == null || !preprocessResult.WasTransformed ||
			    string.IsNullOrWhiteSpace(preprocessResult.SourceFilePath) ||
			    string.IsNullOrWhiteSpace(preprocessResult.TargetFilePath))
			{
				return false;
			}

			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

			if (diffViewer.IsClosed)
			{
				return false;
			}

			session.ManagedTempDirectory = managedTempDir;
			session.RawLeftSnapshotPath = rawLeftSnapshot;
			session.RawRightSnapshotPath = rawRightSnapshot;
			if (!string.IsNullOrWhiteSpace(preprocessResult.ObjectType))
			{
				session.ObjectType = preprocessResult.ObjectType;
			}
			if (!string.IsNullOrWhiteSpace(preprocessResult.ObjectName))
			{
				session.ObjectName = preprocessResult.ObjectName;
			}

			// Re-resolve frame & labels in case siting completed while preprocessing ran off-thread.
			if (existingFrame == null || existingCodeWindow == null)
			{
				TryFindHostingWindowFrame(diffViewer, out existingFrame, out existingCodeWindow);
				CaptureLabelsFromCodeWindow(existingCodeWindow, session);
			}

			string baseCaption = !string.IsNullOrWhiteSpace(session.BaseCaption)
				? session.BaseCaption
				: displayFileName;
			string smartCaption = baseCaption + " [D365 Smart]";
			string leftLabel = !string.IsNullOrWhiteSpace(session.LeftLabel)
				? session.LeftLabel
				: displayFileName + " (Baseline)";
			string rightLabel = !string.IsNullOrWhiteSpace(session.RightLabel)
				? session.RightLabel
				: displayFileName + " (Modified)";
			string inlineLabel = !string.IsNullOrWhiteSpace(session.InlineLabel)
				? session.InlineLabel
				: smartCaption;

			RegisterSmartDiffPair(
				preprocessResult.SourceFilePath,
				preprocessResult.TargetFilePath,
				session.RawLeftPath,
				session.RawRightPath,
				displayFileName,
				session.ObjectType,
				session.ObjectName,
				baseCaption,
				session.Tooltip,
				leftLabel,
				rightLabel,
				inlineLabel,
				managedTempDir,
				rawLeftSnapshot,
				rawRightSnapshot,
				session.OriginalRightIsLocalWorkspaceFile);

			var diffService = Package.GetGlobalService(typeof(SVsDifferenceService)) as IVsDifferenceService;
			if (diffService == null)
			{
				return false;
			}

			uint diffOptions = (uint)(__VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary |
			                          __VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary);
			IVsWindowFrame newFrame = diffService.OpenComparisonWindow2(
				preprocessResult.SourceFilePath,
				preprocessResult.TargetFilePath,
				SanitizeDiffLabel(smartCaption),
				SanitizeDiffLabel(session.Tooltip ?? smartCaption),
				SanitizeDiffLabel(leftLabel),
				SanitizeDiffLabel(rightLabel),
				SanitizeDiffLabel(inlineLabel),
				string.Empty,
				diffOptions);

			if (newFrame != null)
			{
				ErrorHandler.Succeeded(newFrame.Show());
				if (existingFrame != null && !ReferenceEquals(existingFrame, newFrame))
				{
					ErrorHandler.Succeeded(existingFrame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave));
				}
				return true;
			}

			return false;
		}

		private static void SwitchSmartDiffToRawXml(
			IWpfDifferenceViewer diffViewer,
			D365DiffTabSession session)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			if (diffViewer == null || diffViewer.IsClosed)
			{
				return;
			}

			IVsWindowFrame existingFrame;
			IVsDifferenceCodeWindow existingCodeWindow;
			TryFindHostingWindowFrame(diffViewer, out existingFrame, out existingCodeWindow);
			CaptureLabelsFromCodeWindow(existingCodeWindow, session);

			string leftFileToOpen = ResolveExistingRawPath(session.RawLeftSnapshotPath, session.RawLeftPath, preferPrimary: true);
			string rightFileToOpen = ResolveExistingRawPath(
				session.OriginalRightIsLocalWorkspaceFile ? session.RawRightPath : session.RawRightSnapshotPath,
				session.OriginalRightIsLocalWorkspaceFile ? session.RawRightSnapshotPath : session.RawRightPath,
				preferPrimary: true);

			if (string.IsNullOrWhiteSpace(leftFileToOpen) || string.IsNullOrWhiteSpace(rightFileToOpen))
			{
				return;
			}

			// Copy left (and temp right) into fresh files for the Raw XML tab so VS's VSDIFFOPT_*Temporary cleanup
			// on closing the Raw XML tab never deletes our preserved snapshots!
			string rawTabTempDir = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", Path.GetRandomFileName());
			Directory.CreateDirectory(rawTabTempDir);
			string safeXmlName = SanitizeFileName(session.DisplayFileName, "Object.xml");
			if (!safeXmlName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
			{
				safeXmlName += ".xml";
			}

			string leftForRawTab = Path.Combine(rawTabTempDir, "left_" + safeXmlName);
			File.Copy(leftFileToOpen, leftForRawTab, overwrite: true);

			bool rightIsTemp;
			string rightForRawTab;
			if (session.OriginalRightIsLocalWorkspaceFile &&
			    !string.IsNullOrWhiteSpace(session.RawRightPath) &&
			    File.Exists(session.RawRightPath))
			{
				rightForRawTab = session.RawRightPath;
				rightIsTemp = false;
			}
			else
			{
				rightForRawTab = Path.Combine(rawTabTempDir, "right_" + safeXmlName);
				File.Copy(rightFileToOpen, rightForRawTab, overwrite: true);
				rightIsTemp = true;
			}

			string baseCaption = !string.IsNullOrWhiteSpace(session.BaseCaption)
				? session.BaseCaption
				: (session.DisplayFileName ?? safeXmlName);
			string rawCaption = baseCaption + " [Raw XML]";
			string leftLabel = !string.IsNullOrWhiteSpace(session.LeftLabel) ? session.LeftLabel : safeXmlName + " (Baseline)";
			string rightLabel = !string.IsNullOrWhiteSpace(session.RightLabel) ? session.RightLabel : safeXmlName + " (Modified)";
			string inlineLabel = !string.IsNullOrWhiteSpace(session.InlineLabel) ? session.InlineLabel : rawCaption;

			RegisterExplicitRawPair(
				leftForRawTab,
				rightForRawTab,
				session.DisplayFileName,
				session.ObjectType,
				session.ObjectName,
				baseCaption,
				session.Tooltip,
				leftLabel,
				rightLabel,
				inlineLabel,
				session.ManagedTempDirectory,
				session.RawLeftSnapshotPath,
				session.RawRightSnapshotPath,
				session.OriginalRightIsLocalWorkspaceFile);

			var diffService = Package.GetGlobalService(typeof(SVsDifferenceService)) as IVsDifferenceService;
			if (diffService == null)
			{
				return;
			}

			uint diffOptions = (uint)__VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary |
			                   (rightIsTemp ? (uint)__VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary : 0u);
			IVsWindowFrame newFrame = diffService.OpenComparisonWindow2(
				leftForRawTab,
				rightForRawTab,
				SanitizeDiffLabel(rawCaption),
				SanitizeDiffLabel(session.Tooltip ?? rawCaption),
				SanitizeDiffLabel(leftLabel),
				SanitizeDiffLabel(rightLabel),
				SanitizeDiffLabel(inlineLabel),
				string.Empty,
				diffOptions);

			if (newFrame != null)
			{
				ErrorHandler.Succeeded(newFrame.Show());
				if (existingFrame != null && !ReferenceEquals(existingFrame, newFrame))
				{
					ErrorHandler.Succeeded(existingFrame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave));
				}
			}
		}

		private static string ResolveExistingRawPath(string primary, string fallback, bool preferPrimary)
		{
			string first = preferPrimary ? primary : fallback;
			string second = preferPrimary ? fallback : primary;

			if (!string.IsNullOrWhiteSpace(first) && File.Exists(first))
			{
				return first;
			}

			if (!string.IsNullOrWhiteSpace(second) && File.Exists(second))
			{
				return second;
			}

			return null;
		}

		private static void TryFindHostingWindowFrame(
			IWpfDifferenceViewer targetViewer,
			out IVsWindowFrame matchedFrame,
			out IVsDifferenceCodeWindow matchedCodeWindow)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			matchedFrame = null;
			matchedCodeWindow = null;

			if (targetViewer == null)
			{
				return;
			}

			var uiShell = Package.GetGlobalService(typeof(SVsUIShell)) as IVsUIShell;
			if (uiShell == null)
			{
				return;
			}

			IEnumWindowFrames enumFrames;
			if (!ErrorHandler.Succeeded(uiShell.GetDocumentWindowEnum(out enumFrames)) || enumFrames == null)
			{
				return;
			}

			var frames = new IVsWindowFrame[1];
			uint fetched;
			while (enumFrames.Next(1, frames, out fetched) == VSConstants.S_OK && fetched == 1)
			{
				IVsWindowFrame frame = frames[0];
				if (frame == null)
				{
					continue;
				}

				if (TryMatchDifferenceCodeWindow(frame, targetViewer, out IVsDifferenceCodeWindow diffCodeWindow))
				{
					matchedFrame = frame;
					matchedCodeWindow = diffCodeWindow;
					return;
				}
			}
		}

		private static bool TryMatchDifferenceCodeWindow(
			IVsWindowFrame frame,
			IWpfDifferenceViewer targetViewer,
			out IVsDifferenceCodeWindow matchedCodeWindow)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			matchedCodeWindow = null;

			object docView;
			if (ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out docView)) &&
			    docView is IVsDifferenceCodeWindow cw &&
			    ReferenceEquals(cw.DifferenceViewer, targetViewer))
			{
				matchedCodeWindow = cw;
				return true;
			}

			Guid diffCodeWindowGuid = typeof(IVsDifferenceCodeWindow).GUID;
			IntPtr viewPtr = IntPtr.Zero;
			try
			{
				if (ErrorHandler.Succeeded(frame.QueryViewInterface(ref diffCodeWindowGuid, out viewPtr)) && viewPtr != IntPtr.Zero)
				{
					var queried = Marshal.GetObjectForIUnknown(viewPtr) as IVsDifferenceCodeWindow;
					if (queried != null && ReferenceEquals(queried.DifferenceViewer, targetViewer))
					{
						matchedCodeWindow = queried;
						return true;
					}
				}
			}
			catch
			{
			}
			finally
			{
				if (viewPtr != IntPtr.Zero)
				{
					Marshal.Release(viewPtr);
				}
			}

			return false;
		}

		private static void CaptureLabelsFromCodeWindow(IVsDifferenceCodeWindow codeWindow, D365DiffTabSession session)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			if (codeWindow == null || session == null)
			{
				return;
			}

			if (string.IsNullOrWhiteSpace(session.BaseCaption) && !string.IsNullOrWhiteSpace(codeWindow.Caption))
			{
				session.BaseCaption = StripModeSuffix(codeWindow.Caption);
			}
			if (string.IsNullOrWhiteSpace(session.Tooltip) && !string.IsNullOrWhiteSpace(codeWindow.Tooltip))
			{
				session.Tooltip = codeWindow.Tooltip;
			}
			string leftLabelText = ExtractLabelText(codeWindow.LeftLabel);
			if (string.IsNullOrWhiteSpace(session.LeftLabel) && !string.IsNullOrWhiteSpace(leftLabelText))
			{
				session.LeftLabel = StripModeSuffix(leftLabelText);
			}

			string rightLabelText = ExtractLabelText(codeWindow.RightLabel);
			if (string.IsNullOrWhiteSpace(session.RightLabel) && !string.IsNullOrWhiteSpace(rightLabelText))
			{
				session.RightLabel = StripModeSuffix(rightLabelText);
			}

			string inlineLabelText = ExtractLabelText(codeWindow.InlineLabel);
			if (string.IsNullOrWhiteSpace(session.InlineLabel) && !string.IsNullOrWhiteSpace(inlineLabelText))
			{
				session.InlineLabel = StripModeSuffix(inlineLabelText);
			}
		}

		private static string ExtractLabelText(object label)
		{
			if (label == null)
			{
				return null;
			}

			if (label is string s)
			{
				return s;
			}

			if (label is TextBlock tb)
			{
				return tb.Text;
			}

			if (label is ContentControl cc)
			{
				return ExtractLabelText(cc.Content);
			}

			if (label is Decorator dec)
			{
				return ExtractLabelText(dec.Child);
			}

			if (label is Panel panel)
			{
				var parts = new List<string>();
				foreach (object child in panel.Children)
				{
					string text = ExtractLabelText(child);
					if (!string.IsNullOrWhiteSpace(text))
					{
						parts.Add(text.Trim());
					}
				}
				return parts.Count > 0 ? string.Join(" ", parts) : null;
			}

			return null;
		}

		private static string StripModeSuffix(string text)
		{
			if (string.IsNullOrWhiteSpace(text))
			{
				return text;
			}

			string trimmed = text.Trim();
			string[] suffixes = { " [D365 Smart]", " [Raw XML]" };
			foreach (string suffix in suffixes)
			{
				if (trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					trimmed = trimmed.Substring(0, trimmed.Length - suffix.Length).TrimEnd();
				}
			}
			return trimmed;
		}

		private static string SanitizeDiffLabel(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return string.Empty;
			}

			// DifferenceService.DiffFiles serializes labels into a '|'-delimited physicalView string
			// and runs String.Format over caption/tooltip/label placeholders.
			return text.Replace("|", " - ").Replace("{", "{{").Replace("}", "}}");
		}

		private static string TryGetBufferFilePath(ITextBuffer buffer, ITextDocumentFactoryService textDocumentFactoryService)
		{
			if (buffer == null || textDocumentFactoryService == null)
			{
				return null;
			}

			ITextDocument doc;
			if (textDocumentFactoryService.TryGetTextDocument(buffer, out doc) && doc != null)
			{
				return doc.FilePath;
			}

			if (buffer is IProjectionBuffer projectionBuffer)
			{
				foreach (ITextBuffer sourceBuffer in projectionBuffer.SourceBuffers)
				{
					if (textDocumentFactoryService.TryGetTextDocument(sourceBuffer, out doc) && doc != null && !string.IsNullOrWhiteSpace(doc.FilePath))
					{
						return doc.FilePath;
					}
				}
			}

			return null;
		}

		private static string TryGetBufferText(ITextBuffer buffer)
		{
			if (buffer == null || buffer.CurrentSnapshot == null)
			{
				return null;
			}

			try
			{
				return buffer.CurrentSnapshot.GetText();
			}
			catch
			{
				return null;
			}
		}

		private static bool IsLikelyLocalWorkspaceFile(string filePath)
		{
			if (string.IsNullOrWhiteSpace(filePath))
			{
				return false;
			}

			try
			{
				string fullPath = Path.GetFullPath(filePath);
				string tempRoot = Path.GetFullPath(Path.GetTempPath());
				if (fullPath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				return File.Exists(fullPath);
			}
			catch
			{
				return false;
			}
		}

		private static string SafeFileName(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				return "Object.xml";
			}

			try
			{
				return Path.GetFileName(path);
			}
			catch
			{
				return path;
			}
		}

		private static string SanitizeFileName(string fileName, string fallback)
		{
			if (string.IsNullOrWhiteSpace(fileName))
			{
				return fallback;
			}

			string result = fileName.Trim();
			foreach (char invalid in Path.GetInvalidFileNameChars())
			{
				result = result.Replace(invalid, '_');
			}
			return string.IsNullOrWhiteSpace(result) ? fallback : result;
		}
	}

	/// <summary>
	/// Official MEF listener for every Visual Studio diff window. Detects Dynamics 365 F&amp;O AOT XML
	/// comparisons opened from ANY entry point (TFVC Pending Changes right-click/double-click, Changeset,
	/// Shelveset, Code Review, Source Control Explorer, View History, Solution Explorer, or Git) and
	/// routes them through <see cref="D365DiffPreprocessor"/> or attaches a native full-width VS InfoBar.
	/// </summary>
	[Export(typeof(IWpfTextViewCreationListener))]
	[ContentType("text")]
	[TextViewRole(PredefinedTextViewRoles.Document)]
	internal sealed class D365DiffViewerCreationListener : IWpfTextViewCreationListener
	{
		[Import]
		internal ITextDocumentFactoryService TextDocumentFactoryService { get; set; }

		public void TextViewCreated(IWpfTextView textView)
		{
			if (textView == null)
			{
				return;
			}

			var diffViewModel = textView.TextViewModel as IDifferenceTextViewModel;
			if (diffViewModel == null || diffViewModel.Viewer == null)
			{
				return;
			}

			try
			{
				bool isNewlyAttached;
				var session = D365DiffSessionCoordinator.GetOrAttachSession(
					diffViewModel.Viewer,
					TextDocumentFactoryService,
					out isNewlyAttached);

				if (session != null)
				{
					D365DiffSessionCoordinator.ScheduleSessionHandling(diffViewModel.Viewer, session);
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine("[D365FO.SmartDiff] D365DiffViewerCreationListener failed: " + ex);
			}
		}
	}

	/// <summary>
	/// Attaches a native full-width Visual Studio InfoBar (<see cref="IVsInfoBarHost"/> via
	/// <see cref="__VSFPROPID7.VSFPROPID_InfoBarHost"/>) to a D365 F&amp;O Diff window frame so users can
	/// toggle between D365 Smart Diff and Native Raw XML in one click without modifying text view margins
	/// or breaking Left/Right side-by-side line alignment.
	/// </summary>
	internal sealed class D365DiffInfoBarController : IVsInfoBarUIEvents
	{
		private const string ToggleActionContext = "D365FO.SmartDiff.ToggleDiffMode";

		private readonly IVsInfoBarHost _infoBarHost;
		private readonly IVsInfoBarUIElement _uiElement;
		private readonly IWpfDifferenceViewer _diffViewer;
		private readonly D365DiffTabSession _session;
		private uint _cookie;
		private bool _isDetached;

		private D365DiffInfoBarController(
			IVsInfoBarHost infoBarHost,
			IVsInfoBarUIElement uiElement,
			IWpfDifferenceViewer diffViewer,
			D365DiffTabSession session)
		{
			_infoBarHost = infoBarHost;
			_uiElement = uiElement;
			_diffViewer = diffViewer;
			_session = session;
		}

		public static void TryAttach(
			IVsWindowFrame hostFrame,
			IWpfDifferenceViewer diffViewer,
			D365DiffTabSession session)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			if (hostFrame == null || diffViewer == null || diffViewer.IsClosed || session == null)
			{
				return;
			}

			if (Interlocked.Exchange(ref session.InfoBarAttached, 1) != 0)
			{
				return;
			}

			try
			{
				object hostObj;
				if (!ErrorHandler.Succeeded(hostFrame.GetProperty((int)__VSFPROPID7.VSFPROPID_InfoBarHost, out hostObj)) ||
				    !(hostObj is IVsInfoBarHost infoBarHost))
				{
					return;
				}

				var factory = Package.GetGlobalService(typeof(SVsInfoBarUIFactory)) as IVsInfoBarUIFactory;
				if (factory == null)
				{
					return;
				}

				string modeLabel = session.IsSmartDiff
					? D365Localization.Get("DiffBarSmartBadge")
					: D365Localization.Get("DiffBarRawXmlBadge");

				string actionText = session.IsSmartDiff
					? D365Localization.Get("DiffBarSwitchToRawXml")
					: D365Localization.Get("DiffBarSwitchToSmartDiff");

				string fileInfo = session.DisplayFileName ?? string.Empty;
				if (!string.IsNullOrWhiteSpace(session.ObjectType))
				{
					fileInfo = string.IsNullOrWhiteSpace(fileInfo)
						? session.ObjectType
						: fileInfo + " (" + session.ObjectType + ")";
				}

				var textSpans = new List<IVsInfoBarTextSpan>
				{
					new InfoBarTextSpan(modeLabel, bold: true)
				};
				if (!string.IsNullOrWhiteSpace(fileInfo))
				{
					textSpans.Add(new InfoBarTextSpan(" — " + fileInfo));
				}

				var actionItems = new IVsInfoBarActionItem[]
				{
					new InfoBarButton(actionText, ToggleActionContext)
				};

				ImageMoniker icon = session.IsSmartDiff ? KnownMonikers.Code : KnownMonikers.XMLFile;
				var model = new InfoBarModel(textSpans, actionItems, icon, isCloseButtonVisible: true);

				IVsInfoBarUIElement uiElement = factory.CreateInfoBar(model);
				if (uiElement == null)
				{
					return;
				}

				var controller = new D365DiffInfoBarController(infoBarHost, uiElement, diffViewer, session);
				uiElement.Advise(controller, out controller._cookie);
				diffViewer.Closed += controller.OnDiffViewerClosed;
				infoBarHost.AddInfoBar(uiElement);
			}
			catch (Exception ex)
			{
				Debug.WriteLine("[D365FO.SmartDiff] TryAttach InfoBar failed: " + ex);
			}
		}

		public void OnActionItemClicked(IVsInfoBarUIElement infoBarUIElement, IVsInfoBarActionItem actionItem)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			if (_isDetached || actionItem == null)
			{
				return;
			}

			if (string.Equals(actionItem.ActionContext as string, ToggleActionContext, StringComparison.Ordinal))
			{
				D365DiffSessionCoordinator.ToggleDiffModeAsync(_diffViewer, _session).FireAndForget();
			}
		}

		public void OnClosed(IVsInfoBarUIElement infoBarUIElement)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			Detach(removeFromHost: false);
		}

		private void OnDiffViewerClosed(object sender, EventArgs e)
		{
			DetachOnMainThreadAsync().FireAndForget();
		}

		private async Task DetachOnMainThreadAsync()
		{
			await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
			Detach(removeFromHost: true);
		}

		private void Detach(bool removeFromHost)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			if (_isDetached)
			{
				return;
			}

			_isDetached = true;
			_diffViewer.Closed -= OnDiffViewerClosed;

			try
			{
				if (_cookie != 0 && _uiElement != null)
				{
					_uiElement.Unadvise(_cookie);
					_cookie = 0;
				}
			}
			catch
			{
			}

			if (removeFromHost)
			{
				try
				{
					_infoBarHost?.RemoveInfoBar(_uiElement);
				}
				catch
				{
				}
			}
		}
	}
}
