using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Core.AiReview;
using D365FO.SmartDiff.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace D365FO.SmartDiff.ReviewWindow
{
	public partial class D365ReviewDiffControl : UserControl
	{
		private readonly D365DiffPreprocessor _preprocessor = new D365DiffPreprocessor();
		private readonly CollectionViewSource _sidebarViewSource;
		private CancellationTokenSource _bpCts;
		private CancellationTokenSource _aiPrCts;
		private CancellationTokenSource _aiFileCts;
		private CancellationTokenSource _copyFeedbackCts;
		private CancellationTokenSource _aiCopyFeedbackCts;
		private ScrollViewer _cardsScrollViewer;
		private DiffAllFilesSettings _subscribedSettings;
		private bool _isSyncingContextCombo;
		private bool _isLanguageSubscribed;
		private bool _isProcessingScrollExpand;
		private int _suppressScrollAutoExpandCount;

		public D365ReviewSessionVm ViewModel { get; private set; }

		public D365ReviewDiffControl()
		{
			InitializeComponent();
			ViewModel = new D365ReviewSessionVm();
			this.DataContext = ViewModel;

			// Use a dedicated CollectionViewSource for the sidebar so grouping by D365 object type
			// never alters or regroups the main right-hand card stack (lstFileCards).
			_sidebarViewSource = new CollectionViewSource { Source = ViewModel.Files };
			lstFileNav.ItemsSource = _sidebarViewSource.View;
		}

		public void LoadReviewSession(
			string title,
			IEnumerable<D365ReviewFileModel> files,
			Action<D365ReviewFileModel, bool> openSingleFileDiffAction,
			Action<D365ReviewFileModel> openLocalFileAction = null,
			Func<Task> refreshSessionFunc = null,
			ISet<string> preservedViewedPaths = null)
		{
			CancelRunningBpCheck();
			CancelRunningAiReviews();
			SuppressScrollAutoExpandTemporarily();

			ViewModel.LoadSession(
				title,
				files,
				openSingleFileDiffAction,
				openLocalFileAction,
				refreshSessionFunc,
				preservedViewedPaths);

			SyncContextLinesComboSelection(ViewModel.SelectedContextLines);
			ApplySidebarGrouping();

			if (lstFileCards.Items.Count > 0)
			{
				lstFileCards.ScrollIntoView(lstFileCards.Items[0]);
			}
		}

		public void Cleanup()
		{
			CancelRunningBpCheck();
			CancelRunningAiReviews();
			CancelCopyFeedback();
			CancelAiCopyFeedback();
			ViewModel.CancelPendingDiffRecompute();
			DetachScrollViewer();
			DetachLocalization();
			DetachSettingsListener();
		}

		private void D365ReviewDiffControl_Loaded(object sender, RoutedEventArgs e)
		{
			AttachScrollViewer();
			AttachLocalization();
			AttachSettingsListener();
			ViewModel.RefreshAiAvailability();
		}

		private void D365ReviewDiffControl_Unloaded(object sender, RoutedEventArgs e)
		{
			DetachScrollViewer();
			DetachLocalization();
			DetachSettingsListener();
		}

		private void AttachSettingsListener()
		{
			var current = DiffAllFilesSettings.CurrentSettings;
			if (_subscribedSettings == current)
			{
				return;
			}

			DetachSettingsListener();
			if (current != null)
			{
				current.PropertyChanged += OnSettingsPropertyChanged;
				_subscribedSettings = current;
			}
		}

		private void DetachSettingsListener()
		{
			if (_subscribedSettings != null)
			{
				_subscribedSettings.PropertyChanged -= OnSettingsPropertyChanged;
				_subscribedSettings = null;
			}
		}

		private void OnSettingsPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e == null ||
				e.PropertyName == nameof(DiffAllFilesSettings.IsAiReviewReady) ||
				e.PropertyName == nameof(DiffAllFilesSettings.EnableAiCodeReview) ||
				e.PropertyName == nameof(DiffAllFilesSettings.AiReviewProvider) ||
				e.PropertyName == nameof(DiffAllFilesSettings.AiEndpointUrl) ||
				e.PropertyName == nameof(DiffAllFilesSettings.AiModelName) ||
				e.PropertyName == nameof(DiffAllFilesSettings.AiAzureDeploymentName) ||
				e.PropertyName == nameof(DiffAllFilesSettings.AiApiKeyEnvVar))
			{
				RefreshAiAvailabilityOnUiThreadAsync().FireAndForget();
			}
		}

		private async Task RefreshAiAvailabilityOnUiThreadAsync()
		{
			try
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.RefreshAiAvailability();
			}
			catch
			{
			}
		}

		private void AttachLocalization()
		{
			if (_isLanguageSubscribed)
			{
				return;
			}

			D365Localization.LanguageChanged += OnLanguageChanged;
			_isLanguageSubscribed = true;
		}

		private void DetachLocalization()
		{
			if (!_isLanguageSubscribed)
			{
				return;
			}

			D365Localization.LanguageChanged -= OnLanguageChanged;
			_isLanguageSubscribed = false;
		}

		private void OnLanguageChanged(object sender, EventArgs e)
		{
			RefreshLocalizationOnUiThreadAsync().FireAndForget();
		}

		private async Task RefreshLocalizationOnUiThreadAsync()
		{
			try
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.RefreshLocalizedStrings();
				SyncContextLinesComboSelection(ViewModel.SelectedContextLines);
			}
			catch
			{
			}
		}

		private void AttachScrollViewer()
		{
			if (_cardsScrollViewer != null)
			{
				return;
			}

			_cardsScrollViewer = FindVisualChild<ScrollViewer>(lstFileCards);
			if (_cardsScrollViewer != null)
			{
				_cardsScrollViewer.ScrollChanged += LstFileCardsScrollViewer_ScrollChanged;
			}
		}

		private void DetachScrollViewer()
		{
			if (_cardsScrollViewer != null)
			{
				_cardsScrollViewer.ScrollChanged -= LstFileCardsScrollViewer_ScrollChanged;
				_cardsScrollViewer = null;
			}
		}

		private void SuppressScrollAutoExpandTemporarily()
		{
			Interlocked.Increment(ref _suppressScrollAutoExpandCount);
			ReleaseScrollAutoExpandSuppressionAsync().FireAndForget();
		}

		private async Task ReleaseScrollAutoExpandSuppressionAsync()
		{
			try
			{
				await Task.Delay(120);
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
			}
			catch
			{
			}
			finally
			{
				int remaining = Interlocked.Decrement(ref _suppressScrollAutoExpandCount);
				if (remaining < 0)
				{
					Interlocked.Exchange(ref _suppressScrollAutoExpandCount, 0);
				}
			}
		}

		private void LstFileCardsScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
		{
			if (_isProcessingScrollExpand || Volatile.Read(ref _suppressScrollAutoExpandCount) > 0 || e.VerticalChange <= 0)
			{
				return;
			}

			if (!ViewModel.AutoExpandCardsOnScroll)
			{
				return;
			}

			var scrollViewer = sender as ScrollViewer;
			if (scrollViewer == null || scrollViewer.ViewportHeight <= 0)
			{
				return;
			}

			_isProcessingScrollExpand = true;
			try
			{
				const int maxAutoExpandsPerScrollEvent = 2;
				int expandedThisPass = 0;
				double viewportBottom = scrollViewer.ViewportHeight + 60.0;

				for (int i = 0; i < lstFileCards.Items.Count && expandedThisPass < maxAutoExpandsPerScrollEvent; i++)
				{
					var card = lstFileCards.Items[i] as ReviewFileCardVm;
					if (card == null || !card.IsVisible || !card.CanAutoExpandOnScroll)
					{
						continue;
					}

					var container = lstFileCards.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;
					if (container == null || !container.IsVisible || container.ActualHeight <= 0)
					{
						continue;
					}

					Point topLeft;
					try
					{
						topLeft = container.TranslatePoint(new Point(0, 0), scrollViewer);
					}
					catch
					{
						continue;
					}

					// Expand auto-collapsed cards as they enter the visible reading zone while scrolling down.
					if (topLeft.Y >= -40.0 && topLeft.Y <= viewportBottom)
					{
						if (card.AutoExpandOnScroll())
						{
							expandedThisPass++;
						}
					}
				}
			}
			finally
			{
				_isProcessingScrollExpand = false;
			}
		}

		private void ApplySidebarGrouping()
		{
			if (_sidebarViewSource == null)
			{
				return;
			}

			_sidebarViewSource.GroupDescriptions.Clear();
			if (ViewModel.IsSidebarGrouped)
			{
				_sidebarViewSource.GroupDescriptions.Add(new PropertyGroupDescription("SidebarGroupKey"));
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

		private void CancelRunningAiReviews()
		{
			try
			{
				_aiPrCts?.Cancel();
				_aiPrCts?.Dispose();
			}
			catch
			{
			}
			_aiPrCts = null;
			ViewModel.IsRunningAiReview = false;

			try
			{
				_aiFileCts?.Cancel();
				_aiFileCts?.Dispose();
			}
			catch
			{
			}
			_aiFileCts = null;
			foreach (var f in ViewModel.Files)
			{
				f.IsRunningAiReview = false;
			}
		}

		private void CancelCopyFeedback()
		{
			try
			{
				_copyFeedbackCts?.Cancel();
				_copyFeedbackCts?.Dispose();
			}
			catch
			{
			}
			_copyFeedbackCts = null;
		}

		private void CancelAiCopyFeedback()
		{
			try
			{
				_aiCopyFeedbackCts?.Cancel();
				_aiCopyFeedbackCts?.Dispose();
			}
			catch
			{
			}
			_aiCopyFeedbackCts = null;
		}

		private void D365ReviewDiffControl_PreviewKeyDown(object sender, KeyEventArgs e)
		{
			var settings = DiffAllFilesSettings.CurrentSettings;
			if (settings != null && !settings.EnablePrKeyboardShortcuts)
			{
				return;
			}

			if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
			{
				if (txtFilter != null)
				{
					txtFilter.Focus();
					txtFilter.SelectAll();
					e.Handled = true;
				}
				return;
			}

			if (Keyboard.Modifiers != ModifierKeys.None)
			{
				return;
			}

			// Do not hijack typing inside the filter box or dropdowns.
			if (e.OriginalSource is TextBox || e.OriginalSource is PasswordBox || e.OriginalSource is ComboBox || e.OriginalSource is ComboBoxItem)
			{
				return;
			}

			ReviewFileCardVm activeCard = GetActiveCard();
			switch (e.Key)
			{
				case Key.J:
					NavigateToCard(ViewModel.FindAdjacentVisibleFile(activeCard, +1));
					e.Handled = true;
					break;
				case Key.K:
					NavigateToCard(ViewModel.FindAdjacentVisibleFile(activeCard, -1));
					e.Handled = true;
					break;
				case Key.N:
					NavigateToCard(ViewModel.FindAdjacentUnviewedFile(activeCard, +1));
					e.Handled = true;
					break;
				case Key.P:
					NavigateToCard(ViewModel.FindAdjacentUnviewedFile(activeCard, -1));
					e.Handled = true;
					break;
				case Key.V:
					if (activeCard != null)
					{
						activeCard.IsViewed = !activeCard.IsViewed;
						e.Handled = true;
					}
					break;
			}
		}

		private ReviewFileCardVm GetActiveCard()
		{
			var selected = lstFileNav.SelectedItem as ReviewFileCardVm;
			if (selected != null && selected.IsVisible)
			{
				return selected;
			}

			return ViewModel.Files.FirstOrDefault(f => f.IsVisible);
		}

		private void NavigateToCard(ReviewFileCardVm targetCard)
		{
			if (targetCard == null)
			{
				return;
			}

			SuppressScrollAutoExpandTemporarily();
			targetCard.SetExpandedByUser(true);
			lstFileNav.SelectedItem = targetCard;
			lstFileNav.ScrollIntoView(targetCard);
			lstFileCards.ScrollIntoView(targetCard);
		}

		private void btnClearFilter_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.FilterText = string.Empty;
			if (txtFilter != null)
			{
				txtFilter.Focus();
			}
		}

		private void btnExpandAll_Click(object sender, RoutedEventArgs e)
		{
			SuppressScrollAutoExpandTemporarily();
			ViewModel.SetAllExpanded(true);
		}

		private void btnCollapseAll_Click(object sender, RoutedEventArgs e)
		{
			SuppressScrollAutoExpandTemporarily();
			ViewModel.SetAllExpanded(false);
		}

		private void btnToggleCard_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card != null)
			{
				card.SetExpandedByUser(!card.IsExpanded);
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
				// Pass card.IsRawXmlMode so clicking "Open Diff" respects the user's per-file Smart vs Native XML/Text choice.
				ViewModel.OpenSingleFileDiffAction(card.Model, card.IsRawXmlMode);
			}
		}

		private void btnOpenLocalFile_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card != null && ViewModel.OpenLocalFileAction != null)
			{
				ViewModel.OpenLocalFileAction(card.Model);
			}
		}

		private void btnRunAiReview_Click(object sender, RoutedEventArgs e)
		{
			if (ViewModel.IsRunningAiReview)
			{
				try { _aiPrCts?.Cancel(); } catch { }
				return;
			}

			RunPrAiReviewAsync().FireAndForget();
		}

		private async Task RunPrAiReviewAsync()
		{
			var settings = DiffAllFilesSettings.CurrentSettings;
			var config = settings != null ? settings.CreateAiReviewConfiguration() : new AiReviewConfiguration();
			if (!config.IsConfigured())
			{
				ViewModel.ApplyAiReviewResult(new AiReviewResult
				{
					Success = false,
					ErrorMessage = D365Localization.Get("AiReviewNotConfigured")
				});
				return;
			}

			try { _aiPrCts?.Cancel(); _aiPrCts?.Dispose(); } catch { }
			var cts = new CancellationTokenSource();
			_aiPrCts = cts;
			var token = cts.Token;

			ViewModel.IsRunningAiReview = true;
			try
			{
				var request = new AiReviewRequest
				{
					SessionTitle = ViewModel.SessionTitle,
					Files = ViewModel.Files.Where(f => f.IsVisible).Select(f => f.Model).ToList(),
					ResponseLanguage = D365Localization.CurrentLanguage,
					IsSingleFileReview = false
				};

				if (request.Files.Count == 0)
				{
					request.Files = ViewModel.Files.Select(f => f.Model).ToList();
				}

				AiReviewResult result = await AiCodeReviewService.Default.ReviewAsync(request, config, token);
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				if (!token.IsCancellationRequested)
				{
					ViewModel.ApplyAiReviewResult(result);
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.ApplyAiReviewResult(new AiReviewResult
				{
					Success = false,
					ErrorMessage = ex.Message
				});
			}
			finally
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.IsRunningAiReview = false;
				if (_aiPrCts == cts)
				{
					_aiPrCts = null;
				}
				cts.Dispose();
			}
		}

		private void btnRunFileAiReview_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card == null || !card.CanRunFileAiReview)
			{
				return;
			}

			RunFileAiReviewAsync(card).FireAndForget();
		}

		private async Task RunFileAiReviewAsync(ReviewFileCardVm card)
		{
			var settings = DiffAllFilesSettings.CurrentSettings;
			var config = settings != null ? settings.CreateAiReviewConfiguration() : new AiReviewConfiguration();
			if (!config.IsConfigured())
			{
				card.ApplyAiReviewResult(new AiReviewResult
				{
					Success = false,
					ErrorMessage = D365Localization.Get("AiReviewNotConfigured")
				});
				return;
			}

			if (_aiFileCts == null || _aiFileCts.IsCancellationRequested)
			{
				_aiFileCts = new CancellationTokenSource();
			}
			var token = _aiFileCts.Token;

			card.IsRunningAiReview = true;
			try
			{
				var request = new AiReviewRequest
				{
					SessionTitle = card.DisplayFileName,
					Files = new List<D365ReviewFileModel> { card.Model },
					ResponseLanguage = D365Localization.CurrentLanguage,
					IsSingleFileReview = true
				};

				AiReviewResult result = await AiCodeReviewService.Default.ReviewAsync(request, config, token);
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				if (!token.IsCancellationRequested)
				{
					card.ApplyAiReviewResult(result);
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				card.ApplyAiReviewResult(new AiReviewResult
				{
					Success = false,
					ErrorMessage = ex.Message
				});
			}
			finally
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				card.IsRunningAiReview = false;
			}
		}

		private void btnCopyAiReview_Click(object sender, RoutedEventArgs e)
		{
			string md = !string.IsNullOrWhiteSpace(ViewModel.AiReviewRawMarkdown)
				? ViewModel.AiReviewRawMarkdown
				: ViewModel.AiReviewSummary;
			SafeSetClipboard(md);
			ShowCopiedAiFeedbackAsync().FireAndForget();
		}

		private async Task ShowCopiedAiFeedbackAsync()
		{
			CancelAiCopyFeedback();
			var cts = new CancellationTokenSource();
			_aiCopyFeedbackCts = cts;
			var token = cts.Token;

			ViewModel.AiReviewCopyButtonText = D365Localization.Get("AiReviewCopiedBtn");
			try
			{
				await Task.Delay(2000, token);
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
				if (!token.IsCancellationRequested)
				{
					ViewModel.AiReviewCopyButtonText = D365Localization.Get("AiReviewCopyBtn");
				}
			}
			catch (OperationCanceledException)
			{
			}
		}

		private void btnDismissAiReview_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.ClearAiReviewResult();
		}

		private void btnDismissFileAiReview_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			var card = btn != null ? btn.Tag as ReviewFileCardVm : null;
			if (card != null)
			{
				card.ClearAiReviewResult();
			}
		}

		private void btnJumpToAiFindingFile_Click(object sender, RoutedEventArgs e)
		{
			var btn = sender as Button;
			string fileName = btn != null ? btn.Tag as string : null;
			var target = ViewModel.FindCardByFileName(fileName);
			if (target != null)
			{
				NavigateToCard(target);
			}
		}

		private void btnRefreshSession_Click(object sender, RoutedEventArgs e)
		{
			if (!ViewModel.CanRefreshSession)
			{
				return;
			}

			RunRefreshSessionAsync().FireAndForget();
		}

		private async Task RunRefreshSessionAsync()
		{
			var refreshFunc = ViewModel.RefreshSessionFunc;
			if (refreshFunc == null || ViewModel.IsRefreshing)
			{
				return;
			}

			ViewModel.IsRefreshing = true;
			try
			{
				await refreshFunc();
			}
			catch
			{
			}
			finally
			{
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
				ViewModel.IsRefreshing = false;
			}
		}

		private void btnCopyMarkdown_Click(object sender, RoutedEventArgs e)
		{
			string md = ViewModel.BuildMarkdownSummary();
			SafeSetClipboard(md);
			ShowCopiedMarkdownFeedbackAsync().FireAndForget();
		}

		private async Task ShowCopiedMarkdownFeedbackAsync()
		{
			CancelCopyFeedback();
			var cts = new CancellationTokenSource();
			_copyFeedbackCts = cts;
			var token = cts.Token;

			ViewModel.CopyMarkdownButtonText = D365Localization.Get("BtnCopiedMarkdown");
			try
			{
				await Task.Delay(2000, token);
				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
				if (!token.IsCancellationRequested)
				{
					ViewModel.CopyMarkdownButtonText = D365Localization.Get("BtnCopyMarkdown");
				}
			}
			catch (OperationCanceledException)
			{
			}
		}

		private void btnPrevUnviewed_Click(object sender, RoutedEventArgs e)
		{
			NavigateToCard(ViewModel.FindAdjacentUnviewedFile(GetActiveCard(), -1));
		}

		private void btnNextUnviewed_Click(object sender, RoutedEventArgs e)
		{
			NavigateToCard(ViewModel.FindAdjacentUnviewedFile(GetActiveCard(), +1));
		}

		private void btnSetSidebarFlat_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.IsSidebarGrouped = false;
			ApplySidebarGrouping();
			RefreshToggleBinding(sender as ToggleButton);
		}

		private void btnSetSidebarGrouped_Click(object sender, RoutedEventArgs e)
		{
			ViewModel.IsSidebarGrouped = true;
			ApplySidebarGrouping();
			RefreshToggleBinding(sender as ToggleButton);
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
				using (var throttler = ReentrantSemaphore.Create(
					initialCount: bpConcurrency,
					joinableTaskContext: ThreadHelper.JoinableTaskContext,
					mode: ReentrantSemaphore.ReentrancyMode.NotRecognized))
				{
					var tasks = d365Cards.Select(card => throttler.ExecuteAsync(async () =>
					{
						token.ThrowIfCancellationRequested();
						await _preprocessor.RunOnDemandBpCheckAsync(card.Model, options, token);
						int done = Interlocked.Increment(ref completed);

						await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
						card.RefreshBpFromModel();
						ViewModel.BpRunButtonText = D365Localization.Format("BtnCancelBpProgressFormat", done, d365Cards.Count);
					}, token)).ToList();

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

			SuppressScrollAutoExpandTemporarily();
			selectedCard.SetExpandedByUser(true);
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

		private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
		{
			if (parent == null)
			{
				return null;
			}

			int count = VisualTreeHelper.GetChildrenCount(parent);
			for (int i = 0; i < count; i++)
			{
				DependencyObject child = VisualTreeHelper.GetChild(parent, i);
				if (child is T typed)
				{
					return typed;
				}

				T nested = FindVisualChild<T>(child);
				if (nested != null)
				{
					return nested;
				}
			}

			return null;
		}
	}
}
