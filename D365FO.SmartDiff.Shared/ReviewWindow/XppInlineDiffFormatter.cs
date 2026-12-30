using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using D365FO.SmartDiff.Core;

namespace D365FO.SmartDiff.ReviewWindow
{
	/// <summary>
	/// High-performance WPF attached behavior that renders intra-line word diff highlights,
	/// lightweight X++ / XML syntax coloring, and inline D365 Label hints onto a <see cref="TextBlock"/>.
	/// </summary>
	public static class XppInlineDiffFormatter
	{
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

		// Theme-safe frozen brushes (readable across VS Light, Dark, and Blue themes)
		private static readonly Brush AddedWordBg = CreateFrozenBrush(0x5A, 0x2E, 0xA0, 0x43);
		private static readonly Brush RemovedWordBg = CreateFrozenBrush(0x5A, 0xF8, 0x51, 0x49);
		private static readonly Brush KeywordBrush = CreateFrozenBrush(0xFF, 0x4E, 0x94, 0xCE);
		private static readonly Brush CommentBrush = CreateFrozenBrush(0xFF, 0x6A, 0x99, 0x55);
		private static readonly Brush StringBrush = CreateFrozenBrush(0xFF, 0xC9, 0x7A, 0x52);
		private static readonly Brush LabelTokenBrush = CreateFrozenBrush(0xFF, 0x2B, 0x91, 0xAF);
		private static readonly Brush XmlTagBrush = CreateFrozenBrush(0xFF, 0x4E, 0x94, 0xCE);
		private static readonly Brush XmlAttrBrush = CreateFrozenBrush(0xFF, 0x2B, 0x91, 0xAF);
		private static readonly Brush LabelHintBrush = CreateFrozenBrush(0xB0, 0x80, 0x80, 0x80);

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
					AppendSyntaxColoredRuns(tb.Inlines, seg.Text, line.IsRawXml, segBg);
				}
			}
			else
			{
				AppendSyntaxColoredRuns(tb.Inlines, fullText, line.IsRawXml, null);
			}

			if (!string.IsNullOrWhiteSpace(line.LabelHint))
			{
				var hintRun = new Run("   // " + line.LabelHint)
				{
					Foreground = LabelHintBrush,
					FontStyle = FontStyles.Italic
				};
				tb.Inlines.Add(hintRun);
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
