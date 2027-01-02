using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Core.AiReview;
using D365FO.SmartDiff.StructuresAndEnums;
using Microsoft.Win32;

namespace D365FO.SmartDiff.Settings
{
	/// <summary>
	/// Interaction logic for DiffAllFilesSettingsPageControl.xaml
	/// </summary>
	public partial class DiffAllFilesSettingsPageControl : UserControl
	{
		/// <summary>
		/// A handle to the Settings instance that this control is bound to.
		/// </summary>
		private readonly DiffAllFilesSettings _settings;
		private bool _isSyncingCombos;

		public DiffAllFilesSettingsPageControl(DiffAllFilesSettings settings)
		{
			_settings = settings ?? throw new ArgumentNullException(nameof(settings), $"The settings passed to the '{nameof(DiffAllFilesSettingsPageControl)}' class cannot be null.");

			UiStrings.SyncFromVisualStudioAsync().FireAndForget();
			InitializeComponent();
			this.DataContext = _settings;
			_settings.PropertyChanged += Settings_PropertyChanged;
			this.Unloaded += (s, e) => _settings.PropertyChanged -= Settings_PropertyChanged;
			SyncAllComboBoxesFromSettings();
			UpdateAiKeyStatusLabel();
		}

		private void Settings_PropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e == null)
			{
				SyncAllComboBoxesFromSettings();
				UpdateAiKeyStatusLabel();
				return;
			}

			switch (e.PropertyName)
			{
				case nameof(DiffAllFilesSettings.UiLanguagePreference):
				case nameof(DiffAllFilesSettings.CompareModeToUse):
				case nameof(DiffAllFilesSettings.DefaultPrDiffLayout):
				case nameof(DiffAllFilesSettings.DefaultPrContextLines):
				case nameof(DiffAllFilesSettings.AiReviewProvider):
					SyncAllComboBoxesFromSettings();
					UpdateAiKeyStatusLabel();
					break;
			}
		}

		private void SyncAllComboBoxesFromSettings()
		{
			_isSyncingCombos = true;
			try
			{
				SelectComboByTag(cmbUiLanguage, _settings.UiLanguagePreference.ToString());
				string defaultModeTag = _settings.CompareModeToUse == CompareModes.CombinedIntoSingleFile
					? "CombinedIntoSingleFile"
					: "IndividualFiles";
				SelectComboByTag(cmbDefaultCompareMode, defaultModeTag);
				SelectComboByTag(cmbDefaultPrLayout, _settings.DefaultPrDiffLayout.ToString());
				SelectComboByTag(cmbDefaultPrContextLines, _settings.DefaultPrContextLines.ToString());
				SelectComboByTag(cmbAiProvider, _settings.AiReviewProvider.ToString());
			}
			finally
			{
				_isSyncingCombos = false;
			}
		}

		private void UpdateAiKeyStatusLabel()
		{
			if (lblAiKeyStatus != null)
			{
				lblAiKeyStatus.Text = AiSecretStore.HasStoredKey()
					? D365Localization.Get("OptAiKeyStatusSaved")
					: D365Localization.Get("OptAiKeyStatusNotSet");
			}
		}

		private static void SelectComboByTag(ComboBox combo, string tag)
		{
			if (combo == null)
			{
				return;
			}

			foreach (object item in combo.Items)
			{
				var cbi = item as ComboBoxItem;
				if (cbi != null && cbi.Tag != null && string.Equals(cbi.Tag.ToString(), tag, StringComparison.OrdinalIgnoreCase))
				{
					combo.SelectedItem = cbi;
					return;
				}
			}

			if (combo.Items.Count > 0)
			{
				combo.SelectedIndex = 0;
			}
		}

		private void btnRestoreDefaultSettings_Click(object sender, RoutedEventArgs e)
		{
			_settings.ResetSettings();
			SyncAllComboBoxesFromSettings();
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

		private void btnBrowsePackagesDir_Click(object sender, RoutedEventArgs e)
		{
			var dlg = new OpenFileDialog
			{
				ValidateNames = false,
				CheckFileExists = false,
				CheckPathExists = true,
				FileName = "PackagesLocalDirectory"
			};

			if (!string.IsNullOrWhiteSpace(_settings.PackagesLocalDirectoryOverride) &&
				Directory.Exists(_settings.PackagesLocalDirectoryOverride))
			{
				dlg.InitialDirectory = _settings.PackagesLocalDirectoryOverride;
			}

			if (dlg.ShowDialog() == true)
			{
				string chosenDir = Path.GetDirectoryName(dlg.FileName);
				if (!string.IsNullOrWhiteSpace(chosenDir) && Directory.Exists(chosenDir))
				{
					_settings.PackagesLocalDirectoryOverride = chosenDir;
				}
			}
		}

		private void UserControl_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
		{
			// Find all TextBoxes in this control and force Text bindings to update so changes aren't lost on OK click.
			foreach (var textBox in DiffAllFilesHelper.FindVisualChildren<TextBox>(sender as UserControl))
			{
				var bindingExpression = textBox.GetBindingExpression(TextBox.TextProperty);
				if (bindingExpression != null) bindingExpression.UpdateSource();
			}
		}

		private void radioCompareMode_LetUserDecide_Checked(object sender, RoutedEventArgs e)
		{
			_settings.CompareModesAvailable = CompareModes.AllowUserToChoose;
		}

		private void radioCompareMode_Independent_Checked(object sender, RoutedEventArgs e)
		{
			_settings.CompareModesAvailable = CompareModes.IndividualFiles;
		}

		private void radioCompareMode_Combined_Checked(object sender, RoutedEventArgs e)
		{
			_settings.CompareModesAvailable = CompareModes.CombinedIntoSingleFile;
		}

		private void cmbUiLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingCombos) return;
			var cbi = cmbUiLanguage.SelectedItem as ComboBoxItem;
			if (cbi != null && cbi.Tag != null && Enum.TryParse(cbi.Tag.ToString(), out UiLanguagePreference pref))
			{
				_settings.UiLanguagePreference = pref;
			}
		}

		private void cmbDefaultCompareMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingCombos) return;
			var cbi = cmbDefaultCompareMode.SelectedItem as ComboBoxItem;
			if (cbi != null && cbi.Tag != null && Enum.TryParse(cbi.Tag.ToString(), out CompareModes mode))
			{
				_settings.CompareModeToUse = mode;
			}
		}

		private void cmbDefaultPrLayout_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingCombos) return;
			var cbi = cmbDefaultPrLayout.SelectedItem as ComboBoxItem;
			if (cbi != null && cbi.Tag != null && Enum.TryParse(cbi.Tag.ToString(), out PrDiffLayoutMode layout))
			{
				_settings.DefaultPrDiffLayout = layout;
			}
		}

		private void cmbDefaultPrContextLines_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingCombos) return;
			var cbi = cmbDefaultPrContextLines.SelectedItem as ComboBoxItem;
			if (cbi != null && cbi.Tag != null && int.TryParse(cbi.Tag.ToString(), out int lines))
			{
				_settings.DefaultPrContextLines = lines;
			}
		}

		private void cmbAiProvider_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingCombos) return;
			var cbi = cmbAiProvider.SelectedItem as ComboBoxItem;
			if (cbi != null && cbi.Tag != null && Enum.TryParse(cbi.Tag.ToString(), out AiReviewProviderKind provider))
			{
				_settings.AiReviewProvider = provider;
			}
		}

		private void btnSaveAiApiKey_Click(object sender, RoutedEventArgs e)
		{
			if (pwdAiApiKey != null)
			{
				AiSecretStore.SaveApiKey(pwdAiApiKey.Password);
				pwdAiApiKey.Clear();
				UpdateAiKeyStatusLabel();
				_settings.NotifyAiReviewConfigurationChanged();
			}
		}

		private void btnClearAiApiKey_Click(object sender, RoutedEventArgs e)
		{
			AiSecretStore.ClearApiKey();
			if (pwdAiApiKey != null)
			{
				pwdAiApiKey.Clear();
			}
			UpdateAiKeyStatusLabel();
			_settings.NotifyAiReviewConfigurationChanged();
		}
	}
}
