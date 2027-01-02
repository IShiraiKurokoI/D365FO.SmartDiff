using System;
using System.Diagnostics;
using System.Windows;
using D365FO.SmartDiff.Core;

namespace D365FO.SmartDiff.Settings
{
	/// <summary>
	/// Shared UI-triggered actions invoked by both the classic Tools -&gt; Options pages (VS 2022)
	/// and native VS 2026 Unified Settings command buttons.
	/// </summary>
	internal static class DiffToolActions
	{
		private static readonly object ProcessLock = new object();
		private static Process _configureDiffToolProcess;

		public static void LaunchConfigureTfvcDiffTool()
		{
			lock (ProcessLock)
			{
				try
				{
					if (_configureDiffToolProcess != null && !_configureDiffToolProcess.HasExited)
					{
						return;
					}
				}
				catch
				{
					_configureDiffToolProcess = null;
				}
			}

			var tfFilePath = DiffAllFilesHelper.TfFilePath;
			if (string.IsNullOrWhiteSpace(tfFilePath))
			{
				MessageBox.Show(D365Localization.Get("NotifyTfNotFound"), D365Localization.Get("NotifyTfNotFoundTitle"));
				return;
			}

			var process = new Process();
			process.StartInfo.FileName = tfFilePath;
			process.StartInfo.Arguments = "diff /configure";
			process.StartInfo.CreateNoWindow = true;
			process.StartInfo.UseShellExecute = false;
			process.EnableRaisingEvents = true;
			process.Exited += (sender, args) =>
			{
				lock (ProcessLock)
				{
					if (ReferenceEquals(_configureDiffToolProcess, process))
					{
						_configureDiffToolProcess = null;
					}
				}
				try { process.Dispose(); } catch { }
			};

			lock (ProcessLock)
			{
				_configureDiffToolProcess = process;
			}

			process.Start();
		}

		public const string GitHubRepositoryUrl = "https://github.com/IShiraiKurokoI/D365FO.SmartDiff";
		public const string GitHubIssuesUrl = "https://github.com/IShiraiKurokoI/D365FO.SmartDiff/issues/new/choose";

		public static void ClearAllCaches()
		{
			D365BpService.ClearCache();
			D365LabelResolver.ClearAllCaches();
			MessageBox.Show(
				D365Localization.Get("NotifyCachesCleared"),
				D365Localization.Get("NotifyCachesClearedTitle"),
				MessageBoxButton.OK,
				MessageBoxImage.Information);
		}

		public static void OpenGitHubRepository()
		{
			OpenValidatedHttpsUrl(GitHubRepositoryUrl);
		}

		public static void OpenGitHubIssues()
		{
			OpenValidatedHttpsUrl(GitHubIssuesUrl);
		}

		public static void OpenValidatedHttpsUrl(string url)
		{
			if (string.IsNullOrWhiteSpace(url))
			{
				return;
			}

			if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) &&
				string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
				}
				catch
				{
				}
			}
		}
	}
}
