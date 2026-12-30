using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using Microsoft.VisualStudio.Shell;

namespace D365FO.SmartDiff.ReviewWindow
{
	/// <summary>
	/// Multi-instance Visual Studio MDI Document-style ToolWindow hosting the GitHub PR-style D365 F&amp;O Review UI.
	/// Each distinct review session (Pending Changes, Shelveset, Changeset) gets its own independent tab and manages
	/// its own temp directory lifecycle cleanly on reload or close.
	/// </summary>
	[Guid(WindowGuidString)]
	public sealed class D365ReviewDiffToolWindow : ToolWindowPane
	{
		public const string WindowGuidString = "D0802859-6A08-4210-9205-B3867D2A3023";

		private readonly D365ReviewDiffControl _control;
		private readonly object _tempDirsLock = new object();
		private List<string> _ownedTempDirectories = new List<string>();

		public string SessionKey { get; set; }

		public D365ReviewDiffToolWindow() : base(null)
		{
			UiStrings.SyncFromVisualStudioAsync().FireAndForget();
			this.Caption = D365Localization.Get("ReviewDefaultTitle");
			_control = new D365ReviewDiffControl();
			this.Content = _control;
		}

		public void LoadReviewSession(
			string sessionKey,
			string title,
			IEnumerable<D365ReviewFileModel> files,
			List<string> sessionTempDirectories,
			Action<D365ReviewFileModel, bool> openSingleFileDiffAction)
		{
			ThreadHelper.ThrowIfNotOnUIThread();
			UiStrings.SyncFromVisualStudio();
			SessionKey = sessionKey;
			this.Caption = string.IsNullOrWhiteSpace(title) ? D365Localization.Get("ReviewDefaultTitle") : title;

			ReplaceOwnedTempDirectories(sessionTempDirectories);
			_control.LoadReviewSession(title, files, openSingleFileDiffAction);
		}

		protected override void OnClose()
		{
			_control.CancelRunningBpCheck();
			ReplaceOwnedTempDirectories(null);
			base.OnClose();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_control.CancelRunningBpCheck();
				ReplaceOwnedTempDirectories(null);
			}
			base.Dispose(disposing);
		}

		private void ReplaceOwnedTempDirectories(List<string> newDirectories)
		{
			List<string> dirsToCleanup;
			lock (_tempDirsLock)
			{
				dirsToCleanup = _ownedTempDirectories;
				_ownedTempDirectories = newDirectories != null ? new List<string>(newDirectories) : new List<string>();
			}

			if (dirsToCleanup != null && dirsToCleanup.Count > 0)
			{
				Task.Run(() =>
				{
					foreach (var dir in dirsToCleanup)
					{
						SafeDeleteDirectory(dir);
					}
				}).FireAndForget();
			}
		}

		private static void SafeDeleteDirectory(string directoryPath)
		{
			try
			{
				if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
				{
					return;
				}

				var directoryInfo = new DirectoryInfo(directoryPath) { Attributes = FileAttributes.Normal };
				foreach (var info in directoryInfo.GetFileSystemInfos("*", SearchOption.AllDirectories))
				{
					info.Attributes = FileAttributes.Normal;
				}
				directoryInfo.Delete(true);
			}
			catch
			{
			}
		}
	}
}
