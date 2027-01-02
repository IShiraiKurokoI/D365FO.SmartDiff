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
        public int DocumentOrder { get; set; }
        public string ControlType { get; set; }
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
    /// Extracts clean, normalized, deterministically sorted X++ source code from D365 F&amp;O AOT XML files,
    /// assembling complete valid X++ classes matching Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.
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
            var controlTypeLookup = rootName == "AxForm"
                ? BuildFormControlTypeLookup(document.Root)
                : null;
            int orderCounter = 0;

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
                CollectMethods(rootMethods, string.Empty, null, result.Methods, seenMethods, ref orderCounter);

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
                        CollectMethods(dsMethods, dsScope, null, result.Methods, seenMethods, ref orderCounter);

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
                                CollectMethods(fieldMethods, fieldScope, null, result.Methods, seenMethods, ref orderCounter);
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
                        string ctrlType = ResolveControlType(ctrl, ctrlName, controlTypeLookup);
                        var ctrlMethods = ctrl.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                        CollectMethods(ctrlMethods, ctrlScope, ctrlType, result.Methods, seenMethods, ref orderCounter);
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
                            CollectSingleMethod(conflictMethod, conflictScope, null, result.Methods, seenMethods, ref orderCounter);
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
                CollectMethods(directMethods, string.Empty, null, result.Methods, seenMethods, ref orderCounter);
            }

            // 7. DeltaMethods on AxForm (AxFormDataSourceRoot.DeltaMethods, AxFormDataSourceField.DeltaMethods, AxFormControl.DeltaMethods)
            // All three serialize with [DataMember(Name="Methods")] directly under DataSources / Design in delta/V1 forms.
            if (rootName == "AxForm")
            {
                CollectFormDeltaMethods(document.Root, controlTypeLookup, result.Methods, seenMethods, ref orderCounter);
            }

            // 8. Promote root "classDeclaration" method to Declaration when <Declaration> is absent
            // (matches Microsoft SourceBuilder.GetCompleteSource for AxForm and AxQuery).
            if (string.IsNullOrWhiteSpace(result.Declaration))
            {
                var classDeclMethod = result.Methods.FirstOrDefault(m =>
                    string.IsNullOrEmpty(m.Scope) &&
                    string.Equals(m.Name, "classDeclaration", StringComparison.OrdinalIgnoreCase));
                if (classDeclMethod != null && !string.IsNullOrWhiteSpace(classDeclMethod.Code))
                {
                    result.Declaration = classDeclMethod.Code;
                    result.Methods.Remove(classDeclMethod);
                }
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
        /// Renders extracted X++ code into a complete, valid X++ source document matching Microsoft's
        /// <c>SourceBuilder.GetCompleteSource</c> (methods placed inside the class opening/closing braces
        /// with proper 4-space indentation, rather than closing the class right after &lt;Declaration&gt;).
        /// </summary>
        /// <param name="extraction">The extracted X++ code components.</param>
        /// <param name="preserveDocumentOrder">
        /// When true (e.g. when comparing a structured XML side against an &lt;UnparsableSource&gt; side),
        /// preserves original XML document order instead of alphabetical sorting so the diff stays noise-free.
        /// </param>
        public static string RenderXppSection(XppExtractionResult extraction, bool preserveDocumentOrder = false)
        {
            if (extraction == null || !extraction.HasAnyCode)
            {
                return "// (No X++ source code in this object)";
            }

            // Matches Microsoft SourceBuilder.GetCompleteSource:
            // When <UnparsableSource> is present, it already contains the full unified X++ editor buffer.
            if (!string.IsNullOrWhiteSpace(extraction.UnparsableSource))
            {
                return extraction.UnparsableSource;
            }

            var orderedMethods = preserveDocumentOrder
                ? extraction.Methods.OrderBy(m => m.DocumentOrder).ToList()
                : extraction.Methods;

            // Declaration-only object (no methods at all)
            if (orderedMethods.Count == 0)
            {
                return extraction.Declaration ?? string.Empty;
            }

            bool hasDeclaration = !string.IsNullOrWhiteSpace(extraction.Declaration);
            string declHead = null;
            string declTail = null;
            int memberIndentLevel = 0;
            bool wrapInsideClassBraces = false;

            if (hasDeclaration &&
                TrySplitDeclarationAtClassClosingBrace(extraction.Declaration, out declHead, out declTail, out memberIndentLevel))
            {
                wrapInsideClassBraces = true;
            }

            var sb = new StringBuilder();

            if (wrapInsideClassBraces)
            {
                sb.Append(declHead);
                // If declaration has no member variables (ends directly with '{'), start first method on the next line
                // (matches Microsoft SourceBuilder & VS X++ editor); otherwise leave one blank line after fields.
                sb.Append(declHead.EndsWith("{", StringComparison.Ordinal) ? "\r\n" : "\r\n\r\n");
            }
            else if (hasDeclaration)
            {
                sb.Append(extraction.Declaration);
                sb.Append("\r\n\r\n");
            }

            bool wroteAnyBodyMember = false;

            // 1. Root-level methods
            var rootMethods = orderedMethods.Where(m => string.IsNullOrEmpty(m.Scope)).ToList();
            for (int i = 0; i < rootMethods.Count; i++)
            {
                if (wroteAnyBodyMember)
                {
                    sb.Append("\r\n\r\n");
                }

                AppendIndentedBlock(sb, rootMethods[i].Code, memberIndentLevel);
                wroteAnyBodyMember = true;
            }

            // 2. Form DataSource (+ nested DataField) classes (matches SourceBuilder.AppendFormDataSource / AppendFormDataSourceField)
            var dataSourceMethods = orderedMethods
                .Where(m => !string.IsNullOrEmpty(m.Scope) &&
                            (m.Scope.StartsWith("DataSource:", StringComparison.Ordinal) ||
                             string.Equals(m.Scope, "DataSource", StringComparison.Ordinal)))
                .ToList();
            if (dataSourceMethods.Count > 0)
            {
                var dsOrder = new List<string>();
                var dsDirectMap = new Dictionary<string, List<XppCodeBlock>>(StringComparer.OrdinalIgnoreCase);
                var dsFieldOrder = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var dsFieldMap = new Dictionary<string, Dictionary<string, List<XppCodeBlock>>>(StringComparer.OrdinalIgnoreCase);

                foreach (var m in dataSourceMethods)
                {
                    ParseDataSourceScope(m.Scope, out string dsName, out string fieldName);
                    if (!dsDirectMap.ContainsKey(dsName))
                    {
                        dsOrder.Add(dsName);
                        dsDirectMap[dsName] = new List<XppCodeBlock>();
                        dsFieldOrder[dsName] = new List<string>();
                        dsFieldMap[dsName] = new Dictionary<string, List<XppCodeBlock>>(StringComparer.OrdinalIgnoreCase);
                    }

                    if (string.IsNullOrEmpty(fieldName))
                    {
                        dsDirectMap[dsName].Add(m);
                    }
                    else
                    {
                        if (!dsFieldMap[dsName].ContainsKey(fieldName))
                        {
                            dsFieldOrder[dsName].Add(fieldName);
                            dsFieldMap[dsName][fieldName] = new List<XppCodeBlock>();
                        }
                        dsFieldMap[dsName][fieldName].Add(m);
                    }
                }

                foreach (string dsName in dsOrder)
                {
                    if (wroteAnyBodyMember)
                    {
                        sb.Append("\r\n\r\n");
                    }

                    string dsIndent = MakeIndent(memberIndentLevel);
                    sb.Append(dsIndent).Append("[DataSource]\r\n");
                    sb.Append(dsIndent).Append("class ").Append(dsName).Append("\r\n");
                    sb.Append(dsIndent).Append("{\r\n");

                    bool wroteInDs = false;
                    foreach (var dm in dsDirectMap[dsName])
                    {
                        if (wroteInDs)
                        {
                            sb.Append("\r\n\r\n");
                        }
                        AppendIndentedBlock(sb, dm.Code, memberIndentLevel + 1);
                        wroteInDs = true;
                    }

                    foreach (string fieldName in dsFieldOrder[dsName])
                    {
                        if (wroteInDs)
                        {
                            sb.Append("\r\n\r\n");
                        }
                        string fieldIndent = MakeIndent(memberIndentLevel + 1);
                        sb.Append(fieldIndent).Append("[DataField]\r\n");
                        sb.Append(fieldIndent).Append("class ").Append(fieldName).Append("\r\n");
                        sb.Append(fieldIndent).Append("{\r\n");

                        var fieldMethods = dsFieldMap[dsName][fieldName];
                        for (int fi = 0; fi < fieldMethods.Count; fi++)
                        {
                            if (fi > 0)
                            {
                                sb.Append("\r\n\r\n");
                            }
                            AppendIndentedBlock(sb, fieldMethods[fi].Code, memberIndentLevel + 2);
                        }

                        sb.Append("\r\n").Append(fieldIndent).Append("}");
                        wroteInDs = true;
                    }

                    sb.Append("\r\n").Append(dsIndent).Append("}");
                    wroteAnyBodyMember = true;
                }
            }

            // 3. Form Control classes (matches SourceBuilder.AppendFormControl)
            var controlMethods = orderedMethods
                .Where(m => !string.IsNullOrEmpty(m.Scope) &&
                            (m.Scope.StartsWith("Control:", StringComparison.Ordinal) ||
                             string.Equals(m.Scope, "Control", StringComparison.Ordinal)))
                .ToList();
            if (controlMethods.Count > 0)
            {
                var ctrlOrder = new List<string>();
                var ctrlMap = new Dictionary<string, List<XppCodeBlock>>(StringComparer.OrdinalIgnoreCase);

                foreach (var m in controlMethods)
                {
                    string ctrlName = m.Scope.StartsWith("Control:", StringComparison.Ordinal)
                        ? m.Scope.Substring("Control:".Length)
                        : "Control";
                    if (!ctrlMap.ContainsKey(ctrlName))
                    {
                        ctrlOrder.Add(ctrlName);
                        ctrlMap[ctrlName] = new List<XppCodeBlock>();
                    }
                    ctrlMap[ctrlName].Add(m);
                }

                foreach (string ctrlName in ctrlOrder)
                {
                    if (wroteAnyBodyMember)
                    {
                        sb.Append("\r\n\r\n");
                    }

                    var methodsForCtrl = ctrlMap[ctrlName];
                    string ctrlType = methodsForCtrl.Select(m => m.ControlType).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
                    string ctrlIndent = MakeIndent(memberIndentLevel);

                    if (!string.IsNullOrWhiteSpace(ctrlType))
                    {
                        sb.Append(ctrlIndent).Append("[Control(\"").Append(ctrlType).Append("\")]\r\n");
                    }
                    else
                    {
                        sb.Append(ctrlIndent).Append("[Control]\r\n");
                    }

                    sb.Append(ctrlIndent).Append("class ").Append(ctrlName).Append("\r\n");
                    sb.Append(ctrlIndent).Append("{\r\n");

                    for (int ci = 0; ci < methodsForCtrl.Count; ci++)
                    {
                        if (ci > 0)
                        {
                            sb.Append("\r\n\r\n");
                        }
                        AppendIndentedBlock(sb, methodsForCtrl[ci].Code, memberIndentLevel + 1);
                    }

                    sb.Append("\r\n").Append(ctrlIndent).Append("}");
                    wroteAnyBodyMember = true;
                }
            }

            // 4. Form Conflict / any other scoped methods
            var otherMethods = orderedMethods
                .Where(m => !string.IsNullOrEmpty(m.Scope) &&
                            !m.Scope.StartsWith("DataSource:", StringComparison.Ordinal) &&
                            !string.Equals(m.Scope, "DataSource", StringComparison.Ordinal) &&
                            !m.Scope.StartsWith("Control:", StringComparison.Ordinal) &&
                            !string.Equals(m.Scope, "Control", StringComparison.Ordinal))
                .ToList();
            for (int i = 0; i < otherMethods.Count; i++)
            {
                if (wroteAnyBodyMember)
                {
                    sb.Append("\r\n\r\n");
                }

                string indent = MakeIndent(memberIndentLevel);
                sb.Append(indent).Append("// [").Append(otherMethods[i].Scope).Append("]\r\n");
                AppendIndentedBlock(sb, otherMethods[i].Code, memberIndentLevel);
                wroteAnyBodyMember = true;
            }

            if (wrapInsideClassBraces)
            {
                sb.Append("\r\n").Append(declTail);
            }

            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Splits an X++ class/table/form/query &lt;Declaration&gt; right before its closing '}'
        /// (mirroring Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.AppendClassDeclaration),
        /// ignoring '}' characters inside comments or string literals and supporting namespace wrappers.
        /// </summary>
        private static bool TrySplitDeclarationAtClassClosingBrace(
            string declaration,
            out string declHead,
            out string declTail,
            out int memberIndentLevel)
        {
            declHead = null;
            declTail = null;
            memberIndentLevel = 1;

            if (string.IsNullOrWhiteSpace(declaration))
            {
                return false;
            }

            bool hasNamespace = HasTopLevelNamespaceDeclaration(declaration);
            int lastBrace = FindLastCodeClosingBrace(declaration, declaration.Length - 1);
            if (lastBrace < 0)
            {
                return false;
            }

            int classCloseIndex = lastBrace;
            if (hasNamespace)
            {
                int innerBrace = FindLastCodeClosingBrace(declaration, lastBrace - 1);
                if (innerBrace >= 0)
                {
                    classCloseIndex = innerBrace;
                    memberIndentLevel = 2;
                }
            }

            // Ensure there is an actual opening '{' before the closing brace (so macros/fragments are not split)
            int openBraceBefore = declaration.LastIndexOf('{', classCloseIndex);
            if (openBraceBefore < 0)
            {
                return false;
            }

            // If the closing '}' is on its own line (only horizontal spaces before it), keep its line indentation in declTail.
            int lineStart = declaration.LastIndexOf('\n', classCloseIndex);
            lineStart = lineStart < 0 ? 0 : lineStart + 1;

            bool onlyIndentBeforeBrace = true;
            for (int i = lineStart; i < classCloseIndex; i++)
            {
                if (declaration[i] != ' ' && declaration[i] != '\t')
                {
                    onlyIndentBeforeBrace = false;
                    break;
                }
            }

            int splitPos = onlyIndentBeforeBrace ? lineStart : classCloseIndex;
            declHead = declaration.Substring(0, splitPos).TrimEnd('\r', '\n', ' ', '\t');
            declTail = declaration.Substring(splitPos).TrimEnd();

            return !string.IsNullOrWhiteSpace(declHead) && !string.IsNullOrWhiteSpace(declTail);
        }

        private static bool HasTopLevelNamespaceDeclaration(string declaration)
        {
            string[] lines = declaration.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            foreach (string rawLine in lines)
            {
                string trimmed = rawLine.TrimStart();
                if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal) ||
                    trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal) ||
                    trimmed.StartsWith("[", StringComparison.Ordinal) || trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (trimmed.StartsWith("namespace ", StringComparison.Ordinal) ||
                    trimmed.StartsWith("namespace\t", StringComparison.Ordinal))
                {
                    return true;
                }

                // First real non-using/non-comment statement is not a namespace declaration
                if (!trimmed.StartsWith("using ", StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return false;
        }

        private static int FindLastCodeClosingBrace(string code, int startIndex)
        {
            if (string.IsNullOrEmpty(code) || startIndex < 0)
            {
                return -1;
            }

            int idx = code.LastIndexOf('}', Math.Min(startIndex, code.Length - 1));
            while (idx >= 0 && IsInsideCommentOrString(code, idx))
            {
                idx = idx > 0 ? code.LastIndexOf('}', idx - 1) : -1;
            }

            return idx;
        }

        /// <summary>
        /// Scans forward up to <paramref name="targetIndex"/> to accurately determine whether that character
        /// lies inside a single-line comment (//), block comment (/* */), or string literal ("..." / '...').
        /// </summary>
        private static bool IsInsideCommentOrString(string text, int targetIndex)
        {
            bool inLineComment = false;
            bool inBlockComment = false;
            bool inDoubleQuote = false;
            bool inSingleQuote = false;
            bool verbatimString = false;

            int limit = Math.Min(targetIndex, text.Length - 1);
            for (int i = 0; i <= limit; i++)
            {
                char c = text[i];
                char next = i + 1 < text.Length ? text[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n')
                    {
                        inLineComment = false;
                    }
                    continue;
                }

                if (inBlockComment)
                {
                    if (c == '*' && next == '/')
                    {
                        if (i == targetIndex || i + 1 == targetIndex)
                        {
                            return true;
                        }
                        inBlockComment = false;
                        i++;
                    }
                    continue;
                }

                if (inDoubleQuote)
                {
                    if (!verbatimString && c == '\\' && next != '\0')
                    {
                        if (i + 1 == targetIndex)
                        {
                            return true;
                        }
                        i++;
                        continue;
                    }
                    if (c == '"')
                    {
                        if (verbatimString && next == '"')
                        {
                            i++;
                            continue;
                        }
                        if (i == targetIndex)
                        {
                            return true;
                        }
                        inDoubleQuote = false;
                        verbatimString = false;
                    }
                    continue;
                }

                if (inSingleQuote)
                {
                    if (!verbatimString && c == '\\' && next != '\0')
                    {
                        if (i + 1 == targetIndex)
                        {
                            return true;
                        }
                        i++;
                        continue;
                    }
                    if (c == '\'')
                    {
                        if (verbatimString && next == '\'')
                        {
                            i++;
                            continue;
                        }
                        if (i == targetIndex)
                        {
                            return true;
                        }
                        inSingleQuote = false;
                        verbatimString = false;
                    }
                    continue;
                }

                if (i == targetIndex)
                {
                    return false;
                }

                if (c == '/' && next == '/')
                {
                    inLineComment = true;
                    i++;
                }
                else if (c == '/' && next == '*')
                {
                    inBlockComment = true;
                    i++;
                }
                else if (c == '@' && (next == '"' || next == '\''))
                {
                    verbatimString = true;
                    inDoubleQuote = next == '"';
                    inSingleQuote = next == '\'';
                    i++;
                }
                else if (c == '"')
                {
                    inDoubleQuote = true;
                    verbatimString = false;
                }
                else if (c == '\'')
                {
                    inSingleQuote = true;
                    verbatimString = false;
                }
            }

            return inLineComment || inBlockComment || inDoubleQuote || inSingleQuote;
        }

        private static void ParseDataSourceScope(string scope, out string dsName, out string fieldName)
        {
            dsName = "DataSource";
            fieldName = null;

            if (string.IsNullOrEmpty(scope))
            {
                return;
            }

            string rest = scope.StartsWith("DataSource:", StringComparison.Ordinal)
                ? scope.Substring("DataSource:".Length)
                : (string.Equals(scope, "DataSource", StringComparison.Ordinal) ? "DataSource" : scope);

            int fieldMarker = rest.IndexOf(".Field:", StringComparison.Ordinal);
            if (fieldMarker >= 0)
            {
                dsName = rest.Substring(0, fieldMarker);
                fieldName = rest.Substring(fieldMarker + ".Field:".Length);
            }
            else
            {
                dsName = rest;
            }
        }

        private static void AppendIndentedBlock(StringBuilder sb, string code, int indentLevel)
        {
            if (string.IsNullOrEmpty(code))
            {
                return;
            }

            if (indentLevel <= 0)
            {
                sb.Append(code);
                return;
            }

            string indent = MakeIndent(indentLevel);
            string[] lines = code.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append("\r\n");
                }
                if (lines[i].Length > 0)
                {
                    sb.Append(indent).Append(lines[i]);
                }
            }
        }

        private static string MakeIndent(int indentLevel)
        {
            return indentLevel <= 0 ? string.Empty : new string(' ', indentLevel * 4);
        }

        private static Dictionary<string, string> BuildFormControlTypeLookup(XElement formRoot)
        {
            var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var design = formRoot.Elements().FirstOrDefault(e => e.Name.LocalName == "Design");
            if (design == null)
            {
                return lookup;
            }

            foreach (var elem in design.Descendants())
            {
                string name = GetChildValue(elem, "Name").Trim();
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                string ctrlType = GetChildValue(elem, "Type").Trim();
                if (string.IsNullOrEmpty(ctrlType))
                {
                    var xsiType = elem.Attributes().FirstOrDefault(a => a.Name.LocalName == "type");
                    if (xsiType != null && !string.IsNullOrWhiteSpace(xsiType.Value))
                    {
                        ctrlType = NormalizeFormControlTypeName(xsiType.Value);
                    }
                }

                if (!string.IsNullOrEmpty(ctrlType) && !lookup.ContainsKey(name))
                {
                    lookup[name] = ctrlType;
                }
            }

            return lookup;
        }

        private static string ResolveControlType(XElement ctrlElement, string ctrlName, Dictionary<string, string> lookup)
        {
            string directType = GetChildValue(ctrlElement, "Type").Trim();
            if (!string.IsNullOrEmpty(directType))
            {
                return directType;
            }

            if (!string.IsNullOrWhiteSpace(ctrlName) && lookup != null && lookup.TryGetValue(ctrlName.Trim(), out string found))
            {
                return found;
            }

            return null;
        }

        private static string NormalizeFormControlTypeName(string rawType)
        {
            string t = rawType.Trim();
            int colon = t.LastIndexOf(':');
            if (colon >= 0)
            {
                t = t.Substring(colon + 1);
            }
            if (t.StartsWith("AxForm", StringComparison.Ordinal) && t.EndsWith("Control", StringComparison.Ordinal) && t.Length > 13)
            {
                t = t.Substring(6, t.Length - 13);
            }
            return t;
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

        private static void CollectFormDeltaMethods(
            XElement formRoot,
            Dictionary<string, string> controlTypeLookup,
            List<XppCodeBlock> target,
            HashSet<string> seenMethods,
            ref int orderCounter)
        {
            var dataSources = formRoot.Elements().FirstOrDefault(e => e.Name.LocalName == "DataSources");
            if (dataSources != null)
            {
                foreach (var ds in dataSources.Elements())
                {
                    string dsName = GetChildValue(ds, "Name");
                    string dsScope = string.IsNullOrWhiteSpace(dsName) ? "DataSource" : "DataSource:" + dsName;
                    var dsMethods = ds.Elements().FirstOrDefault(e => e.Name.LocalName == "Methods");
                    CollectMethods(dsMethods, dsScope, null, target, seenMethods, ref orderCounter);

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
                            CollectMethods(fieldMethods, fieldScope, null, target, seenMethods, ref orderCounter);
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
                    string ctrlType = ResolveControlType(parentCtrl, ctrlName, controlTypeLookup);
                    CollectMethods(methodsElem, ctrlScope, ctrlType, target, seenMethods, ref orderCounter);
                }
            }
        }

        private static void CollectMethods(
            XElement methodsContainer,
            string scope,
            string controlType,
            List<XppCodeBlock> target,
            HashSet<string> seenMethods,
            ref int orderCounter)
        {
            if (methodsContainer == null)
            {
                return;
            }

            foreach (var methodElem in methodsContainer.Elements().Where(e => e.Name.LocalName == "Method" || e.Name.LocalName == "AxMethod"))
            {
                CollectSingleMethod(methodElem, scope, controlType, target, seenMethods, ref orderCounter);
            }
        }

        private static void CollectSingleMethod(
            XElement methodElem,
            string scope,
            string controlType,
            List<XppCodeBlock> target,
            HashSet<string> seenMethods,
            ref int orderCounter)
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
                IsDeclaration = false,
                DocumentOrder = orderCounter++,
                ControlType = controlType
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
