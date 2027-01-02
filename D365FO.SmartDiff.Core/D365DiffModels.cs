using System;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Configuration options controlling D365 F&amp;O smart diff preprocessing.
    /// </summary>
    public sealed class D365DiffOptions
    {
        /// <summary>
        /// Enables D365 F&amp;O smart XML parsing and virtual diff view generation. Default: true.
        /// </summary>
        public bool EnableSmartDiff { get; set; } = true;

        /// <summary>
        /// When true, Section 2 displays only metadata properties that differ between left and right.
        /// When false, all flattened metadata properties are rendered on both sides. Default: true.
        /// </summary>
        public bool OnlyShowChangedMetadataProperties { get; set; } = true;

        /// <summary>
        /// When true, resolves D365 label references (@Model:LabelId / @SYS12345) into inline hints
        /// on metadata changes and code diff lines. Default: true.
        /// </summary>
        public bool EnableLabelHints { get; set; } = true;

        /// <summary>
        /// Enables Best Practice (BP) checking (Section 1). Default: false to avoid extra latency during routine diffs.
        /// </summary>
        public bool EnableBpCheck { get; set; } = false;

        /// <summary>
        /// Timeout in seconds when invoking out-of-process xppbp.exe. Default: 45 seconds.
        /// </summary>
        public int BpCheckTimeoutSeconds { get; set; } = 45;

        /// <summary>
        /// When true, ignores indentation and extra whitespace differences when computing code diffs. Default: false.
        /// </summary>
        public bool IgnoreWhitespace { get; set; } = false;

        /// <summary>
        /// When true, computes token-level intra-line change highlighting for modified lines. Default: true.
        /// </summary>
        public bool EnableInlineWordDiff { get; set; } = true;

        /// <summary>
        /// Optional custom path to D365 F&amp;O PackagesLocalDirectory. When empty, resolved automatically via SERVICEDRIVE.
        /// </summary>
        public string PackagesLocalDirectoryOverride { get; set; } = string.Empty;

        /// <summary>
        /// When true, parses D365 F&amp;O .label.txt files into a key-aligned structured diff table
        /// (Added / Modified / Removed label entries with comment changes). Default: true.
        /// </summary>
        public bool EnableStructuredLabelDiff { get; set; } = true;

        /// <summary>
        /// When true, checks sibling language .label.txt files (e.g. en-US vs zh-Hans / ja) for missing
        /// translations of added or modified label IDs. Default: false (opt-in).
        /// </summary>
        public bool EnableMissingLabelTranslationCheck { get; set; } = false;

        /// <summary>
        /// When true, separates symmetric StaticBP delta (+ New / - Fixed) from local workspace xppbp.exe
        /// diagnostics so pre-existing compiler BP warnings are not mislabeled as newly introduced. Default: true.
        /// </summary>
        public bool SeparateWorkspaceBpDiagnostics { get; set; } = true;

        /// <summary>
        /// Output file extension used for generated virtual diff files so editors apply X++ syntax highlighting.
        /// </summary>
        public string VirtualFileExtension { get; set; } = ".xpp";
    }

    /// <summary>
    /// Input request describing a pair of files being compared.
    /// </summary>
    public sealed class D365PreprocessRequest
    {
        /// <summary>
        /// Path to the left (source / server / base) file on disk. May be null or empty for added files.
        /// </summary>
        public string SourceFilePath { get; set; }

        /// <summary>
        /// Path to the right (target / local / shelved) file on disk. May be null or empty for deleted files.
        /// </summary>
        public string TargetFilePath { get; set; }

        /// <summary>
        /// Original workspace or server path of the item (used to infer extension, object name, and local model/package path for BP checks).
        /// </summary>
        public string OriginalLogicalPath { get; set; }

        /// <summary>
        /// Optional local workspace file path (if the right side corresponds to a real file in PackagesLocalDirectory or mapped TFVC folder).
        /// </summary>
        public string LocalWorkspaceFilePath { get; set; }

        /// <summary>
        /// Temporary directory where transformed virtual .xpp files should be written.
        /// </summary>
        public string OutputDirectory { get; set; }

        /// <summary>
        /// Display label for the left side.
        /// </summary>
        public string SourceLabel { get; set; }

        /// <summary>
        /// Display label for the right side.
        /// </summary>
        public string TargetLabel { get; set; }
    }

    /// <summary>
    /// Output of the D365 F&amp;O diff preprocessing pipeline.
    /// </summary>
    public sealed class D365PreprocessResult
    {
        /// <summary>
        /// True if the pair was recognized as a D365 F&amp;O XML object and transformed into virtual diff files;
        /// false if passed through untouched.
        /// </summary>
        public bool WasTransformed { get; set; }

        /// <summary>
        /// Detected D365 root element type (e.g., AxClass, AxTable), or null if passed through.
        /// </summary>
        public string ObjectType { get; set; }

        /// <summary>
        /// Detected D365 object name (from &lt;Name&gt; element or filename), or null if passed through.
        /// </summary>
        public string ObjectName { get; set; }

        /// <summary>
        /// Final left file path to send to the diff tool (virtual .xpp path if transformed, original path otherwise).
        /// </summary>
        public string SourceFilePath { get; set; }

        /// <summary>
        /// Final right file path to send to the diff tool (virtual .xpp path if transformed, original path otherwise).
        /// </summary>
        public string TargetFilePath { get; set; }

        /// <summary>
        /// Rendered left text content (populated when transformed).
        /// </summary>
        public string RenderedSourceContent { get; set; }

        /// <summary>
        /// Rendered right text content (populated when transformed).
        /// </summary>
        public string RenderedTargetContent { get; set; }

        /// <summary>
        /// Non-fatal diagnostic note (for example, fallback reason if XML was malformed).
        /// </summary>
        public string DiagnosticMessage { get; set; }

        public static D365PreprocessResult Passthrough(D365PreprocessRequest request, string diagnosticMessage = null)
        {
            return new D365PreprocessResult
            {
                WasTransformed = false,
                SourceFilePath = request != null ? request.SourceFilePath : null,
                TargetFilePath = request != null ? request.TargetFilePath : null,
                DiagnosticMessage = diagnosticMessage
            };
        }
    }
}
