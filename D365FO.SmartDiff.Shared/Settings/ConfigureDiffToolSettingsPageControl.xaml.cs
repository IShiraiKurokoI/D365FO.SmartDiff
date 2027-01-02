using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace D365FO.SmartDiff.Settings
{
	/// <summary>
	/// Interaction logic for ConfigureDiffToolSettingsPageControl.xaml
	/// </summary>
	public partial class ConfigureDiffToolSettingsPageControl : UserControl
	{
		public ConfigureDiffToolSettingsPageControl()
		{
			UiStrings.SyncFromVisualStudioAsync().FireAndForget();
			InitializeComponent();
			this.DataContext = DiffAllFilesSettings.CurrentSettings;
			DiffAllFilesSettings.CurrentSettingsChanged += OnCurrentSettingsChanged;
			this.Unloaded += (s, e) => DiffAllFilesSettings.CurrentSettingsChanged -= OnCurrentSettingsChanged;
		}

		private void OnCurrentSettingsChanged(object sender, EventArgs e)
		{
			this.DataContext = DiffAllFilesSettings.CurrentSettings;
		}

		private void btnConfigureDiffTool_Click(object sender, RoutedEventArgs e)
		{
			DiffToolActions.LaunchConfigureTfvcDiffTool();
		}

		private void btnClearCaches_Click(object sender, RoutedEventArgs e)
		{
			DiffToolActions.ClearAllCaches();
		}

		private void btnOpenGitHubRepo_Click(object sender, RoutedEventArgs e)
		{
			DiffToolActions.OpenGitHubRepository();
		}

		private void btnReportGitHubIssue_Click(object sender, RoutedEventArgs e)
		{
			DiffToolActions.OpenGitHubIssues();
		}

		private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
		{
			// Open only validated HTTPS URLs in the default browser.
			if (e != null && e.Uri != null && string.Equals(e.Uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
			{
				Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
			}
			if (e != null)
			{
				e.Handled = true;
			}
		}
	}
}
