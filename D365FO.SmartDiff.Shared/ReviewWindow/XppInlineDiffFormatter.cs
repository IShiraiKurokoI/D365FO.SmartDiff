using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using D365FO.SmartDiff.Core;

namespace D365FO.SmartDiff.ReviewWindow
{
	/// <summary>
	/// High-performance WPF attached behavior that renders intra-line word diff highlights,
	/// lightweight X++ / XML syntax coloring, and inline D365 Label hints onto either a single-line
	/// <see cref="TextBlock"/> or a mouse-drag selectable read-only <see cref="RichTextBox"/> hunk table
	/// (both Unified and Side-by-Side Split views) with smart clean-code copying and mouse-wheel forwarding.
	/// </summary>
	public static class XppInlineDiffFormatter
	{
		private static readonly object LabelHintRunTag = new object();

		private sealed class DiffCellMeta
		{
			public ReviewDiffLineVm Line { get; set; }
			public bool IsCodeCell { get; set; }
			public bool IsRightSide { get; set; }
			public bool IsSplitView { get; set; }
		}

		private sealed class HunkRtbState
		{
			public ReviewDiffHunkVm Hunk;
			public ReviewDiffHunkVm RenderedHunk;
			public bool IsSplit;
			public bool Populated;
			public bool EventsHooked;
			public bool IsSubscribedToHunk;
			public bool DragStartIsRightSide = true;
			public ReviewDiffLineVm LastRightClickLine;
			public bool LastRightClickIsRightSide = true;
		}

		private static readonly ConditionalWeakTable<RichTextBox, HunkRtbState> RtbStates =
			new ConditionalWeakTable<RichTextBox, HunkRtbState>();

		public static readonly DependencyProperty LineModelProperty = DependencyProperty.RegisterAttached(
			"LineModel",
			typeof(ReviewDiffLineVm),
			typeof(XppInlineDiffFormatter),
			new PropertyMetadata(null, OnLineModelChanged));

		public static ReviewDiffLineVm GetLineModel(DependencyObject obj)
		{
			return (ReviewDiffLineVm)obj.GetValue(LineModelProperty);
		}

		public static void SetLineModel(DependencyObject obj, ReviewDiffLineVm value)
		{
			obj.SetValue(LineModelProperty, value);
		}

		public static readonly DependencyProperty UnifiedHunkProperty = DependencyProperty.RegisterAttached(
			"UnifiedHunk",
			typeof(ReviewDiffHunkVm),
			typeof(XppInlineDiffFormatter),
			new PropertyMetadata(null, OnUnifiedHunkChanged));

		public static ReviewDiffHunkVm GetUnifiedHunk(DependencyObject obj)
		{
			return (ReviewDiffHunkVm)obj.GetValue(UnifiedHunkProperty);
		}

		public static void SetUnifiedHunk(DependencyObject obj, ReviewDiffHunkVm value)
		{
			obj.SetValue(UnifiedHunkProperty, value);
		}

		public static readonly DependencyProperty SplitHunkProperty = DependencyProperty.RegisterAttached(
			"SplitHunk",
			typeof(ReviewDiffHunkVm),
			typeof(XppInlineDiffFormatter),
			new PropertyMetadata(null, OnSplitHunkChanged));

		public static ReviewDiffHunkVm GetSplitHunk(DependencyObject obj)
		{
			return (ReviewDiffHunkVm)obj.GetValue(SplitHunkProperty);
		}

		public static void SetSplitHunk(DependencyObject obj, ReviewDiffHunkVm value)
		{
			obj.SetValue(SplitHunkProperty, value);
		}

		// Theme-safe frozen brushes (readable across VS Light, Dark, and Blue themes)
		private static readonly Brush DiffAddedBg = CreateFrozenBrush(0x24, 0x2E, 0xA0, 0x43);
		private static readonly Brush DiffRemovedBg = CreateFrozenBrush(0x24, 0xF8, 0x51, 0x49);
		private static readonly Brush DiffEmptyPadBg = CreateFrozenBrush(0x0E, 0x80, 0x80, 0x80);
		private static readonly Brush DiffAddedText = CreateFrozenBrush(0xFF, 0x2D, 0xA4, 0x4E);
		private static readonly Brush DiffRemovedText = CreateFrozenBrush(0xFF, 0xF8, 0x51, 0x49);
		private static readonly Brush SubtleMutedBrush = CreateFrozenBrush(0x99, 0x80, 0x80, 0x80);
		private static readonly Brush SplitDividerBrush = CreateFrozenBrush(0x33, 0x80, 0x80, 0x80);

		private static readonly Brush AddedWordBg = CreateFrozenBrush(0x5A, 0x2E, 0xA0, 0x43);
		private static readonly Brush RemovedWordBg = CreateFrozenBrush(0x5A, 0xF8, 0x51, 0x49);
		private static readonly Brush KeywordBrush = CreateFrozenBrush(0xFF, 0x4E, 0x94, 0xCE);
		private static readonly Brush CommentBrush = CreateFrozenBrush(0xFF, 0x6A, 0x99, 0x55);
		private static readonly Brush StringBrush = CreateFrozenBrush(0xFF, 0xC9, 0x7A, 0x52);
		private static readonly Brush LabelTokenBrush = CreateFrozenBrush(0xFF, 0x2B, 0x91, 0xAF);
		private static readonly Brush XmlTagBrush = CreateFrozenBrush(0xFF, 0x4E, 0x94, 0xCE);
		private static readonly Brush XmlAttrBrush = CreateFrozenBrush(0xFF, 0x2B, 0x91, 0xAF);
		private static readonly Brush LabelHintBrush = CreateFrozenBrush(0xB0, 0x80, 0x80, 0x80);

		private static readonly FontFamily CodeFontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New");

		private static readonly HashSet<string> XppKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"public", "private", "protected", "internal", "final", "static", "abstract", "display", "edit",
			"class", "interface", "extends", "implements", "void", "boolean", "int", "int64", "str", "real",
			"date", "utcdatetime", "container", "anytype", "var", "if", "else", "for", "while", "do", "switch",
			"case", "default", "break", "continue", "return", "throw", "try", "catch", "finally", "retry",
			"select", "from", "where", "join", "exists", "notexists", "outer", "order", "group", "by", "asc", "desc",
			"firstonly", "firstonly1", "forupdate", "nofetch", "crosscompany", "index", "hint", "validtimestate",
			"ttsbegin", "ttscommit", "ttsabort", "new", "super", "this", "next", "true", "false", "null",
			"insert_recordset", "update_recordset", "delete_from", "using", "namespace", "const", "readonly",
			"ExtensionOf", "Hookable", "Wrappable", "Replaceable", "SysObsolete", "DataContract", "DataMember",
			"Form", "FormControlEventHandler", "FormDataSourceEventHandler", "DataEventHandler", "SubscribesTo"
		};

		private static Brush CreateFrozenBrush(byte a, byte r, byte g, byte b)
		{
			var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
			brush.Freeze();
			return brush;
		}

		private static void OnUnifiedHunkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			AttachHunk(d as RichTextBox, e.OldValue as ReviewDiffHunkVm, e.NewValue as ReviewDiffHunkVm, isSplit: false);
		}

		private static void OnSplitHunkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			AttachHunk(d as RichTextBox, e.OldValue as ReviewDiffHunkVm, e.NewValue as ReviewDiffHunkVm, isSplit: true);
		}

		private static void AttachHunk(RichTextBox rtb, ReviewDiffHunkVm oldHunk, ReviewDiffHunkVm newHunk, bool isSplit)
		{
			if (rtb == null)
			{
				return;
			}

			HunkRtbState state = RtbStates.GetOrCreateValue(rtb);
			state.IsSplit = isSplit;

			if (!state.EventsHooked)
			{
				state.EventsHooked = true;
				rtb.Loaded += OnRichTextBoxLoaded;
				rtb.Unloaded += OnRichTextBoxUnloaded;
				rtb.PreviewMouseWheel += OnRichTextBoxPreviewMouseWheel;
				rtb.PreviewMouseLeftButtonDown += OnRichTextBoxPreviewMouseLeftButtonDown;
				rtb.PreviewMouseRightButtonDown += OnRichTextBoxPreviewMouseRightButtonDown;
				DataObject.AddCopyingHandler(rtb, OnRichTextBoxCopying);
			}

			if (oldHunk != null && state.IsSubscribedToHunk)
			{
				oldHunk.PropertyChanged -= CreateOrGetPropertyChangedHandler(rtb);
				state.IsSubscribedToHunk = false;
			}

			state.Hunk = newHunk;
			state.RenderedHunk = null;
			state.Populated = false;
			state.LastRightClickLine = null;

			if (newHunk != null)
			{
				newHunk.PropertyChanged += CreateOrGetPropertyChangedHandler(rtb);
				state.IsSubscribedToHunk = true;
			}

			RefreshRichTextBoxDocument(rtb, state);
		}

		private static readonly ConditionalWeakTable<RichTextBox, PropertyChangedEventHandler> HunkPropHandlers =
			new ConditionalWeakTable<RichTextBox, PropertyChangedEventHandler>();

		private static PropertyChangedEventHandler CreateOrGetPropertyChangedHandler(RichTextBox rtb)
		{
			PropertyChangedEventHandler handler;
			if (!HunkPropHandlers.TryGetValue(rtb, out handler))
			{
				var weakRtb = new WeakReference<RichTextBox>(rtb);
				handler = (s, args) =>
				{
					if (args == null ||
					    args.PropertyName == nameof(ReviewDiffHunkVm.ShowUnifiedLines) ||
					    args.PropertyName == nameof(ReviewDiffHunkVm.ShowSplitLines))
					{
						if (weakRtb.TryGetTarget(out RichTextBox targetRtb) &&
						    RtbStates.TryGetValue(targetRtb, out HunkRtbState st))
						{
							RefreshRichTextBoxDocument(targetRtb, st);
						}
					}
				};
				HunkPropHandlers.Add(rtb, handler);
			}
			return handler;
		}

		private static void OnRichTextBoxLoaded(object sender, RoutedEventArgs e)
		{
			var rtb = sender as RichTextBox;
			if (rtb == null || !RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				return;
			}

			if (state.Hunk != null && !state.IsSubscribedToHunk)
			{
				state.Hunk.PropertyChanged += CreateOrGetPropertyChangedHandler(rtb);
				state.IsSubscribedToHunk = true;
			}

			RefreshRichTextBoxDocument(rtb, state);
		}

		private static void OnRichTextBoxUnloaded(object sender, RoutedEventArgs e)
		{
			var rtb = sender as RichTextBox;
			if (rtb == null || !RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				return;
			}

			if (state.Hunk != null && state.IsSubscribedToHunk)
			{
				state.Hunk.PropertyChanged -= CreateOrGetPropertyChangedHandler(rtb);
				state.IsSubscribedToHunk = false;
			}
		}

		private static void RefreshRichTextBoxDocument(RichTextBox rtb, HunkRtbState state)
		{
			ReviewDiffHunkVm hunk = state.Hunk;
			bool shouldShow = hunk != null && (state.IsSplit ? hunk.ShowSplitLines : hunk.ShowUnifiedLines);

			if (!shouldShow)
			{
				if (state.Populated)
				{
					rtb.Document = CreateEmptyDocument();
					state.Populated = false;
					state.RenderedHunk = null;
				}
				return;
			}

			if (state.Populated && ReferenceEquals(state.RenderedHunk, hunk))
			{
				return;
			}

			rtb.Document = state.IsSplit ? BuildSplitDocument(hunk) : BuildUnifiedDocument(hunk);
			state.Populated = true;
			state.RenderedHunk = hunk;
		}

		private static FlowDocument CreateEmptyDocument()
		{
			return new FlowDocument
			{
				PagePadding = new Thickness(0),
				IsHyphenationEnabled = false,
				FontFamily = CodeFontFamily
			};
		}

		private static FlowDocument BuildUnifiedDocument(ReviewDiffHunkVm hunk)
		{
			var doc = new FlowDocument
			{
				PagePadding = new Thickness(0),
				IsHyphenationEnabled = false,
				FontFamily = CodeFontFamily,
				FontSize = 12.0
			};

			var table = new Table
			{
				CellSpacing = 0,
				Margin = new Thickness(0)
			};

			// In WPF FlowDocument Table, GridUnitType.Auto distributes all remaining width after fixed pixel
			// columns evenly (unlike GridUnitType.Star, which rescales pixel columns proportionally when no Auto column exists).
			table.Columns.Add(new TableColumn { Width = new GridLength(46) });
			table.Columns.Add(new TableColumn { Width = new GridLength(46) });
			table.Columns.Add(new TableColumn { Width = new GridLength(20) });
			table.Columns.Add(new TableColumn { Width = GridLength.Auto });

			var group = new TableRowGroup();

			foreach (var line in hunk.Lines)
			{
				var row = new TableRow { Tag = line };
				if (line.IsAdded)
				{
					row.Background = DiffAddedBg;
				}
				else if (line.IsRemoved)
				{
					row.Background = DiffRemovedBg;
				}

				var oldNumMeta = new DiffCellMeta { Line = line, IsCodeCell = false, IsRightSide = false, IsSplitView = false };
				var newNumMeta = new DiffCellMeta { Line = line, IsCodeCell = false, IsRightSide = false, IsSplitView = false };
				var prefixMeta = new DiffCellMeta { Line = line, IsCodeCell = false, IsRightSide = false, IsSplitView = false };
				var codeMeta = new DiffCellMeta { Line = line, IsCodeCell = true, IsRightSide = false, IsSplitView = false };

				row.Cells.Add(CreateGutterCell(line.OldLineNumberText, 11.5, SubtleMutedBrush, TextAlignment.Right, new Thickness(0, 1, 6, 1), false, oldNumMeta));
				row.Cells.Add(CreateGutterCell(line.NewLineNumberText, 11.5, SubtleMutedBrush, TextAlignment.Right, new Thickness(0, 1, 6, 1), false, newNumMeta));

				Brush prefixBrush = line.IsAdded ? DiffAddedText : (line.IsRemoved ? DiffRemovedText : SubtleMutedBrush);
				row.Cells.Add(CreateGutterCell(line.PrefixChar, 12.0, prefixBrush, TextAlignment.Center, new Thickness(0, 1, 0, 1), true, prefixMeta));

				row.Cells.Add(CreateCodeCell(line, 12.0, new Thickness(4, 1, 8, 1), codeMeta));
				group.Rows.Add(row);
			}

			table.RowGroups.Add(group);
			doc.Blocks.Add(table);
			return doc;
		}

		private static FlowDocument BuildSplitDocument(ReviewDiffHunkVm hunk)
		{
			var doc = new FlowDocument
			{
				PagePadding = new Thickness(0),
				IsHyphenationEnabled = false,
				FontFamily = CodeFontFamily,
				FontSize = 11.5
			};

			var table = new Table
			{
				CellSpacing = 0,
				Margin = new Thickness(0)
			};

			// GridLength.Auto splits remaining width 50/50 between left and right code columns regardless of content length.
			table.Columns.Add(new TableColumn { Width = new GridLength(42) });
			table.Columns.Add(new TableColumn { Width = new GridLength(16) });
			table.Columns.Add(new TableColumn { Width = GridLength.Auto });
			table.Columns.Add(new TableColumn { Width = new GridLength(1) });
			table.Columns.Add(new TableColumn { Width = new GridLength(42) });
			table.Columns.Add(new TableColumn { Width = new GridLength(16) });
			table.Columns.Add(new TableColumn { Width = GridLength.Auto });

			var group = new TableRowGroup();

			foreach (var splitRow in hunk.SplitRows)
			{
				var row = new TableRow { Tag = splitRow };
				var left = splitRow.Left;
				var right = splitRow.Right;

				Brush leftBg = (left != null && left.IsRemoved)
					? DiffRemovedBg
					: ((left != null && left.IsEmptyPadding) ? DiffEmptyPadBg : null);

				Brush rightBg = (right != null && right.IsAdded)
					? DiffAddedBg
					: ((right != null && right.IsEmptyPadding) ? DiffEmptyPadBg : null);

				var leftGutterMeta = new DiffCellMeta { Line = left, IsCodeCell = false, IsRightSide = false, IsSplitView = true };
				var leftCodeMeta = new DiffCellMeta { Line = left, IsCodeCell = true, IsRightSide = false, IsSplitView = true };
				var rightGutterMeta = new DiffCellMeta { Line = right, IsCodeCell = false, IsRightSide = true, IsSplitView = true };
				var rightCodeMeta = new DiffCellMeta { Line = right, IsCodeCell = true, IsRightSide = true, IsSplitView = true };

				var c0 = CreateGutterCell(left != null ? left.OldLineNumberText : string.Empty, 11.0, SubtleMutedBrush, TextAlignment.Right, new Thickness(0, 1, 5, 1), false, leftGutterMeta);
				var c1 = CreateGutterCell(left != null ? left.PrefixChar : string.Empty, 11.5, DiffRemovedText, TextAlignment.Center, new Thickness(0, 1, 0, 1), true, leftGutterMeta);
				var c2 = CreateCodeCell(left, 11.5, new Thickness(3, 1, 6, 1), leftCodeMeta);

				if (leftBg != null)
				{
					c0.Background = leftBg;
					c1.Background = leftBg;
					c2.Background = leftBg;
				}

				var divider = new TableCell(new Paragraph { Margin = new Thickness(0) })
				{
					Background = SplitDividerBrush,
					Padding = new Thickness(0)
				};

				var c4 = CreateGutterCell(right != null ? right.NewLineNumberText : string.Empty, 11.0, SubtleMutedBrush, TextAlignment.Right, new Thickness(0, 1, 5, 1), false, rightGutterMeta);
				var c5 = CreateGutterCell(right != null ? right.PrefixChar : string.Empty, 11.5, DiffAddedText, TextAlignment.Center, new Thickness(0, 1, 0, 1), true, rightGutterMeta);
				var c6 = CreateCodeCell(right, 11.5, new Thickness(3, 1, 6, 1), rightCodeMeta);

				if (rightBg != null)
				{
					c4.Background = rightBg;
					c5.Background = rightBg;
					c6.Background = rightBg;
				}

				row.Cells.Add(c0);
				row.Cells.Add(c1);
				row.Cells.Add(c2);
				row.Cells.Add(divider);
				row.Cells.Add(c4);
				row.Cells.Add(c5);
				row.Cells.Add(c6);
				group.Rows.Add(row);
			}

			table.RowGroups.Add(group);
			doc.Blocks.Add(table);
			return doc;
		}

		private static TableCell CreateGutterCell(
			string text,
			double fontSize,
			Brush foreground,
			TextAlignment alignment,
			Thickness padding,
			bool bold,
			DiffCellMeta meta)
		{
			var para = new Paragraph
			{
				Margin = new Thickness(0),
				TextAlignment = alignment,
				FontSize = fontSize,
				Foreground = foreground,
				FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
			};

			if (!string.IsNullOrEmpty(text))
			{
				para.Inlines.Add(new Run(text));
			}

			return new TableCell(para)
			{
				Padding = padding,
				Tag = meta
			};
		}

		private static TableCell CreateCodeCell(ReviewDiffLineVm line, double fontSize, Thickness padding, DiffCellMeta meta)
		{
			var para = new Paragraph
			{
				Margin = new Thickness(0),
				FontSize = fontSize,
				TextAlignment = TextAlignment.Left
			};

			if (line != null && !line.IsEmptyPadding)
			{
				PopulateLineInlines(para.Inlines, line);
			}

			return new TableCell(para)
			{
				Padding = padding,
				Tag = meta
			};
		}

		private static void OnRichTextBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
		{
			if (e.Handled)
			{
				return;
			}

			var fe = sender as FrameworkElement;
			var parent = fe != null ? VisualTreeHelper.GetParent(fe) as UIElement : null;
			if (parent != null)
			{
				e.Handled = true;
				var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
				{
					RoutedEvent = UIElement.MouseWheelEvent,
					Source = sender
				};
				parent.RaiseEvent(forwarded);
			}
		}

		private static void OnRichTextBoxPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
		{
			var rtb = sender as RichTextBox;
			if (rtb == null || !RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				return;
			}

			DiffCellMeta meta = HitTestCellMeta(rtb, e.GetPosition(rtb));
			if (meta != null)
			{
				state.DragStartIsRightSide = meta.IsRightSide;
			}
		}

		private static void OnRichTextBoxPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
		{
			var rtb = sender as RichTextBox;
			if (rtb == null || !RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				return;
			}

			DiffCellMeta meta = HitTestCellMeta(rtb, e.GetPosition(rtb));
			if (meta != null)
			{
				state.LastRightClickLine = meta.Line;
				state.LastRightClickIsRightSide = meta.IsRightSide;
			}
			else
			{
				state.LastRightClickLine = null;
			}
		}

		private static void OnRichTextBoxCopying(object sender, DataObjectCopyingEventArgs e)
		{
			if (e.IsDragDrop)
			{
				return;
			}

			var rtb = sender as RichTextBox;
			if (rtb == null || rtb.Selection == null || rtb.Selection.IsEmpty)
			{
				return;
			}

			string cleanCode = GetSelectedCodeText(rtb);
			if (cleanCode == null)
			{
				return;
			}

			// Cancel default RTF/Table copy and place clean plain code text on the clipboard
			e.CancelCommand();
			try
			{
				Clipboard.SetText(cleanCode);
			}
			catch
			{
			}
		}

		/// <summary>
		/// Prepares context menu state for a selectable diff hunk <see cref="RichTextBox"/>.
		/// </summary>
		public static void PrepareContextMenuState(
			RichTextBox rtb,
			out bool hasSelection,
			out ReviewDiffLineVm clickedLine,
			out bool isSplitView,
			out bool isRightSide)
		{
			hasSelection = rtb != null && rtb.Selection != null && !rtb.Selection.IsEmpty;
			clickedLine = null;
			isSplitView = false;
			isRightSide = true;

			if (rtb == null || !RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				return;
			}

			isSplitView = state.IsSplit;
			clickedLine = state.LastRightClickLine;
			isRightSide = state.LastRightClickIsRightSide;

			if (clickedLine == null)
			{
				DiffCellMeta meta = HitTestCellMeta(rtb, Mouse.GetPosition(rtb));
				if (meta != null)
				{
					clickedLine = meta.Line;
					isRightSide = meta.IsRightSide;
				}
			}
		}

		/// <summary>
		/// Extracts clean code text from the current mouse-drag selection inside a diff hunk <see cref="RichTextBox"/>,
		/// automatically omitting line numbers, +/- prefixes, inline label hints (unless explicitly selected),
		/// and (in Split View) restricting multi-row selection to the side where dragging began.
		/// </summary>
		public static string GetSelectedCodeText(RichTextBox rtb)
		{
			if (rtb == null || rtb.Selection == null || rtb.Selection.IsEmpty)
			{
				return string.Empty;
			}

			TextPointer selStart = rtb.Selection.Start;
			TextPointer selEnd = rtb.Selection.End;
			if (selStart == null || selEnd == null || selStart.CompareTo(selEnd) >= 0)
			{
				return string.Empty;
			}

			TableCell startCell = FindAncestor<TableCell>(selStart.Parent);
			TableCell endCell = FindAncestor<TableCell>(selEnd.Parent);

			// Single-cell selection
			if (startCell != null && ReferenceEquals(startCell, endCell))
			{
				var meta = startCell.Tag as DiffCellMeta;
				if (meta != null && meta.IsCodeCell)
				{
					return ExtractCodeCellSelection(startCell, selStart, selEnd);
				}

				return StripLineBreaks(new TextRange(selStart, selEnd).Text);
			}

			// Multi-cell / multi-row selection across the hunk table
			var table = FindFirstTable(rtb.Document);
			if (table == null || table.RowGroups.Count == 0)
			{
				return new TextRange(selStart, selEnd).Text;
			}

			bool isSplit = false;
			bool targetRightSide = true;
			if (RtbStates.TryGetValue(rtb, out HunkRtbState state))
			{
				isSplit = state.IsSplit;
				targetRightSide = state.DragStartIsRightSide;
			}

			var collectedLines = new List<string>();
			foreach (TableRow row in table.RowGroups[0].Rows)
			{
				TableCell codeCell = GetCodeCellForRow(row, isSplit, targetRightSide);
				if (codeCell == null)
				{
					continue;
				}

				var meta = codeCell.Tag as DiffCellMeta;
				if (meta != null && meta.Line != null && meta.Line.IsEmptyPadding)
				{
					continue;
				}

				Paragraph para = codeCell.Blocks.FirstBlock as Paragraph;
				if (para == null)
				{
					continue;
				}

				bool isEmptyPara = para.ContentStart.CompareTo(para.ContentEnd) == 0;
				if (isEmptyPara)
				{
					if (selStart.CompareTo(para.ContentStart) <= 0 && selEnd.CompareTo(para.ContentEnd) >= 0)
					{
						collectedLines.Add(string.Empty);
					}
					continue;
				}

				if (selEnd.CompareTo(para.ContentStart) <= 0 || selStart.CompareTo(para.ContentEnd) >= 0)
				{
					continue;
				}

				TextPointer from = selStart.CompareTo(para.ContentStart) > 0 ? selStart : para.ContentStart;
				TextPointer to = selEnd.CompareTo(para.ContentEnd) < 0 ? selEnd : para.ContentEnd;
				collectedLines.Add(ExtractCodeCellSelection(codeCell, from, to));
			}

			if (collectedLines.Count == 0)
			{
				return new TextRange(selStart, selEnd).Text;
			}

			return string.Join(Environment.NewLine, collectedLines);
		}

		private static string ExtractCodeCellSelection(TableCell codeCell, TextPointer from, TextPointer to)
		{
			Paragraph para = codeCell != null ? codeCell.Blocks.FirstBlock as Paragraph : null;
			if (para == null)
			{
				return StripLineBreaks(new TextRange(from, to).Text);
			}

			TextPointer clampedFrom = from.CompareTo(para.ContentStart) < 0 ? para.ContentStart : from;
			TextPointer clampedTo = to.CompareTo(para.ContentEnd) > 0 ? para.ContentEnd : to;
			if (clampedFrom.CompareTo(clampedTo) >= 0)
			{
				return string.Empty;
			}

			var lastRun = para.Inlines.LastInline as Run;
			if (lastRun != null && ReferenceEquals(lastRun.Tag, LabelHintRunTag))
			{
				// If user explicitly dragged inside the label hint comment itself, allow copying the hint text
				if (clampedFrom.CompareTo(lastRun.ContentStart) >= 0)
				{
					return StripLineBreaks(new TextRange(clampedFrom, clampedTo).Text);
				}

				// Otherwise exclude the trailing virtual "// LabelText" hint so pasted X++ compiles cleanly
				if (clampedTo.CompareTo(lastRun.ElementStart) > 0)
				{
					clampedTo = lastRun.ElementStart;
				}

				if (clampedFrom.CompareTo(clampedTo) >= 0)
				{
					return string.Empty;
				}
			}

			return StripLineBreaks(new TextRange(clampedFrom, clampedTo).Text);
		}

		private static string StripLineBreaks(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return string.Empty;
			}
			return text.Replace("\r", string.Empty).Replace("\n", string.Empty);
		}

		private static TableCell GetCodeCellForRow(TableRow row, bool isSplit, bool targetRightSide)
		{
			if (row == null)
			{
				return null;
			}

			if (!isSplit)
			{
				return row.Cells.Count > 3 ? row.Cells[3] : null;
			}

			int idx = targetRightSide ? 6 : 2;
			return row.Cells.Count > idx ? row.Cells[idx] : null;
		}

		private static Table FindFirstTable(FlowDocument doc)
		{
			if (doc == null)
			{
				return null;
			}

			foreach (Block block in doc.Blocks)
			{
				var table = block as Table;
				if (table != null)
				{
					return table;
				}
			}
			return null;
		}

		private static DiffCellMeta HitTestCellMeta(RichTextBox rtb, Point point)
		{
			try
			{
				TextPointer ptr = rtb.GetPositionFromPoint(point, true);
				if (ptr == null)
				{
					return null;
				}

				TableCell cell = FindAncestor<TableCell>(ptr.Parent);
				return cell != null ? cell.Tag as DiffCellMeta : null;
			}
			catch
			{
				return null;
			}
		}

		private static T FindAncestor<T>(DependencyObject current) where T : class
		{
			while (current != null)
			{
				var match = current as T;
				if (match != null)
				{
					return match;
				}

				var ce = current as FrameworkContentElement;
				if (ce != null)
				{
					current = ce.Parent;
					continue;
				}

				var fe = current as FrameworkElement;
				if (fe != null)
				{
					current = fe.Parent ?? VisualTreeHelper.GetParent(fe);
					continue;
				}

				current = LogicalTreeHelper.GetParent(current);
			}
			return null;
		}

		private static void OnLineModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			var tb = d as TextBlock;
			if (tb == null)
			{
				return;
			}

			tb.Inlines.Clear();

			var line = e.NewValue as ReviewDiffLineVm;
			if (line == null || line.IsEmptyPadding)
			{
				return;
			}

			PopulateLineInlines(tb.Inlines, line);
		}

		private static void PopulateLineInlines(InlineCollection inlines, ReviewDiffLineVm line)
		{
			string fullText = line.Text ?? string.Empty;
			if (fullText.Length == 0 && string.IsNullOrWhiteSpace(line.LabelHint))
			{
				return;
			}

			Brush highlightBg = line.IsAdded ? AddedWordBg : (line.IsRemoved ? RemovedWordBg : null);
			var segments = line.InlineSegments;

			if (segments != null && segments.Count > 0 && highlightBg != null)
			{
				foreach (var seg in segments)
				{
					if (string.IsNullOrEmpty(seg.Text))
					{
						continue;
					}

					Brush segBg = seg.IsHighlighted ? highlightBg : null;
					AppendSyntaxColoredRuns(inlines, seg.Text, line.IsRawXml, segBg);
				}
			}
			else
			{
				AppendSyntaxColoredRuns(inlines, fullText, line.IsRawXml, null);
			}

			if (!string.IsNullOrWhiteSpace(line.LabelHint))
			{
				var hintRun = new Run("   // " + line.LabelHint)
				{
					Foreground = LabelHintBrush,
					FontStyle = FontStyles.Italic,
					Tag = LabelHintRunTag
				};
				inlines.Add(hintRun);
			}
		}

		private static void AppendSyntaxColoredRuns(InlineCollection inlines, string text, bool isRawXml, Brush background)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}

			if (isRawXml)
			{
				AppendXmlRuns(inlines, text, background);
			}
			else
			{
				AppendXppRuns(inlines, text, background);
			}
		}

		private static void AppendXppRuns(InlineCollection inlines, string text, Brush background)
		{
			int len = text.Length;
			int i = 0;

			while (i < len)
			{
				// Single-line comment // ...
				if (text[i] == '/' && i + 1 < len && text[i + 1] == '/')
				{
					AddRun(inlines, text.Substring(i), CommentBrush, background);
					return;
				}

				// String literal "..." or '...'
				if (text[i] == '"' || text[i] == '\'')
				{
					char quote = text[i];
					int start = i;
					i++;
					while (i < len)
					{
						if (text[i] == '\\' && i + 1 < len)
						{
							i += 2;
							continue;
						}
						if (text[i] == quote)
						{
							i++;
							break;
						}
						i++;
					}

					string literal = text.Substring(start, i - start);
					Brush fg = (literal.Length >= 4 && literal[1] == '@') ? LabelTokenBrush : StringBrush;
					AddRun(inlines, literal, fg, background);
					continue;
				}

				// D365 Label token @Model:Id or @SYS123
				if (text[i] == '@' && i + 1 < len && char.IsLetter(text[i + 1]))
				{
					int start = i;
					i++;
					while (i < len && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == ':'))
					{
						i++;
					}
					AddRun(inlines, text.Substring(start, i - start), LabelTokenBrush, background);
					continue;
				}

				// Identifier / keyword
				if (char.IsLetter(text[i]) || text[i] == '_')
				{
					int start = i;
					i++;
					while (i < len && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
					{
						i++;
					}

					string word = text.Substring(start, i - start);
					Brush fg = XppKeywords.Contains(word) ? KeywordBrush : null;
					AddRun(inlines, word, fg, background);
					continue;
				}

				// Normal punctuation / whitespace / digits batched together
				int plainStart = i;
				i++;
				while (i < len &&
				       text[i] != '/' &&
				       text[i] != '"' &&
				       text[i] != '\'' &&
				       text[i] != '@' &&
				       !char.IsLetter(text[i]) &&
				       text[i] != '_')
				{
					i++;
				}
				AddRun(inlines, text.Substring(plainStart, i - plainStart), null, background);
			}
		}

		private static void AppendXmlRuns(InlineCollection inlines, string text, Brush background)
		{
			int len = text.Length;
			int i = 0;

			while (i < len)
			{
				if (text[i] == '<')
				{
					// XML comment
					if (i + 3 < len && text[i + 1] == '!' && text[i + 2] == '-' && text[i + 3] == '-')
					{
						int endComment = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
						int end = endComment >= 0 ? endComment + 3 : len;
						AddRun(inlines, text.Substring(i, end - i), CommentBrush, background);
						i = end;
						continue;
					}

					// Tag start and name
					int start = i;
					i++;
					if (i < len && (text[i] == '/' || text[i] == '?')) i++;
					while (i < len && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == ':' || text[i] == '-' || text[i] == '.'))
					{
						i++;
					}
					AddRun(inlines, text.Substring(start, i - start), XmlTagBrush, background);

					// Attributes inside tag until '>'
					while (i < len && text[i] != '>')
					{
						if (text[i] == '"' || text[i] == '\'')
						{
							char q = text[i];
							int sStart = i++;
							while (i < len && text[i] != q) i++;
							if (i < len) i++;
							AddRun(inlines, text.Substring(sStart, i - sStart), StringBrush, background);
						}
						else if (char.IsLetter(text[i]) || text[i] == '_')
						{
							int aStart = i++;
							while (i < len && (char.IsLetterOrDigit(text[i]) || text[i] == ':' || text[i] == '-' || text[i] == '_')) i++;
							AddRun(inlines, text.Substring(aStart, i - aStart), XmlAttrBrush, background);
						}
						else if (text[i] == '/' && i + 1 < len && text[i + 1] == '>')
						{
							AddRun(inlines, "/>", XmlTagBrush, background);
							i += 2;
							break;
						}
						else
						{
							AddRun(inlines, text[i].ToString(), null, background);
							i++;
						}
					}

					if (i < len && text[i] == '>')
					{
						AddRun(inlines, ">", XmlTagBrush, background);
						i++;
					}
					continue;
				}

				int plainStart = i;
				while (i < len && text[i] != '<') i++;
				AddRun(inlines, text.Substring(plainStart, i - plainStart), null, background);
			}
		}

		private static void AddRun(InlineCollection inlines, string text, Brush foreground, Brush background)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}

			var run = new Run(text);
			if (foreground != null)
			{
				run.Foreground = foreground;
			}
			if (background != null)
			{
				run.Background = background;
			}
			inlines.Add(run);
		}
	}
}
