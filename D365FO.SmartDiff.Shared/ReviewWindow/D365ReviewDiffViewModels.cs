using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Settings;
using D365FO.SmartDiff.StructuresAndEnums;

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

	public sealed class ReviewMetadataChangeVm
	{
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
	}

	/// <summary>
	/// Groups metadata property changes belonging to the same D365 AOT element path (e.g., Fields › DeliveryRefRecId)
	/// so newly added fields/controls display cleanly under one collapsible/summarized node header.
	/// </summary>
	public sealed class ReviewMetadataGroupVm
	{
		public string ElementPath { get; set; }
		public string ElementXPath { get; set; }
		public bool HasElementXPath { get { return !string.IsNullOrWhiteSpace(ElementXPath); } }
		public string Category { get; set; }
		public string SummaryBadge { get; set; }
		public bool IsAllAdded { get; set; }
		public bool IsAllRemoved { get; set; }
		public ObservableCollection<ReviewMetadataChangeVm> Items { get; private set; } = new ObservableCollection<ReviewMetadataChangeVm>();
	}

	public sealed class ReviewBpIssueVm
	{
		public bool IsNewIssue { get; set; }
		public string Badge { get { return IsNewIssue ? D365Localization.Get("BpBadgeAdded") : D365Localization.Get("BpBadgeRemoved"); } }
		public string FormattedText { get; set; }
	}

	public sealed class ReviewFileCardVm : INotifyPropertyChanged
	{
		private readonly Action _onCardStateChanged;
		private bool _isExpanded = true;
		private bool _isVisible = true;
		private bool _isViewed = false;
		private bool _isRawXmlMode = false;
		private bool _isAutoCollapsed = false;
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
		public bool CanToggleRawXml { get { return Model.IsD365Object; } }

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

		public bool HasBpChanges { get { return BpIssues.Count > 0; } }
		public bool ShowBpSection { get { return !IsRawXmlMode && HasBpChanges; } }
		public string BpBadgeText
		{
			get
			{
				int added = Model.BpAddedIssues != null ? Model.BpAddedIssues.Count : 0;
				int removed = Model.BpRemovedIssues != null ? Model.BpRemovedIssues.Count : 0;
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
		public bool ShowNoCodeChangesNotice { get { return !HasCodeChanges && !IsBinaryFile; } }

		public string ModeChipText { get { return IsRawXmlMode ? D365Localization.Get("RawXmlLabel") : ObjectType; } }
		public string OpenDiffButtonText { get { return IsRawXmlMode ? D365Localization.Get("OpenSingleDiffRawXml") : D365Localization.Get("OpenSingleDiffSmart"); } }

		/// <summary>
		/// Dynamically switches THIS file between D365 Smart Diff (false) and Native Raw XML Diff (true).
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
				OnPropertyChanged(nameof(ShowBpSection));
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
					IsExpanded = false;
				}
				OnPropertyChanged(nameof(IsViewed));
				OnPropertyChanged(nameof(StatusShortBadge));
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
				if (_isExpanded && _isAutoCollapsed)
				{
					_isAutoCollapsed = false;
					OnPropertyChanged(nameof(ShowAutoCollapsedBadge));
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
		public ObservableCollection<ReviewDiffHunkVm> CodeHunks { get; private set; } = new ObservableCollection<ReviewDiffHunkVm>();

		public ReviewFileCardVm(
			D365ReviewFileModel model,
			Action onCardStateChanged,
			bool initialExpanded = true,
			bool autoCollapsed = false,
			int initialContextLines = 3,
			bool initialIgnoreWhitespace = false,
			bool initialIsSplitView = false)
		{
			Model = model ?? throw new ArgumentNullException(nameof(model));
			_onCardStateChanged = onCardStateChanged;
			_isExpanded = initialExpanded;
			_isAutoCollapsed = !initialExpanded && autoCollapsed;
			_currentContextLines = initialContextLines;
			_currentIgnoreWhitespace = initialIgnoreWhitespace;
			_currentIsSplitView = initialIsSplitView;
			_activeDiff = model.CodeDiff;

			RefreshBpFromModel();
			PopulateMetadataGroups();
			PopulateHunks(_activeDiff);
		}

		public void RefreshBpFromModel()
		{
			BpIssues.Clear();
			if (Model.BpAddedIssues != null)
			{
				foreach (var d in Model.BpAddedIssues)
				{
					BpIssues.Add(new ReviewBpIssueVm { IsNewIssue = true, FormattedText = d.FormatLine().TrimStart('/', ' ') });
				}
			}

			if (Model.BpRemovedIssues != null)
			{
				foreach (var d in Model.BpRemovedIssues)
				{
					BpIssues.Add(new ReviewBpIssueVm { IsNewIssue = false, FormattedText = d.FormatLine().TrimStart('/', ' ') });
				}
			}

			OnPropertyChanged(nameof(HasBpChanges));
			OnPropertyChanged(nameof(ShowBpSection));
			OnPropertyChanged(nameof(BpBadgeText));
		}

		public void ApplyDiffSettings(int contextLines, bool ignoreWhitespace, bool isSplitView)
		{
			bool needRecompute = _currentContextLines != contextLines || _currentIgnoreWhitespace != ignoreWhitespace;
			_currentContextLines = contextLines;
			_currentIgnoreWhitespace = ignoreWhitespace;
			_currentIsSplitView = isSplitView;

			if (needRecompute)
			{
				RecomputeActiveDiff();
			}
			else
			{
				foreach (var h in CodeHunks)
				{
					h.IsSplitView = isSplitView;
				}
			}
		}

		private void RecomputeActiveDiff()
		{
			if (Model.IsBinaryFile)
			{
				return;
			}

			string leftText = IsRawXmlMode ? (Model.RawLeftXml ?? string.Empty) : (Model.PureLeftCode ?? string.Empty);
			string rightText = IsRawXmlMode ? (Model.RawRightXml ?? string.Empty) : (Model.PureRightCode ?? string.Empty);

			var settings = DiffAllFilesSettings.CurrentSettings;
			bool computeInlineDiffs = settings == null || settings.EnableInlineWordDiff;
			bool enableLabelHints = settings == null || settings.EnableLabelHints;
			string packagesRootOverride = settings != null ? settings.PackagesLocalDirectoryOverride : null;

			var diff = UnifiedDiffEngine.ComputeDiff(leftText, rightText, _currentContextLines, _currentIgnoreWhitespace, computeInlineDiffs: computeInlineDiffs);
			if (!IsRawXmlMode && enableLabelHints)
			{
				D365LabelResolver.EnrichDiffWithLabelHints(diff, packagesRootOverride);
			}

			_activeDiff = diff;
			PopulateHunks(diff);

			OnPropertyChanged(nameof(AddedLines));
			OnPropertyChanged(nameof(RemovedLines));
			OnPropertyChanged(nameof(AddedLinesText));
			OnPropertyChanged(nameof(RemovedLinesText));
			OnPropertyChanged(nameof(HasCodeChanges));
			OnPropertyChanged(nameof(ShowNoCodeChangesNotice));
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

			bool rawXmlHighlight = IsRawXmlMode ||
				(!Model.IsD365Object &&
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
		private bool _isRunningBpCheck = false;
		private string _bpRunButtonText = D365Localization.Get("BtnRunBpCheck");

		public event PropertyChangedEventHandler PropertyChanged;

		public ObservableCollection<ReviewFileCardVm> Files { get; private set; } = new ObservableCollection<ReviewFileCardVm>();

		/// <summary>
		/// Callback invoked when user clicks "单独对比" on a file card.
		/// Parameters: (model, openRawXml).
		/// </summary>
		public Action<D365ReviewFileModel, bool> OpenSingleFileDiffAction { get; set; }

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
				ApplyFilter();
			}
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
				ReapplyDiffSettingsToAllCards();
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
				ReapplyDiffSettingsToAllCards();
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
				ReapplyDiffSettingsToAllCards();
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

		public void LoadSession(string title, IEnumerable<D365ReviewFileModel> models, Action<D365ReviewFileModel, bool> openSingleFileAction)
		{
			OpenSingleFileDiffAction = openSingleFileAction;
			SessionTitle = string.IsNullOrWhiteSpace(title) ? D365Localization.Get("ReviewDefaultTitle") : title;

			var settings = DiffAllFilesSettings.CurrentSettings;
			int fileThreshold = settings != null ? Math.Max(1, settings.AutoCollapseFileThreshold) : 15;
			int lineThreshold = settings != null ? Math.Max(50, settings.AutoCollapseLineThreshold) : 350;

			_selectedContextLines = settings != null ? settings.DefaultPrContextLines : 3;
			_ignoreWhitespace = settings != null && settings.DefaultPrIgnoreWhitespace;
			_isSplitView = settings != null && settings.DefaultPrDiffLayout == PrDiffLayoutMode.Split;
			OnPropertyChanged(nameof(SelectedContextLines));
			OnPropertyChanged(nameof(IgnoreWhitespace));
			OnPropertyChanged(nameof(IsSplitView));
			OnPropertyChanged(nameof(IsUnifiedView));

			var modelList = models != null ? models.ToList() : new List<D365ReviewFileModel>();
			bool largeSession = modelList.Count > fileThreshold;

			Files.Clear();
			for (int i = 0; i < modelList.Count; i++)
			{
				var m = modelList[i];
				int totalLineChurn = m.AddedLines + m.RemovedLines;
				bool shouldAutoCollapse = (largeSession && i >= fileThreshold) || totalLineChurn > lineThreshold;
				var card = new ReviewFileCardVm(
					m,
					OnAnyCardStateChanged,
					initialExpanded: !shouldAutoCollapse,
					autoCollapsed: shouldAutoCollapse,
					initialContextLines: _selectedContextLines,
					initialIgnoreWhitespace: _ignoreWhitespace,
					initialIsSplitView: _isSplitView);
				Files.Add(card);
			}

			_filterText = string.Empty;
			_quickFilterMode = "All";
			BpRunButtonText = D365Localization.Get("BtnRunBpCheck");
			OnPropertyChanged(nameof(FilterText));
			OnPropertyChanged(nameof(QuickFilterMode));
			OnPropertyChanged(nameof(IsFilterAll));
			OnPropertyChanged(nameof(IsFilterCode));
			OnPropertyChanged(nameof(IsFilterMetadata));
			OnPropertyChanged(nameof(IsFilterBp));
			OnPropertyChanged(nameof(IsFilterUnviewed));
			OnPropertyChanged(nameof(CanStartBpCheck));
			NotifyTotalsChanged();
		}

		public void SetAllExpanded(bool expanded)
		{
			foreach (var f in Files)
			{
				f.IsExpanded = expanded;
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

		private void ReapplyDiffSettingsToAllCards()
		{
			foreach (var f in Files)
			{
				f.ApplyDiffSettings(_selectedContextLines, _ignoreWhitespace, _isSplitView);
			}
			NotifyTotalsChanged();
		}

		private void OnAnyCardStateChanged()
		{
			NotifyTotalsChanged();
			if (_quickFilterMode == "Unviewed" || _quickFilterMode == "Code" || _quickFilterMode == "Metadata")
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
				bool matchesSearch = string.IsNullOrEmpty(q) ||
					(f.DisplayFileName != null && f.DisplayFileName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.ObjectType != null && f.ObjectType.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.ObjectName != null && f.ObjectName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
					(f.LogicalPath != null && f.LogicalPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);

				bool matchesQuickFilter = true;
				if (_quickFilterMode == "Code") matchesQuickFilter = f.HasCodeChanges;
				else if (_quickFilterMode == "Metadata") matchesQuickFilter = f.HasMetadataChanges;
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
