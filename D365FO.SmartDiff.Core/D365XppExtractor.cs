using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Represents a single extracted X++ code block (declaration or method).
    /// </summary>
    public sealed class XppCodeBlock
    {
        public string Scope { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public bool IsDeclaration { get; set; }
    }

    /// <summary>
    /// Result of extracting X++ code from a D365 F&amp;O XML document.
    /// Matches Microsoft.Dynamics.AX.Metadata.MetaModel.AxPropertyCollection / AxFormPropertyCollection / AxMacroDictionary.
    /// </summary>
    public sealed class XppExtractionResult
    {
        public string Declaration { get; set; }
        public string UnparsableSource { get; set; }
        public List<XppCodeBlock> Methods { get; set; } = new List<XppCodeBlock>();
        public bool HasAnyCode
        {
            get
            {
                return !string.IsNullOrWhiteSpace(Declaration) ||
                       !string.IsNullOrWhiteSpace(UnparsableSource) ||
                       Methods.Count > 0;
            }
        }
    }

    /// <summary>
    /// Extracts clean, normalized, deterministically sorted X++ source code from D365 F&amp;O AOT XML files.
    /// Supports Classes, Macros (AxMacroDictionary), Tables, Views, Data Entities, Maps, Queries,
    /// Forms (including nested DataSources, DataSource Fields, DataControls, Members/Conflicts, and DeltaMethods),
    /// UnparsableSource blocks, and Extensions.
    /// </summary>
    public static class D365XppExtractor
    {
        public static XppExtractionResult Extract(XDocument document)
        {
            var result = new XppExtractionResult();
            if (document == null || document.Root == null)
            {
                return result;
            }

            string rootName = document.Root.Name.LocalName;

            // Special handling for AxMacroDictionary (official Microsoft schema: <Source> or <Macros>/<AxMacro>)
            if (rootName == "AxMacroDictionary")
            {
                ExtractMacroDictionary(document.Root, result);
                return result;
            }

            var seenMethods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var rootSourceCode = document.Root.Elements()
                .FirstOrDefault(e => e.Name.LocalName == "SourceCode");

            if (rootSourceCode != null)
            {
                // 1. Root <Declaration> (AxPropertyCollection.DeclarationAsCData)
                var declElement = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "Declaration");
                if (declElement != null)
                {
                    string normalizedDecl = NormalizeXppCode(declElement.Value);
                    if (!string.IsNullOrWhiteSpace(normalizedDecl))
                    {
                        result.Declaration = normalizedDecl;
                    }
                }

                // 2. Root <UnparsableSource> (AxPropertyCollection.UnparsableSourceAsCData — saved when X++ has syntax errors)
                var unparsableElem = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "UnparsableSource");
                if (unparsableElem != null)
                {
                    string normalizedUnparsable = NormalizeXppCode(unparsableElem.Value);
                    if (!string.IsNullOrWhiteSpace(normalizedUnparsable))
                    {
                        result.UnparsableSource = normalizedUnparsable;
                    }
                }

                // 3. Root <Methods>/<Method>
                var rootMethods = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "Methods");
                CollectMethods(rootMethods, string.Empty, result.Methods, seenMethods);

                // 4. Form-style <DataSources>/<DataSource> (AxFormDataSourceProperyCollection)
                var dataSourcesElem = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "DataSources");
                if (dataSourcesElem != null)
                {
                    foreach (var ds in dataSourcesElem.Elements().Where(e => e.Name.LocalName == "DataSource"))
                    {
                        string dsName = GetChildValue(ds, "Name");
                        string dsScope = string.IsNullOrWhiteSpace(dsName) ? "DataSource" : "DataSource:" + dsName;

                        var dsMethods = ds.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                        CollectMethods(dsMethods, dsScope, result.Methods, seenMethods);

                        // DataSource -> Fields -> Field -> Methods (AxFormDataSourceFieldPropertyCollection)
                        var dsFields = ds.Elements().FirstOrDefault(e => e.Name.LocalName == "Fields");
                        if (dsFields != null)
                        {
                            foreach (var field in dsFields.Elements().Where(e => e.Name.LocalName == "Field"))
                            {
                                string fieldName = GetChildValue(field, "DataField");
                                if (string.IsNullOrWhiteSpace(fieldName))
                                {
                                    fieldName = GetChildValue(field, "Name");
                                }

                                string fieldScope = dsScope + ".Field:" + (string.IsNullOrWhiteSpace(fieldName) ? "Unknown" : fieldName);
                                var fieldMethods = field.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                                CollectMethods(fieldMethods, fieldScope, result.Methods, seenMethods);
                            }
                        }
                    }
                }

                // 5. Form-style <DataControls>/<Control> (AxFormControlPropertyCollection)
                var dataControlsElem = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "DataControls");
                if (dataControlsElem != null)
                {
                    foreach (var ctrl in dataControlsElem.Elements().Where(e => e.Name.LocalName == "Control"))
                    {
                        string ctrlName = GetChildValue(ctrl, "Name");
                        string ctrlScope = string.IsNullOrWhiteSpace(ctrlName) ? "Control" : "Control:" + ctrlName;
                        var ctrlMethods = ctrl.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                        CollectMethods(ctrlMethods, ctrlScope, result.Methods, seenMethods);
                    }
                }

                // 6. Form-style <Members>/<Conflict> (AxFormParentNotFoundForMethodPropertyCollection)
                var membersElem = rootSourceCode.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "Members");
                if (membersElem != null)
                {
                    foreach (var conflict in membersElem.Elements().Where(e => e.Name.LocalName == "Conflict"))
                    {
                        string origPath = GetChildValue(conflict, "OriginalPath");
                        string conflictScope = string.IsNullOrWhiteSpace(origPath) ? "Conflict" : "Conflict:" + origPath;
                        var conflictMethod = conflict.Elements().FirstOrDefault(e => e.Name.LocalName == "Method");
                        if (conflictMethod != null)
                        {
                            CollectSingleMethod(conflictMethod, conflictScope, result.Methods, seenMethods);
                        }
                    }
                }
            }
            else
            {
                // Fallback: legacy/V1 objects may carry top-level <Declaration>, <UnparsableSource>, or <Methods> directly under root
                var directDecl = document.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Declaration");
                if (directDecl != null)
                {
                    string normalizedDecl = NormalizeXppCode(directDecl.Value);
                    if (!string.IsNullOrWhiteSpace(normalizedDecl))
                    {
                        result.Declaration = normalizedDecl;
                    }
                }

                var directUnparsable = document.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "UnparsableSource");
                if (directUnparsable != null)
                {
                    string normalizedUnparsable = NormalizeXppCode(directUnparsable.Value);
                    if (!string.IsNullOrWhiteSpace(normalizedUnparsable))
                    {
                        result.UnparsableSource = normalizedUnparsable;
                    }
                }

                var directMethods = document.Root.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "Methods");
                CollectMethods(directMethods, string.Empty, result.Methods, seenMethods);
            }

            // 7. DeltaMethods on AxForm (AxFormDataSourceRoot.DeltaMethods, AxFormDataSourceField.DeltaMethods, AxFormControl.DeltaMethods)
            // All three serialize with [DataMember(Name="Methods")] directly under DataSources / Design in delta/V1 forms.
            if (rootName == "AxForm")
            {
                CollectFormDeltaMethods(document.Root, result.Methods, seenMethods);
            }

            // Sort methods deterministically: root methods first (empty scope), then scoped methods alphabetically by Scope then Name.
            result.Methods = result.Methods
                .OrderBy(m => string.IsNullOrEmpty(m.Scope) ? 0 : 1)
                .ThenBy(m => m.Scope ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return result;
        }

        /// <summary>
        /// Renders extracted X++ code blocks into clean X++ text suitable for side-by-side diffing.
        /// </summary>
        public static string RenderXppSection(XppExtractionResult extraction)
        {
            if (extraction == null || !extraction.HasAnyCode)
            {
                return "// (No X++ source code in this object)";
            }

            var sb = new StringBuilder();
            bool hasWrittenBlock = false;

            if (!string.IsNullOrWhiteSpace(extraction.Declaration))
            {
                sb.AppendLine("// [Declaration]");
                sb.AppendLine(extraction.Declaration);
                hasWrittenBlock = true;
            }

            if (!string.IsNullOrWhiteSpace(extraction.UnparsableSource))
            {
                if (hasWrittenBlock)
                {
                    sb.AppendLine();
                }
                sb.AppendLine("// [UnparsableSource]");
                sb.AppendLine(extraction.UnparsableSource);
                hasWrittenBlock = true;
            }

            for (int i = 0; i < extraction.Methods.Count; i++)
            {
                if (hasWrittenBlock || i > 0)
                {
                    sb.AppendLine();
                }

                var method = extraction.Methods[i];
                if (string.IsNullOrEmpty(method.Scope))
                {
                    sb.AppendLine(string.Format("// [Method] {0}", method.Name));
                }
                else
                {
                    sb.AppendLine(string.Format("// [{0} -> Method] {1}", method.Scope, method.Name));
                }

                sb.AppendLine(method.Code);
                hasWrittenBlock = true;
            }

            return sb.ToString().TrimEnd();
        }

        private static void ExtractMacroDictionary(XElement root, XppExtractionResult result)
        {
            var sourceElem = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Source");
            if (sourceElem != null)
            {
                string normalized = NormalizeXppCode(sourceElem.Value);
                if (!string.IsNullOrWhiteSpace(normalized))
                {
                    result.Declaration = normalized;
                    return;
                }
            }

            var macrosElem = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Macros");
            if (macrosElem != null)
            {
                var lines = new List<string>();
                foreach (var macro in macrosElem.Elements().Where(e => e.Name.LocalName == "AxMacro"))
                {
                    string name = GetChildValue(macro, "Name").Trim();
                    string val = GetChildValue(macro, "Value").Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        lines.Add(string.IsNullOrEmpty(val)
                            ? string.Format("#define.{0}", name)
                            : string.Format("#define.{0}({1})", name, val));
                    }
                }
                if (lines.Count > 0)
                {
                    result.Declaration = string.Join("\r\n", lines);
                }
            }
        }

        private static void CollectFormDeltaMethods(XElement formRoot, List<XppCodeBlock> target, HashSet<string> seenMethods)
        {
            var dataSources = formRoot.Elements().FirstOrDefault(e => e.Name.LocalName == "DataSources");
            if (dataSources != null)
            {
                foreach (var ds in dataSources.Elements())
                {
                    string dsName = GetChildValue(ds, "Name");
                    string dsScope = string.IsNullOrWhiteSpace(dsName) ? "DataSource" : "DataSource:" + dsName;
                    var dsMethods = ds.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                    CollectMethods(dsMethods, dsScope, target, seenMethods);

                    var dsFields = ds.Elements().FirstOrDefault(e => e.Name.LocalName == "Fields");
                    if (dsFields != null)
                    {
                        foreach (var field in dsFields.Elements())
                        {
                            string fieldName = GetChildValue(field, "DataField");
                            if (string.IsNullOrWhiteSpace(fieldName))
                            {
                                fieldName = GetChildValue(field, "Name");
                            }
                            string fieldScope = dsScope + ".Field:" + (string.IsNullOrWhiteSpace(fieldName) ? "Unknown" : fieldName);
                            var fieldMethods = field.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                            CollectMethods(fieldMethods, fieldScope, target, seenMethods);
                        }
                    }
                }
            }

            var design = formRoot.Elements().FirstOrDefault(e => e.Name.LocalName == "Design");
            if (design != null)
            {
                foreach (var methodsElem in design.Descendants().Where(e => e.Name.LocalName == "Methods"))
                {
                    var parentCtrl = methodsElem.Parent;
                    if (parentCtrl == null)
                    {
                        continue;
                    }
                    string ctrlName = GetChildValue(parentCtrl, "Name");
                    string ctrlScope = string.IsNullOrWhiteSpace(ctrlName) ? "Control" : "Control:" + ctrlName;
                    CollectMethods(methodsElem, ctrlScope, target, seenMethods);
                }
            }
        }

        private static void CollectMethods(XElement methodsContainer, string scope, List<XppCodeBlock> target, HashSet<string> seenMethods)
        {
            if (methodsContainer == null)
            {
                return;
            }

            foreach (var methodElem in methodsContainer.Elements().Where(e => e.Name.LocalName == "Method" || e.Name.LocalName == "AxMethod"))
            {
                CollectSingleMethod(methodElem, scope, target, seenMethods);
            }
        }

        private static void CollectSingleMethod(XElement methodElem, string scope, List<XppCodeBlock> target, HashSet<string> seenMethods)
        {
            if (methodElem == null)
            {
                return;
            }

            string methodName = GetChildValue(methodElem, "Name");
            string sourceText = GetChildValue(methodElem, "Source");
            string normalized = NormalizeXppCode(sourceText);

            if (string.IsNullOrWhiteSpace(methodName))
            {
                methodName = InferMethodNameFromSource(normalized) ?? "(UnnamedMethod)";
            }

            string trimmedName = methodName.Trim();
            string dedupeKey = (scope ?? string.Empty) + "|" + trimmedName;
            if (!seenMethods.Add(dedupeKey))
            {
                return;
            }

            target.Add(new XppCodeBlock
            {
                Scope = scope,
                Name = trimmedName,
                Code = normalized,
                IsDeclaration = false
            });
        }

        private static string GetChildValue(XElement parent, string localName)
        {
            if (parent == null)
            {
                return string.Empty;
            }

            var child = parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName);
            return child != null ? child.Value : string.Empty;
        }

        private static string InferMethodNameFromSource(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            foreach (string rawLine in code.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("//") || line.StartsWith("/*") || line.StartsWith("*") || line.StartsWith("["))
                {
                    continue;
                }

                int parenIndex = line.IndexOf('(');
                if (parenIndex > 0)
                {
                    string beforeParen = line.Substring(0, parenIndex).Trim();
                    string[] tokens = beforeParen.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length > 0)
                    {
                        return tokens[tokens.Length - 1];
                    }
                }
                break;
            }

            return null;
        }

        /// <summary>
        /// Normalizes X++ code extracted from XML:
        /// - Standardizes line endings to CRLF
        /// - Expands ONLY leading indentation tabs to 4 spaces (preserving literal tabs inside string literals)
        /// - Trims trailing whitespace on each line
        /// - Trims leading/trailing empty lines added by CDATA framing
        /// - Dedents common excess leading indentation while preserving relative indentation
        /// </summary>
        public static string NormalizeXppCode(string rawSource)
        {
            if (string.IsNullOrWhiteSpace(rawSource))
            {
                return string.Empty;
            }

            // XElement.Value already concatenates CDATA sections and unescapes XML entities (&lt;, &gt;, &amp;, &quot;, &apos;).
            string unified = rawSource.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] rawLines = unified.Split('\n');

            var lines = new List<string>(rawLines.Length);
            for (int i = 0; i < rawLines.Length; i++)
            {
                string expanded = ExpandLeadingTabs(rawLines[i]).TrimEnd(' ', '\t');
                lines.Add(expanded);
            }

            // Trim leading and trailing blank lines
            while (lines.Count > 0 && lines[0].Length == 0)
            {
                lines.RemoveAt(0);
            }
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            if (lines.Count == 0)
            {
                return string.Empty;
            }

            // Compute minimal common indentation across non-empty lines
            int minIndent = int.MaxValue;
            foreach (string line in lines)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                int spaces = 0;
                while (spaces < line.Length && line[spaces] == ' ')
                {
                    spaces++;
                }

                if (spaces < minIndent)
                {
                    minIndent = spaces;
                }
            }

            if (minIndent == int.MaxValue)
            {
                minIndent = 0;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                if (line.Length >= minIndent && minIndent > 0)
                {
                    line = line.Substring(minIndent);
                }

                if (i > 0)
                {
                    sb.Append("\r\n");
                }
                sb.Append(line);
            }

            return sb.ToString();
        }

        private static string ExpandLeadingTabs(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return string.Empty;
            }

            int idx = 0;
            bool hasLeadingTab = false;
            while (idx < line.Length && (line[idx] == ' ' || line[idx] == '\t'))
            {
                if (line[idx] == '\t')
                {
                    hasLeadingTab = true;
                }
                idx++;
            }

            if (!hasLeadingTab)
            {
                return line;
            }

            var sb = new StringBuilder(line.Length + 16);
            for (int i = 0; i < idx; i++)
            {
                if (line[i] == '\t')
                {
                    sb.Append("    ");
                }
                else
                {
                    sb.Append(line[i]);
                }
            }
            sb.Append(line, idx, line.Length - idx);
            return sb.ToString();
        }
    }
}
