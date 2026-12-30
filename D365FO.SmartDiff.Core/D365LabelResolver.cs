using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Lightweight, cached resolver for Dynamics 365 F&amp;O label references:
    /// - Modern format: @LabelFileId:LabelName (e.g. @MyModel:CustomSales)
    /// - Legacy AX format: @SYS12345 (file prefix SYS, key @SYS12345)
    ///
    /// Resolves labels first from an optional in-session overlay (e.g. label files edited in the current
    /// Pending Changes / Shelveset) and then lazily from %SERVICEDRIVE%\AosService\PackagesLocalDirectory
    /// without hardcoding any paths.
    /// </summary>
    public static class D365LabelResolver
    {
        // Matches official Microsoft.Dynamics.Framework.Tools.LabelEditor.17.0.dll patterns:
        // - Modern: @<LabelFileId>:<LabelId> where LabelFileId is [a-zA-Z]\w*
        // - Legacy: @<3-char LabelFileId><digits> (case-insensitive, e.g. @SYS12345, @sys12345, @MCR100)
        private static readonly Regex LabelRefRegex = new Regex(
            @"(?<![A-Za-z0-9_])@(?<file>[A-Za-z]\w*):(?<id>[A-Za-z0-9_]+)|(?<![A-Za-z0-9_])@(?<legacyPrefix>[A-Za-z][A-Za-z0-9]{2})(?<legacyNum>\d+)\b",
            RegexOptions.Compiled);

        private static readonly ConcurrentDictionary<string, Dictionary<string, string>> DiskLabelCache =
            new ConcurrentDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, List<string>> DiskLabelFileIndex =
            new ConcurrentDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, Dictionary<string, string>> SessionOverlayCache =
            new ConcurrentDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static readonly object IndexLock = new object();
        private static string _indexedPackagesRoot;
        private static D365UiLanguage _indexedLanguage;
        private static bool _indexBuilt;

        /// <summary>
        /// Registers or updates label entries from an in-flight/edited .label.txt file (e.g. inside the current Shelveset or Pending Changes).
        /// </summary>
        public static void RegisterSessionLabelFileContent(string labelFileNameOrId, string labelTxtContent)
        {
            if (string.IsNullOrWhiteSpace(labelFileNameOrId) || string.IsNullOrEmpty(labelTxtContent))
            {
                return;
            }

            string fileId = ExtractLabelFileIdFromFileName(labelFileNameOrId);
            if (string.IsNullOrWhiteSpace(fileId))
            {
                return;
            }

            var parsed = ParseLabelTxt(labelTxtContent);
            if (parsed.Count > 0)
            {
                SessionOverlayCache[fileId] = parsed;
            }
        }

        /// <summary>
        /// Clears the per-session overlay labels (e.g. when starting a new review session).
        /// </summary>
        public static void ClearSessionOverlay()
        {
            SessionOverlayCache.Clear();
        }

        /// <summary>
        /// Clears all cached label indices (useful in unit tests or after label file rebuilds).
        /// </summary>
        public static void ClearAllCaches()
        {
            SessionOverlayCache.Clear();
            DiskLabelCache.Clear();
            DiskLabelFileIndex.Clear();
            lock (IndexLock)
            {
                _indexBuilt = false;
                _indexedPackagesRoot = null;
            }
        }

        /// <summary>
        /// Parses a D365 F&amp;O .label.txt file into a case-insensitive LabelId -> LabelText map,
        /// matching Microsoft.Dynamics.Framework.Tools.LabelEditor.17.0.dll format:
        /// comment lines start with ' ;' or ';', entries are 'LabelId=Text', and literal '\r'/'\n' are normalized.
        /// </summary>
        public static Dictionary<string, string> ParseLabelTxt(string content)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(content))
            {
                return map;
            }

            using (var reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == ';' || line[0] == ' ')
                    {
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1)
                        .Replace("\\r\\n", " ")
                        .Replace("\\n", " ")
                        .Replace("\\r", " ")
                        .Trim();
                    if (!string.IsNullOrEmpty(key))
                    {
                        map[key] = val;
                    }
                }
            }

            return map;
        }

        /// <summary>
        /// Attempts to resolve a single D365 label reference (e.g. "@MyModel:CustomSales" or "@SYS12345").
        /// </summary>
        public static bool TryResolve(string labelReference, out string resolvedText, string overridePackagesRoot = null)
        {
            resolvedText = null;
            if (string.IsNullOrWhiteSpace(labelReference))
            {
                return false;
            }

            string trimmed = labelReference.Trim();
            Match m = LabelRefRegex.Match(trimmed);
            if (!m.Success || m.Index != 0 || m.Length != trimmed.Length)
            {
                return false;
            }

            return TryResolveMatch(m, out resolvedText, overridePackagesRoot);
        }

        /// <summary>
        /// Scans a text string (code line or metadata value) for D365 label references and returns a compact hint string
        /// (e.g. '@MyModel:InvalidQty = "Invalid quantity"'). Returns empty string if no labels can be resolved.
        /// </summary>
        public static string BuildInlineLabelHint(string text, string overridePackagesRoot = null)
        {
            if (string.IsNullOrWhiteSpace(text) || text.IndexOf('@') < 0)
            {
                return string.Empty;
            }

            var matches = LabelRefRegex.Matches(text);
            if (matches.Count == 0)
            {
                return string.Empty;
            }

            var hints = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in matches)
            {
                string token = m.Value;
                if (!seen.Add(token))
                {
                    continue;
                }

                if (TryResolveMatch(m, out string resolved, overridePackagesRoot) && !string.IsNullOrWhiteSpace(resolved))
                {
                    hints.Add(string.Format("{0} = \"{1}\"", token, Truncate(resolved, 70)));
                    if (hints.Count >= 3)
                    {
                        break;
                    }
                }
            }

            return hints.Count > 0 ? string.Join("  |  ", hints) : string.Empty;
        }

        /// <summary>
        /// Populates <see cref="DiffLine.LabelHint"/> for all lines in a diff result that reference resolvable D365 labels.
        /// </summary>
        public static void EnrichDiffWithLabelHints(UnifiedDiffResult diff, string overridePackagesRoot = null)
        {
            if (diff == null || diff.Hunks == null)
            {
                return;
            }

            foreach (var hunk in diff.Hunks)
            {
                if (hunk.Lines == null)
                {
                    continue;
                }

                foreach (var line in hunk.Lines)
                {
                    if (line == null || string.IsNullOrWhiteSpace(line.Text) || line.Text.IndexOf('@') < 0)
                    {
                        continue;
                    }

                    string hint = BuildInlineLabelHint(line.Text, overridePackagesRoot);
                    if (!string.IsNullOrEmpty(hint))
                    {
                        line.LabelHint = hint;
                    }
                }
            }
        }

        private static bool TryResolveMatch(Match m, out string resolvedText, string overridePackagesRoot)
        {
            resolvedText = null;
            string fileId;
            string primaryKey;
            string altKey = null;

            if (m.Groups["file"].Success)
            {
                fileId = m.Groups["file"].Value;
                primaryKey = m.Groups["id"].Value;
                altKey = m.Value;
            }
            else
            {
                fileId = m.Groups["legacyPrefix"].Value;
                primaryKey = m.Value; // e.g. @SYS12345
                altKey = fileId + m.Groups["legacyNum"].Value;
            }

            // 1. Check in-session overlay (most recent edits in current Shelveset / Pending Changes)
            if (SessionOverlayCache.TryGetValue(fileId, out var sessionDict))
            {
                if (TryLookupKey(sessionDict, primaryKey, altKey, out resolvedText))
                {
                    return true;
                }
            }

            // 2. Check cached disk label file
            var diskDict = GetOrLoadDiskLabelFile(fileId, overridePackagesRoot);
            if (diskDict != null && TryLookupKey(diskDict, primaryKey, altKey, out resolvedText))
            {
                return true;
            }

            return false;
        }

        private static bool TryLookupKey(Dictionary<string, string> dict, string primaryKey, string altKey, out string value)
        {
            if (dict.TryGetValue(primaryKey, out value))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(altKey) && dict.TryGetValue(altKey, out value))
            {
                return true;
            }

            value = null;
            return false;
        }

        private static Dictionary<string, string> GetOrLoadDiskLabelFile(string fileId, string overridePackagesRoot)
        {
            string packagesRoot = !string.IsNullOrWhiteSpace(overridePackagesRoot)
                ? overridePackagesRoot
                : D365EnvironmentLocator.GetPackagesLocalDirectory();

            if (string.IsNullOrWhiteSpace(packagesRoot) || !Directory.Exists(packagesRoot))
            {
                return null;
            }

            EnsureDiskIndexBuilt(packagesRoot);

            if (DiskLabelCache.TryGetValue(fileId, out var cached))
            {
                return cached;
            }

            if (!DiskLabelFileIndex.TryGetValue(fileId, out List<string> filePaths) || filePaths == null || filePaths.Count == 0)
            {
                DiskLabelCache[fileId] = null;
                return null;
            }

            try
            {
                var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (string filePath in filePaths)
                {
                    if (!File.Exists(filePath))
                    {
                        continue;
                    }

                    string content = File.ReadAllText(filePath, Encoding.UTF8);
                    var parsed = ParseLabelTxt(content);
                    foreach (var kv in parsed)
                    {
                        if (!merged.ContainsKey(kv.Key))
                        {
                            merged[kv.Key] = kv.Value;
                        }
                    }

                    // Stop once en-US fallback has been merged (candidate list is capped at 3)
                    string parentDir = Path.GetFileName(Path.GetDirectoryName(filePath) ?? string.Empty);
                    if (string.Equals(parentDir, "en-US", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }

                var result = merged.Count > 0 ? merged : null;
                DiskLabelCache[fileId] = result;
                return result;
            }
            catch
            {
                DiskLabelCache[fileId] = null;
                return null;
            }
        }

        private static void EnsureDiskIndexBuilt(string packagesRoot)
        {
            D365UiLanguage targetLanguage = D365Localization.CurrentLanguage;
            if (_indexBuilt &&
                _indexedLanguage == targetLanguage &&
                string.Equals(_indexedPackagesRoot, packagesRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            lock (IndexLock)
            {
                if (_indexBuilt &&
                    _indexedLanguage == targetLanguage &&
                    string.Equals(_indexedPackagesRoot, packagesRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                DiskLabelFileIndex.Clear();
                DiskLabelCache.Clear();

                try
                {
                    // Layout: PackagesLocalDirectory\<Package>\<Model>\AxLabelFile\LabelResources\<culture>\<LabelFileId>.<culture>.label.txt
                    foreach (string pkgDir in Directory.EnumerateDirectories(packagesRoot))
                    {
                        string pkgName = Path.GetFileName(pkgDir);
                        if (string.Equals(pkgName, "bin", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        IEnumerable<string> modelDirs;
                        try
                        {
                            modelDirs = Directory.EnumerateDirectories(pkgDir);
                        }
                        catch
                        {
                            continue;
                        }

                        foreach (string modelDir in modelDirs)
                        {
                            string labelResDir = Path.Combine(modelDir, "AxLabelFile", "LabelResources");
                            if (!Directory.Exists(labelResDir))
                            {
                                continue;
                            }

                            IndexLabelResourcesDirectory(labelResDir);
                        }
                    }
                }
                catch
                {
                    // Never fail diffing if filesystem access is restricted.
                }

                _indexedPackagesRoot = packagesRoot;
                _indexedLanguage = targetLanguage;
                _indexBuilt = true;
            }
        }

        private static void IndexLabelResourcesDirectory(string labelResDir)
        {
            string[] preferredCultures = D365Localization.GetPreferredLabelCultures();

            try
            {
                var cultureDirs = Directory.GetDirectories(labelResDir);
                // Order preferred cultures first so active VS language wins, followed by en-US fallback
                var ordered = cultureDirs
                    .OrderBy(d =>
                    {
                        string name = Path.GetFileName(d);
                        for (int i = 0; i < preferredCultures.Length; i++)
                        {
                            if (string.Equals(name, preferredCultures[i], StringComparison.OrdinalIgnoreCase))
                            {
                                return i;
                            }
                        }
                        return preferredCultures.Length;
                    })
                    .ThenBy(d => d, StringComparer.OrdinalIgnoreCase);

                foreach (string cultureDir in ordered)
                {
                    foreach (string file in Directory.EnumerateFiles(cultureDir, "*.label.txt"))
                    {
                        string fileId = ExtractLabelFileIdFromFileName(file);
                        if (!string.IsNullOrWhiteSpace(fileId))
                        {
                            if (!DiskLabelFileIndex.TryGetValue(fileId, out List<string> list))
                            {
                                list = new List<string>(2);
                                DiskLabelFileIndex[fileId] = list;
                            }

                            if (list.Count < 3)
                            {
                                list.Add(file);
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// Extracts the D365 Label File ID from filenames like "MyModel.en-US.label.txt", "SYS_en-US.label.txt", or "MyModel".
        /// </summary>
        public static string ExtractLabelFileIdFromFileName(string fileNameOrPath)
        {
            if (string.IsNullOrWhiteSpace(fileNameOrPath))
            {
                return string.Empty;
            }

            string name = Path.GetFileName(fileNameOrPath);
            if (name.EndsWith(".label.txt", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - ".label.txt".Length);
            }

            // Strip trailing culture segment like ".en-US" or "_en-US"
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                name = name.Substring(0, dot);
            }
            else
            {
                int underscore = name.LastIndexOf('_');
                if (underscore > 0 && name.Length - underscore <= 8)
                {
                    name = name.Substring(0, underscore);
                }
            }

            return name.Trim();
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen)
            {
                return s ?? string.Empty;
            }
            return s.Substring(0, maxLen) + "...";
        }
    }
}
