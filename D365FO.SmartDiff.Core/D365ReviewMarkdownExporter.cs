using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Generates a clean Markdown Code Review summary from a list of <see cref="D365ReviewFileModel"/> items
    /// (localized to the active EN / ZH / JA language) for pasting into Azure DevOps, Teams, or PR comments.
    /// </summary>
    public static class D365ReviewMarkdownExporter
    {
        public static string BuildMarkdownSummary(string sessionTitle, IEnumerable<D365ReviewFileModel> models)
        {
            var list = models != null ? models.Where(m => m != null).ToList() : new List<D365ReviewFileModel>();
            var sb = new StringBuilder();

            string title = string.IsNullOrWhiteSpace(sessionTitle)
                ? D365Localization.Get("ReviewDefaultTitle")
                : sessionTitle.Trim();

            int totalFiles = list.Count;
            int totalAdded = list.Sum(m => m.AddedLines);
            int totalRemoved = list.Sum(m => m.RemovedLines);
            int totalMeta = list.Sum(m => m.MetadataChangeCount);
            int totalLabels = list.Sum(m => m.LabelChangeCount);
            int totalBpNew = list.Sum(m => m.BpAddedIssues != null ? m.BpAddedIssues.Count : 0);
            int totalBpFixed = list.Sum(m => m.BpRemovedIssues != null ? m.BpRemovedIssues.Count : 0);
            int totalBpCurrent = list.Sum(m => m.BpWorkspaceIssues != null ? m.BpWorkspaceIssues.Count : 0);

            sb.Append("## ").AppendLine(title);
            sb.AppendLine();
            sb.AppendLine(D365Localization.Format(
                "ExportMdOverviewFormat",
                totalFiles,
                totalAdded,
                totalRemoved,
                totalMeta,
                totalLabels,
                totalBpNew,
                totalBpFixed,
                totalBpCurrent));
            sb.AppendLine();

            // 1. Changed files table
            sb.Append("### ").AppendLine(D365Localization.Get("ExportMdSectionFiles"));
            sb.AppendLine();
            sb.AppendLine("| Status | Type | File | Diff | Metadata | Labels | BP |");
            sb.AppendLine("| --- | --- | --- | --- | :---: | :---: | --- |");
            foreach (var m in list)
            {
                string diffCell = m.IsBinaryFile
                    ? ("Binary" + (string.IsNullOrWhiteSpace(m.BinarySizeSummary) ? string.Empty : (" (" + m.BinarySizeSummary + ")")))
                    : string.Format("`+{0} -{1}`", m.AddedLines, m.RemovedLines);
                string metaCell = m.MetadataChangeCount > 0 ? m.MetadataChangeCount.ToString() : "-";
                string labelCell = m.LabelChangeCount > 0 ? m.LabelChangeCount.ToString() : "-";

                var bpParts = new List<string>();
                int bpAdd = m.BpAddedIssues != null ? m.BpAddedIssues.Count : 0;
                int bpRem = m.BpRemovedIssues != null ? m.BpRemovedIssues.Count : 0;
                int bpCur = m.BpWorkspaceIssues != null ? m.BpWorkspaceIssues.Count : 0;
                if (bpAdd > 0) bpParts.Add("+" + bpAdd);
                if (bpRem > 0) bpParts.Add("-" + bpRem);
                if (bpCur > 0) bpParts.Add("~" + bpCur);
                string bpCell = bpParts.Count > 0 ? string.Join(" ", bpParts) : "-";

                sb.Append("| ")
                  .Append(EscapeMd(m.ChangeStatusLabel ?? "Modified")).Append(" | ")
                  .Append(EscapeMd(m.ObjectType ?? "FILE")).Append(" | `")
                  .Append(EscapeMd(m.DisplayFileName ?? m.LogicalPath ?? string.Empty)).Append("` | ")
                  .Append(diffCell).Append(" | ")
                  .Append(metaCell).Append(" | ")
                  .Append(labelCell).Append(" | ")
                  .Append(bpCell).AppendLine(" |");
            }

            // 2. Metadata property changes
            var filesWithMeta = list.Where(m => m.MetadataChanges != null && m.MetadataChanges.Count > 0).ToList();
            if (filesWithMeta.Count > 0)
            {
                sb.AppendLine();
                sb.Append("### ").AppendLine(D365Localization.Get("ExportMdSectionMetadata"));
                foreach (var m in filesWithMeta)
                {
                    sb.AppendLine();
                    sb.Append("#### `").Append(EscapeMd(m.DisplayFileName)).Append("` (")
                      .Append(EscapeMd(m.ObjectType)).AppendLine(")");
                    sb.AppendLine();
                    sb.AppendLine("| Element | Property | Old | New | XPath |");
                    sb.AppendLine("| --- | --- | --- | --- | --- |");
                    foreach (var mc in m.MetadataChanges)
                    {
                        sb.Append("| ")
                          .Append(EscapeMd(mc.ElementPath)).Append(" | ")
                          .Append(EscapeMd(mc.PropertyDisplayName)).Append(" | `")
                          .Append(EscapeMd(mc.OldValue)).Append("` | `")
                          .Append(EscapeMd(mc.NewValue)).Append("` | `")
                          .Append(EscapeMd(mc.XPath)).AppendLine("` |");
                    }
                }
            }

            // 3. Structured label changes & missing translations
            var filesWithLabels = list.Where(m =>
                (m.LabelChanges != null && m.LabelChanges.Count > 0) ||
                (m.MissingLabelTranslations != null && m.MissingLabelTranslations.Count > 0)).ToList();
            if (filesWithLabels.Count > 0)
            {
                sb.AppendLine();
                sb.Append("### ").AppendLine(D365Localization.Get("ExportMdSectionLabels"));
                foreach (var m in filesWithLabels)
                {
                    sb.AppendLine();
                    sb.Append("#### `").Append(EscapeMd(m.DisplayFileName)).AppendLine("`");

                    if (m.MissingLabelTranslations != null && m.MissingLabelTranslations.Count > 0)
                    {
                        sb.AppendLine();
                        foreach (var miss in m.MissingLabelTranslations)
                        {
                            sb.Append("- ⚠️ `").Append(EscapeMd(miss.LabelId)).Append("` (")
                              .Append(EscapeMd(miss.SourceCulture)).Append(") → ")
                              .Append(D365Localization.Get("MissingTranslationBadge")).Append(": **")
                              .Append(EscapeMd(string.Join(", ", miss.MissingCultures))).AppendLine("**");
                        }
                    }

                    if (m.LabelChanges != null && m.LabelChanges.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine("| Label ID | Change | Old | New |");
                        sb.AppendLine("| --- | :---: | --- | --- |");
                        foreach (var lc in m.LabelChanges)
                        {
                            sb.Append("| `").Append(EscapeMd(lc.LabelId)).Append("` | ")
                              .Append(lc.ChangeKind).Append(" | ")
                              .Append(EscapeMd(lc.OldText)).Append(" | ")
                              .Append(EscapeMd(lc.NewText)).AppendLine(" |");
                        }
                    }
                }
            }

            // 4. BP Diagnostics
            var filesWithBp = list.Where(m =>
                (m.BpAddedIssues != null && m.BpAddedIssues.Count > 0) ||
                (m.BpRemovedIssues != null && m.BpRemovedIssues.Count > 0) ||
                (m.BpWorkspaceIssues != null && m.BpWorkspaceIssues.Count > 0)).ToList();
            if (filesWithBp.Count > 0)
            {
                sb.AppendLine();
                sb.Append("### ").AppendLine(D365Localization.Get("ExportMdSectionBp"));
                foreach (var m in filesWithBp)
                {
                    sb.AppendLine();
                    sb.Append("#### `").Append(EscapeMd(m.DisplayFileName)).AppendLine("`");
                    if (m.BpAddedIssues != null)
                    {
                        foreach (var d in m.BpAddedIssues)
                        {
                            sb.Append("- **+ New BP**: ").AppendLine(d.FormatLine().TrimStart('/', ' '));
                        }
                    }
                    if (m.BpRemovedIssues != null)
                    {
                        foreach (var d in m.BpRemovedIssues)
                        {
                            sb.Append("- **- Fixed BP**: ").AppendLine(d.FormatLine().TrimStart('/', ' '));
                        }
                    }
                    if (m.BpWorkspaceIssues != null)
                    {
                        foreach (var d in m.BpWorkspaceIssues)
                        {
                            sb.Append("- **Current BP (xppbp)**: ").AppendLine(d.FormatLine().TrimStart('/', ' '));
                        }
                    }
                }
            }

            return sb.ToString().TrimEnd();
        }

        private static string EscapeMd(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Replace("|", "\\|");
        }
    }
}
