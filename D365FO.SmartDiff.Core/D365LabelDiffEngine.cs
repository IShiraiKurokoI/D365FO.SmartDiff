using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace D365FO.SmartDiff.Core
{
    public sealed class D365LabelEntry
    {
        public string LabelId { get; set; }
        public string Text { get; set; }
        public string Comment { get; set; }
    }

    public sealed class D365LabelEntryChange
    {
        public string LabelId { get; set; }
        public string OldText { get; set; }
        public string NewText { get; set; }
        public string OldComment { get; set; }
        public string NewComment { get; set; }
        public MetadataChangeKind ChangeKind { get; set; }
    }

    public sealed class D365MissingLabelTranslation
    {
        public string LabelId { get; set; }
        public string SourceCulture { get; set; }
        public List<string> MissingCultures { get; set; } = new List<string>();
    }

    /// <summary>
    /// Key-aligned structured diff and optional cross-culture missing-translation analyzer
    /// for Dynamics 365 F&amp;O <c>.label.txt</c> files.
    /// </summary>
    public static class D365LabelDiffEngine
    {
        private static readonly Regex LabelFileNameRegex = new Regex(
            @"^(?<id>.+?)\.(?<culture>[A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,8})*)\.label\.txt$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsLabelTxtFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            return path.TrimEnd().EndsWith(".label.txt", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Parses a D365 label file path such as <c>MyModel.en-US.label.txt</c> into LabelFileId and Culture.
        /// </summary>
        public static bool TryParseLabelFileInfo(string path, out string labelFileId, out string culture)
        {
            labelFileId = string.Empty;
            culture = string.Empty;

            if (!IsLabelTxtFile(path))
            {
                return false;
            }

            string fileName;
            try
            {
                fileName = Path.GetFileName(path);
            }
            catch (ArgumentException)
            {
                int idx = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
                fileName = idx >= 0 ? path.Substring(idx + 1) : path;
            }

            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            Match m = LabelFileNameRegex.Match(fileName);
            if (m.Success)
            {
                labelFileId = m.Groups["id"].Value;
                culture = m.Groups["culture"].Value;
                return !string.IsNullOrWhiteSpace(labelFileId);
            }

            // Fallback: strip .label.txt suffix
            labelFileId = fileName.Substring(0, fileName.Length - ".label.txt".Length);
            return !string.IsNullOrWhiteSpace(labelFileId);
        }

        /// <summary>
        /// Parses a D365 F&amp;O <c>.label.txt</c> file into an ordered, case-insensitive map of LabelId -&gt; Entry (text + comment).
        /// Matches Microsoft LabelEditor format where entry comments appear on the line immediately following <c>LabelId=Text</c>
        /// prefixed with <c> ;</c> or <c>;</c>.
        /// </summary>
        public static Dictionary<string, D365LabelEntry> ParseEntries(string content)
        {
            var entries = new Dictionary<string, D365LabelEntry>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(content))
            {
                return entries;
            }

            D365LabelEntry lastEntry = null;
            using (var reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0)
                    {
                        lastEntry = null;
                        continue;
                    }

                    // Comment line associated with the immediately preceding label entry
                    if (line[0] == ';' || (line.Length >= 2 && line[0] == ' ' && line[1] == ';'))
                    {
                        if (lastEntry != null)
                        {
                            string commentText = line.TrimStart(' ', ';').Trim();
                            if (!string.IsNullOrEmpty(commentText))
                            {
                                lastEntry.Comment = string.IsNullOrEmpty(lastEntry.Comment)
                                    ? commentText
                                    : (lastEntry.Comment + " " + commentText);
                            }
                        }
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        lastEntry = null;
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    if (string.IsNullOrEmpty(key))
                    {
                        lastEntry = null;
                        continue;
                    }

                    string val = line.Substring(eq + 1);
                    var entry = new D365LabelEntry
                    {
                        LabelId = key,
                        Text = val,
                        Comment = string.Empty
                    };
                    entries[key] = entry;
                    lastEntry = entry;
                }
            }

            return entries;
        }

        /// <summary>
        /// Computes order-independent structured label changes between left (base) and right (new) <c>.label.txt</c> contents.
        /// </summary>
        public static List<D365LabelEntryChange> ComputeLabelChanges(string leftContent, string rightContent)
        {
            var left = ParseEntries(leftContent);
            var right = ParseEntries(rightContent);

            var allKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in left.Keys) allKeys.Add(k);
            foreach (string k in right.Keys) allKeys.Add(k);

            var changes = new List<D365LabelEntryChange>();
            foreach (string key in allKeys)
            {
                bool hasLeft = left.TryGetValue(key, out D365LabelEntry leftEntry);
                bool hasRight = right.TryGetValue(key, out D365LabelEntry rightEntry);

                if (!hasLeft && hasRight)
                {
                    changes.Add(new D365LabelEntryChange
                    {
                        LabelId = rightEntry.LabelId,
                        OldText = string.Empty,
                        NewText = rightEntry.Text ?? string.Empty,
                        OldComment = string.Empty,
                        NewComment = rightEntry.Comment ?? string.Empty,
                        ChangeKind = MetadataChangeKind.Added
                    });
                }
                else if (hasLeft && !hasRight)
                {
                    changes.Add(new D365LabelEntryChange
                    {
                        LabelId = leftEntry.LabelId,
                        OldText = leftEntry.Text ?? string.Empty,
                        NewText = string.Empty,
                        OldComment = leftEntry.Comment ?? string.Empty,
                        NewComment = string.Empty,
                        ChangeKind = MetadataChangeKind.Removed
                    });
                }
                else if (hasLeft && hasRight)
                {
                    string lt = leftEntry.Text ?? string.Empty;
                    string rt = rightEntry.Text ?? string.Empty;
                    string lc = leftEntry.Comment ?? string.Empty;
                    string rc = rightEntry.Comment ?? string.Empty;

                    if (!string.Equals(lt, rt, StringComparison.Ordinal) ||
                        !string.Equals(lc, rc, StringComparison.Ordinal))
                    {
                        changes.Add(new D365LabelEntryChange
                        {
                            LabelId = rightEntry.LabelId,
                            OldText = lt,
                            NewText = rt,
                            OldComment = lc,
                            NewComment = rc,
                            ChangeKind = MetadataChangeKind.Modified
                        });
                    }
                }
            }

            return changes;
        }

        /// <summary>
        /// Analyzes all <c>.label.txt</c> models in a review session and populates
        /// <see cref="D365ReviewFileModel.MissingLabelTranslations"/> when an Added or Modified label ID
        /// is missing in one or more sibling language files of the same LabelFileId.
        /// Discovers sibling cultures from both in-session models and adjacent local LabelResources folders on disk.
        /// </summary>
        public static void PopulateMissingTranslations(IList<D365ReviewFileModel> models)
        {
            if (models == null || models.Count == 0)
            {
                return;
            }

            var labelModels = models
                .Where(m => m != null && m.IsLabelFile && !string.IsNullOrWhiteSpace(m.LabelFileId) && !string.IsNullOrWhiteSpace(m.LabelCulture))
                .ToList();

            if (labelModels.Count == 0)
            {
                return;
            }

            foreach (var group in labelModels.GroupBy(m => m.LabelFileId, StringComparer.OrdinalIgnoreCase))
            {
                string fileId = group.Key;
                var cultureEntries = new Dictionary<string, Dictionary<string, D365LabelEntry>>(StringComparer.OrdinalIgnoreCase);

                // 1. Seed from sibling language files on disk (same LabelResources parent directory) if available locally
                foreach (var model in group)
                {
                    DiscoverDiskSiblingCultures(model.LocalWorkspaceFilePath, fileId, cultureEntries);
                }

                // 2. Overlay with in-session target (new) contents so newly added translations in this Shelveset/Pending Changes take priority
                foreach (var model in group)
                {
                    cultureEntries[model.LabelCulture] = ParseEntries(model.RawRightXml ?? model.PureRightCode ?? string.Empty);
                }

                if (cultureEntries.Count < 2)
                {
                    continue;
                }

                var allCultures = cultureEntries.Keys
                    .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var model in group)
                {
                    model.MissingLabelTranslations.Clear();
                    if (model.LabelChanges == null || model.LabelChanges.Count == 0)
                    {
                        continue;
                    }

                    foreach (var change in model.LabelChanges)
                    {
                        if (change.ChangeKind != MetadataChangeKind.Added && change.ChangeKind != MetadataChangeKind.Modified)
                        {
                            continue;
                        }

                        var missing = new List<string>();
                        foreach (string targetCulture in allCultures)
                        {
                            if (string.Equals(targetCulture, model.LabelCulture, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (!cultureEntries.TryGetValue(targetCulture, out var targetMap) ||
                                !targetMap.ContainsKey(change.LabelId))
                            {
                                missing.Add(targetCulture);
                            }
                        }

                        if (missing.Count > 0)
                        {
                            model.MissingLabelTranslations.Add(new D365MissingLabelTranslation
                            {
                                LabelId = change.LabelId,
                                SourceCulture = model.LabelCulture,
                                MissingCultures = missing
                            });
                        }
                    }
                }
            }
        }

        private static void DiscoverDiskSiblingCultures(
            string localWorkspaceFilePath,
            string expectedFileId,
            Dictionary<string, Dictionary<string, D365LabelEntry>> cultureEntries)
        {
            if (string.IsNullOrWhiteSpace(localWorkspaceFilePath))
            {
                return;
            }

            try
            {
                string cultureDir = Path.GetDirectoryName(localWorkspaceFilePath);
                if (string.IsNullOrEmpty(cultureDir))
                {
                    return;
                }

                // Typical D365 layout: ...\AxLabelFile\LabelResources\<culture>\<FileId>.<culture>.label.txt
                string labelResourcesRoot = Path.GetDirectoryName(cultureDir);
                if (string.IsNullOrEmpty(labelResourcesRoot) || !Directory.Exists(labelResourcesRoot))
                {
                    return;
                }

                foreach (string subDir in Directory.EnumerateDirectories(labelResourcesRoot))
                {
                    string folderCulture = Path.GetFileName(subDir);
                    if (string.IsNullOrWhiteSpace(folderCulture))
                    {
                        continue;
                    }

                    string candidate = Path.Combine(subDir, string.Format("{0}.{1}.label.txt", expectedFileId, folderCulture));
                    if (!File.Exists(candidate))
                    {
                        continue;
                    }

                    if (!cultureEntries.ContainsKey(folderCulture))
                    {
                        string content = File.ReadAllText(candidate);
                        cultureEntries[folderCulture] = ParseEntries(content);
                    }
                }
            }
            catch
            {
            }
        }
    }
}
