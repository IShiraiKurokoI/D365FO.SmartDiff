using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using D365FO.SmartDiff.Core;
using Microsoft.VisualStudio.Shell;
using D365FO.SmartDiff.Settings;

namespace D365FO.SmartDiff.ReviewWindow
{
	public partial class D365ReviewDiffControl : UserControl
	{
		private readonly D365DiffPreprocessor _preprocessor = new D365DiffPreprocessor();
		private CancellationTokenSource _bpCts;
		private bool _isSyncingContextCombo;

		public D365ReviewSessionVm ViewModel { get; private set; }

		public D365ReviewDiffControl()
		{
			InitializeComponent();
			ViewModel = new D365ReviewSessionVm();
			this.DataContext = ViewModel;
		}

		public void LoadReviewSession(string title, IEnumerable<D365ReviewFileModel> files, Action<D365ReviewFileModel, bool> openSingleFileDiffAction)
		{
			CancelRunningBpCheck();
			ViewModel.LoadSession(title, files, openSingleFileDiffAction);
			SyncContextLinesComboSelection(ViewModel.SelectedContextLines);
			if (lstFileCards.Items.Count > 0)
			{
				lstFileCards.ScrollIntoView(lstFileCards.Items[0]);
			}
		}

		private void SyncContextLinesComboSelection(int contextLines)
		{
			if (cmbContextLines == null)
			{
				return;
			}

			_isSyncingContextCombo = true;
			try
			{
				string targetTag = contextLines.ToString();
				foreach (object item in cmbContextLines.Items)
				{
					var cbi = item as ComboBoxItem;
					if (cbi != null && cbi.Tag != null && string.Equals(cbi.Tag.ToString(), targetTag, StringComparison.Ordinal))
					{
						cmbContextLines.SelectedItem = cbi;
						return;
					}
				}
				cmbContextLines.SelectedIndex = 0;
			}
			finally
			{
				_isSyncingContextCombo = false;
			}
		}

		public void CancelRunningBpCheck()
		{
			try
			{
				_bpCts?.Cancel();
				_bpCts?.Dispose();
			}
			catch
			{
			}
			_bpCts = null;
			ViewModel.IsRunningBpCheck = false;
			ViewModel.BpRunButtonText = D365Localization.Get("BtnRunBpCheck");
		}

		private void btnExpandAll_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.SetAllExpanded(true);
		}

		private void btnCollapseAll_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.SetAllExpanded(false);
		}

		private void btnToggleCard_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card != null)
			{
				card.IsExpanded = !card.IsExpanded;
			}
		}

		private void btnExpandGap_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var hunk = btn != null ? btn.Tag as ReviewDiffHunkVm : null;
			if (hunk != null)
			{
				hunk.IsExpanded = true;
			}
		}

		private void btnOpenSingleFileDiff_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card != null && ViewModel.OpenSingleFileDiffAction != null)
			{
				// Pass card.IsRawXmlMode so clicking "单独对比" respects the user's per-file Smart vs Native XML choice!
				ViewModel.OpenSingleFileDiffAction(card.Model, card.IsRawXmlMode);
			}
		}

		private void btnQuickFilter_Click(object sender, RoutedEventArgs e)
		{
			var tb = sender as ToggleButton;
			if (tb != null && tb.Tag != null)
			{
				ViewModel.QuickFilterMode = tb.Tag.ToString();
				RefreshToggleBinding(tb);
			}
		}

		private void btnSetUnifiedView_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.IsSplitView = false;
			RefreshToggleBinding(sender as ToggleButton);
		}

		private void btnSetSplitView_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.IsSplitView = true;
			RefreshToggleBinding(sender as ToggleButton);
		}

		private void btnSetCardSmartMode_Click(object sender, RoutedEventArgs e)
		{
			var tb = sender as ToggleButton;
			var card = tb != null ? tb.Tag as ReviewFileCardVm : null;
			if (card != null)
			{
				card.IsRawXmlMode = false;
			}
			RefreshToggleBinding(tb);
		}

		private void btnSetCardRawXmlMode_Click(object sender, RoutedEventArgs e)
		{
			var tb = sender as ToggleButton;
			var card = tb != null ? tb.Tag as ReviewFileCardVm : null;
			if (card != null)
			{
				card.IsRawXmlMode = true;
			}
			RefreshToggleBinding(tb);
		}

		private static void RefreshToggleBinding(ToggleButton tb)
		{
			if (tb != null)
			{
				var expr = tb.GetBindingExpression(ToggleButton.IsCheckedProperty);
				if (expr != null)
				{
					expr.UpdateTarget();
				}
			}
		}

		private void btnRunBpCheck_Click(object sender, RoutedEventArgs e)
		{
			if (ViewModel.IsRunningBpCheck)
			{
				CancelRunningBpCheck();
				return;
			}

			RunOnDemandBpCheckAsync().FireAndForget();
		}

		private async Task RunOnDemandBpCheckAsync()
		{
			var d365Cards = ViewModel.Files.Where(f => f.Model != null && f.Model.IsD365Object).ToList();
			if (d365Cards.Count == 0)
			{
				ViewModel.BpRunButtonText = D365Localization.Get("BtnNoD365Objects");
				return;
			}

			_bpCts = new CancellationTokenSource();
			var token = _bpCts.Token;
			ViewModel.IsRunningBpCheck = true;

			try
			{
				var currentSettings = DiffAllFilesSettings.CurrentSettings;
				var options = currentSettings != null
					? currentSettings.CreateD365DiffOptions()
					: new D365DiffOptions();
				options.EnableBpCheck = true;

				int completed = 0;
				ViewModel.BpRunButtonText = D365Localization.Format("BtnCancelBpProgressFormat", 0, d365Cards.Count);

				int bpConcurrency = currentSettings != null ? Math.Max(1, Math.Min(8, currentSettings.MaxBpCheckConcurrency)) : 3;
				using (var throttler = new SemaphoreSlim(bpConcurrency))
				{
					var tasks = d365Cards.Select(async card =>
					{
						await throttler.WaitAsync(token);
						try
						{
							token.ThrowIfCancellationRequested();
							await _preprocessor.RunOnDemandBpCheckAsync(card.Model, options, token);
							int done = Interlocked.Increment(ref completed);

							await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
							card.RefreshBpFromModel();
							ViewModel.BpRunButtonText = D365Localization.Format("BtnCancelBpProgressFormat", done, d365Cards.Count);
						}
						finally
						{
							throttler.Release();
						}
					}).ToList();

					await Task.WhenAll(tasks);
				}

				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.NotifyBpUpdated();
				ViewModel.BpRunButtonText = D365Localization.Get("BtnRerunBpCheck");
			}
			catch (OperationCanceledException)
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.BpRunButtonText = D365Localization.Get("BtnRunBpCheck");
			}
			catch
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.BpRunButtonText = D365Localization.Get("BtnRetryBpCheck");
			}
			finally
			{
				ViewModel.IsRunningBpCheck = false;
				if (_bpCts != null)
				{
					_bpCts.Dispose();
					_bpCts = null;
				}
			}
		}

		private void cmbContextLines_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			if (_isSyncingContextCombo || ViewModel == null || cmbContextLines == null)
			{
				return;
			}

			var selectedItem = cmbContextLines.SelectedItem as ComboBoxItem;
			if (selectedItem != null && selectedItem.Tag != null && int.TryParse(selectedItem.Tag.ToString(), out int lines))
			{
				ViewModel.SelectedContextLines = lines;
			}
		}

		private void lstFileNav_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			var selectedCard = lstFileNav.SelectedItem as ReviewFileCardVm;
			if (selectedCard == null)
			{
				return;
			}

			selectedCard.IsExpanded = true;
			lstFileCards.ScrollIntoView(selectedCard);
		}

		private void btnCopyHunkNewCode_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var hunk = btn != null ? btn.Tag as ReviewDiffHunkVm : null;
			if (hunk != null)
			{
				SafeSetClipboard(hunk.GetNewSideCodeText());
			}
		}

		private void btnCopyHunkPatch_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var hunk = btn != null ? btn.Tag as ReviewDiffHunkVm : null;
			if (hunk != null)
			{
				SafeSetClipboard(hunk.GetUnifiedPatchText());
			}
		}

		private void rtbCodeHunk_ContextMenuOpening(object sender, ContextMenuEventArgs e)
		{
			var rtb = sender as RichTextBox;
			var menu = rtb != null ? rtb.ContextMenu : null;
			if (rtb == null || menu == null)
			{
				return;
			}

			XppInlineDiffFormatter.PrepareContextMenuState(
				rtb,
				out bool hasSelection,
				out ReviewDiffLineVm clickedLine,
				out bool isSplitView,
				out bool isRightSide);

			bool hasLine = clickedLine != null && !clickedLine.IsEmptyPadding;
			menu.Tag = clickedLine;

			foreach (object item in menu.Items)
			{
				var mi = item as MenuItem;
				if (mi == null)
				{
					continue;
				}

				string actionTag = mi.Tag as string;
				if (string.Equals(actionTag, "CopySelection", StringComparison.Ordinal))
				{
					mi.IsEnabled = hasSelection;
				}
				else if (string.Equals(actionTag, "CopyLine", StringComparison.Ordinal) ||
				         string.Equals(actionTag, "CopyLinePrefix", StringComparison.Ordinal))
				{
					mi.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
				}
				else if (string.Equals(actionTag, "CopySideLine", StringComparison.Ordinal))
				{
					mi.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
					if (isSplitView)
					{
						mi.Header = isRightSide
							? D365Localization.Get("MenuCopyRightLine")
							: D365Localization.Get("MenuCopyLeftLine");
					}
				}
			}
		}

		private void mnuCopySelectedCode_Click(object sender, RoutedEventArgs e)
		{
			var rtb = GetContextMenuTargetRichTextBox(sender as MenuItem);
			if (rtb != null && rtb.Selection != null && !rtb.Selection.IsEmpty)
			{
				string cleanCode = XppInlineDiffFormatter.GetSelectedCodeText(rtb);
				if (!string.IsNullOrEmpty(cleanCode))
				{
					SafeSetClipboard(cleanCode);
				}
			}
		}

		private void mnuSelectAllHunk_Click(object sender, RoutedEventArgs e)
		{
			var rtb = GetContextMenuTargetRichTextBox(sender as MenuItem);
			if (rtb != null)
			{
				rtb.Focus();
				rtb.SelectAll();
			}
		}

		private void mnuCopyLine_Click(object sender, RoutedEventArgs e)
		{
			var line = ResolveContextMenuLine(sender as MenuItem);
			if (line != null && !line.IsEmptyPadding)
			{
				SafeSetClipboard(line.Text ?? string.Empty);
			}
		}

		private void mnuCopyLineWithPrefix_Click(object sender, RoutedEventArgs e)
		{
			var line = ResolveContextMenuLine(sender as MenuItem);
			if (line != null && !line.IsEmptyPadding)
			{
				SafeSetClipboard((line.PrefixChar ?? string.Empty) + (line.Text ?? string.Empty));
			}
		}

		private static RichTextBox GetContextMenuTargetRichTextBox(MenuItem mi)
		{
			var menu = mi != null ? mi.Parent as ContextMenu : null;
			return menu != null ? menu.PlacementTarget as RichTextBox : null;
		}

		private static ReviewDiffLineVm ResolveContextMenuLine(MenuItem mi)
		{
			if (mi == null)
			{
				return null;
			}

			var direct = mi.Tag as ReviewDiffLineVm;
			if (direct != null)
			{
				return direct;
			}

			var menu = mi.Parent as ContextMenu;
			return menu != null ? menu.Tag as ReviewDiffLineVm : null;
		}

		private void mnuCopyXPath_Click(object sender, RoutedEventArgs e)
		{
			var mi = sender as MenuItem;
			string xpath = mi != null ? mi.Tag as string : null;
			if (!string.IsNullOrWhiteSpace(xpath))
			{
				SafeSetClipboard(xpath);
			}
		}

		private static void SafeSetClipboard(string text)
		{
			try
			{
				Clipboard.SetText(text ?? string.Empty);
			}
			catch
			{
			}
		}
	}
}
