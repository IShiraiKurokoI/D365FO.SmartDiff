using System;
using System.Collections.Generic;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Complete structured diff model for a single file displayed in the GitHub PR-style Multi-File Review window.
    /// Carries BOTH the D365 smart diff representation AND the raw XML representation so the user can toggle
    /// per-file between D365 Smart Diff and Native Raw XML Diff dynamically.
    /// </summary>
    public sealed class D365ReviewFileModel
    {
        public string DisplayFileName { get; set; }
        public string LogicalPath { get; set; }
        public string LocalWorkspaceFilePath { get; set; }
        public bool IsD365Object { get; set; }
        public bool IsLabelFile { get; set; }
        public string LabelFileId { get; set; }
        public string LabelCulture { get; set; }
        public bool IsBinaryFile { get; set; }
        public string BinarySizeSummary { get; set; }
        public string ObjectType { get; set; }
        public string ObjectName { get; set; }
        public string ChangeStatusLabel { get; set; } // Added / Deleted / Modified
        public bool OnlyShowChangedMetadataProperties { get; set; } = true;

        // Smart virtual .xpp file paths for "Open this file in dedicated VS Diff tab"
        public string SourceFilePath { get; set; }
        public string TargetFilePath { get; set; }

        // Original raw XML / raw file paths so user can dynamically switch to Native XML Diff per file
        public string RawSourceFilePath { get; set; }
        public string RawTargetFilePath { get; set; }
        public string RawLeftXml { get; set; }
        public string RawRightXml { get; set; }

        public string SourceLabelPrefix { get; set; }
        public string TargetLabelPrefix { get; set; }
        public string SourceLabelDetail { get; set; }
        public string TargetLabelDetail { get; set; }
        public string TempDirectory { get; set; }

        // Section 1: Best Practice diagnostics diff (StaticBP symmetric delta + xppbp workspace diagnostics)
        public bool BpCheckEnabled { get; set; }
        public string BpStatusSummary { get; set; }
        public List<BpDiagnosticItem> BpAddedIssues { get; set; } = new List<BpDiagnosticItem>();
        public List<BpDiagnosticItem> BpRemovedIssues { get; set; } = new List<BpDiagnosticItem>();
        public List<BpDiagnosticItem> BpWorkspaceIssues { get; set; } = new List<BpDiagnosticItem>();

        // Section 2: Metadata property changes with resolved D365 property names & Label hints
        public List<D365MetadataPropertyChange> MetadataChanges { get; set; } = new List<D365MetadataPropertyChange>();

        // Section 2B: Structured .label.txt key-aligned changes & optional missing cross-language translation alerts
        public List<D365LabelEntryChange> LabelChanges { get; set; } = new List<D365LabelEntryChange>();
        public List<D365MissingLabelTranslation> MissingLabelTranslations { get; set; } = new List<D365MissingLabelTranslation>();

        // Section 3: Pure X++ code diff (or raw file text diff for non-D365 files)
        public string PureLeftCode { get; set; }
        public string PureRightCode { get; set; }
        public UnifiedDiffResult CodeDiff { get; set; } = new UnifiedDiffResult();

        public int AddedLines { get { return CodeDiff != null ? CodeDiff.AddedLines : 0; } }
        public int RemovedLines { get { return CodeDiff != null ? CodeDiff.RemovedLines : 0; } }
        public int MetadataChangeCount { get { return MetadataChanges != null ? MetadataChanges.Count : 0; } }
        public int LabelChangeCount { get { return LabelChanges != null ? LabelChanges.Count : 0; } }
        public bool HasAnyVisualChanges
        {
            get
            {
                return IsBinaryFile ||
                       AddedLines > 0 ||
                       RemovedLines > 0 ||
                       MetadataChangeCount > 0 ||
                       LabelChangeCount > 0 ||
                       (MissingLabelTranslations != null && MissingLabelTranslations.Count > 0) ||
                       (BpAddedIssues != null && BpAddedIssues.Count > 0) ||
                       (BpRemovedIssues != null && BpRemovedIssues.Count > 0) ||
                       (BpWorkspaceIssues != null && BpWorkspaceIssues.Count > 0);
            }
        }
    }
}
