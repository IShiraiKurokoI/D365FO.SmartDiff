using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Represents a single Best Practice diagnostic entry.
    /// </summary>
    public sealed class BpDiagnosticItem
    {
        public string Source { get; set; }      // e.g. "xppbp" or "StaticBP"
        public string Severity { get; set; }    // e.g. "Warning", "Error", "Info"
        public string Moniker { get; set; }     // e.g. "BPXmlDocNoDocumentationComments"
        public string Location { get; set; }    // e.g. "Method:calcTotal" or "Metadata:Label"
        public string Message { get; set; }

        public string FormatLine()
        {
            string loc = string.IsNullOrWhiteSpace(Location) ? string.Empty : (" (" + Location + ")");
            string mon = string.IsNullOrWhiteSpace(Moniker) ? "BP" : Moniker;
            return string.Format("// [{0}][{1}] {2}{3}: {4}", Source, Severity, mon, loc, Message);
        }
    }

    /// <summary>
    /// Aggregated Best Practice check report for one side of a D365 F&amp;O object.
    /// </summary>
    public sealed class BpCheckReport
    {
        public List<BpDiagnosticItem> Diagnostics { get; set; } = new List<BpDiagnosticItem>();
        public string StatusNote { get; set; }

        public string RenderSection()
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(StatusNote))
            {
                sb.AppendLine("// " + StatusNote);
            }

            if (Diagnostics == null || Diagnostics.Count == 0)
            {
                sb.AppendLine("// (No Best Practice issues detected)");
            }
            else
            {
                var sorted = Diagnostics
                    .OrderBy(d => d.Source ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Severity ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Moniker ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Location ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Message ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var item in sorted)
                {
                    sb.AppendLine(item.FormatLine());
                }
            }

            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// Asynchronous, cached Best Practice (BP) checker for D365 F&amp;O objects.
    /// Combines:
    /// 1) Fresh BPCheck.xml log lookup (milliseconds, zero process spawn)
    /// 2) Out-of-process async xppbp.exe execution located via SERVICEDRIVE / DynamicsVSTools (cancellable, never blocks UI)
    /// 3) Fast deterministic static BP rules that run symmetrically on both Server/Shelveset XML and Local XML
    /// </summary>
    public sealed class D365BpService
    {
        private sealed class CachedBpLogEntry
        {
            public DateTime LastWriteTimeUtc { get; set; }
            public List<ParsedBpLogRecord> Records { get; set; }
        }

        private sealed class ParsedBpLogRecord
        {
            public string Path { get; set; }
            public string ElementName { get; set; }
            public BpDiagnosticItem Item { get; set; }
        }

        private static readonly ConcurrentDictionary<string, BpCheckReport> ReportCache =
            new ConcurrentDictionary<string, BpCheckReport>(StringComparer.Ordinal);

        private static readonly ConcurrentDictionary<string, CachedBpLogEntry> BpLogCache =
            new ConcurrentDictionary<string, CachedBpLogEntry>(StringComparer.OrdinalIgnoreCase);

        private static readonly Regex HardcodedInfoLogRegex = new Regex(
            @"\b(error|warning|info|checkFailed)\s*\(\s*""(?!@)([^""\\]{3,})""",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex EmptyCatchRegex = new Regex(
            @"\bcatch\b[^{]*\{\s*\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex TodoCommentRegex = new Regex(
            @"//\s*(TODO|FIXME|HACK)\b(.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline);

        private static readonly Regex SelectStarRegex = new Regex(
            @"\bselect\s+(firstonly\s+|firstonly1\s+|forupdate\s+|crosscompany\s+)*\*\s+from\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex PublicMethodHeaderRegex = new Regex(
            @"^\s*(public|protected)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TtsBeginRegex = new Regex(
            @"\bttsbegin\s*;",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TtsCommitRegex = new Regex(
            @"\bttscommit\s*;",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex WhileSelectWithTtsBeginRegex = new Regex(
            @"\bwhile\s+select\b[^{]*\{[^{}]*\bttsbegin\s*;",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex SingleLineCommentRegex = new Regex(
            @"//[^\r\n]*",
            RegexOptions.Compiled);

        private static readonly Regex BlockCommentRegex = new Regex(
            @"/\*.*?\*/",
            RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex StringLiteralRegex = new Regex(
            @"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'",
            RegexOptions.Compiled);

        /// <summary>
        /// Clears the in-memory BP report and parsed BPCheck.xml caches.
        /// </summary>
        public static void ClearCache()
        {
            ReportCache.Clear();
            BpLogCache.Clear();
        }

        /// <summary>
        /// Evaluates Best Practice diagnostics asynchronously with caching and cancellation support.
        /// </summary>
        public async Task<BpCheckReport> CheckAsync(
            XDocument document,
            XppExtractionResult extractedCode,
            string rawXmlContent,
            string objectType,
            string objectName,
            string localWorkspaceFilePath,
            bool isLocalWorkspaceSide,
            int timeoutSeconds,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (document == null || string.IsNullOrWhiteSpace(rawXmlContent))
            {
                return new BpCheckReport
                {
                    StatusNote = "BP Check: (No object content on this side)"
                };
            }

            string contentHash = ComputeSha256(rawXmlContent);
            string cacheKey = string.Format("{0}|{1}|{2}|{3}",
                contentHash,
                objectType ?? string.Empty,
                objectName ?? string.Empty,
                isLocalWorkspaceSide ? (localWorkspaceFilePath ?? "local") : "snapshot");

            if (ReportCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            var report = new BpCheckReport();

            // 1. Always run fast deterministic static BP rules on both left (server/base) and right (local/shelved)
            var staticIssues = RunStaticBpRules(document, extractedCode, objectType);
            report.Diagnostics.AddRange(staticIssues);

            // 2. On the local workspace side, enrich with official BPCheck.xml cache or async out-of-process xppbp.exe
            if (isLocalWorkspaceSide && !string.IsNullOrWhiteSpace(localWorkspaceFilePath) && File.Exists(localWorkspaceFilePath))
            {
                var location = D365EnvironmentLocator.TryInferElementLocation(localWorkspaceFilePath);
                if (location != null && !string.IsNullOrEmpty(location.PackagesLocalDirectory))
                {
                    bool usedExistingLog = false;
                    if (!string.IsNullOrEmpty(location.BpCheckXmlPath) && File.Exists(location.BpCheckXmlPath))
                    {
                        DateTime xmlWriteUtc = File.GetLastWriteTimeUtc(localWorkspaceFilePath);
                        DateTime bpWriteUtc = File.GetLastWriteTimeUtc(location.BpCheckXmlPath);

                        if (bpWriteUtc >= xmlWriteUtc)
                        {
                            var logIssues = GetDiagnosticsFromCachedBpLog(location.BpCheckXmlPath, objectType, objectName);
                            report.Diagnostics.AddRange(logIssues);
                            report.StatusNote = string.Format("BP Source: Cached BPCheck.xml ({0}) + StaticBP", Path.GetFileName(location.BpCheckXmlPath));
                            usedExistingLog = true;
                        }
                    }

                    if (!usedExistingLog)
                    {
                        string xppbpExe = D365EnvironmentLocator.LocateXppBpExecutable();
                        if (!string.IsNullOrEmpty(xppbpExe))
                        {
                            var xppbpResult = await RunXppBpProcessAsync(
                                xppbpExe,
                                location,
                                objectType,
                                objectName,
                                timeoutSeconds,
                                cancellationToken).ConfigureAwait(false);

                            report.Diagnostics.AddRange(xppbpResult.Diagnostics);
                            report.StatusNote = xppbpResult.StatusNote;
                        }
                        else
                        {
                            report.StatusNote = "BP Source: StaticBP (xppbp.exe not found via SERVICEDRIVE/DynamicsVSTools)";
                        }
                    }
                }
                else
                {
                    report.StatusNote = "BP Source: StaticBP (file outside PackagesLocalDirectory/Metadata layout)";
                }
            }
            else
            {
                report.StatusNote = "BP Source: StaticBP (historical/shelved snapshot; compiled xppbp.exe context applies to local workspace)";
            }

            ReportCache[cacheKey] = report;
            return report;
        }

        /// <summary>
        /// Reads and caches parsed <c>BPCheck.xml</c> records keyed by file path and <see cref="File.GetLastWriteTimeUtc"/>,
        /// avoiding repeated XML parsing when checking dozens of objects in the same D365 model.
        /// </summary>
        public static List<BpDiagnosticItem> GetDiagnosticsFromCachedBpLog(string bpCheckXmlPath, string objectType, string objectName)
        {
            var results = new List<BpDiagnosticItem>();
            if (string.IsNullOrWhiteSpace(bpCheckXmlPath) || !File.Exists(bpCheckXmlPath))
            {
                return results;
            }

            DateTime writeUtc;
            try
            {
                writeUtc = File.GetLastWriteTimeUtc(bpCheckXmlPath);
            }
            catch
            {
                return results;
            }

            CachedBpLogEntry entry;
            if (!BpLogCache.TryGetValue(bpCheckXmlPath, out entry) || entry.LastWriteTimeUtc != writeUtc)
            {
                string bpXml = File.ReadAllText(bpCheckXmlPath);
                entry = new CachedBpLogEntry
                {
                    LastWriteTimeUtc = writeUtc,
                    Records = ParseAllBpCheckRecords(bpXml)
                };
                BpLogCache[bpCheckXmlPath] = entry;
            }

            string targetPathToken = string.IsNullOrWhiteSpace(objectType) || string.IsNullOrWhiteSpace(objectName)
                ? string.Empty
                : string.Format("{0}/{1}", objectType, objectName);

            foreach (var rec in entry.Records)
            {
                if (MatchesTargetObject(rec.Path, rec.ElementName, objectType, objectName, targetPathToken))
                {
                    results.Add(rec.Item);
                }
            }

            return results;
        }

        /// <summary>
        /// Parses a D365 F&amp;O BPCheck.xml log file and returns diagnostics matching the target object.
        /// </summary>
        public static List<BpDiagnosticItem> ParseBpCheckXml(string bpXmlContent, string objectType, string objectName)
        {
            var results = new List<BpDiagnosticItem>();
            var records = ParseAllBpCheckRecords(bpXmlContent);
            if (records.Count == 0)
            {
                return results;
            }

            string targetPathToken = string.IsNullOrWhiteSpace(objectType) || string.IsNullOrWhiteSpace(objectName)
                ? string.Empty
                : string.Format("{0}/{1}", objectType, objectName);

            foreach (var rec in records)
            {
                if (MatchesTargetObject(rec.Path, rec.ElementName, objectType, objectName, targetPathToken))
                {
                    results.Add(rec.Item);
                }
            }

            return results;
        }

        private static List<ParsedBpLogRecord> ParseAllBpCheckRecords(string bpXmlContent)
        {
            var records = new List<ParsedBpLogRecord>();
            var doc = D365XmlDetector.TryParseXmlSafe(bpXmlContent);
            if (doc == null || doc.Root == null)
            {
                return records;
            }

            foreach (var diag in doc.Descendants().Where(e => e.Name.LocalName == "Diagnostic"))
            {
                string path = GetElementOrAttributeValue(diag, "Path");
                string elemName = GetElementOrAttributeValue(diag, "ElementName");
                string moniker = GetElementOrAttributeValue(diag, "Moniker");
                string severity = GetElementOrAttributeValue(diag, "Severity");
                string message = GetElementOrAttributeValue(diag, "Message");
                string line = GetElementOrAttributeValue(diag, "Line");

                string location = path;
                if (!string.IsNullOrWhiteSpace(line) && line != "0")
                {
                    location = string.IsNullOrWhiteSpace(location) ? ("Line " + line) : (location + ":L" + line);
                }

                records.Add(new ParsedBpLogRecord
                {
                    Path = path,
                    ElementName = elemName,
                    Item = new BpDiagnosticItem
                    {
                        Source = "xppbp",
                        Severity = string.IsNullOrWhiteSpace(severity) ? "Warning" : severity,
                        Moniker = string.IsNullOrWhiteSpace(moniker) ? "BPWarning" : moniker,
                        Location = location,
                        Message = string.IsNullOrWhiteSpace(message) ? "(No message)" : message.Trim()
                    }
                });
            }

            return records;
        }

        /// <summary>
        /// Runs fast, deterministic static Best Practice checks directly on parsed XML and extracted X++ code.
        /// </summary>
        public static List<BpDiagnosticItem> RunStaticBpRules(XDocument document, XppExtractionResult extractedCode, string objectType)
        {
            var issues = new List<BpDiagnosticItem>();
            if (document == null || document.Root == null)
            {
                return issues;
            }

            // Rule 1: Metadata BP checks for AxTable & AxDataEntityView
            if (string.Equals(objectType, "AxTable", StringComparison.Ordinal))
            {
                CheckTableMetadataBp(document.Root, issues);
            }
            else if (string.Equals(objectType, "AxDataEntityView", StringComparison.Ordinal))
            {
                CheckDataEntityMetadataBp(document.Root, issues);
            }

            // Rule 2: X++ source code static BP checks
            if (extractedCode != null)
            {
                if (!string.IsNullOrWhiteSpace(extractedCode.Declaration))
                {
                    CheckXppBlockBp("Declaration", extractedCode.Declaration, isDeclaration: true, issues: issues);
                }

                foreach (var method in extractedCode.Methods)
                {
                    string loc = string.IsNullOrEmpty(method.Scope)
                        ? ("Method:" + method.Name)
                        : (method.Scope + "." + method.Name);
                    CheckXppBlockBp(loc, method.Code, isDeclaration: false, issues: issues);
                }
            }

            return issues;
        }

        private static void CheckTableMetadataBp(XElement root, List<BpDiagnosticItem> issues)
        {
            string tableType = GetDirectChildValue(root, "TableType");
            bool isTempTable = tableType.Equals("TempDB", StringComparison.OrdinalIgnoreCase) ||
                               tableType.Equals("InMemory", StringComparison.OrdinalIgnoreCase);

            string label = GetDirectChildValue(root, "Label");
            if (string.IsNullOrWhiteSpace(label))
            {
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Warning",
                    Moniker = "BPTableMissingLabel",
                    Location = "Metadata:Label",
                    Message = "Table does not specify a Label property."
                });
            }

            string titleField1 = GetDirectChildValue(root, "TitleField1");
            string titleField2 = GetDirectChildValue(root, "TitleField2");
            if (string.IsNullOrWhiteSpace(titleField1) && string.IsNullOrWhiteSpace(titleField2))
            {
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Warning",
                    Moniker = "BPTableMissingTitleFields",
                    Location = "Metadata:TitleField1/TitleField2",
                    Message = "Table does not define TitleField1 or TitleField2."
                });
            }

            if (!isTempTable)
            {
                string cacheLookup = GetDirectChildValue(root, "CacheLookup");
                if (string.IsNullOrWhiteSpace(cacheLookup) || cacheLookup.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new BpDiagnosticItem
                    {
                        Source = "StaticBP",
                        Severity = "Info",
                        Moniker = "BPTableCacheLookupNone",
                        Location = "Metadata:CacheLookup",
                        Message = "Table CacheLookup is not configured (or set to None)."
                    });
                }

                string clusteredIndex = GetDirectChildValue(root, "ClusteredIndex");
                string primaryIndex = GetDirectChildValue(root, "PrimaryIndex");
                if (string.IsNullOrWhiteSpace(clusteredIndex) && string.IsNullOrWhiteSpace(primaryIndex))
                {
                    issues.Add(new BpDiagnosticItem
                    {
                        Source = "StaticBP",
                        Severity = "Info",
                        Moniker = "BPTableMissingIndexConfig",
                        Location = "Metadata:PrimaryIndex/ClusteredIndex",
                        Message = "Regular table does not specify PrimaryIndex or ClusteredIndex."
                    });
                }
            }
        }

        private static void CheckDataEntityMetadataBp(XElement root, List<BpDiagnosticItem> issues)
        {
            string isPublic = GetDirectChildValue(root, "IsPublic");
            if (isPublic.Equals("Yes", StringComparison.OrdinalIgnoreCase))
            {
                string publicEntityName = GetDirectChildValue(root, "PublicEntityName");
                string publicCollectionName = GetDirectChildValue(root, "PublicCollectionName");
                if (string.IsNullOrWhiteSpace(publicEntityName) || string.IsNullOrWhiteSpace(publicCollectionName))
                {
                    issues.Add(new BpDiagnosticItem
                    {
                        Source = "StaticBP",
                        Severity = "Warning",
                        Moniker = "BPDataEntityMissingPublicName",
                        Location = "Metadata:IsPublic",
                        Message = "Public Data Entity (IsPublic=Yes) is missing PublicEntityName or PublicCollectionName."
                    });
                }
            }
        }

        private static void CheckXppBlockBp(string location, string code, bool isDeclaration, List<BpDiagnosticItem> issues)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            // Missing XML doc comment on public/protected methods
            if (!isDeclaration)
            {
                string trimmed = code.TrimStart();
                bool hasXmlDoc = trimmed.StartsWith("///", StringComparison.Ordinal);
                if (!hasXmlDoc)
                {
                    // Find first non-attribute, non-comment line
                    string signatureLine = code
                        .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim())
                        .FirstOrDefault(l => !l.StartsWith("//") && !l.StartsWith("/*") && !l.StartsWith("*") && !l.StartsWith("["));

                    if (!string.IsNullOrEmpty(signatureLine) && PublicMethodHeaderRegex.IsMatch(signatureLine))
                    {
                        issues.Add(new BpDiagnosticItem
                        {
                            Source = "StaticBP",
                            Severity = "Info",
                            Moniker = "BPXmlDocNoDocumentationComments",
                            Location = location,
                            Message = "Public/protected method is missing XML documentation comments (/// <summary>)."
                        });
                    }
                }
            }

            // Hardcoded label strings in info/warning/error/checkFailed
            foreach (Match m in HardcodedInfoLogRegex.Matches(code))
            {
                string fn = m.Groups[1].Value;
                string literal = m.Groups[2].Value;
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Warning",
                    Moniker = "BPHardcodedLabelString",
                    Location = location,
                    Message = string.Format("Hardcoded string in {0}(\"{1}\") should use a label (@Model:LabelId).", fn, Truncate(literal, 40))
                });
            }

            // Strip comments and string literals before structural X++ checks (ttsbegin/ttscommit, catch, select *)
            string strippedCode = StripCommentsAndStrings(code);

            // Empty catch blocks
            if (EmptyCatchRegex.IsMatch(strippedCode))
            {
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Warning",
                    Moniker = "BPEmptyCatchBlock",
                    Location = location,
                    Message = "Empty catch block swallows exceptions without handling or logging."
                });
            }

            // Unbalanced ttsbegin / ttscommit
            if (!isDeclaration)
            {
                int ttsBeginCount = TtsBeginRegex.Matches(strippedCode).Count;
                int ttsCommitCount = TtsCommitRegex.Matches(strippedCode).Count;
                if (ttsBeginCount != ttsCommitCount)
                {
                    issues.Add(new BpDiagnosticItem
                    {
                        Source = "StaticBP",
                        Severity = "Warning",
                        Moniker = "BPTtsBeginCommitMismatch",
                        Location = location,
                        Message = string.Format("Unbalanced transaction block: {0} ttsbegin vs {1} ttscommit.", ttsBeginCount, ttsCommitCount)
                    });
                }

                if (ttsBeginCount > 0 && WhileSelectWithTtsBeginRegex.IsMatch(strippedCode))
                {
                    issues.Add(new BpDiagnosticItem
                    {
                        Source = "StaticBP",
                        Severity = "Warning",
                        Moniker = "BPWhileSelectWithTtsBegin",
                        Location = location,
                        Message = "ttsbegin detected inside a 'while select' loop; consider wrapping the transaction outside or using set-based operations."
                    });
                }
            }

            // select * from
            if (SelectStarRegex.IsMatch(strippedCode))
            {
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Info",
                    Moniker = "BPSelectAllFields",
                    Location = location,
                    Message = "Avoid 'select * from'; specify an explicit field list when possible."
                });
            }

            // TODO / FIXME / HACK comments
            foreach (Match m in TodoCommentRegex.Matches(code))
            {
                issues.Add(new BpDiagnosticItem
                {
                    Source = "StaticBP",
                    Severity = "Info",
                    Moniker = "BPTodoComment",
                    Location = location,
                    Message = string.Format("Unresolved {0} comment: {1}", m.Groups[1].Value.ToUpperInvariant(), Truncate(m.Groups[2].Value.Trim(), 60))
                });
            }
        }

        private static string StripCommentsAndStrings(string code)
        {
            string s = BlockCommentRegex.Replace(code, " ");
            s = SingleLineCommentRegex.Replace(s, " ");
            s = StringLiteralRegex.Replace(s, "\"\"");
            return s;
        }

        private static async Task<BpCheckReport> RunXppBpProcessAsync(
            string xppbpExe,
            D365LocalElementLocation location,
            string objectType,
            string objectName,
            int timeoutSeconds,
            CancellationToken cancellationToken)
        {
            string tempXmlLog = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", "bp_" + Guid.NewGuid().ToString("N") + ".xml");
            string logDir = Path.GetDirectoryName(tempXmlLog);
            if (!string.IsNullOrEmpty(logDir) && !Directory.Exists(logDir))
            {
                Directory.CreateDirectory(logDir);
            }

            // Matches official Microsoft.Dynamics.Framework.Tools.BuildTasks.17.0.dll CLI flags:
            //   -metadata="<PackagesLocalDirectory>" -compilermetadata="<PackagesLocalDirectory>" -modelmodule="<Package>" -xmllog="<tempXmlLog>"
            string arguments = string.Format(
                "-metadata=\"{0}\" -compilermetadata=\"{0}\" -modelmodule=\"{1}\" -xmllog=\"{2}\"",
                location.PackagesLocalDirectory.TrimEnd('\\'),
                location.PackageName,
                tempXmlLog);

            var psi = new ProcessStartInfo
            {
                FileName = xppbpExe,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            try
            {
                using (var process = new Process { StartInfo = psi, EnableRaisingEvents = true })
                {
                    var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                    process.Exited += (s, e) =>
                    {
                        try { tcs.TrySetResult(process.ExitCode); }
                        catch { tcs.TrySetResult(-1); }
                    };

                    if (!process.Start())
                    {
                        return new BpCheckReport { StatusNote = "BP Source: StaticBP (failed to start xppbp.exe)" };
                    }

                    // Drain stdout/stderr asynchronously so child process never deadlocks on buffer full
                    var stdoutTask = process.StandardOutput.ReadToEndAsync();
                    var stderrTask = process.StandardError.ReadToEndAsync();

                    using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, timeoutSeconds)));

                        using (timeoutCts.Token.Register(() =>
                        {
                            try
                            {
                                if (!process.HasExited)
                                {
                                    process.Kill();
                                }
                            }
                            catch
                            {
                            }
                            tcs.TrySetCanceled();
                        }))
                        {
                            try
                            {
                                await tcs.Task.ConfigureAwait(false);
                            }
                            catch (TaskCanceledException)
                            {
                                if (cancellationToken.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException(cancellationToken);
                                }
                                return new BpCheckReport
                                {
                                    StatusNote = string.Format("BP Source: StaticBP (xppbp.exe timed out after {0}s)", timeoutSeconds)
                                };
                            }
                        }
                    }

                    await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);

                    if (File.Exists(tempXmlLog))
                    {
                        string xmlText = File.ReadAllText(tempXmlLog);
                        var parsed = ParseBpCheckXml(xmlText, objectType, objectName);
                        return new BpCheckReport
                        {
                            Diagnostics = parsed,
                            StatusNote = string.Format("BP Source: xppbp.exe ({0}/{1}) + StaticBP", location.PackageName, location.ModelName)
                        };
                    }

                    return new BpCheckReport
                    {
                        StatusNote = "BP Source: StaticBP (xppbp.exe completed without generating XML log)"
                    };
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new BpCheckReport
                {
                    StatusNote = "BP Source: StaticBP (xppbp.exe invocation error: " + ex.Message + ")"
                };
            }
            finally
            {
                try
                {
                    if (File.Exists(tempXmlLog))
                    {
                        File.Delete(tempXmlLog);
                    }
                }
                catch
                {
                }
            }
        }

        private static bool MatchesTargetObject(string path, string elementName, string objectType, string objectName, string targetPathToken)
        {
            if (string.IsNullOrWhiteSpace(objectName))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(elementName) &&
                elementName.Equals(objectName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(path))
            {
                string normalized = path.Replace('\\', '/');
                if (!string.IsNullOrWhiteSpace(targetPathToken) &&
                    normalized.IndexOf(targetPathToken, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                // Also match dynamics://Class/MyClass or /AxClass/MyClass/Methods/...
                if (normalized.IndexOf("/" + objectName + "/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    normalized.EndsWith("/" + objectName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetElementOrAttributeValue(XElement parent, string localName)
        {
            var child = parent.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase));
            if (child != null)
            {
                return child.Value;
            }

            var attr = parent.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase));
            return attr != null ? attr.Value : string.Empty;
        }

        private static string GetDirectChildValue(XElement root, string localName)
        {
            var child = root.Elements().FirstOrDefault(e => e.Name.LocalName == localName);
            return child != null ? (child.Value ?? string.Empty).Trim() : string.Empty;
        }

        private static string ComputeSha256(string text)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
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
