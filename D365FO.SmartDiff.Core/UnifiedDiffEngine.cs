using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace D365FO.SmartDiff.Core
{
    public enum DiffLineKind
    {
        Context = 0,
        Added = 1,
        Removed = 2
    }

    /// <summary>
    /// Represents a span inside a single diff line for intra-line (word/character) change highlighting.
    /// </summary>
    public sealed class DiffInlineSegment
    {
        public string Text { get; set; }
        public bool IsHighlighted { get; set; }
    }

    public sealed class DiffLine
    {
        public DiffLineKind Kind { get; set; }
        public int? OldLineNumber { get; set; }
        public int? NewLineNumber { get; set; }
        public string Text { get; set; }

        /// <summary>
        /// Optional intra-line segments populated when a Removed line pairs with an Added line.
        /// </summary>
        public List<DiffInlineSegment> InlineSegments { get; set; }

        /// <summary>
        /// Optional resolved D365 label hint for @Model:LabelId references on this line.
        /// </summary>
        public string LabelHint { get; set; }
    }

    /// <summary>
    /// Aligned left/right row for Side-by-Side (Split) diff rendering.
    /// </summary>
    public sealed class SplitDiffRow
    {
        public DiffLine LeftLine { get; set; }
        public DiffLine RightLine { get; set; }
    }

    /// <summary>
    /// Represents a GitHub-style diff hunk or a collapsible unchanged-lines gap between hunks.
    /// </summary>
    public sealed class DiffHunk
    {
        public bool IsCollapsedGap { get; set; }
        public int OldStartLine { get; set; }
        public int OldLineCount { get; set; }
        public int NewStartLine { get; set; }
        public int NewLineCount { get; set; }
        public string HeaderContext { get; set; }
        public List<DiffLine> Lines { get; set; } = new List<DiffLine>();
        public List<SplitDiffRow> SplitRows { get; set; } = new List<SplitDiffRow>();

        public string HunkHeaderText
        {
            get
            {
                if (IsCollapsedGap)
                {
                    return D365Localization.Format("CollapsedGapFormat",
                        Lines.Count,
                        OldStartLine,
                        OldStartLine + Math.Max(0, Lines.Count - 1));
                }

                string suffix = string.IsNullOrWhiteSpace(HeaderContext) ? string.Empty : ("  " + HeaderContext);
                return string.Format("@@ -{0},{1} +{2},{3} @@{4}",
                    OldStartLine, OldLineCount, NewStartLine, NewLineCount, suffix);
            }
        }
    }

    public sealed class UnifiedDiffResult
    {
        public int AddedLines { get; set; }
        public int RemovedLines { get; set; }
        public List<DiffHunk> Hunks { get; set; } = new List<DiffHunk>();
        public bool HasChanges { get { return AddedLines > 0 || RemovedLines > 0; } }
    }

    /// <summary>
    /// Memory-optimized Myers O((N+M)D) line diff engine producing GitHub-style hunks with:
    /// - Compact O(D^2 / 2) diagonal trace storage (instead of full 2*max+1 arrays per step)
    /// - Configurable context folding and expandable gaps
    /// - Ignore-whitespace comparison mode (while preserving original display text)
    /// - Intra-line token-level change highlighting
    /// - Pre-aligned Split (Side-by-Side) rows
    /// </summary>
    public static class UnifiedDiffEngine
    {
        /// <summary>
        /// Computes a GitHub-style unified and split diff with context folding, optional ignore-whitespace,
        /// and intra-line word diff highlighting.
        /// Pass contextLines &lt; 0 to disable folding (show full file).
        /// </summary>
        public static UnifiedDiffResult ComputeDiff(
            string oldText,
            string newText,
            int contextLines = 3,
            bool ignoreWhitespace = false,
            bool computeInlineDiffs = true)
        {
            string[] oldLines = SplitLines(oldText);
            string[] newLines = SplitLines(newText);

            string[] oldKeys = ignoreWhitespace ? BuildWhitespaceNormalizedKeys(oldLines) : oldLines;
            string[] newKeys = ignoreWhitespace ? BuildWhitespaceNormalizedKeys(newLines) : newLines;

            var allDiffLines = ComputeMyersDiffLines(oldLines, oldKeys, newLines, newKeys);

            int added = 0;
            int removed = 0;
            foreach (var line in allDiffLines)
            {
                if (line.Kind == DiffLineKind.Added) added++;
                else if (line.Kind == DiffLineKind.Removed) removed++;
            }

            var result = new UnifiedDiffResult
            {
                AddedLines = added,
                RemovedLines = removed
            };

            if (allDiffLines.Count == 0 || (added == 0 && removed == 0))
            {
                return result;
            }

            if (contextLines < 0)
            {
                result.Hunks.Add(BuildHunk(allDiffLines, 0, allDiffLines.Count, oldLines, computeInlineDiffs));
                return result;
            }

            // Identify indices of changed lines
            var changedIndices = new List<int>();
            for (int i = 0; i < allDiffLines.Count; i++)
            {
                if (allDiffLines[i].Kind != DiffLineKind.Context)
                {
                    changedIndices.Add(i);
                }
            }

            // Build merged [start, end) ranges including contextLines around each change
            var ranges = new List<Tuple<int, int>>();
            foreach (int idx in changedIndices)
            {
                int start = Math.Max(0, idx - contextLines);
                int end = Math.Min(allDiffLines.Count, idx + contextLines + 1);
                if (ranges.Count > 0 && start <= ranges[ranges.Count - 1].Item2 + 1)
                {
                    var prev = ranges[ranges.Count - 1];
                    ranges[ranges.Count - 1] = Tuple.Create(prev.Item1, Math.Max(prev.Item2, end));
                }
                else
                {
                    ranges.Add(Tuple.Create(start, end));
                }
            }

            int cursor = 0;
            foreach (var range in ranges)
            {
                if (range.Item1 > cursor)
                {
                    var gapLines = allDiffLines.GetRange(cursor, range.Item1 - cursor);
                    result.Hunks.Add(BuildCollapsedGapHunk(gapLines));
                }

                result.Hunks.Add(BuildHunk(allDiffLines, range.Item1, range.Item2, oldLines, computeInlineDiffs));
                cursor = range.Item2;
            }

            if (cursor < allDiffLines.Count)
            {
                var trailingGap = allDiffLines.GetRange(cursor, allDiffLines.Count - cursor);
                result.Hunks.Add(BuildCollapsedGapHunk(trailingGap));
            }

            return result;
        }

        private static DiffHunk BuildCollapsedGapHunk(List<DiffLine> gapLines)
        {
            var splitRows = new List<SplitDiffRow>(gapLines.Count);
            foreach (var l in gapLines)
            {
                splitRows.Add(new SplitDiffRow { LeftLine = l, RightLine = l });
            }

            return new DiffHunk
            {
                IsCollapsedGap = true,
                OldStartLine = gapLines[0].OldLineNumber ?? 1,
                OldLineCount = gapLines.Count,
                NewStartLine = gapLines[0].NewLineNumber ?? 1,
                NewLineCount = gapLines.Count,
                Lines = gapLines,
                SplitRows = splitRows
            };
        }

        private static DiffHunk BuildHunk(List<DiffLine> allLines, int start, int end, string[] oldLines, bool computeInlineDiffs)
        {
            var slice = allLines.GetRange(start, end - start);
            int oldStart = slice.FirstOrDefault(l => l.OldLineNumber.HasValue)?.OldLineNumber ?? 1;
            int newStart = slice.FirstOrDefault(l => l.NewLineNumber.HasValue)?.NewLineNumber ?? 1;
            int oldCount = slice.Count(l => l.Kind != DiffLineKind.Added);
            int newCount = slice.Count(l => l.Kind != DiffLineKind.Removed);

            string headerContext = FindNearestMethodContext(oldLines, oldStart - 1);
            var splitRows = BuildSplitRowsAndInlineDiffs(slice, computeInlineDiffs);

            return new DiffHunk
            {
                IsCollapsedGap = false,
                OldStartLine = oldStart,
                OldLineCount = oldCount,
                NewStartLine = newStart,
                NewLineCount = newCount,
                HeaderContext = headerContext,
                Lines = slice,
                SplitRows = splitRows
            };
        }

        private static List<SplitDiffRow> BuildSplitRowsAndInlineDiffs(List<DiffLine> slice, bool computeInlineDiffs)
        {
            var rows = new List<SplitDiffRow>(slice.Count);
            int i = 0;

            while (i < slice.Count)
            {
                if (slice[i].Kind == DiffLineKind.Context)
                {
                    rows.Add(new SplitDiffRow { LeftLine = slice[i], RightLine = slice[i] });
                    i++;
                    continue;
                }

                // Collect consecutive Removed lines followed by consecutive Added lines
                var removedBlock = new List<DiffLine>();
                while (i < slice.Count && slice[i].Kind == DiffLineKind.Removed)
                {
                    removedBlock.Add(slice[i]);
                    i++;
                }

                var addedBlock = new List<DiffLine>();
                while (i < slice.Count && slice[i].Kind == DiffLineKind.Added)
                {
                    addedBlock.Add(slice[i]);
                    i++;
                }

                int pairCount = Math.Min(removedBlock.Count, addedBlock.Count);
                if (computeInlineDiffs && pairCount > 0)
                {
                    for (int p = 0; p < pairCount; p++)
                    {
                        ComputeIntraLineDiff(removedBlock[p], addedBlock[p]);
                    }
                }

                int maxCount = Math.Max(removedBlock.Count, addedBlock.Count);
                for (int r = 0; r < maxCount; r++)
                {
                    rows.Add(new SplitDiffRow
                    {
                        LeftLine = r < removedBlock.Count ? removedBlock[r] : null,
                        RightLine = r < addedBlock.Count ? addedBlock[r] : null
                    });
                }
            }

            return rows;
        }

        /// <summary>
        /// Computes token-level intra-line segments between a paired Removed line and Added line.
        /// </summary>
        internal static void ComputeIntraLineDiff(DiffLine removedLine, DiffLine addedLine)
        {
            if (removedLine == null || addedLine == null)
            {
                return;
            }

            string left = removedLine.Text ?? string.Empty;
            string right = addedLine.Text ?? string.Empty;

            // Avoid expensive token diff on gigantic minified lines
            if (left.Length > 1000 || right.Length > 1000)
            {
                return;
            }

            var leftTokens = TokenizeLine(left);
            var rightTokens = TokenizeLine(right);
            if (leftTokens.Count == 0 || rightTokens.Count == 0 || leftTokens.Count + rightTokens.Count > 240)
            {
                return;
            }

            // Trim common prefix & suffix tokens first
            int prefix = 0;
            while (prefix < leftTokens.Count && prefix < rightTokens.Count &&
                   string.Equals(leftTokens[prefix], rightTokens[prefix], StringComparison.Ordinal))
            {
                prefix++;
            }

            int suffix = 0;
            while (suffix < leftTokens.Count - prefix && suffix < rightTokens.Count - prefix &&
                   string.Equals(leftTokens[leftTokens.Count - 1 - suffix], rightTokens[rightTokens.Count - 1 - suffix], StringComparison.Ordinal))
            {
                suffix++;
            }

            int midL = leftTokens.Count - prefix - suffix;
            int midR = rightTokens.Count - prefix - suffix;

            // Compute LCS on the middle tokens for exact word highlighting
            bool[] leftCommon = new bool[leftTokens.Count];
            bool[] rightCommon = new bool[rightTokens.Count];

            for (int i = 0; i < prefix; i++)
            {
                leftCommon[i] = true;
                rightCommon[i] = true;
            }
            for (int s = 0; s < suffix; s++)
            {
                leftCommon[leftTokens.Count - 1 - s] = true;
                rightCommon[rightTokens.Count - 1 - s] = true;
            }

            if (midL > 0 && midR > 0 && midL * midR <= 16000)
            {
                int[,] dp = new int[midL + 1, midR + 1];
                for (int i = midL - 1; i >= 0; i--)
                {
                    for (int j = midR - 1; j >= 0; j--)
                    {
                        if (string.Equals(leftTokens[prefix + i], rightTokens[prefix + j], StringComparison.Ordinal))
                        {
                            dp[i, j] = dp[i + 1, j + 1] + 1;
                        }
                        else
                        {
                            dp[i, j] = dp[i + 1, j] >= dp[i, j + 1] ? dp[i + 1, j] : dp[i, j + 1];
                        }
                    }
                }

                int ci = 0;
                int cj = 0;
                while (ci < midL && cj < midR)
                {
                    if (string.Equals(leftTokens[prefix + ci], rightTokens[prefix + cj], StringComparison.Ordinal))
                    {
                        leftCommon[prefix + ci] = true;
                        rightCommon[prefix + cj] = true;
                        ci++;
                        cj++;
                    }
                    else if (dp[ci + 1, cj] >= dp[ci, cj + 1])
                    {
                        ci++;
                    }
                    else
                    {
                        cj++;
                    }
                }
            }

            // Only attach intra-line highlights if the two lines share enough similarity (>= 20% common chars)
            int commonChars = 0;
            for (int i = 0; i < leftTokens.Count; i++)
            {
                if (leftCommon[i]) commonChars += leftTokens[i].Length;
            }

            int totalChars = Math.Max(1, Math.Max(left.Length, right.Length));
            if (commonChars * 5 < totalChars)
            {
                return;
            }

            removedLine.InlineSegments = BuildMergedSegments(leftTokens, leftCommon);
            addedLine.InlineSegments = BuildMergedSegments(rightTokens, rightCommon);
        }

        private static List<DiffInlineSegment> BuildMergedSegments(List<string> tokens, bool[] isCommon)
        {
            var segments = new List<DiffInlineSegment>();
            var sb = new StringBuilder();
            bool currentHighlighted = !isCommon[0];

            for (int i = 0; i < tokens.Count; i++)
            {
                bool highlighted = !isCommon[i];
                if (highlighted != currentHighlighted && sb.Length > 0)
                {
                    segments.Add(new DiffInlineSegment { Text = sb.ToString(), IsHighlighted = currentHighlighted });
                    sb.Clear();
                    currentHighlighted = highlighted;
                }
                sb.Append(tokens[i]);
            }

            if (sb.Length > 0)
            {
                segments.Add(new DiffInlineSegment { Text = sb.ToString(), IsHighlighted = currentHighlighted });
            }

            return segments;
        }

        private static List<string> TokenizeLine(string line)
        {
            var tokens = new List<string>();
            int i = 0;
            while (i < line.Length)
            {
                char c = line[i];
                if (char.IsWhiteSpace(c))
                {
                    int start = i;
                    while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                    tokens.Add(line.Substring(start, i - start));
                }
                else if (char.IsLetterOrDigit(c) || c == '_' || c == '@')
                {
                    int start = i;
                    i++;
                    while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                    tokens.Add(line.Substring(start, i - start));
                }
                else
                {
                    tokens.Add(c.ToString());
                    i++;
                }
            }
            return tokens;
        }

        private static string FindNearestMethodContext(string[] lines, int beforeIndex)
        {
            if (lines == null || lines.Length == 0 || beforeIndex <= 0)
            {
                return string.Empty;
            }

            int idx = Math.Min(beforeIndex, lines.Length - 1);
            for (int i = idx; i >= 0; i--)
            {
                string raw = lines[i];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string trimmed = raw.Trim();
                if (trimmed.StartsWith("// [Method]", StringComparison.Ordinal) ||
                    trimmed.StartsWith("// [Declaration]", StringComparison.Ordinal) ||
                    (trimmed.StartsWith("// [", StringComparison.Ordinal) && trimmed.Contains("-> Method]")))
                {
                    return trimmed.Substring(3).Trim();
                }

                if (LooksLikeXppMethodOrClassHeader(raw, trimmed))
                {
                    return trimmed.Length > 100 ? trimmed.Substring(0, 97) + "..." : trimmed;
                }
            }

            return string.Empty;
        }

        private static bool LooksLikeXppMethodOrClassHeader(string rawLine, string trimmed)
        {
            if (trimmed.StartsWith("//", StringComparison.Ordinal) ||
                trimmed.StartsWith("/*", StringComparison.Ordinal) ||
                trimmed.StartsWith("*", StringComparison.Ordinal) ||
                trimmed.StartsWith("[", StringComparison.Ordinal) ||
                trimmed.StartsWith("#", StringComparison.Ordinal) ||
                trimmed.StartsWith("{", StringComparison.Ordinal) ||
                trimmed.StartsWith("}", StringComparison.Ordinal) ||
                trimmed.EndsWith(";", StringComparison.Ordinal))
            {
                return false;
            }

            int leadingSpaces = 0;
            while (leadingSpaces < rawLine.Length && rawLine[leadingSpaces] == ' ')
            {
                leadingSpaces++;
            }

            // Class or interface declaration at root or nested form scope (0, 4, or 8 spaces)
            if (leadingSpaces <= 8 &&
                (trimmed.StartsWith("class ", StringComparison.Ordinal) ||
                 trimmed.StartsWith("interface ", StringComparison.Ordinal) ||
                 trimmed.Contains(" class ") ||
                 trimmed.Contains(" interface ")))
            {
                return true;
            }

            // Method signature at class/datasource/control member level (typically 4, 8, or 12 spaces)
            if (leadingSpaces >= 4 && leadingSpaces <= 12)
            {
                int parenIdx = trimmed.IndexOf('(');
                if (parenIdx > 0)
                {
                    string beforeParen = trimmed.Substring(0, parenIdx).Trim();
                    // Exclude control-flow keywords and assignments
                    if (beforeParen.IndexOf('=') >= 0 ||
                        beforeParen.IndexOf('.') >= 0 ||
                        beforeParen.IndexOf(':') >= 0)
                    {
                        return false;
                    }

                    string[] tokens = beforeParen.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length >= 2)
                    {
                        string first = tokens[0];
                        if (!string.Equals(first, "if", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "else", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "while", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "for", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "switch", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "catch", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "return", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "throw", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "new", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(first, "select", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string[] SplitLines(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new string[0];
            }

            string normalized = text.Replace("\r\n", "\n").Replace("\r", "\n");
            return normalized.Split('\n');
        }

        private static string[] BuildWhitespaceNormalizedKeys(string[] lines)
        {
            var keys = new string[lines.Length];
            var sb = new StringBuilder();

            for (int idx = 0; idx < lines.Length; idx++)
            {
                string line = lines[idx] ?? string.Empty;
                sb.Clear();
                bool inSpace = false;
                string trimmed = line.Trim();
                for (int i = 0; i < trimmed.Length; i++)
                {
                    char c = trimmed[i];
                    if (char.IsWhiteSpace(c))
                    {
                        if (!inSpace)
                        {
                            sb.Append(' ');
                            inSpace = true;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                        inSpace = false;
                    }
                }
                keys[idx] = sb.ToString();
            }

            return keys;
        }

        /// <summary>
        /// Myers shortest edit script algorithm with common prefix/suffix trimming and compact trace snapshots.
        /// </summary>
        private static List<DiffLine> ComputeMyersDiffLines(string[] aDisplay, string[] aKey, string[] bDisplay, string[] bKey)
        {
            int n = aDisplay.Length;
            int m = bDisplay.Length;

            // Trim common prefix and suffix to shrink DP search space dramatically on large files
            int prefix = 0;
            while (prefix < n && prefix < m && string.Equals(aKey[prefix], bKey[prefix], StringComparison.Ordinal))
            {
                prefix++;
            }

            int suffix = 0;
            while (suffix < (n - prefix) && suffix < (m - prefix) &&
                   string.Equals(aKey[n - 1 - suffix], bKey[m - 1 - suffix], StringComparison.Ordinal))
            {
                suffix++;
            }

            var result = new List<DiffLine>(Math.Max(n, m) + 16);

            // Emit common prefix (show new-side text when ignore-whitespace matched differently indented lines)
            for (int i = 0; i < prefix; i++)
            {
                result.Add(new DiffLine
                {
                    Kind = DiffLineKind.Context,
                    OldLineNumber = i + 1,
                    NewLineNumber = i + 1,
                    Text = bDisplay[i]
                });
            }

            int midN = n - prefix - suffix;
            int midM = m - prefix - suffix;

            if (midN == 0 && midM > 0)
            {
                for (int j = 0; j < midM; j++)
                {
                    result.Add(new DiffLine
                    {
                        Kind = DiffLineKind.Added,
                        OldLineNumber = null,
                        NewLineNumber = prefix + j + 1,
                        Text = bDisplay[prefix + j]
                    });
                }
            }
            else if (midM == 0 && midN > 0)
            {
                for (int i = 0; i < midN; i++)
                {
                    result.Add(new DiffLine
                    {
                        Kind = DiffLineKind.Removed,
                        OldLineNumber = prefix + i + 1,
                        NewLineNumber = null,
                        Text = aDisplay[prefix + i]
                    });
                }
            }
            else if (midN > 0 && midM > 0)
            {
                var midDiff = ComputeMyersMiddle(aDisplay, aKey, prefix, midN, bDisplay, bKey, prefix, midM);
                result.AddRange(midDiff);
            }

            // Emit common suffix
            for (int s = 0; s < suffix; s++)
            {
                int oldIdx = n - suffix + s;
                int newIdx = m - suffix + s;
                result.Add(new DiffLine
                {
                    Kind = DiffLineKind.Context,
                    OldLineNumber = oldIdx + 1,
                    NewLineNumber = newIdx + 1,
                    Text = bDisplay[newIdx]
                });
            }

            return result;
        }

        private static List<DiffLine> ComputeMyersMiddle(
            string[] aDisplay, string[] aKey, int aOffset, int n,
            string[] bDisplay, string[] bKey, int bOffset, int m)
        {
            int max = n + m;

            // Safety cap for extreme giant completely-rewritten files (> 12,000 changed lines)
            if (max > 12000)
            {
                var fallback = new List<DiffLine>(n + m);
                for (int i = 0; i < n; i++)
                {
                    fallback.Add(new DiffLine { Kind = DiffLineKind.Removed, OldLineNumber = aOffset + i + 1, Text = aDisplay[aOffset + i] });
                }
                for (int j = 0; j < m; j++)
                {
                    fallback.Add(new DiffLine { Kind = DiffLineKind.Added, NewLineNumber = bOffset + j + 1, Text = bDisplay[bOffset + j] });
                }
                return fallback;
            }

            int vSize = 2 * max + 1;
            int offset = max;
            var v = new int[vSize];

            // Compact diagonal trace: at step d, only diagonals k in [-d, d] with step 2 (d+1 values) are active.
            // Storing (d + 1) ints instead of (2*max + 1) ints reduces memory consumption by 10x-20x on large files.
            var compactTrace = new List<int[]>();

            for (int d = 0; d <= max; d++)
            {
                // Save the state of v before step d (active diagonals from step d-1 live in [-(d-1)..(d-1)]).
                // For d == 0, save a single 0 entry; for d > 0, save the d active diagonals of step d-1.
                if (d == 0)
                {
                    compactTrace.Add(new int[] { 0 });
                }
                else
                {
                    var prevSlice = new int[d];
                    int prevD = d - 1;
                    for (int idx = 0; idx < d; idx++)
                    {
                        int pk = -prevD + 2 * idx;
                        prevSlice[idx] = v[offset + pk];
                    }
                    compactTrace.Add(prevSlice);
                }

                for (int k = -d; k <= d; k += 2)
                {
                    int x;
                    if (k == -d || (k != d && v[offset + k - 1] < v[offset + k + 1]))
                    {
                        x = v[offset + k + 1];
                    }
                    else
                    {
                        x = v[offset + k - 1] + 1;
                    }

                    int y = x - k;
                    while (x < n && y < m && string.Equals(aKey[aOffset + x], bKey[bOffset + y], StringComparison.Ordinal))
                    {
                        x++;
                        y++;
                    }

                    v[offset + k] = x;

                    if (x >= n && y >= m)
                    {
                        return BacktrackCompactMyers(compactTrace, aDisplay, aOffset, n, bDisplay, bOffset, m);
                    }
                }
            }

            return new List<DiffLine>();
        }

        private static int ReadCompactDiagonal(int[] prevSlice, int prevD, int k)
        {
            if (prevD < 0)
            {
                return 0;
            }

            int idx = (k + prevD) >> 1;
            if (idx < 0 || idx >= prevSlice.Length)
            {
                return 0;
            }
            return prevSlice[idx];
        }

        private static List<DiffLine> BacktrackCompactMyers(
            List<int[]> compactTrace,
            string[] aDisplay,
            int aOffset,
            int n,
            string[] bDisplay,
            int bOffset,
            int m)
        {
            var reversed = new List<DiffLine>(n + m);
            int x = n;
            int y = m;

            for (int d = compactTrace.Count - 1; d >= 0; d--)
            {
                int[] prevSlice = compactTrace[d];
                int prevD = d - 1;
                int k = x - y;

                int prevK;
                if (d == 0)
                {
                    prevK = 0;
                }
                else if (k == -d || (k != d && ReadCompactDiagonal(prevSlice, prevD, k - 1) < ReadCompactDiagonal(prevSlice, prevD, k + 1)))
                {
                    prevK = k + 1;
                }
                else
                {
                    prevK = k - 1;
                }

                int prevX = d == 0 ? 0 : ReadCompactDiagonal(prevSlice, prevD, prevK);
                int prevY = prevX - prevK;

                while (x > prevX && y > prevY)
                {
                    x--;
                    y--;
                    reversed.Add(new DiffLine
                    {
                        Kind = DiffLineKind.Context,
                        OldLineNumber = aOffset + x + 1,
                        NewLineNumber = bOffset + y + 1,
                        Text = bDisplay[bOffset + y]
                    });
                }

                if (d > 0)
                {
                    if (x == prevX)
                    {
                        y--;
                        reversed.Add(new DiffLine
                        {
                            Kind = DiffLineKind.Added,
                            OldLineNumber = null,
                            NewLineNumber = bOffset + y + 1,
                            Text = bDisplay[bOffset + y]
                        });
                    }
                    else
                    {
                        x--;
                        reversed.Add(new DiffLine
                        {
                            Kind = DiffLineKind.Removed,
                            OldLineNumber = aOffset + x + 1,
                            NewLineNumber = null,
                            Text = aDisplay[aOffset + x]
                        });
                    }
                }
            }

            reversed.Reverse();
            return reversed;
        }
    }
}
