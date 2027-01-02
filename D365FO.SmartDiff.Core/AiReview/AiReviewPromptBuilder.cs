using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace D365FO.SmartDiff.Core.AiReview
{
    /// <summary>
    /// Builds compact, high-signal D365 F&amp;O X++ &amp; Metadata code-review prompts from <see cref="D365ReviewFileModel"/>
    /// instances and parses structured JSON findings (with graceful Markdown fallback).
    /// </summary>
    public static class AiReviewPromptBuilder
    {
        public static string BuildSystemPrompt(AiReviewConfiguration config, D365UiLanguage language)
        {
            string langInstruction;
            switch (language)
            {
                case D365UiLanguage.Chinese:
                    langInstruction = "Respond strictly in Simplified Chinese (简体中文).";
                    break;
                case D365UiLanguage.Japanese:
                    langInstruction = "Respond strictly in Japanese (日本語).";
                    break;
                default:
                    langInstruction = "Respond strictly in English.";
                    break;
            }

            var sb = new StringBuilder();
            sb.AppendLine("You are a senior Microsoft Dynamics 365 Finance and Operations (D365 F&O) X++ and Metadata architect conducting a strict code review.");
            sb.AppendLine("Focus on high-impact D365 F&O risks:");
            sb.AppendLine("1. Transaction integrity: ttsbegin/ttscommit balance, avoiding tts inside while select loops, select forupdate / optimistic concurrency.");
            sb.AppendLine("2. Database & performance: missing indexes on where/join/order by, unbounded while select, N+1 queries, unnecessary crossCompany/changeCompany, missing firstOnly/field lists.");
            sb.AppendLine("3. Extensibility & CoC: Chain of Command [ExtensionOf(...)] next call placement, parameter mutation, overlayering/upgrade safety.");
            sb.AppendLine("4. Metadata & security: Table field EDT/Mandatory/AllowEdit/DeleteActions/Caching, DataEntity IsPublic/PublicEntityName/Staging, Security Privilege/Duty access levels, Label regressions.");
            sb.AppendLine("5. Correctness & maintainability: null/RecId checks, exception handling, hardcoded text instead of labels, BP violations.");
            sb.AppendLine(langInstruction);
            sb.AppendLine();
            sb.AppendLine("Return ONLY a valid JSON object matching this exact schema (no prose outside JSON):");
            sb.AppendLine("{");
            sb.AppendLine("  \"summary\": \"Concise overall review verdict (2-4 sentences).\",");
            sb.AppendLine("  \"findings\": [");
            sb.AppendLine("    {");
            sb.AppendLine("      \"severity\": \"critical | warning | suggestion | info\",");
            sb.AppendLine("      \"category\": \"Performance | Transaction | Security | Metadata | CoC | Label | Bug | BestPractice\",");
            sb.AppendLine("      \"file\": \"Exact DisplayFileName from the diff\",");
            sb.AppendLine("      \"location\": \"Method name, XPath, or line reference\",");
            sb.AppendLine("      \"title\": \"Short issue title\",");
            sb.AppendLine("      \"detail\": \"Clear explanation of why this is a risk\",");
            sb.AppendLine("      \"suggestion\": \"Concrete fix or X++ snippet\"");
            sb.AppendLine("    }");
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            sb.AppendLine("If no issues are found, return an empty findings array and confirm the change looks solid in summary.");

            if (config != null && !string.IsNullOrWhiteSpace(config.CustomSystemPrompt))
            {
                sb.AppendLine();
                sb.AppendLine("Additional team-specific review rules:");
                sb.AppendLine(config.CustomSystemPrompt.Trim());
            }

            return sb.ToString().Trim();
        }

        public static string BuildUserPrompt(AiReviewRequest request, int maxChars, out bool wasTruncated)
        {
            wasTruncated = false;
            if (maxChars < 4000)
            {
                maxChars = 4000;
            }

            var sb = new StringBuilder();
            sb.Append("Review Target: ").AppendLine(string.IsNullOrWhiteSpace(request.SessionTitle) ? "D365 F&O Change Set" : request.SessionTitle);
            sb.Append("Scope: ").AppendLine(request.IsSingleFileReview ? "Single File Review" : "Full Change Set Review");
            sb.AppendLine();

            var files = request.Files ?? new List<D365ReviewFileModel>();
            int includedFiles = 0;

            foreach (var f in files)
            {
                if (f == null || f.IsBinaryFile)
                {
                    continue;
                }

                var fileChunk = new StringBuilder();
                fileChunk.Append("=== FILE: ").Append(f.DisplayFileName ?? "(unknown)")
                         .Append(" | Type: ").Append(f.ObjectType ?? "File")
                         .Append(" | Status: ").Append(f.ChangeStatusLabel ?? "Modified")
                         .Append(" | +").Append(f.AddedLines).Append("/-").Append(f.RemovedLines)
                         .AppendLine(" ===");

                if (f.BpAddedIssues != null && f.BpAddedIssues.Count > 0)
                {
                    fileChunk.AppendLine("[New BP Diagnostics]");
                    foreach (var bp in f.BpAddedIssues.Take(15))
                    {
                        fileChunk.Append("  + ").AppendLine(bp.FormatLine().TrimStart('/', ' '));
                    }
                }

                if (f.BpWorkspaceIssues != null && f.BpWorkspaceIssues.Count > 0)
                {
                    fileChunk.AppendLine("[Local xppbp Diagnostics]");
                    foreach (var bp in f.BpWorkspaceIssues.Take(15))
                    {
                        fileChunk.Append("  * ").AppendLine(bp.FormatLine().TrimStart('/', ' '));
                    }
                }

                if (f.MetadataChanges != null && f.MetadataChanges.Count > 0)
                {
                    fileChunk.AppendLine("[Metadata Property Changes]");
                    foreach (var m in f.MetadataChanges.Take(60))
                    {
                        fileChunk.Append("  - [").Append(m.ChangeKind).Append("] ")
                                 .Append(m.ElementPath).Append(" / ").Append(m.PropertyDisplayName);
                        if (!string.IsNullOrWhiteSpace(m.XPath))
                        {
                            fileChunk.Append(" (").Append(m.XPath).Append(")");
                        }
                        fileChunk.Append(": '").Append(m.OldValue ?? string.Empty)
                                 .Append("' -> '").Append(m.NewValue ?? string.Empty).AppendLine("'");
                    }
                }

                if (f.LabelChanges != null && f.LabelChanges.Count > 0)
                {
                    fileChunk.AppendLine("[Label Entry Changes]");
                    foreach (var l in f.LabelChanges.Take(60))
                    {
                        fileChunk.Append("  - [").Append(l.ChangeKind).Append("] ")
                                 .Append(l.LabelId).Append(": '").Append(l.OldText ?? string.Empty)
                                 .Append("' -> '").Append(l.NewText ?? string.Empty).AppendLine("'");
                    }
                }

                if (f.MissingLabelTranslations != null && f.MissingLabelTranslations.Count > 0)
                {
                    fileChunk.AppendLine("[Missing Cross-Language Translations]");
                    foreach (var mt in f.MissingLabelTranslations.Take(30))
                    {
                        fileChunk.Append("  - ").Append(mt.LabelId).Append(" (").Append(mt.SourceCulture)
                                 .Append(") missing in: ").AppendLine(string.Join(", ", mt.MissingCultures));
                    }
                }

                if (!f.IsLabelFile && f.CodeDiff != null && f.CodeDiff.Hunks != null && f.CodeDiff.Hunks.Count > 0)
                {
                    fileChunk.AppendLine("[Code Diff]");
                    foreach (var hunk in f.CodeDiff.Hunks)
                    {
                        if (hunk.IsCollapsedGap)
                        {
                            continue;
                        }
                        if (!string.IsNullOrWhiteSpace(hunk.HunkHeaderText))
                        {
                            fileChunk.AppendLine(hunk.HunkHeaderText);
                        }
                        foreach (var line in hunk.Lines)
                        {
                            char prefix = line.Kind == DiffLineKind.Added ? '+' : (line.Kind == DiffLineKind.Removed ? '-' : ' ');
                            fileChunk.Append(prefix).AppendLine(line.Text ?? string.Empty);
                        }
                    }
                }

                fileChunk.AppendLine();

                if (sb.Length + fileChunk.Length > maxChars)
                {
                    int remaining = maxChars - sb.Length;
                    if (remaining > 400)
                    {
                        sb.Append(fileChunk.ToString(0, remaining - 80));
                        sb.AppendLine();
                        sb.AppendLine("... [TRUNCATED DUE TO MAX DIFF CHARS LIMIT] ...");
                    }
                    else
                    {
                        sb.AppendLine("... [REMAINING FILES OMITTED DUE TO MAX DIFF CHARS LIMIT] ...");
                    }
                    wasTruncated = true;
                    break;
                }

                sb.Append(fileChunk);
                includedFiles++;
            }

            if (includedFiles == 0)
            {
                sb.AppendLine("(No text or metadata diffs available to review.)");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Parses the LLM response text (JSON object, markdown-fenced JSON, or plain prose fallback) into <see cref="AiReviewResult"/>.
        /// </summary>
        public static AiReviewResult ParseModelResponse(string rawText, string providerDisplayName, string modelName, bool promptWasTruncated)
        {
            var result = new AiReviewResult
            {
                Success = true,
                ProviderDisplayName = providerDisplayName ?? string.Empty,
                ModelName = modelName ?? string.Empty,
                RawMarkdown = rawText ?? string.Empty,
                PromptWasTruncated = promptWasTruncated
            };

            string trimmed = (rawText ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                result.Summary = string.Empty;
                return result;
            }

            string jsonCandidate = ExtractJsonObjectCandidate(trimmed);
            if (!string.IsNullOrEmpty(jsonCandidate))
            {
                try
                {
                    object parsed = MinimalJson.Parse(jsonCandidate);
                    var dict = parsed as Dictionary<string, object>;
                    if (dict != null)
                    {
                        result.Summary = MinimalJson.GetString(dict, "summary");
                        var rawFindings = MinimalJson.GetList(dict, "findings");
                        if (rawFindings != null)
                        {
                            foreach (var item in rawFindings)
                            {
                                var fDict = item as Dictionary<string, object>;
                                if (fDict == null) continue;

                                string title = MinimalJson.GetString(fDict, "title");
                                string detail = MinimalJson.GetString(fDict, "detail");
                                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(detail))
                                {
                                    continue;
                                }

                                result.Findings.Add(new AiReviewFinding
                                {
                                    Severity = ParseSeverity(MinimalJson.GetString(fDict, "severity")),
                                    Category = MinimalJson.GetString(fDict, "category"),
                                    FileName = MinimalJson.GetString(fDict, "file"),
                                    Location = MinimalJson.GetString(fDict, "location"),
                                    Title = title,
                                    Detail = detail,
                                    Suggestion = MinimalJson.GetString(fDict, "suggestion")
                                });
                            }
                        }

                        // Sort Critical -> Warning -> Suggestion -> Info
                        result.Findings = result.Findings
                            .OrderByDescending(f => (int)f.Severity)
                            .ToList();

                        result.RawMarkdown = FormatResultAsMarkdown(result);
                        return result;
                    }
                }
                catch
                {
                    // Fall through to prose summary fallback.
                }
            }

            result.Summary = trimmed;
            return result;
        }

        public static string FormatResultAsMarkdown(AiReviewResult result)
        {
            if (result == null)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            sb.Append("## AI Code Review (").Append(result.ProviderDisplayName);
            if (!string.IsNullOrWhiteSpace(result.ModelName))
            {
                sb.Append(" · ").Append(result.ModelName);
            }
            sb.AppendLine(")");
            sb.AppendLine();

            if (!string.IsNullOrWhiteSpace(result.Summary))
            {
                sb.AppendLine(result.Summary.Trim());
                sb.AppendLine();
            }

            if (result.Findings != null && result.Findings.Count > 0)
            {
                foreach (var f in result.Findings)
                {
                    sb.Append("- **[")
                      .Append(f.Severity.ToString().ToUpperInvariant())
                      .Append("]**");
                    if (!string.IsNullOrWhiteSpace(f.Category))
                    {
                        sb.Append(" `").Append(f.Category).Append("`");
                    }
                    if (!string.IsNullOrWhiteSpace(f.FileName))
                    {
                        sb.Append(" ").Append(f.FileName);
                        if (!string.IsNullOrWhiteSpace(f.Location))
                        {
                            sb.Append(" (").Append(f.Location).Append(")");
                        }
                    }
                    sb.Append(": **").Append(f.Title).AppendLine("**");
                    if (!string.IsNullOrWhiteSpace(f.Detail))
                    {
                        sb.Append("  - ").AppendLine(f.Detail.Trim());
                    }
                    if (!string.IsNullOrWhiteSpace(f.Suggestion))
                    {
                        sb.Append("  - Suggestion: ").AppendLine(f.Suggestion.Trim());
                    }
                }
            }

            return sb.ToString().TrimEnd();
        }

        private static AiReviewFindingSeverity ParseSeverity(string raw)
        {
            string s = (raw ?? string.Empty).Trim().ToLowerInvariant();
            if (s == "critical" || s == "error" || s == "high" || s == "blocker")
            {
                return AiReviewFindingSeverity.Critical;
            }
            if (s == "warning" || s == "warn" || s == "medium")
            {
                return AiReviewFindingSeverity.Warning;
            }
            if (s == "suggestion" || s == "low" || s == "refactor")
            {
                return AiReviewFindingSeverity.Suggestion;
            }
            return AiReviewFindingSeverity.Info;
        }

        private static string ExtractJsonObjectCandidate(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            int start = text.IndexOf('{');
            int end = text.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                return null;
            }

            return text.Substring(start, end - start + 1);
        }
    }

    /// <summary>
    /// Zero-dependency, C# 7.3 / netstandard2.0 JSON serializer and parser for AI provider HTTP payloads and responses.
    /// Avoids any Newtonsoft.Json or System.Text.Json binding conflicts inside Visual Studio 2022 / 2026.
    /// </summary>
    internal static class MinimalJson
    {
        public static string EscapeString(string value)
        {
            if (value == null)
            {
                return "null";
            }

            var sb = new StringBuilder(value.Length + 8);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string GetString(Dictionary<string, object> obj, string key)
        {
            if (obj == null || string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            object val;
            if (!obj.TryGetValue(key, out val) || val == null)
            {
                return string.Empty;
            }

            return Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> obj, string key)
        {
            if (obj == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            object val;
            return obj.TryGetValue(key, out val) ? val as Dictionary<string, object> : null;
        }

        public static List<object> GetList(Dictionary<string, object> obj, string key)
        {
            if (obj == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            object val;
            return obj.TryGetValue(key, out val) ? val as List<object> : null;
        }

        public static object Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var parser = new Parser(json);
            return parser.ParseValue();
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _pos;

            public Parser(string s)
            {
                _s = s;
                _pos = 0;
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _s.Length)
                {
                    return null;
                }

                char c = _s[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't' && MatchLiteral("true")) return true;
                if (c == 'f' && MatchLiteral("false")) return false;
                if (c == 'n' && MatchLiteral("null")) return null;
                return ParseNumber();
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                _pos++; // '{'
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    return dict;
                }

                while (_pos < _s.Length)
                {
                    SkipWhitespace();
                    if (_pos >= _s.Length || _s[_pos] != '"')
                    {
                        break;
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _s.Length || _s[_pos] != ':')
                    {
                        break;
                    }
                    _pos++; // ':'

                    object val = ParseValue();
                    dict[key] = val;

                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_pos < _s.Length && _s[_pos] == '}')
                    {
                        _pos++;
                    }
                    break;
                }

                return dict;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // '['
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (_pos < _s.Length)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_pos < _s.Length && _s[_pos] == ']')
                    {
                        _pos++;
                    }
                    break;
                }

                return list;
            }

            private string ParseString()
            {
                var sb = new StringBuilder();
                _pos++; // opening '"'
                while (_pos < _s.Length)
                {
                    char c = _s[_pos++];
                    if (c == '"')
                    {
                        break;
                    }

                    if (c == '\\' && _pos < _s.Length)
                    {
                        char esc = _s[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _s.Length &&
                                    int.TryParse(_s.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codePoint))
                                {
                                    sb.Append((char)codePoint);
                                    _pos += 4;
                                }
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private object ParseNumber()
            {
                int start = _pos;
                while (_pos < _s.Length && ("-0123456789.eE+".IndexOf(_s[_pos]) >= 0))
                {
                    _pos++;
                }

                string token = _s.Substring(start, _pos - start);
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    return d;
                }
                return 0d;
            }

            private bool MatchLiteral(string literal)
            {
                if (_pos + literal.Length <= _s.Length &&
                    string.Compare(_s, _pos, literal, 0, literal.Length, StringComparison.Ordinal) == 0)
                {
                    _pos += literal.Length;
                    return true;
                }
                return false;
            }

            private void SkipWhitespace()
            {
                while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos]))
                {
                    _pos++;
                }
            }
        }
    }
}
