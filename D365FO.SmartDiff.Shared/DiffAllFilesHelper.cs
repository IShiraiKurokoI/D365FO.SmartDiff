using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff
{
	public static class DiffAllFilesHelper
	{
		public const string NO_FILE_TO_COMPARE_NEW_FILE_LABEL_STRING = "[No File To Compare: File is being added to source control]";
		public const string NO_FILE_TO_COMPARE_DELETED_FILE_LABEL_STRING = "[No File To Compare: File is being deleted from source control]";
		private const string _NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL_STRING = "[No File To Compare: File version does not exist in source control]";

		public static string NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL(string filePath, string version)
		{
			return String.Format("{0}: {1};{2}", _NO_FILE_TO_COMPARE_NO_FILE_VERSION_LABEL_STRING, filePath, version);
		}

		/// <summary>
		/// The default length of time to sleep a thread, in milliseconds.
		/// </summary>
		public const int DEFAULT_THREAD_SLEEP_TIME = 100;

		/// <summary>
		/// The default length of time to await the UI thread so that other UI operations can be processed.
		/// </summary>
		public const int DEFAULT_UI_THREAD_AWAIT_TIME_TO_ALLOW_OTHER_UI_OPERATIONS_TO_PROCESS = 25;

		/// <summary>
		/// Gets the full path to TF.exe.
		/// </summary>
		public static string TfFilePath
		{
			get
			{
				string vsIdeDirectoryPath = Path.GetDirectoryName(PackageHelper.VisualStudioExecutablePath);

				string potentialPathToTfExe = Path.Combine(vsIdeDirectoryPath, @"CommonExtensions\Microsoft\TeamFoundation\Team Explorer\TF.exe");
				if (File.Exists(potentialPathToTfExe))
				{
					return potentialPathToTfExe;
				}

				potentialPathToTfExe = Path.Combine(vsIdeDirectoryPath, "TF.exe");
				if (File.Exists(potentialPathToTfExe))
				{
					return potentialPathToTfExe;
				}

				return null;
			}
		}

		/// <summary>
		/// Gets all of the diff tool configurations that are specified in the registry for Tfs.
		/// <para>If a file extension does not have a configured diff tool, it should be handled by the built-in Visual Studio diff tool.</para>
		/// </summary>
		public static List<FileExtensionDiffToolConfiguration> TfsDiffToolsConfigured
		{
			get
			{
				Microsoft.VisualStudio.Shell.ThreadHelper.ThrowIfNotOnUIThread();
				var diffToolsConfigured = new List<FileExtensionDiffToolConfiguration>();

				// Get the current Visual Studio version.
				var visualStudioRegistryRoot = PackageHelper.DTE2.RegistryRoot;

				// Check the registry to see which file types are configured to use an external diff tool.
				// File type and diff tool paths are stored in HKEY_CURRENT_USER\Software\Microsoft\VisualStudio\[Version]\TeamFoundation\SourceControl\DiffTools.
				using (var diffToolsKey = Registry.CurrentUser.OpenSubKey(string.Format(@"{0}\TeamFoundation\SourceControl\DiffTools", visualStudioRegistryRoot)))
				{
					// If we couldn't find the configured diff tools, just return an empty array.
					if (diffToolsKey == null) return diffToolsConfigured;

					// Loop through each file extension that has an explicit diff tool configured.
					foreach (var fileExtension in diffToolsKey.GetSubKeyNames())
					{
						// If the extension subkey does not have a "Compare" subkey for us to grab values from, just move on to the next extension subkey.
						var extensionSubKey = diffToolsKey.OpenSubKey(fileExtension);
						if (!extensionSubKey.GetSubKeyNames().Contains("Compare")) continue;
						
						// If the Compare subkey does not have a "Command" value and "Arguments" value, just move on to the next extension subkey.
						var compareSubKey = extensionSubKey.OpenSubKey("Compare");
						if (!compareSubKey.GetValueNames().Contains("Command") || !compareSubKey.GetValueNames().Contains("Arguments")) continue;

						// Get the executable to use for this file extension and the format its arguments should be provided in.
						string executableFilePath = (string)compareSubKey.GetValue("Command");
						string executableArgumentsFormat = (string)compareSubKey.GetValue("Arguments");

						// Add this file extension's configuration to our list.
						diffToolsConfigured.Add(new FileExtensionDiffToolConfiguration(fileExtension, new DiffToolConfiguration(executableFilePath, executableArgumentsFormat)));
					}
				}

				// If the list contains a catch-all file extension, make sure it is at the end of the list.
				var catchAllDiffToolConfiguration = diffToolsConfigured.FirstOrDefault(d => d.FileExtension.Equals(".*"));
				if (catchAllDiffToolConfiguration != null)
				{
					diffToolsConfigured.Remove(catchAllDiffToolConfiguration);
					diffToolsConfigured.Add(catchAllDiffToolConfiguration);
				}

				// Return the configured diff tools.
				return diffToolsConfigured;
			}
		}


		/// <summary>
		/// Escapes a value for safe embedding inside double quotes on a Windows command line (CommandLineToArgvW rules).
		/// Prevents quote-injection or trailing-backslash escaping issues when launching external diff tools.
		/// </summary>
		public static string EscapeCommandLineArgument(string value)
		{
			if (string.IsNullOrEmpty(value))
			{
				return "\"\"";
			}

			var sb = new StringBuilder();
			sb.Append('"');
			int backslashCount = 0;
			foreach (char c in value)
			{
				if (c == '\\')
				{
					backslashCount++;
				}
				else if (c == '"')
				{
					sb.Append('\\', backslashCount * 2 + 1);
					sb.Append('"');
					backslashCount = 0;
				}
				else
				{
					if (backslashCount > 0)
					{
						sb.Append('\\', backslashCount);
						backslashCount = 0;
					}
					sb.Append(c);
				}
			}

			if (backslashCount > 0)
			{
				sb.Append('\\', backslashCount * 2);
			}

			sb.Append('"');
			return sb.ToString();
		}

		/// <summary>
		/// Formats an exception chain into a readable error message without relying on external utility packages.
		/// </summary>
		public static string FormatExceptionMessages(Exception ex)
		{
			if (ex == null)
			{
				return string.Empty;
			}

			var sb = new StringBuilder();
			Exception current = ex;
			while (current != null)
			{
				if (sb.Length > 0)
				{
					sb.AppendLine();
				}
				sb.Append(current.Message);
				current = current.InnerException;
			}
			return sb.ToString();
		}

		/// <summary>
		/// Best-effort cleanup of orphaned D365FOSmartDiffTemp subdirectories older than the configured retention period.
		/// </summary>
		public static void CleanupStaleTempDirectories(int retentionHours = 24)
		{
			try
			{
				string tempRoot = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp");
				if (!Directory.Exists(tempRoot))
				{
					return;
				}

				int hours = retentionHours < 1 ? 1 : retentionHours;
				DateTime cutoffUtc = DateTime.UtcNow.AddHours(-hours);
				foreach (string dir in Directory.GetDirectories(tempRoot))
				{
					try
					{
						var info = new DirectoryInfo(dir);
						if (info.LastWriteTimeUtc < cutoffUtc)
						{
							info.Attributes = FileAttributes.Normal;
							foreach (var item in info.GetFileSystemInfos("*", SearchOption.AllDirectories))
							{
								item.Attributes = FileAttributes.Normal;
							}
							info.Delete(true);
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Recursively finds the visual children of the given control.
		/// </summary>
		/// <typeparam name="T">The type of control to look for.</typeparam>
		/// <param name="dependencyObject">The dependency object.</param>
		public static IEnumerable<T> FindVisualChildren<T>(DependencyObject dependencyObject) where T : DependencyObject
		{
			if (dependencyObject != null)
			{
				for (int index = 0; index < VisualTreeHelper.GetChildrenCount(dependencyObject); index++)
				{
					DependencyObject child = VisualTreeHelper.GetChild(dependencyObject, index);
					if (child != null && child is T)
					{
						yield return (T)child;
					}

					foreach (T childOfChild in FindVisualChildren<T>(child))
					{
						yield return childOfChild;
					}
				}
			}
		}
	}
}