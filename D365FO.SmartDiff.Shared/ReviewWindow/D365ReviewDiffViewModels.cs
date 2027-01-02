using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Core.AiReview;
using D365FO.SmartDiff.Settings;
using D365FO.SmartDiff.StructuresAndEnums;
using Microsoft.VisualStudio.Shell;

namespace D365FO.SmartDiff.ReviewWindow
{
	public sealed class ReviewDiffLineVm
	{
		public DiffLineKind Kind { get; set; }
		public string OldLineNumberText { get; set; }
		public string NewLineNumberText { get; set; }
		public string PrefixChar { get; set; }
		public string Text { get; set; }
		public List<DiffInlineSegment> InlineSegments { get; set; }
		public string LabelHint { get; set; }
		public bool IsRawXml { get; set; }
		public bool IsEmptyPadding { get; set; }
		public bool IsAdded { get { return !IsEmptyPadding && Kind == DiffLineKind.Added; } }
		public bool IsRemoved { get { return !IsEmptyPadding && Kind == DiffLineKind.Removed; } }
		public bool IsContext { get { return !IsEmptyPadding && Kind == DiffLineKind.Context; } }

		public static ReviewDiffLineVm FromModel(DiffLine line, bool isRawXml)
		{
			if (line == null)
			{
				return new ReviewDiffLineVm
				{
					IsEmptyPadding = true,
					OldLineNumberText = string.Empty,
					NewLineNumberText = string.Empty,
					PrefixChar = string.Empty,
					Text = string.Empty,
					IsRawXml = isRawXml
				};
			}

			return new ReviewDiffLineVm
			{
				Kind = line.Kind,
				OldLineNumberText = line.OldLineNumber.HasValue ? line.OldLineNumber.Value.ToString() : string.Empty,
				NewLineNumberText = line.NewLineNumber.HasValue ? line.NewLineNumber.Value.ToString() : string.Empty,
				PrefixChar = line.Kind == DiffLineKind.Added ? "+" : (line.Kind == DiffLineKind.Removed ? "-" : " "),
				Text = line.Text ?? string.Empty,
				InlineSegments = line.InlineSegments,
				LabelHint = line.LabelHint,
				IsRawXml = isRawXml,
				IsEmptyPadding = false
			};
		}
	}

	public sealed class ReviewSplitRowVm
	{
		public ReviewDiffLineVm Left { get; set; }
		public ReviewDiffLineVm Right { get; set; }
	}

	public sealed class ReviewDiffHunkVm : INotifyPropertyChanged
	{
		private bool _isCollapsedGap;
		private bool _isExpanded;
		private bool _isSplitView;
		private string _headerText;
		private int _collapsedCount;
		private int _collapsedStartLine;
		private int _collapsedEndLine;

		public event PropertyChangedEventHandler PropertyChanged;

		public bool IsCollapsedGap
		{
			get { return _isCollapsedGap; }
			set
			{
				_isCollapsedGap = value;
				OnPropertyChanged(nameof(IsCollapsedGap));
				NotifyDisplayFlags();
			}
		}

		public bool IsExpanded
		{
			get { return _isExpanded; }
			set
			{
				_isExpanded = value;
				OnPropertyChanged(nameof(IsExpanded));
				NotifyDisplayFlags();
			}
		}

		public bool IsSplitView
		{
			get { return _isSplitView; }
			set
			{
				if (_isSplitView == value) return;
				_isSplitView = value;
				OnPropertyChanged(nameof(IsSplitView));
				NotifyDisplayFlags();
			}
		}

		public bool ShowExpandBar { get { return IsCollapsedGap && !IsExpanded; } }
		public bool ShowLines { get { return !IsCollapsedGap || IsExpanded; } }
		public bool ShowHunkHeader { get { return !IsCollapsedGap; } }
		public bool ShowUnifiedLines { get { return ShowLines && !IsSplitView; } }
		public bool ShowSplitLines { get { return ShowLines && IsSplitView; } }

		public string HeaderText
		{
			get { return _headerText; }
			set { _headerText = value; OnPropertyChanged(nameof(HeaderText)); }
		}

		public ObservableCollection<ReviewDiffLineVm> Lines { get; set; } = new ObservableCollection<ReviewDiffLineVm>();
		public ObservableCollection<ReviewSplitRowVm> SplitRows { get; set; } = new ObservableCollection<ReviewSplitRowVm>();

		public void RefreshLocalizedStrings()
		{
			if (_isCollapsedGap && _collapsedCount > 0)
			{
				HeaderText = D365Localization.Format("CollapsedGapFormat", _collapsedCount, _collapsedStartLine, _collapsedEndLine);
			}
		}

		public string GetNewSideCodeText()
		{
			var sb = new StringBuilder();
			foreach (var line in Lines)
			{
				if (!line.IsRemoved)
				{
					sb.AppendLine(line.Text ?? string.Empty);
				}
			}
			return sb.ToString().TrimEnd('\r', '\n');
		}

		public string GetUnifiedPatchText()
		{
			var sb = new StringBuilder();
			if (!string.IsNullOrWhiteSpace(HeaderText) && !IsCollapsedGap)
			{
				sb.AppendLine(HeaderText);
			}
			foreach (var line in Lines)
			{
				sb.Append(line.PrefixChar).AppendLine(line.Text ?? string.Empty);
			}
			return sb.ToString().TrimEnd('\r', '\n');
		}

		public static ReviewDiffHunkVm FromModel(DiffHunk hunk, bool isRawXml, bool isSplitView)
		{
			var vm = new ReviewDiffHunkVm
			{
				IsCollapsedGap = hunk.IsCollapsedGap,
				IsExpanded = !hunk.IsCollapsedGap,
				IsSplitView = isSplitView,
				HeaderText = hunk.HunkHeaderText
			};

			if (hunk.IsCollapsedGap && hunk.Lines != null && hunk.Lines.Count > 0)
			{
				var first = hunk.Lines[0];
				var last = hunk.Lines[hunk.Lines.Count - 1];
				vm._collapsedCount = hunk.Lines.Count;
				vm._collapsedStartLine = first.NewLineNumber ?? first.OldLineNumber ?? 1;
				vm._collapsedEndLine = last.NewLineNumber ?? last.OldLineNumber ?? vm._collapsedStartLine;
				vm.HeaderText = D365Localization.Format("CollapsedGapFormat", vm._collapsedCount, vm._collapsedStartLine, vm._collapsedEndLine);
			}

			foreach (var line in hunk.Lines)
			{
				vm.Lines.Add(ReviewDiffLineVm.FromModel(line, isRawXml));
			}

			if (hunk.SplitRows != null && hunk.SplitRows.Count > 0)
			{
				foreach (var row in hunk.SplitRows)
				{
					vm.SplitRows.Add(new ReviewSplitRowVm
					{
						Left = ReviewDiffLineVm.FromModel(row.LeftLine, isRawXml),
						Right = ReviewDiffLineVm.FromModel(row.RightLine, isRawXml)
					});
				}
			}
			else
			{
				foreach (var line in hunk.Lines)
				{
					var lvm = ReviewDiffLineVm.FromModel(line, isRawXml);
					vm.SplitRows.Add(new ReviewSplitRowVm { Left = lvm, Right = lvm });
				}
			}

			return vm;
		}

		private void NotifyDisplayFlags()
		{
			OnPropertyChanged(nameof(ShowExpandBar));
			OnPropertyChanged(nameof(ShowLines));
			OnPropertyChanged(nameof(ShowHunkHeader));
			OnPropertyChanged(nameof(ShowUnifiedLines));
			OnPropertyChanged(nameof(ShowSplitLines));
		}

		private void OnPropertyChanged(string name)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}

	public sealed class ReviewMetadataChangeVm : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;

		public string ElementPath { get; set; }
		public string XPath { get; set; }
		public string PropertyDisplayName { get; set; }
		public string XmlPropertyName { get; set; }
		public string Category { get; set; }
		public string OldValue { get; set; }
		public string NewValue { get; set; }
		public string OldLabelHint { get; set; }
		public string NewLabelHint { get; set; }
		public string SemanticHint { get; set; }
		public MetadataChangeKind ChangeKind { get; set; }

		public bool HasXPath { get { return !string.IsNullOrWhiteSpace(XPath); } }
		public bool HasOldLabelHint { get { return !string.IsNullOrWhiteSpace(OldLabelHint); } }
		public bool HasNewLabelHint { get { return !string.IsNullOrWhiteSpace(NewLabelHint); } }
		public bool HasSemanticHint { get { return !string.IsNullOrWhiteSpace(SemanticHint); } }

		public string ChangeKindLabel
		{
			get
			{
				if (ChangeKind == MetadataChangeKind.Added) return D365Localization.Get("ChangeKindAdded");
				if (ChangeKind == MetadataChangeKind.Removed) return D365Localization.Get("ChangeKindRemoved");
				return D365Localization.Get("ChangeKindModified");
			}
		}

		public string PropertyToolTip
		{
			get
			{
				string baseInfo = HasXPath
					? string.Format("XPath: {0}\nXML Tag: {1} | Category: {2}", XPath, XmlPropertyName, Category)
					: string.Format("XML Tag: {0} | Category: {1}", XmlPropertyName, Category);

				if (HasSemanticHint)
				{
					return baseInfo + "\n" + SemanticHint;
				}
				return baseInfo;
			}
		}

		public bool IsAdded { get { return ChangeKind == MetadataChangeKind.Added; } }
		public bool IsRemoved { get { return ChangeKind == MetadataChangeKind.Removed; } }
		public bool IsModified { get { return ChangeKind == MetadataChangeKind.Modified; } }

		public void RefreshLocalizedStrings()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChangeKindLabel)));
		}
	}

	/// <summary>
	/// Groups metadata property changes belonging to the same D365 AOT element path (e.g., Fields › DeliveryRefRecId)
	/// so newly added fields/controls display cleanly under one collapsible/summarized node header.
	/// </summary>
	public sealed class ReviewMetadataGroupVm : INotifyPropertyChanged
	{
		private string _summaryBadge;

		public event PropertyChangedEventHandler PropertyChanged;

		public string ElementPath { get; set; }
		public string ElementXPath { get; set; }
		public bool HasElementXPath { get { return !string.IsNullOrWhiteSpace(ElementXPath); } }
		public string Category { get; set; }
		public string SummaryBadge
		{
			get { return _summaryBadge; }
			set { _summaryBadge = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SummaryBadge))); }
		}
		public bool IsAllAdded { get; set; }
		public bool IsAllRemoved { get; set; }
		public ObservableCollection<ReviewMetadataChangeVm> Items { get; private set; } = new ObservableCollection<ReviewMetadataChangeVm>();

		public void RefreshLocalizedStrings()
		{
			foreach (var item in Items)
			{
				item.RefreshLocalizedStrings();
			}

			if (IsAllAdded && Items.Count > 1)
			{
				SummaryBadge = D365Localization.Format("GroupAddedNodeFormat", Items.Count);
			}
			else if (IsAllRemoved && Items.Count > 1)
			{
				SummaryBadge = D365Localization.Format("GroupRemovedNodeFormat", Items.Count);
			}
		}
	}

	public enum ReviewBpIssueKind
	{
		Added = 0,
		Removed = 1,
		WorkspaceCurrent = 2
	}

	public sealed class ReviewBpIssueVm : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;

		public ReviewBpIssueKind Kind { get; set; }
		public bool IsNewIssue { get { return Kind == ReviewBpIssueKind.Added; } }
		public bool IsFixedIssue { get { return Kind == ReviewBpIssueKind.Removed; } }
		public bool IsWorkspaceIssue { get { return Kind == ReviewBpIssueKind.WorkspaceCurrent; } }
		public string Badge
		{
			get
			{
				if (Kind == ReviewBpIssueKind.Added) return D365Localization.Get("BpBadgeAdded");
				if (Kind == ReviewBpIssueKind.Removed) return D365Localization.Get("BpBadgeRemoved");
				return D365Localization.Get("BpBadgeWorkspace");
			}
		}
		public string FormattedText { get; set; }

		public void RefreshLocalizedStrings()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Badge)));
		}
	}

	public sealed class ReviewLabelChangeVm : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;

		public string LabelId { get; set; }
		public string OldText { get; set; }
		public string NewText { get; set; }
		public string OldComment { get; set; }
		public string NewComment { get; set; }
		public MetadataChangeKind ChangeKind { get; set; }

		public bool HasOldComment { get { return !string.IsNullOrWhiteSpace(OldComment); } }
		public bool HasNewComment { get { return !string.IsNullOrWhiteSpace(NewComment); } }
		public bool IsAdded { get { return ChangeKind == MetadataChangeKind.Added; } }
		public bool IsRemoved { get { return ChangeKind == MetadataChangeKind.Removed; } }
		public bool IsModified { get { return ChangeKind == MetadataChangeKind.Modified; } }

		public string ChangeKindLabel
		{
			get
			{
				if (ChangeKind == MetadataChangeKind.Added) return D365Localization.Get("ChangeKindAdded");
				if (ChangeKind == MetadataChangeKind.Removed) return D365Localization.Get("ChangeKindRemoved");
				return D365Localization.Get("ChangeKindModified");
			}
		}

		public void RefreshLocalizedStrings()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChangeKindLabel)));
		}
	}

	public sealed class ReviewMissingTranslationVm : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;

		public string LabelId { get; set; }
		public string SourceCulture { get; set; }
		public string MissingCulturesText { get; set; }

		public string SummaryText
		{
			get
			{
				return D365Localization.Format("MissingTranslationItemFormat", LabelId ?? string.Empty, SourceCulture ?? string.Empty, MissingCulturesText ?? string.Empty);
			}
		}

		public void RefreshLocalizedStrings()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SummaryText)));
		}
	}

	public sealed class ReviewAiFindingVm : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler PropertyChanged;

		public AiReviewFindingSeverity Severity { get; set; }
		public string Category { get; set; }
		public string FileName { get; set; }
		public string Location { get; set; }
		public string Title { get; set; }
		public string Detail { get; set; }
		public string Suggestion { get; set; }

		public bool IsCritical { get { return Severity == AiReviewFindingSeverity.Critical; } }
		public bool IsWarning { get { return Severity == AiReviewFindingSeverity.Warning; } }
		public bool IsSuggestion { get { return Severity == AiReviewFindingSeverity.Suggestion; } }
		public bool HasCategory { get { return !string.IsNullOrWhiteSpace(Category); } }
		public bool HasFileName { get { return !string.IsNullOrWhiteSpace(FileName); } }
		public bool HasLocation { get { return !string.IsNullOrWhiteSpace(Location); } }
		public bool HasDetail { get { return !string.IsNullOrWhiteSpace(Detail); } }
		public bool HasSuggestion { get { return !string.IsNullOrWhiteSpace(Suggestion); } }

		public string SeverityLabel
		{
			get
			{
				switch (Severity)
				{
					case AiReviewFindingSeverity.Critical: return D365Localization.Get("AiSeverityCritical");
					case AiReviewFindingSeverity.Warning: return D365Localization.Get("AiSeverityWarning");
					case AiReviewFindingSeverity.Suggestion: return D365Localization.Get("AiSeveritySuggestion");
					default: return D365Localization.Get("AiSeverityInfo");
				}
			}
		}

		public string SuggestionDisplayText
		{
			get { return HasSuggestion ? (D365Localization.Get("AiReviewFindingSuggestionPrefix") + Suggestion) : string.Empty; }
		}

		public static ReviewAiFindingVm FromModel(AiReviewFinding finding)
		{
			return new ReviewAiFindingVm
			{
				Severity = finding.Severity,
				Category = finding.Category ?? string.Empty,
				FileName = finding.FileName ?? string.Empty,
				Location = finding.Location ?? string.Empty,
				Title = finding.Title ?? string.Empty,
				Detail = finding.Detail ?? string.Empty,
				Suggestion = finding.Suggestion ?? string.Empty
			};
		}

		public void RefreshLocalizedStrings()
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SeverityLabel)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SuggestionDisplayText)));
		}
	}

	public sealed class ReviewFileCardVm : INotifyPropertyChanged
	{
		private readonly Action _onCardStateChanged;
		private bool _isExpanded = true;
		private bool _isVisible = true;
		private bool _isViewed = false;
		private bool _isRawXmlMode = false;
		private bool _isAutoCollapsed = false;
		private bool _wasManuallyCollapsed = false;
		private bool _needsDiffRecompute = false;
		private bool _isRunningAiReview = false;
		private bool _hasAiReviewResult = false;
		private bool _hasAiReviewError = false;
		private bool _aiReviewTruncated = false;
		private string _aiReviewErrorText = string.Empty;
		private string _aiReviewSummary = string.Empty;
		private string _aiReviewMetaText = string.Empty;
		private string _aiReviewRawMarkdown = string.Empty;
		private int _currentContextLines = 3;
		private bool _currentIgnoreWhitespace = false;
		private bool _currentIsSplitView = false;
		private UnifiedDiffResult _activeDiff;

		public event PropertyChangedEventHandler PropertyChanged;

		public D365ReviewFileModel Model { get; private set; }

		public string DisplayFileName { get { return Model.DisplayFileName; } }
		public string LogicalPath { get { return Model.LogicalPath; } }
		public string ObjectType { get { return Model.ObjectType; } }
		public string ObjectName { get { return Model.ObjectName; } }
		public string ChangeStatusLabel { get { return Model.ChangeStatusLabel; } }
		public bool IsLabelFile { get { return Model.IsLabelFile; } }
		public bool CanToggleRawXml { get { return Model.IsD365Object || Model.IsLabelFile; } }
		public string SidebarGroupKey { get { return string.IsNullOrWhiteSpace(ObjectType) ? "Other" : ObjectType; } }

		public bool CanOpenLocalFile
		{
			get
			{
				return !string.IsNullOrWhiteSpace(Model.LocalWorkspaceFilePath) && File.Exists(Model.LocalWorkspaceFilePath);
			}
		}

		public string StatusShortBadge
		{
			get
			{
				if (IsViewed) return "✓";
				if (string.Equals(ChangeStatusLabel, "Added", StringComparison.OrdinalIgnoreCase)) return "A";
				if (string.Equals(ChangeStatusLabel, "Deleted", StringComparison.OrdinalIgnoreCase)) return "D";
				return "M";
			}
		}

		public int AddedLines { get { return _activeDiff != null ? _activeDiff.AddedLines : 0; } }
		public int RemovedLines { get { return _activeDiff != null ? _activeDiff.RemovedLines : 0; } }
		public string AddedLinesText { get { return "+" + AddedLines; } }
		public string RemovedLinesText { get { return "-" + RemovedLines; } }

		public int MetadataChangeCount { get { return MetadataChanges.Count; } }
		public bool HasMetadataChanges { get { return MetadataChanges.Count > 0; } }
		public bool ShowMetadataSection { get { return !IsRawXmlMode && HasMetadataChanges; } }
		public string MetadataBadgeText { get { return D365Localization.Format("MetadataBadgeFormat", MetadataChanges.Count); } }

		public int LabelChangeCount { get { return LabelChanges.Count; } }
		public bool HasLabelChanges { get { return LabelChanges.Count > 0; } }
		public bool ShowStructuredLabelSection { get { return Model.IsLabelFile && !IsRawXmlMode && HasLabelChanges; } }
		public string LabelBadgeText { get { return D365Localization.Format("LabelBadgeFormat", LabelChanges.Count); } }

		public bool HasMissingTranslations { get { return MissingTranslations.Count > 0; } }
		public bool ShowMissingTranslations { get { return Model.IsLabelFile && !IsRawXmlMode && HasMissingTranslations; } }
		public string MissingTranslationBadgeText { get { return "⚠ " + MissingTranslations.Count; } }

		public bool HasBpChanges { get { return BpIssues.Count > 0; } }
		public bool ShowBpSection { get { return !IsRawXmlMode && HasBpChanges; } }
		public string BpBadgeText
		{
			get
			{
				int added = Model.BpAddedIssues != null ? Model.BpAddedIssues.Count : 0;
				int removed = Model.BpRemovedIssues != null ? Model.BpRemovedIssues.Count : 0;
				int workspace = Model.BpWorkspaceIssues != null ? Model.BpWorkspaceIssues.Count : 0;
				if (workspace > 0 && (added > 0 || removed > 0))
				{
					return string.Format("BP +{0}/-{1} · {2}", added, removed, workspace);
				}
				if (workspace > 0)
				{
					return string.Format("BP {0}", workspace);
				}
				return string.Format("BP +{0}/-{1}", added, removed);
			}
		}

		public bool IsBinaryFile { get { return Model.IsBinaryFile; } }
		public bool ShowBinaryNotice { get { return Model.IsBinaryFile; } }
		public string BinaryNoticeText
		{
			get
			{
				return string.IsNullOrWhiteSpace(Model.BinarySizeSummary)
					? D365Localization.Get("BinaryFileNoticeSimple")
					: D365Localization.Format("BinaryFileNoticeFormat", Model.BinarySizeSummary);
			}
		}

		public bool HasCodeChanges { get { return CodeHunks.Count > 0; } }
		public bool ShowCodeSection { get { return HasCodeChanges && (!Model.IsLabelFile || IsRawXmlMode); } }
		public bool ShowNoCodeChangesNotice { get { return !ShowCodeSection && !ShowStructuredLabelSection && !IsBinaryFile; } }

		public bool HasEffectiveChanges
		{
			get
			{
				return IsBinaryFile ||
					   AddedLines > 0 ||
					   RemovedLines > 0 ||
					   HasMetadataChanges ||
					   HasLabelChanges ||
					   HasMissingTranslations ||
					   HasBpChanges;
			}
		}

		public string TogglePrimaryModeText
		{
			get { return Model.IsLabelFile ? D365Localization.Get("ToggleStructuredLabel") : D365Localization.Get("ToggleD365Smart"); }
		}

		public string ToggleSecondaryModeText
		{
			get { return Model.IsLabelFile ? D365Localization.Get("ToggleRawText") : D365Localization.Get("ToggleRawXml"); }
		}

		public string ModeChipText
		{
			get
			{
				if (IsRawXmlMode)
				{
					return Model.IsLabelFile ? D365Localization.Get("ToggleRawText") : D365Localization.Get("RawXmlLabel");
				}
				return ObjectType;
			}
		}

		public string OpenDiffButtonText { get { return IsRawXmlMode ? D365Localization.Get("OpenSingleDiffRawXml") : D365Localization.Get("OpenSingleDiffSmart"); } }

		/// <summary>
		/// True only when this card was collapsed automatically due to large-session thresholds
		/// (never true if the user manually collapsed it or marked it Viewed).
		/// </summary>
		public bool CanAutoExpandOnScroll
		{
			get { return !_isExpanded && _isAutoCollapsed && !_isViewed && !_wasManuallyCollapsed; }
		}

		/// <summary>
		/// Dynamically switches THIS file between D365 Smart/Structured Diff (false) and Native Raw XML/Text Diff (true).
		/// </summary>
		public bool IsRawXmlMode
		{
			get { return _isRawXmlMode; }
			set
			{
				if (!CanToggleRawXml || _isRawXmlMode == value) return;
				_isRawXmlMode = value;
				RecomputeActiveDiff();
				OnPropertyChanged(nameof(IsRawXmlMode));
				OnPropertyChanged(nameof(IsSmartMode));
				OnPropertyChanged(nameof(ShowMetadataSection));
				OnPropertyChanged(nameof(ShowStructuredLabelSection));
				OnPropertyChanged(nameof(ShowMissingTranslations));
				OnPropertyChanged(nameof(ShowBpSection));
				OnPropertyChanged(nameof(ShowCodeSection));
				OnPropertyChanged(nameof(ShowNoCodeChangesNotice));
				OnPropertyChanged(nameof(ModeChipText));
				OnPropertyChanged(nameof(OpenDiffButtonText));
				_onCardStateChanged?.Invoke();
			}
		}

		public bool IsSmartMode
		{
			get { return !_isRawXmlMode; }
			set { IsRawXmlMode = !value; }
		}

		public bool IsViewed
		{
			get { return _isViewed; }
			set
			{
				if (_isViewed == value) return;
				_isViewed = value;
				var settings = DiffAllFilesSettings.CurrentSettings;
				if (_isViewed && (settings == null || settings.CollapseCardWhenMarkedViewed))
				{
					_isAutoCollapsed = false;
					IsExpanded = false;
				}
				OnPropertyChanged(nameof(IsViewed));
				OnPropertyChanged(nameof(StatusShortBadge));
				OnPropertyChanged(nameof(ShowAutoCollapsedBadge));
				_onCardStateChanged?.Invoke();
			}
		}

		public bool IsExpanded
		{
			get { return _isExpanded; }
			set
			{
				if (_isExpanded == value) return;
				_isExpanded = value;
				if (_isExpanded)
				{
					if (_isAutoCollapsed)
					{
						_isAutoCollapsed = false;
						OnPropertyChanged(nameof(ShowAutoCollapsedBadge));
					}
					if (_needsDiffRecompute)
					{
						RecomputeActiveDiff();
					}
				}
				OnPropertyChanged(nameof(IsExpanded));
				OnPropertyChanged(nameof(ExpandChevron));
			}
		}

		public bool ShowAutoCollapsedBadge { get { return !IsExpanded && _isAutoCollapsed; } }
		public string ExpandChevron { get { return IsExpanded ? "▾" : "▸"; } }

		public bool IsVisible
		{
			get { return _isVisible; }
			set { _isVisible = value; OnPropertyChanged(nameof(IsVisible)); }
		}

		public ObservableCollection<ReviewBpIssueVm> BpIssues { get; private set; } = new ObservableCollection<ReviewBpIssueVm>();
		public ObservableCollection<ReviewMetadataChangeVm> MetadataChanges { get; private set; } = new ObservableCollection<ReviewMetadataChangeVm>();
		public ObservableCollection<ReviewMetadataGroupVm> MetadataGroups { get; private set; } = new ObservableCollection<ReviewMetadataGroupVm>();
		public ObservableCollection<ReviewLabelChangeVm> LabelChanges { get; private set; } = new ObservableCollection<ReviewLabelChangeVm>();
		public ObservableCollection<ReviewMissingTranslationVm> MissingTranslations { get; private set; } = new ObservableCollection<ReviewMissingTranslationVm>();
		public ObservableCollection<ReviewDiffHunkVm> CodeHunks { get; private set; } = new ObservableCollection<ReviewDiffHunkVm>();

		public ReviewFileCardVm(
			D365ReviewFileModel model,
			Action onCardStateChanged,
			bool initialExpanded = true,
			bool autoCollapsed = false,
			bool initialViewed = false,
			int initialContextLines = 3,
			bool initialIgnoreWhitespace = false,
			bool initialIsSplitView = false)
		{
			Model = model ?? throw new ArgumentNullException(nameof(model));
			_onCardStateChanged = onCardStateChanged;
			_isViewed = initialViewed;
			_isExpanded = initialExpanded;
			_isAutoCollapsed = !initialExpanded && autoCollapsed && !initialViewed;
			_currentContextLines = initialContextLines;
			_currentIgnoreWhitespace = initialIgnoreWhitespace;
			_currentIsSplitView = initialIsSplitView;
			_activeDiff = model.CodeDiff;

			RefreshBpFromModel();
			PopulateMetadataGroups();
			PopulateLabelsFromModel();
			PopulateHunks(_activeDiff);
		}

		public void SetExpandedByUser(bool expanded)
		{
			if (!expanded)
			{
				_wasManuallyCollapsed = true;
				if (_isAutoCollapsed)
				{
					_isAutoCollapsed = false;
					OnPropertyChanged(nameof(ShowAutoCollapsedBadge));
				}
			}
			else
			{
				_wasManuallyCollapsed = false;
			}

			IsExpanded = expanded;
		}

		public bool AutoExpandOnScroll()
		{
			if (!CanAutoExpandOnScroll)
			{
				return false;
			}

			IsExpanded = true;
			return true;
		}

		public void RefreshBpFromModel()
		{
			BpIssues.Clear();
			if (Model.BpAddedIssues != null)
			{
				foreach (var d in Model.BpAddedIssues)
				{
					BpIssues.Add(new ReviewBpIssueVm { Kind = ReviewBpIssueKind.Added, FormattedText = d.FormatLine().TrimStart('/', ' ') });
				}
			}

			if (Model.BpRemovedIssues != null)
			{
				foreach (var d in Model.BpRemovedIssues)
				{
					BpIssues.Add(new ReviewBpIssueVm { Kind = ReviewBpIssueKind.Removed, FormattedText = d.FormatLine().TrimStart('/', ' ') });
				}
			}

			if (Model.BpWorkspaceIssues != null)
			{
				foreach (var d in Model.BpWorkspaceIssues)
				{
					BpIssues.Add(new ReviewBpIssueVm { Kind = ReviewBpIssueKind.WorkspaceCurrent, FormattedText = d.FormatLine().TrimStart('/', ' ') });
				}
			}

			OnPropertyChanged(nameof(HasBpChanges));
			OnPropertyChanged(nameof(ShowBpSection));
			OnPropertyChanged(nameof(BpBadgeText));
			OnPropertyChanged(nameof(HasEffectiveChanges));
		}

		public void ApplySplitViewOnly(bool isSplitView)
		{
			_currentIsSplitView = isSplitView;
			foreach (var h in CodeHunks)
			{
				h.IsSplitView = isSplitView;
			}
		}

		public void MarkDiffRecomputeDeferred(int contextLines, bool ignoreWhitespace, bool isSplitView)
		{
			bool needRecompute = _currentContextLines != contextLines || _currentIgnoreWhitespace != ignoreWhitespace;
			_currentContextLines = contextLines;
			_currentIgnoreWhitespace = ignoreWhitespace;
			_currentIsSplitView = isSplitView;

			if (needRecompute && !Model.IsBinaryFile)
			{
				_needsDiffRecompute = true;
			}
			else
			{
				ApplySplitViewOnly(isSplitView);
			}
		}

		/// <summary>
		/// Thread-safe background diff computation (does not touch UI collections or fire events).
		/// </summary>
		public UnifiedDiffResult ComputeDiffSnapshot(
			int contextLines,
			bool ignoreWhitespace,
			bool computeInlineDiffs,
			bool enableLabelHints,
			string packagesRootOverride)
		{
			if (Model.IsBinaryFile)
			{
				return _activeDiff;
			}

			string leftText = _isRawXmlMode ? (Model.RawLeftXml ?? string.Empty) : (Model.PureLeftCode ?? string.Empty);
			string rightText = _isRawXmlMode ? (Model.RawRightXml ?? string.Empty) : (Model.PureRightCode ?? string.Empty);

			var diff = UnifiedDiffEngine.ComputeDiff(leftText, rightText, contextLines, ignoreWhitespace, computeInlineDiffs: computeInlineDiffs);
			if (!_isRawXmlMode && enableLabelHints && !Model.IsLabelFile)
			{
				D365LabelResolver.EnrichDiffWithLabelHints(diff, packagesRootOverride);
			}

			return diff;
		}

		public void ApplyPrecomputedDiff(UnifiedDiffResult diff, int contextLines, bool ignoreWhitespace, bool isSplitView)
		{
			_currentContextLines = contextLines;
			_currentIgnoreWhitespace = ignoreWhitespace;
			_currentIsSplitView = isSplitView;
			_needsDiffRecompute = false;

			if (Model.IsBinaryFile)
			{
				return;
			}

			_activeDiff = diff;
			PopulateHunks(diff);

			OnPropertyChanged(nameof(AddedLines));
			OnPropertyChanged(nameof(RemovedLines));
			OnPropertyChanged(nameof(AddedLinesText));
			OnPropertyChanged(nameof(RemovedLinesText));
			OnPropertyChanged(nameof(HasCodeChanges));
			OnPropertyChanged(nameof(ShowCodeSection));
			OnPropertyChanged(nameof(ShowNoCodeChangesNotice));
			OnPropertyChanged(nameof(HasEffectiveChanges));
		}

		public bool MatchesContentQuery(string query)
		{
			if (string.IsNullOrEmpty(query))
			{
				return true;
			}

			foreach (var meta in MetadataChanges)
			{
				if (ContainsIgnoreCase(meta.ElementPath, query) ||
					ContainsIgnoreCase(meta.PropertyDisplayName, query) ||
					ContainsIgnoreCase(meta.XmlPropertyName, query) ||
					ContainsIgnoreCase(meta.XPath, query) ||
					ContainsIgnoreCase(meta.OldValue, query) ||
					ContainsIgnoreCase(meta.NewValue, query) ||
					ContainsIgnoreCase(meta.OldLabelHint, query) ||
					ContainsIgnoreCase(meta.NewLabelHint, query))
				{
					return true;
				}
			}

			foreach (var lbl in LabelChanges)
			{
				if (ContainsIgnoreCase(lbl.LabelId, query) ||
					ContainsIgnoreCase(lbl.OldText, query) ||
					ContainsIgnoreCase(lbl.NewText, query) ||
					ContainsIgnoreCase(lbl.OldComment, query) ||
					ContainsIgnoreCase(lbl.NewComment, query))
				{
					return true;
				}
			}

			foreach (var bp in BpIssues)
			{
				if (ContainsIgnoreCase(bp.FormattedText, query))
				{
					return true;
				}
			}

			if (!Model.IsBinaryFile)
			{
				string leftCode = _isRawXmlMode ? Model.RawLeftXml : Model.PureLeftCode;
				string rightCode = _isRawXmlMode ? Model.RawRightXml : Model.PureRightCode;
				if (ContainsIgnoreCase(leftCode, query) || ContainsIgnoreCase(rightCode, query))
				{
					return true;
				}
			}

			return false;
		}

		public ObservableCollection<ReviewAiFindingVm> AiReviewFindings { get; private set; } = new ObservableCollection<ReviewAiFindingVm>();

		public bool IsRunningAiReview
		{
			get { return _isRunningAiReview; }
			set
			{
				if (_isRunningAiReview == value) return;
				_isRunningAiReview = value;
				OnPropertyChanged(nameof(IsRunningAiReview));
				OnPropertyChanged(nameof(CanRunFileAiReview));
			}
		}

		public bool CanRunFileAiReview { get { return !_isRunningAiReview && !Model.IsBinaryFile; } }
		public bool ShowFileAiReviewSection { get { return _hasAiReviewResult || _hasAiReviewError; } }
		public bool HasAiReviewError { get { return _hasAiReviewError; } }
		public string AiReviewErrorText { get { return _aiReviewErrorText; } }
		public string AiReviewSummary { get { return _aiReviewSummary; } }
		public bool HasAiReviewSummary { get { return !string.IsNullOrWhiteSpace(_aiReviewSummary); } }
		public string AiReviewMetaText { get { return _aiReviewMetaText; } }
		public string AiReviewRawMarkdown { get { return _aiReviewRawMarkdown; } }
		public bool AiReviewTruncated { get { return _aiReviewTruncated; } }
		public bool ShowAiNoFindingsNotice { get { return _hasAiReviewResult && !_hasAiReviewError && AiReviewFindings.Count == 0; } }

		public void ApplyAiReviewResult(AiReviewResult result)
		{
			AiReviewFindings.Clear();
			if (result == null)
			{
				ClearAiReviewResult();
				return;
			}

			_hasAiReviewResult = result.Success;
			_hasAiReviewError = !result.Success;
			_aiReviewErrorText = result.Success ? string.Empty : (result.ErrorMessage ?? string.Empty);
			_aiReviewSummary = result.Success ? (result.Summary ?? string.Empty) : string.Empty;
			_aiReviewRawMarkdown = result.RawMarkdown ?? string.Empty;
			_aiReviewTruncated = result.PromptWasTruncated;
			_aiReviewMetaText = FormatAiMeta(result);

			if (result.Success && result.Findings != null)
			{
				foreach (var finding in result.Findings)
				{
					AiReviewFindings.Add(ReviewAiFindingVm.FromModel(finding));
				}
			}

			NotifyAiReviewChanged();
			if (ShowFileAiReviewSection && !IsExpanded)
			{
				SetExpandedByUser(true);
			}
		}

		public void ClearAiReviewResult()
		{
			AiReviewFindings.Clear();
			_hasAiReviewResult = false;
			_hasAiReviewError = false;
			_aiReviewErrorText = string.Empty;
			_aiReviewSummary = string.Empty;
			_aiReviewMetaText = string.Empty;
			_aiReviewRawMarkdown = string.Empty;
			_aiReviewTruncated = false;
			NotifyAiReviewChanged();
		}

		internal static string FormatAiMeta(AiReviewResult result)
		{
			if (result == null) return string.Empty;
			var parts = new List<string>();
			if (!string.IsNullOrWhiteSpace(result.ProviderDisplayName)) parts.Add(result.ProviderDisplayName);
			if (!string.IsNullOrWhiteSpace(result.ModelName)) parts.Add(result.ModelName);
			if (result.ElapsedMilliseconds > 0) parts.Add(string.Format("{0:0.0}s", result.ElapsedMilliseconds / 1000.0));
			return string.Join(" · ", parts);
		}

		private void NotifyAiReviewChanged()
		{
			OnPropertyChanged(nameof(ShowFileAiReviewSection));
			OnPropertyChanged(nameof(HasAiReviewError));
			OnPropertyChanged(nameof(AiReviewErrorText));
			OnPropertyChanged(nameof(AiReviewSummary));
			OnPropertyChanged(nameof(HasAiReviewSummary));
			OnPropertyChanged(nameof(AiReviewMetaText));
			OnPropertyChanged(nameof(AiReviewRawMarkdown));
			OnPropertyChanged(nameof(AiReviewTruncated));
			OnPropertyChanged(nameof(ShowAiNoFindingsNotice));
		}

		public void RefreshLocalizedStrings()
		{
			foreach (var bp in BpIssues)
			{
				bp.RefreshLocalizedStrings();
			}
			foreach (var g in MetadataGroups)
			{
				g.RefreshLocalizedStrings();
			}
			foreach (var lbl in LabelChanges)
			{
				lbl.RefreshLocalizedStrings();
			}
			foreach (var mt in MissingTranslations)
			{
				mt.RefreshLocalizedStrings();
			}
			foreach (var hunk in CodeHunks)
			{
				hunk.RefreshLocalizedStrings();
			}
			foreach (var finding in AiReviewFindings)
			{
				finding.RefreshLocalizedStrings();
			}

			OnPropertyChanged(nameof(MetadataBadgeText));
			OnPropertyChanged(nameof(LabelBadgeText));
			OnPropertyChanged(nameof(BpBadgeText));
			OnPropertyChanged(nameof(BinaryNoticeText));
			OnPropertyChanged(nameof(TogglePrimaryModeText));
			OnPropertyChanged(nameof(ToggleSecondaryModeText));
			OnPropertyChanged(nameof(ModeChipText));
			OnPropertyChanged(nameof(OpenDiffButtonText));
		}

		private void RecomputeActiveDiff()
		{
			if (Model.IsBinaryFile)
			{
				_needsDiffRecompute = false;
				return;
			}

			var settings = DiffAllFilesSettings.CurrentSettings;
			bool computeInlineDiffs = settings == null || settings.EnableInlineWordDiff;
			bool enableLabelHints = settings == null || settings.EnableLabelHints;
			string packagesRootOverride = settings != null ? settings.PackagesLocalDirectoryOverride : null;

			var diff = ComputeDiffSnapshot(_currentContextLines, _currentIgnoreWhitespace, computeInlineDiffs, enableLabelHints, packagesRootOverride);
			ApplyPrecomputedDiff(diff, _currentContextLines, _currentIgnoreWhitespace, _currentIsSplitView);
		}

		private void PopulateLabelsFromModel()
		{
			LabelChanges.Clear();
			MissingTranslations.Clear();

			if (Model.LabelChanges != null)
			{
				foreach (var change in Model.LabelChanges)
				{
					LabelChanges.Add(new ReviewLabelChangeVm
					{
						LabelId = change.LabelId,
						OldText = change.OldText ?? string.Empty,
						NewText = change.NewText ?? string.Empty,
						OldComment = change.OldComment ?? string.Empty,
						NewComment = change.NewComment ?? string.Empty,
						ChangeKind = change.ChangeKind
					});
				}
			}

			if (Model.MissingLabelTranslations != null)
			{
				foreach (var missing in Model.MissingLabelTranslations)
				{
					MissingTranslations.Add(new ReviewMissingTranslationVm
					{
						LabelId = missing.LabelId,
						SourceCulture = missing.SourceCulture,
						MissingCulturesText = missing.MissingCultures != null ? string.Join(", ", missing.MissingCultures) : string.Empty
					});
				}
			}
		}

		private void PopulateMetadataGroups()
		{
			MetadataChanges.Clear();
			MetadataGroups.Clear();

			if (Model.MetadataChanges == null || Model.MetadataChanges.Count == 0)
			{
				return;
			}

			var groupMap = new Dictionary<string, ReviewMetadataGroupVm>(StringComparer.OrdinalIgnoreCase);

			foreach (var m in Model.MetadataChanges)
			{
				var itemVm = new ReviewMetadataChangeVm
				{
					ElementPath = m.ElementPath,
					XPath = m.XPath,
					PropertyDisplayName = m.PropertyDisplayName,
					XmlPropertyName = m.XmlPropertyName,
					Category = m.Category,
					OldValue = m.OldValue,
					NewValue = m.NewValue,
					OldLabelHint = m.OldLabelHint,
					NewLabelHint = m.NewLabelHint,
					SemanticHint = m.SemanticHint,
					ChangeKind = m.ChangeKind
				};
				MetadataChanges.Add(itemVm);

				string pathKey = string.IsNullOrWhiteSpace(m.ElementPath) ? (Model.ObjectType ?? "Root") : m.ElementPath;
				if (!groupMap.TryGetValue(pathKey, out var groupVm))
				{
					groupVm = new ReviewMetadataGroupVm
					{
						ElementPath = pathKey,
						ElementXPath = ExtractParentXPath(m.XPath, pathKey),
						Category = m.Category
					};
					groupMap[pathKey] = groupVm;
					MetadataGroups.Add(groupVm);
				}

				groupVm.Items.Add(itemVm);
			}

			foreach (var g in MetadataGroups)
			{
				int addedCount = g.Items.Count(x => x.IsAdded);
				int removedCount = g.Items.Count(x => x.IsRemoved);
				int modCount = g.Items.Count(x => x.IsModified);

				if (addedCount == g.Items.Count && g.Items.Count > 1)
				{
					g.IsAllAdded = true;
					g.SummaryBadge = D365Localization.Format("GroupAddedNodeFormat", g.Items.Count);
				}
				else if (removedCount == g.Items.Count && g.Items.Count > 1)
				{
					g.IsAllRemoved = true;
					g.SummaryBadge = D365Localization.Format("GroupRemovedNodeFormat", g.Items.Count);
				}
				else
				{
					var parts = new List<string>();
					if (modCount > 0) parts.Add("~" + modCount);
					if (addedCount > 0) parts.Add("+" + addedCount);
					if (removedCount > 0) parts.Add("-" + removedCount);
					g.SummaryBadge = string.Join(" ", parts);
				}
			}
		}

		private static string ExtractParentXPath(string xpath, string elementPath)
		{
			if (string.IsNullOrWhiteSpace(xpath))
			{
				return string.Empty;
			}

			string parent = StripLastXPathSegment(xpath);
			if (!string.IsNullOrEmpty(elementPath) &&
				elementPath.EndsWith("PropertyModifications", StringComparison.OrdinalIgnoreCase) &&
				parent.IndexOf("/AxPropertyModification[", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				parent = StripLastXPathSegment(parent);
			}

			return parent;
		}

		private static string StripLastXPathSegment(string xpath)
		{
			if (string.IsNullOrWhiteSpace(xpath))
			{
				return string.Empty;
			}

			int bracketDepth = 0;
			bool inSingleQuote = false;
			bool inDoubleQuote = false;
			int lastSlash = -1;

			for (int i = 0; i < xpath.Length; i++)
			{
				char c = xpath[i];
				if (c == '\'' && !inDoubleQuote) inSingleQuote = !inSingleQuote;
				else if (c == '"' && !inSingleQuote) inDoubleQuote = !inDoubleQuote;
				else if (!inSingleQuote && !inDoubleQuote)
				{
					if (c == '[') bracketDepth++;
					else if (c == ']' && bracketDepth > 0) bracketDepth--;
					else if (c == '/' && bracketDepth == 0) lastSlash = i;
				}
			}

			if (lastSlash <= 0)
			{
				return xpath;
			}

			return xpath.Substring(0, lastSlash);
		}

		private void PopulateHunks(UnifiedDiffResult diff)
		{
			CodeHunks.Clear();
			if (diff == null || diff.Hunks == null)
			{
				return;
			}

			bool rawXmlHighlight = (IsRawXmlMode && !Model.IsLabelFile) ||
				(!Model.IsD365Object && !Model.IsLabelFile &&
				 Model.DisplayFileName != null &&
				 (Model.DisplayFileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
				  Model.DisplayFileName.EndsWith(".config", StringComparison.OrdinalIgnoreCase) ||
				  Model.DisplayFileName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
				  Model.DisplayFileName.EndsWith(".rnrproj", StringComparison.OrdinalIgnoreCase) ||
				  Model.DisplayFileName.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)));

			foreach (var hunk in diff.Hunks)
			{
				CodeHunks.Add(ReviewDiffHunkVm.FromModel(hunk, rawXmlHighlight, _currentIsSplitView));
			}
		}

		private static bool ContainsIgnoreCase(string source, string query)
		{
			return !string.IsNullOrEmpty(source) && source.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private void OnPropertyChanged(string name)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}

	public sealed class D365ReviewSessionVm : INotifyPropertyChanged
	{
		private string _sessionTitle = D365Localization.Get("ReviewDefaultTitle");
		private string _filterText = string.Empty;
		private string _quickFilterMode = "All";
		private int _selectedContextLines = 3;
		private bool _ignoreWhitespace = false;
		private bool _isSplitView = false;
		private bool _isSidebarGrouped = false;
		private bool _hideUnchangedFiles = false;
		private bool _searchInContent = true;
		private bool _autoExpandCardsOnScroll = true;
		private bool _isRunningBpCheck = false;
		private bool _isRefreshing = false;
		private bool _isRunningAiReview = false;
		private bool _hasAiReviewResult = false;
		private bool _hasAiReviewError = false;
		private bool _aiReviewTruncated = false;
		private string _aiReviewErrorText = string.Empty;
		private string _aiReviewSummary = string.Empty;
		private string _aiReviewMetaText = string.Empty;
		private string _aiReviewRawMarkdown = string.Empty;
		private string _bpRunButtonText = D365Localization.Get("BtnRunBpCheck");
		private string _copyMarkdownButtonText = D365Localization.Get("BtnCopyMarkdown");
		private string _aiReviewButtonText = D365Localization.Get("BtnAiReview");
		private string _aiReviewCopyButtonText = D365Localization.Get("AiReviewCopyBtn");
		private CancellationTokenSource _recomputeCts;

		public event PropertyChangedEventHandler PropertyChanged;

		public ObservableCollection<ReviewFileCardVm> Files { get; private set; } = new ObservableCollection<ReviewFileCardVm>();
		public ObservableCollection<ReviewAiFindingVm> AiReviewFindings { get; private set; } = new ObservableCollection<ReviewAiFindingVm>();

		/// <summary>
		/// Callback invoked when user clicks "Open Diff" on a file card.
		/// Parameters: (model, openRawXml).
		/// </summary>
		public Action<D365ReviewFileModel, bool> OpenSingleFileDiffAction { get; set; }

		/// <summary>
		/// Callback invoked when user clicks "Edit" on a file card to open the local workspace file directly in VS.
		/// </summary>
		public Action<D365ReviewFileModel> OpenLocalFileAction { get; set; }

		/// <summary>
		/// Callback invoked when user clicks "Refresh" to re-fetch and re-parse the current review session in place.
		/// </summary>
		public Func<Task> RefreshSessionFunc { get; set; }

		public bool CanRefreshSession
		{
			get { return RefreshSessionFunc != null && !_isRefreshing; }
		}

		public bool IsRefreshing
		{
			get { return _isRefreshing; }
			set
			{
				if (_isRefreshing == value) return;
				_isRefreshing = value;
				OnPropertyChanged(nameof(IsRefreshing));
				OnPropertyChanged(nameof(CanRefreshSession));
			}
		}

		public string SessionTitle
		{
			get { return _sessionTitle; }
			set { _sessionTitle = value; OnPropertyChanged(nameof(SessionTitle)); }
		}

		public string FilterText
		{
			get { return _filterText; }
			set
			{
				_filterText = value ?? string.Empty;
				OnPropertyChanged(nameof(FilterText));
				OnPropertyChanged(nameof(HasFilterText));
				ApplyFilter();
			}
		}

		public bool HasFilterText { get { return !string.IsNullOrEmpty(_filterText); } }

		public bool SearchInContent
		{
			get { return _searchInContent; }
			set
			{
				if (_searchInContent == value) return;
				_searchInContent = value;
				OnPropertyChanged(nameof(SearchInContent));
				if (!string.IsNullOrWhiteSpace(_filterText))
				{
					ApplyFilter();
				}
			}
		}

		public bool AutoExpandCardsOnScroll
		{
			get { return _autoExpandCardsOnScroll; }
			set
			{
				if (_autoExpandCardsOnScroll == value) return;
				_autoExpandCardsOnScroll = value;
				DiffAllFilesSettings.CurrentSettings?.SetAndPersistAutoExpandCardsOnScroll(value);
				OnPropertyChanged(nameof(AutoExpandCardsOnScroll));
			}
		}

		public bool HideUnchangedFiles
		{
			get { return _hideUnchangedFiles; }
			set
			{
				if (_hideUnchangedFiles == value) return;
				_hideUnchangedFiles = value;
				DiffAllFilesSettings.CurrentSettings?.SetAndPersistPrHideUnchangedFiles(value);
				OnPropertyChanged(nameof(HideUnchangedFiles));
				ApplyFilter();
			}
		}

		public bool IsSidebarGrouped
		{
			get { return _isSidebarGrouped; }
			set
			{
				if (_isSidebarGrouped == value) return;
				_isSidebarGrouped = value;
				DiffAllFilesSettings.CurrentSettings?.SetAndPersistPrGroupSidebarByType(value);
				OnPropertyChanged(nameof(IsSidebarGrouped));
				OnPropertyChanged(nameof(IsSidebarFlat));
			}
		}

		public bool IsSidebarFlat
		{
			get { return !_isSidebarGrouped; }
			set { IsSidebarGrouped = !value; }
		}

		public bool ShowAiReviewButton
		{
			get { return DiffAllFilesSettings.CurrentSettings != null && DiffAllFilesSettings.CurrentSettings.IsAiReviewReady; }
		}

		public bool IsRunningAiReview
		{
			get { return _isRunningAiReview; }
			set
			{
				if (_isRunningAiReview == value) return;
				_isRunningAiReview = value;
				OnPropertyChanged(nameof(IsRunningAiReview));
				AiReviewButtonText = _isRunningAiReview
					? D365Localization.Get("BtnAiReviewRunning")
					: D365Localization.Get("BtnAiReview");
			}
		}

		public string AiReviewButtonText
		{
			get { return _aiReviewButtonText; }
			set { _aiReviewButtonText = value; OnPropertyChanged(nameof(AiReviewButtonText)); }
		}

		public string AiReviewCopyButtonText
		{
			get { return _aiReviewCopyButtonText; }
			set { _aiReviewCopyButtonText = value; OnPropertyChanged(nameof(AiReviewCopyButtonText)); }
		}

		public bool HasAiReviewPanel { get { return _hasAiReviewResult || _hasAiReviewError; } }
		public bool HasAiReviewError { get { return _hasAiReviewError; } }
		public string AiReviewErrorText { get { return _aiReviewErrorText; } }
		public string AiReviewSummary { get { return _aiReviewSummary; } }
		public bool HasAiReviewSummary { get { return !string.IsNullOrWhiteSpace(_aiReviewSummary); } }
		public string AiReviewMetaText { get { return _aiReviewMetaText; } }
		public string AiReviewRawMarkdown { get { return _aiReviewRawMarkdown; } }
		public bool AiReviewTruncated { get { return _aiReviewTruncated; } }
		public bool ShowAiNoFindingsNotice { get { return _hasAiReviewResult && !_hasAiReviewError && AiReviewFindings.Count == 0; } }

		public void RefreshAiAvailability()
		{
			OnPropertyChanged(nameof(ShowAiReviewButton));
		}

		public void ApplyAiReviewResult(AiReviewResult result)
		{
			AiReviewFindings.Clear();
			if (result == null)
			{
				ClearAiReviewResult();
				return;
			}

			_hasAiReviewResult = result.Success;
			_hasAiReviewError = !result.Success;
			_aiReviewErrorText = result.Success ? string.Empty : (result.ErrorMessage ?? string.Empty);
			_aiReviewSummary = result.Success ? (result.Summary ?? string.Empty) : string.Empty;
			_aiReviewRawMarkdown = result.RawMarkdown ?? string.Empty;
			_aiReviewTruncated = result.PromptWasTruncated;
			_aiReviewMetaText = ReviewFileCardVm.FormatAiMeta(result);
			AiReviewCopyButtonText = D365Localization.Get("AiReviewCopyBtn");

			if (result.Success && result.Findings != null)
			{
				foreach (var finding in result.Findings)
				{
					AiReviewFindings.Add(ReviewAiFindingVm.FromModel(finding));
				}
			}

			NotifyAiReviewChanged();
		}

		public void ClearAiReviewResult()
		{
			AiReviewFindings.Clear();
			_hasAiReviewResult = false;
			_hasAiReviewError = false;
			_aiReviewErrorText = string.Empty;
			_aiReviewSummary = string.Empty;
			_aiReviewMetaText = string.Empty;
			_aiReviewRawMarkdown = string.Empty;
			_aiReviewTruncated = false;
			NotifyAiReviewChanged();
		}

		public ReviewFileCardVm FindCardByFileName(string fileName)
		{
			if (string.IsNullOrWhiteSpace(fileName))
			{
				return null;
			}

			string target = fileName.Trim();
			return Files.FirstOrDefault(f =>
				string.Equals(f.DisplayFileName, target, StringComparison.OrdinalIgnoreCase) ||
				string.Equals(f.ObjectName, target, StringComparison.OrdinalIgnoreCase) ||
				(f.LogicalPath != null && f.LogicalPath.EndsWith(target, StringComparison.OrdinalIgnoreCase)));
		}

		private void NotifyAiReviewChanged()
		{
			OnPropertyChanged(nameof(HasAiReviewPanel));
			OnPropertyChanged(nameof(HasAiReviewError));
			OnPropertyChanged(nameof(AiReviewErrorText));
			OnPropertyChanged(nameof(AiReviewSummary));
			OnPropertyChanged(nameof(HasAiReviewSummary));
			OnPropertyChanged(nameof(AiReviewMetaText));
			OnPropertyChanged(nameof(AiReviewRawMarkdown));
			OnPropertyChanged(nameof(AiReviewTruncated));
			OnPropertyChanged(nameof(ShowAiNoFindingsNotice));
		}

		public string QuickFilterMode
		{
			get { return _quickFilterMode; }
			set
			{
				if (string.Equals(_quickFilterMode, value, StringComparison.Ordinal)) return;
				_quickFilterMode = value ?? "All";
				OnPropertyChanged(nameof(QuickFilterMode));
				OnPropertyChanged(nameof(IsFilterAll));
				OnPropertyChanged(nameof(IsFilterCode));
				OnPropertyChanged(nameof(IsFilterMetadata));
				OnPropertyChanged(nameof(IsFilterBp));
				OnPropertyChanged(nameof(IsFilterUnviewed));
				ApplyFilter();
			}
		}

		public bool IsFilterAll { get { return _quickFilterMode == "All"; } }
		public bool IsFilterCode { get { return _quickFilterMode == "Code"; } }
		public bool IsFilterMetadata { get { return _quickFilterMode == "Metadata"; } }
		public bool IsFilterBp { get { return _quickFilterMode == "Bp"; } }
		public bool IsFilterUnviewed { get { return _quickFilterMode == "Unviewed"; } }

		public int SelectedContextLines
		{
			get { return _selectedContextLines; }
			set
			{
				if (_selectedContextLines == value) return;
				_selectedContextLines = value;
				OnPropertyChanged(nameof(SelectedContextLines));
				ReapplyDiffSettingsAsync(recomputeDiffText: true).FireAndForget();
			}
		}

		public bool IgnoreWhitespace
		{
			get { return _ignoreWhitespace; }
			set
			{
				if (_ignoreWhitespace == value) return;
				_ignoreWhitespace = value;
				OnPropertyChanged(nameof(IgnoreWhitespace));
				ReapplyDiffSettingsAsync(recomputeDiffText: true).FireAndForget();
			}
		}

		public bool IsSplitView
		{
			get { return _isSplitView; }
			set
			{
				if (_isSplitView == value) return;
				_isSplitView = value;
				OnPropertyChanged(nameof(IsSplitView));
				OnPropertyChanged(nameof(IsUnifiedView));
				ApplySplitViewOnlyToAllCards();
			}
		}

		public bool IsUnifiedView
		{
			get { return !_isSplitView; }
			set { IsSplitView = !value; }
		}

		public bool IsRunningBpCheck
		{
			get { return _isRunningBpCheck; }
			set
			{
				_isRunningBpCheck = value;
				OnPropertyChanged(nameof(IsRunningBpCheck));
				OnPropertyChanged(nameof(CanStartBpCheck));
			}
		}

		public bool CanStartBpCheck { get { return !_isRunningBpCheck && Files.Any(f => f.Model.IsD365Object); } }

		public string BpRunButtonText
		{
			get { return _bpRunButtonText; }
			set { _bpRunButtonText = value; OnPropertyChanged(nameof(BpRunButtonText)); }
		}

		public string CopyMarkdownButtonText
		{
			get { return _copyMarkdownButtonText; }
			set { _copyMarkdownButtonText = value; OnPropertyChanged(nameof(CopyMarkdownButtonText)); }
		}

		public int TotalFilesCount { get { return Files.Count; } }
		public int ViewedFilesCount { get { return Files.Count(f => f.IsViewed); } }
		public int TotalAddedLines { get { return Files.Sum(f => f.AddedLines); } }
		public int TotalRemovedLines { get { return Files.Sum(f => f.RemovedLines); } }
		public int TotalMetadataChanges { get { return Files.Sum(f => f.MetadataChangeCount); } }
		public string TotalAddedText { get { return "+" + TotalAddedLines; } }
		public string TotalRemovedText { get { return "-" + TotalRemovedLines; } }
		public string SummaryText
		{
			get
			{
				return D365Localization.Format("ReviewSummaryFormat",
					TotalFilesCount, ViewedFilesCount, TotalMetadataChanges);
			}
		}

		public HashSet<string> CaptureViewedLogicalPaths()
		{
			var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var f in Files)
			{
				if (f.IsViewed && !string.IsNullOrWhiteSpace(f.LogicalPath))
				{
					set.Add(f.LogicalPath);
				}
			}
			return set;
		}

		public void LoadSession(
			string title,
			IEnumerable<D365ReviewFileModel> models,
			Action<D365ReviewFileModel, bool> openSingleFileAction,
			Action<D365ReviewFileModel> openLocalFileAction = null,
			Func<Task> refreshSessionFunc = null,
			ISet<string> preservedViewedPaths = null)
		{
			CancelPendingDiffRecompute();
			ClearAiReviewResult();

			OpenSingleFileDiffAction = openSingleFileAction;
			OpenLocalFileAction = openLocalFileAction;
			RefreshSessionFunc = refreshSessionFunc;
			OnPropertyChanged(nameof(CanRefreshSession));

			SessionTitle = string.IsNullOrWhiteSpace(title) ? D365Localization.Get("ReviewDefaultTitle") : title;

			var settings = DiffAllFilesSettings.CurrentSettings;
			int fileThreshold = settings != null ? Math.Max(1, settings.AutoCollapseFileThreshold) : 15;
			int lineThreshold = settings != null ? Math.Max(50, settings.AutoCollapseLineThreshold) : 350;
			bool collapseViewed = settings == null || settings.CollapseCardWhenMarkedViewed;

			_selectedContextLines = settings != null ? settings.DefaultPrContextLines : 3;
			_ignoreWhitespace = settings != null && settings.DefaultPrIgnoreWhitespace;
			_isSplitView = settings != null && settings.DefaultPrDiffLayout == PrDiffLayoutMode.Split;
			_isSidebarGrouped = settings != null && settings.DefaultPrGroupSidebarByType;
			_hideUnchangedFiles = settings != null && settings.DefaultPrHideUnchangedFiles;
			_searchInContent = settings == null || settings.EnablePrFullTextSearch;
			_autoExpandCardsOnScroll = settings == null || settings.AutoExpandCardsOnScroll;

			OnPropertyChanged(nameof(SelectedContextLines));
			OnPropertyChanged(nameof(IgnoreWhitespace));
			OnPropertyChanged(nameof(IsSplitView));
			OnPropertyChanged(nameof(IsUnifiedView));
			OnPropertyChanged(nameof(IsSidebarGrouped));
			OnPropertyChanged(nameof(IsSidebarFlat));
			OnPropertyChanged(nameof(HideUnchangedFiles));
			OnPropertyChanged(nameof(SearchInContent));
			OnPropertyChanged(nameof(AutoExpandCardsOnScroll));
			OnPropertyChanged(nameof(ShowAiReviewButton));

			var modelList = models != null ? models.ToList() : new List<D365ReviewFileModel>();
			bool largeSession = modelList.Count > fileThreshold;

			Files.Clear();
			for (int i = 0; i < modelList.Count; i++)
			{
				var m = modelList[i];
				bool isPreviouslyViewed = preservedViewedPaths != null &&
					!string.IsNullOrWhiteSpace(m.LogicalPath) &&
					preservedViewedPaths.Contains(m.LogicalPath);

				int totalLineChurn = m.AddedLines + m.RemovedLines;
				bool shouldAutoCollapse = (largeSession && i >= fileThreshold) || totalLineChurn > lineThreshold;
				bool initialExpanded = !(isPreviouslyViewed && collapseViewed) && !shouldAutoCollapse;

				var card = new ReviewFileCardVm(
					m,
					OnAnyCardStateChanged,
					initialExpanded: initialExpanded,
					autoCollapsed: shouldAutoCollapse && !isPreviouslyViewed,
					initialViewed: isPreviouslyViewed,
					initialContextLines: _selectedContextLines,
					initialIgnoreWhitespace: _ignoreWhitespace,
					initialIsSplitView: _isSplitView);
				Files.Add(card);
			}

			_filterText = string.Empty;
			_quickFilterMode = "All";
			BpRunButtonText = D365Localization.Get("BtnRunBpCheck");
			CopyMarkdownButtonText = D365Localization.Get("BtnCopyMarkdown");
			AiReviewButtonText = D365Localization.Get("BtnAiReview");
			AiReviewCopyButtonText = D365Localization.Get("AiReviewCopyBtn");
			OnPropertyChanged(nameof(FilterText));
			OnPropertyChanged(nameof(HasFilterText));
			OnPropertyChanged(nameof(QuickFilterMode));
			OnPropertyChanged(nameof(IsFilterAll));
			OnPropertyChanged(nameof(IsFilterCode));
			OnPropertyChanged(nameof(IsFilterMetadata));
			OnPropertyChanged(nameof(IsFilterBp));
			OnPropertyChanged(nameof(IsFilterUnviewed));
			OnPropertyChanged(nameof(CanStartBpCheck));
			ApplyFilter();
			NotifyTotalsChanged();
		}

		public void SetAllExpanded(bool expanded)
		{
			foreach (var f in Files)
			{
				f.SetExpandedByUser(expanded);
			}
		}

		public void NotifyBpUpdated()
		{
			foreach (var f in Files)
			{
				f.RefreshBpFromModel();
			}
			ApplyFilter();
			NotifyTotalsChanged();
		}

		public ReviewFileCardVm FindAdjacentVisibleFile(ReviewFileCardVm current, int delta)
		{
			var visible = Files.Where(f => f.IsVisible).ToList();
			if (visible.Count == 0)
			{
				return null;
			}

			int idx = current != null ? visible.IndexOf(current) : -1;
			if (idx < 0)
			{
				return delta >= 0 ? visible[0] : visible[visible.Count - 1];
			}

			int nextIdx = (idx + delta + visible.Count) % visible.Count;
			return visible[nextIdx];
		}

		public ReviewFileCardVm FindAdjacentUnviewedFile(ReviewFileCardVm current, int delta)
		{
			var visible = Files.Where(f => f.IsVisible).ToList();
			if (visible.Count == 0)
			{
				return null;
			}

			int startIdx = current != null ? visible.IndexOf(current) : (delta >= 0 ? -1 : visible.Count);
			for (int step = 1; step <= visible.Count; step++)
			{
				int candidateIdx = (startIdx + (delta >= 0 ? step : -step) + visible.Count * 2) % visible.Count;
				var candidate = visible[candidateIdx];
				if (!candidate.IsViewed)
				{
					return candidate;
				}
			}

			return null;
		}

		public string BuildMarkdownSummary()
		{
			return D365ReviewMarkdownExporter.BuildMarkdownSummary(SessionTitle, Files.Select(f => f.Model));
		}

		public void RefreshLocalizedStrings()
		{
			foreach (var f in Files)
			{
				f.RefreshLocalizedStrings();
			}
			foreach (var finding in AiReviewFindings)
			{
				finding.RefreshLocalizedStrings();
			}

			if (!_isRunningBpCheck)
			{
				BpRunButtonText = D365Localization.Get("BtnRunBpCheck");
			}

			AiReviewButtonText = _isRunningAiReview
				? D365Localization.Get("BtnAiReviewRunning")
				: D365Localization.Get("BtnAiReview");
			AiReviewCopyButtonText = D365Localization.Get("AiReviewCopyBtn");
			CopyMarkdownButtonText = D365Localization.Get("BtnCopyMarkdown");
			NotifyTotalsChanged();
		}

		public void CancelPendingDiffRecompute()
		{
			try
			{
				_recomputeCts?.Cancel();
				_recomputeCts?.Dispose();
			}
			catch
			{
			}
			_recomputeCts = null;
		}

		private void ApplySplitViewOnlyToAllCards()
		{
			foreach (var f in Files)
			{
				f.ApplySplitViewOnly(_isSplitView);
			}
		}

		private async Task ReapplyDiffSettingsAsync(bool recomputeDiffText)
		{
			if (!recomputeDiffText)
			{
				ApplySplitViewOnlyToAllCards();
				return;
			}

			CancelPendingDiffRecompute();
			var cts = new CancellationTokenSource();
			_recomputeCts = cts;
			var token = cts.Token;

			int contextLines = _selectedContextLines;
			bool ignoreWhitespace = _ignoreWhitespace;
			bool isSplitView = _isSplitView;

			var settings = DiffAllFilesSettings.CurrentSettings;
			bool computeInlineDiffs = settings == null || settings.EnableInlineWordDiff;
			bool enableLabelHints = settings == null || settings.EnableLabelHints;
			string packagesRootOverride = settings != null ? settings.PackagesLocalDirectoryOverride : null;

			var expandedCards = new List<ReviewFileCardVm>();
			foreach (var f in Files)
			{
				if (!f.IsExpanded)
				{
					// Defer diff recomputation for collapsed cards until the user expands them!
					f.MarkDiffRecomputeDeferred(contextLines, ignoreWhitespace, isSplitView);
				}
				else
				{
					expandedCards.Add(f);
				}
			}

			if (expandedCards.Count == 0)
			{
				NotifyTotalsChanged();
				return;
			}

			try
			{
				var computedPairs = await Task.Run(() =>
				{
					var results = new KeyValuePair<ReviewFileCardVm, UnifiedDiffResult>[expandedCards.Count];
					Parallel.For(0, expandedCards.Count, new ParallelOptions { CancellationToken = token }, i =>
					{
						var card = expandedCards[i];
						var diff = card.ComputeDiffSnapshot(contextLines, ignoreWhitespace, computeInlineDiffs, enableLabelHints, packagesRootOverride);
						results[i] = new KeyValuePair<ReviewFileCardVm, UnifiedDiffResult>(card, diff);
					});
					return results;
				}, token);

				await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(token);
				if (token.IsCancellationRequested)
				{
					return;
				}

				foreach (var pair in computedPairs)
				{
					pair.Key.ApplyPrecomputedDiff(pair.Value, contextLines, ignoreWhitespace, isSplitView);
				}

				NotifyTotalsChanged();
				if (_hideUnchangedFiles || !string.IsNullOrWhiteSpace(_filterText))
				{
					ApplyFilter();
				}
			}
			catch (OperationCanceledException)
			{
			}
		}

		private void OnAnyCardStateChanged()
		{
			NotifyTotalsChanged();
			if (_quickFilterMode == "Unviewed" || _quickFilterMode == "Code" || _quickFilterMode == "Metadata" || _hideUnchangedFiles)
			{
				ApplyFilter();
			}
		}

		private void NotifyTotalsChanged()
		{
			OnPropertyChanged(nameof(TotalFilesCount));
			OnPropertyChanged(nameof(ViewedFilesCount));
			OnPropertyChanged(nameof(TotalAddedLines));
			OnPropertyChanged(nameof(TotalRemovedLines));
			OnPropertyChanged(nameof(TotalMetadataChanges));
			OnPropertyChanged(nameof(TotalAddedText));
			OnPropertyChanged(nameof(TotalRemovedText));
			OnPropertyChanged(nameof(SummaryText));
		}

		private void ApplyFilter()
		{
			string q = (_filterText ?? string.Empty).Trim();
			foreach (var f in Files)
			{
				if (_hideUnchangedFiles && !f.HasEffectiveChanges)
				{
					f.IsVisible = false;
					continue;
				}

				bool matchesSearch = string.IsNullOrEmpty(q) ||
					(f.DisplayFileName != null && f.DisplayFileName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.ObjectType != null && f.ObjectType.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.ObjectName != null && f.ObjectName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.LogicalPath != null && f.LogicalPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(_searchInContent && f.MatchesContentQuery(q));

				bool matchesQuickFilter = true;
				if (_quickFilterMode == "Code") matchesQuickFilter = f.ShowCodeSection;
				else if (_quickFilterMode == "Metadata") matchesQuickFilter = f.HasMetadataChanges || f.HasLabelChanges;
				else if (_quickFilterMode == "Bp") matchesQuickFilter = f.HasBpChanges;
				else if (_quickFilterMode == "Unviewed") matchesQuickFilter = !f.IsViewed;

				f.IsVisible = matchesSearch && matchesQuickFilter;
			}
		}

		private void OnPropertyChanged(string name)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}
}
