using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Unified preprocessing pipeline for D365 F&amp;O TFVC file comparisons.
    /// Intercepts single-file, multi-file, Shelveset/Code Review, and Combined diffs before launching VS Diff or external diff tools.
    /// Non-D365 files (.csproj, App.config, AxLabelFile, generic XML, etc.) are passed through 100% untouched.
    /// </summary>
    public sealed class D365DiffPreprocessor
    {
        private readonly D365BpService _bpService;

        public D365DiffPreprocessor()
            : this(new D365BpService())
        {
        }

        public D365DiffPreprocessor(D365BpService bpService)
        {
            _bpService = bpService ?? new D365BpService();
        }

        /// <summary>
        /// Preprocesses a pair of files on disk. Writes transformed virtual .xpp files to request.OutputDirectory
        /// when the pair represents a supported D365 F&amp;O AOT XML object.
        /// </summary>
        public async Task<D365PreprocessResult> PreprocessAsync(
            D365PreprocessRequest request,
            D365DiffOptions options,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            options = options ?? new D365DiffOptions();
            if (!options.EnableSmartDiff)
            {
                return D365PreprocessResult.Passthrough(request, "D365 Smart Diff disabled in Options.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Strict file extension filter: only .xml files are inspected
            string pathToCheck = !string.IsNullOrWhiteSpace(request.OriginalLogicalPath)
                ? request.OriginalLogicalPath
                : (!string.IsNullOrWhiteSpace(request.TargetFilePath) ? request.TargetFilePath : request.SourceFilePath);

            if (!D365XmlDetector.IsEligibleFilePath(pathToCheck))
            {
                return D365PreprocessResult.Passthrough(request);
            }

            string sourceXml = ReadFileTextIfExists(request.SourceFilePath);
            string targetXml = ReadFileTextIfExists(request.TargetFilePath);

            var result = await PreprocessXmlContentAsync(
                sourceXml,
                targetXml,
                pathToCheck,
                request.LocalWorkspaceFilePath,
                options,
                cancellationToken).ConfigureAwait(false);

            if (!result.WasTransformed)
            {
                return D365PreprocessResult.Passthrough(request, result.DiagnosticMessage);
            }

            // Write virtual .xpp diff files into OutputDirectory
            string outputDir = request.OutputDirectory;
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                outputDir = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", Path.GetRandomFileName());
            }

            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(pathToCheck));
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = SanitizeFileName(result.ObjectName);
            }
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = "D365Object";
            }

            string virtualExt = string.IsNullOrWhiteSpace(options.VirtualFileExtension) ? ".xpp" : options.VirtualFileExtension;
            if (!virtualExt.StartsWith(".", StringComparison.Ordinal))
            {
                virtualExt = "." + virtualExt;
            }

            string virtualSourcePath = Path.Combine(outputDir, "source_" + baseName + virtualExt);
            string virtualTargetPath = Path.Combine(outputDir, "target_" + baseName + virtualExt);

            File.WriteAllText(virtualSourcePath, result.RenderedSourceContent ?? string.Empty, new UTF8Encoding(false));
            File.WriteAllText(virtualTargetPath, result.RenderedTargetContent ?? string.Empty, new UTF8Encoding(false));

            result.SourceFilePath = virtualSourcePath;
            result.TargetFilePath = virtualTargetPath;
            return result;
        }

        /// <summary>
        /// Pure in-memory preprocessing entry point (ideal for unit testing and direct text transformation).
        /// </summary>
        public async Task<D365PreprocessResult> PreprocessXmlContentAsync(
            string sourceXmlContent,
            string targetXmlContent,
            string logicalFilePath,
            string localWorkspaceFilePath,
            D365DiffOptions options,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            options = options ?? new D365DiffOptions();
            if (!options.EnableSmartDiff)
            {
                return new D365PreprocessResult { WasTransformed = false };
            }

            if (!string.IsNullOrWhiteSpace(logicalFilePath) && !D365XmlDetector.IsEligibleFilePath(logicalFilePath))
            {
                return new D365PreprocessResult { WasTransformed = false };
            }

            cancellationToken.ThrowIfCancellationRequested();

            XDocument sourceDoc = D365XmlDetector.TryParseXmlSafe(sourceXmlContent);
            XDocument targetDoc = D365XmlDetector.TryParseXmlSafe(targetXmlContent);

            bool sourceIsD365 = D365XmlDetector.IsD365SourceXml(sourceDoc, out string sourceType, out string sourceName);
            bool targetIsD365 = D365XmlDetector.IsD365SourceXml(targetDoc, out string targetType, out string targetName);

            // Handle Added or Deleted D365 objects cleanly:
            // - If one side is valid D365 XML and the other side is empty/whitespace -> transform both sides!
            // - If NEITHER side is D365 XML (e.g. App.config, AxLabelFile, generic XML) -> passthrough!
            // - If one side has non-empty non-D365 XML -> passthrough to avoid hiding unexpected XML changes.
            bool sourceIsEmpty = string.IsNullOrWhiteSpace(sourceXmlContent);
            bool targetIsEmpty = string.IsNullOrWhiteSpace(targetXmlContent);

            bool shouldTransform =
                (sourceIsD365 && targetIsD365) ||
                (sourceIsD365 && targetIsEmpty) ||
                (targetIsD365 && sourceIsEmpty);

            if (!shouldTransform)
            {
                return new D365PreprocessResult { WasTransformed = false };
            }

            string objectType = targetIsD365 ? targetType : sourceType;
            string objectName = !string.IsNullOrWhiteSpace(targetName)
                ? targetName
                : (!string.IsNullOrWhiteSpace(sourceName)
                    ? sourceName
                    : Path.GetFileNameWithoutExtension(logicalFilePath ?? string.Empty));

            // Section 3 extraction (needed before BP check so static BP rules can inspect extracted X++)
            var sourceCode = sourceIsD365 ? D365XppExtractor.Extract(sourceDoc) : new XppExtractionResult();
            var targetCode = targetIsD365 ? D365XppExtractor.Extract(targetDoc) : new XppExtractionResult();

            // Section 1: Best Practice (BP) check (async + cached, only when enabled)
            string sourceBpText;
            string targetBpText;
            if (options.EnableBpCheck)
            {
                var sourceBpTask = _bpService.CheckAsync(
                    sourceDoc,
                    sourceCode,
                    sourceXmlContent,
                    objectType,
                    objectName,
                    localWorkspaceFilePath: null,
                    isLocalWorkspaceSide: false,
                    timeoutSeconds: options.BpCheckTimeoutSeconds,
                    cancellationToken: cancellationToken);

                var targetBpTask = _bpService.CheckAsync(
                    targetDoc,
                    targetCode,
                    targetXmlContent,
                    objectType,
                    objectName,
                    localWorkspaceFilePath: localWorkspaceFilePath,
                    isLocalWorkspaceSide: !string.IsNullOrWhiteSpace(localWorkspaceFilePath),
                    timeoutSeconds: options.BpCheckTimeoutSeconds,
                    cancellationToken: cancellationToken);

                await Task.WhenAll(sourceBpTask, targetBpTask).ConfigureAwait(false);
                sourceBpText = sourceBpTask.Result.RenderSection();
                targetBpText = targetBpTask.Result.RenderSection();
            }
            else
            {
                const string bpDisabled = "// (BP Check disabled - enable in Tools -> Options -> Dynamics 365 FnO Smart Diff)";
                sourceBpText = bpDisabled;
                targetBpText = bpDisabled;
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Section 2: Metadata / property diff (enriched with official D365 AOT Designer property display names + XPath)
            var sourceMetadata = sourceIsD365 ? D365MetadataFlattener.FlattenWithXPath(sourceDoc) : null;
            var targetMetadata = targetIsD365 ? D365MetadataFlattener.FlattenWithXPath(targetDoc) : null;
            var metadataChanges = D365PropertyMetadataResolver.BuildPropertyChanges(
                objectType,
                sourceMetadata,
                targetMetadata,
                options.OnlyShowChangedMetadataProperties,
                options.EnableLabelHints,
                options.PackagesLocalDirectoryOverride);
            var metadataDiff = RenderResolvedMetadataLines(metadataChanges, options.OnlyShowChangedMetadataProperties);

            // Section 3: X++ source code — invoke Microsoft official SourceBuilder.GetCompleteSource first,
            // falling back to SourceBuilder-aligned XML rendering only when official D365 DLLs are unavailable.
            RenderXppPairOfficialFirst(
                sourceXmlContent, sourceType, sourceCode,
                targetXmlContent, targetType, targetCode,
                allowEmptyString: false,
                out string sourceXppText,
                out string targetXppText);

            string metadataHeaderSuffix = options.OnlyShowChangedMetadataProperties
                ? string.Format("Changed Only | +{0} -{1} ~{2}", metadataDiff.AddedCount, metadataDiff.RemovedCount, metadataDiff.ModifiedCount)
                : "All Flattened Properties";

            string renderedSource = BuildVirtualDocument(
                objectType,
                objectName,
                metadataHeaderSuffix,
                sourceBpText,
                metadataDiff.LeftText,
                sourceXppText);

            string renderedTarget = BuildVirtualDocument(
                objectType,
                objectName,
                metadataHeaderSuffix,
                targetBpText,
                metadataDiff.RightText,
                targetXppText);

            return new D365PreprocessResult
            {
                WasTransformed = true,
                ObjectType = objectType,
                ObjectName = objectName,
                RenderedSourceContent = renderedSource,
                RenderedTargetContent = renderedTarget
            };
        }

        /// <summary>
        /// Builds a complete GitHub PR-style structured review model for a file pair (supporting both D365 AOT XML and non-D365 files),
        /// while also preparing virtual .xpp diff files on disk so the user can open any individual file in a dedicated VS Diff tab.
        /// </summary>
        public async Task<D365ReviewFileModel> BuildReviewFileAsync(
            D365PreprocessRequest request,
            D365DiffOptions options,
            int contextLines = 3,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            options = options ?? new D365DiffOptions();
            cancellationToken.ThrowIfCancellationRequested();

            string logicalPath = !string.IsNullOrWhiteSpace(request.OriginalLogicalPath)
                ? request.OriginalLogicalPath
                : (!string.IsNullOrWhiteSpace(request.TargetFilePath) ? request.TargetFilePath : request.SourceFilePath);

            string displayFileName = Path.GetFileName(logicalPath ?? string.Empty);

            // Binary file protection: detect binary extensions or NUL bytes (excluding UTF-16/UTF-32 BOMs)
            // before reading as text so PR Review never renders garbled binary output or stalls the diff engine.
            bool isBinary = IsLikelyBinaryFile(request.SourceFilePath, logicalPath) ||
                            IsLikelyBinaryFile(request.TargetFilePath, logicalPath);
            if (isBinary)
            {
                long sourceLen = SafeGetFileLength(request.SourceFilePath);
                long targetLen = SafeGetFileLength(request.TargetFilePath);
                string binaryChangeStatus = "Modified";
                string sizeSummary;

                if (sourceLen <= 0 && targetLen > 0)
                {
                    binaryChangeStatus = "Added";
                    sizeSummary = FormatFileSize(targetLen);
                }
                else if (sourceLen > 0 && targetLen <= 0)
                {
                    binaryChangeStatus = "Deleted";
                    sizeSummary = FormatFileSize(sourceLen);
                }
                else if (sourceLen >= 0 && targetLen >= 0)
                {
                    sizeSummary = string.Format("{0} -> {1}", FormatFileSize(sourceLen), FormatFileSize(targetLen));
                }
                else if (targetLen >= 0)
                {
                    sizeSummary = FormatFileSize(targetLen);
                }
                else if (sourceLen >= 0)
                {
                    sizeSummary = FormatFileSize(sourceLen);
                }
                else
                {
                    sizeSummary = string.Empty;
                }

                string binaryExt = SafeGetExtension(displayFileName).TrimStart('.').ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(binaryExt))
                {
                    binaryExt = "BINARY";
                }

                return new D365ReviewFileModel
                {
                    DisplayFileName = displayFileName,
                    LogicalPath = logicalPath,
                    LocalWorkspaceFilePath = request.LocalWorkspaceFilePath,
                    IsD365Object = false,
                    IsBinaryFile = true,
                    BinarySizeSummary = sizeSummary,
                    ObjectType = binaryExt,
                    ObjectName = displayFileName,
                    ChangeStatusLabel = binaryChangeStatus,
                    OnlyShowChangedMetadataProperties = options.OnlyShowChangedMetadataProperties,
                    SourceFilePath = request.SourceFilePath,
                    TargetFilePath = request.TargetFilePath,
                    RawSourceFilePath = request.SourceFilePath,
                    RawTargetFilePath = request.TargetFilePath,
                    TempDirectory = request.OutputDirectory,
                    BpCheckEnabled = false,
                    CodeDiff = new UnifiedDiffResult()
                };
            }

            string rawSource = ReadFileTextIfExists(request.SourceFilePath);
            string rawTarget = ReadFileTextIfExists(request.TargetFilePath);

            string changeStatus = "Modified";
            if (string.IsNullOrWhiteSpace(rawSource) && !string.IsNullOrWhiteSpace(rawTarget))
            {
                changeStatus = "Added";
            }
            else if (!string.IsNullOrWhiteSpace(rawSource) && string.IsNullOrWhiteSpace(rawTarget))
            {
                changeStatus = "Deleted";
            }

            var model = new D365ReviewFileModel
            {
                DisplayFileName = displayFileName,
                LogicalPath = logicalPath,
                LocalWorkspaceFilePath = request.LocalWorkspaceFilePath,
                ChangeStatusLabel = changeStatus,
                OnlyShowChangedMetadataProperties = options.OnlyShowChangedMetadataProperties,
                SourceFilePath = request.SourceFilePath,
                TargetFilePath = request.TargetFilePath,
                RawSourceFilePath = request.SourceFilePath,
                RawTargetFilePath = request.TargetFilePath,
                RawLeftXml = rawSource,
                RawRightXml = rawTarget,
                TempDirectory = request.OutputDirectory,
                BpCheckEnabled = options.EnableBpCheck
            };

            bool eligibleD365 = options.EnableSmartDiff && D365XmlDetector.IsEligibleFilePath(logicalPath);
            if (eligibleD365)
            {
                var sourceDoc = D365XmlDetector.TryParseXmlSafe(rawSource);
                var targetDoc = D365XmlDetector.TryParseXmlSafe(rawTarget);
                bool sourceIsD365 = D365XmlDetector.IsD365SourceXml(sourceDoc, out string sourceType, out string sourceName);
                bool targetIsD365 = D365XmlDetector.IsD365SourceXml(targetDoc, out string targetType, out string targetName);

                bool sourceIsEmpty = string.IsNullOrWhiteSpace(rawSource);
                bool targetIsEmpty = string.IsNullOrWhiteSpace(rawTarget);

                if ((sourceIsD365 && targetIsD365) || (sourceIsD365 && targetIsEmpty) || (targetIsD365 && sourceIsEmpty))
                {
                    string objectType = targetIsD365 ? targetType : sourceType;
                    string objectName = !string.IsNullOrWhiteSpace(targetName)
                        ? targetName
                        : (!string.IsNullOrWhiteSpace(sourceName) ? sourceName : Path.GetFileNameWithoutExtension(displayFileName));

                    model.IsD365Object = true;
                    model.ObjectType = objectType;
                    model.ObjectName = objectName;

                    var sourceCode = sourceIsD365 ? D365XppExtractor.Extract(sourceDoc) : new XppExtractionResult();
                    var targetCode = targetIsD365 ? D365XppExtractor.Extract(targetDoc) : new XppExtractionResult();

                    // Section 1: BP diagnostics diff
                    string sourceBpText;
                    string targetBpText;
                    if (options.EnableBpCheck)
                    {
                        var sourceBpTask = _bpService.CheckAsync(sourceDoc, sourceCode, rawSource, objectType, objectName, null, false, options.BpCheckTimeoutSeconds, cancellationToken);
                        var targetBpTask = _bpService.CheckAsync(targetDoc, targetCode, rawTarget, objectType, objectName, request.LocalWorkspaceFilePath, !string.IsNullOrWhiteSpace(request.LocalWorkspaceFilePath), options.BpCheckTimeoutSeconds, cancellationToken);
                        await Task.WhenAll(sourceBpTask, targetBpTask).ConfigureAwait(false);

                        PopulateBpDelta(model, sourceBpTask.Result, targetBpTask.Result, options.SeparateWorkspaceBpDiagnostics);
                        sourceBpText = sourceBpTask.Result.RenderSection();
                        targetBpText = targetBpTask.Result.RenderSection();
                    }
                    else
                    {
                        const string bpDisabled = "// (BP Check disabled - enable in Tools -> Options -> Dynamics 365 FnO Smart Diff)";
                        sourceBpText = bpDisabled;
                        targetBpText = bpDisabled;
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    // Section 2: Metadata changes with resolved D365 display names + exact XPath + label hints
                    var sourceMeta = sourceIsD365 ? D365MetadataFlattener.FlattenWithXPath(sourceDoc) : null;
                    var targetMeta = targetIsD365 ? D365MetadataFlattener.FlattenWithXPath(targetDoc) : null;
                    model.MetadataChanges = D365PropertyMetadataResolver.BuildPropertyChanges(
                        objectType,
                        sourceMeta,
                        targetMeta,
                        options.OnlyShowChangedMetadataProperties,
                        options.EnableLabelHints,
                        options.PackagesLocalDirectoryOverride);

                    // Section 3: Pure X++ code diff — invoke Microsoft official SourceBuilder.GetCompleteSource first
                    // (NO header banner mixed into diff text -> line 1 edits never collide with headers!)
                    RenderXppPairOfficialFirst(
                        rawSource, sourceType, sourceCode,
                        rawTarget, targetType, targetCode,
                        allowEmptyString: true,
                        out string pureLeftXpp,
                        out string pureRightXpp);

                    model.PureLeftCode = pureLeftXpp;
                    model.PureRightCode = pureRightXpp;
                    model.CodeDiff = UnifiedDiffEngine.ComputeDiff(
                        pureLeftXpp,
                        pureRightXpp,
                        contextLines,
                        options.IgnoreWhitespace,
                        options.EnableInlineWordDiff);
                    if (options.EnableLabelHints)
                    {
                        D365LabelResolver.EnrichDiffWithLabelHints(model.CodeDiff, options.PackagesLocalDirectoryOverride);
                    }

                    // Also emit virtual .xpp files for one-click "Open in VS Diff"
                    var metadataDiff = RenderResolvedMetadataLines(model.MetadataChanges, options.OnlyShowChangedMetadataProperties);
                    string metadataHeaderSuffix = options.OnlyShowChangedMetadataProperties
                        ? string.Format("Changed Only | +{0} -{1} ~{2}", metadataDiff.AddedCount, metadataDiff.RemovedCount, metadataDiff.ModifiedCount)
                        : "All Flattened Properties";

                    string virtualSourceXpp = sourceCode.HasAnyCode ? pureLeftXpp : "// (No X++ source code in this object)";
                    string virtualTargetXpp = targetCode.HasAnyCode ? pureRightXpp : "// (No X++ source code in this object)";
                    string virtualSource = BuildVirtualDocument(objectType, objectName, metadataHeaderSuffix, sourceBpText, metadataDiff.LeftText, virtualSourceXpp);
                    string virtualTarget = BuildVirtualDocument(objectType, objectName, metadataHeaderSuffix, targetBpText, metadataDiff.RightText, virtualTargetXpp);

                    WriteVirtualXppFiles(request, options, displayFileName, objectName, virtualSource, virtualTarget, out string virtualSrcPath, out string virtualTgtPath);
                    model.SourceFilePath = virtualSrcPath;
                    model.TargetFilePath = virtualTgtPath;
                    return model;
                }
            }

            // Structured D365 F&O .label.txt file diff (key-aligned Added/Modified/Removed table + raw text toggle)
            if (options.EnableStructuredLabelDiff && D365LabelDiffEngine.IsLabelTxtFile(logicalPath))
            {
                D365LabelDiffEngine.TryParseLabelFileInfo(logicalPath, out string labelFileId, out string labelCulture);
                model.IsD365Object = false;
                model.IsLabelFile = true;
                model.LabelFileId = labelFileId;
                model.LabelCulture = labelCulture;
                model.ObjectType = "AxLabel";
                model.ObjectName = displayFileName;
                model.LabelChanges = D365LabelDiffEngine.ComputeLabelChanges(rawSource, rawTarget);
                model.PureLeftCode = rawSource;
                model.PureRightCode = rawTarget;
                model.CodeDiff = UnifiedDiffEngine.ComputeDiff(
                    rawSource,
                    rawTarget,
                    contextLines,
                    options.IgnoreWhitespace,
                    options.EnableInlineWordDiff);
                return model;
            }

            // Non-D365 file: compute pure unified diff directly on raw text
            model.IsD365Object = false;
            model.ObjectType = Path.GetExtension(displayFileName ?? string.Empty).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(model.ObjectType))
            {
                model.ObjectType = "FILE";
            }
            model.ObjectName = displayFileName;
            model.PureLeftCode = rawSource;
            model.PureRightCode = rawTarget;
            model.CodeDiff = UnifiedDiffEngine.ComputeDiff(
                rawSource,
                rawTarget,
                contextLines,
                options.IgnoreWhitespace,
                options.EnableInlineWordDiff);
            if (options.EnableLabelHints)
            {
                D365LabelResolver.EnrichDiffWithLabelHints(model.CodeDiff, options.PackagesLocalDirectoryOverride);
            }
            return model;
        }

        /// <summary>
        /// Runs Best Practice (BP) checks on demand for an already-built <see cref="D365ReviewFileModel"/>
        /// inside the PR Review window and refreshes its virtual .xpp files with Section 1 BP results.
        /// </summary>
        public async Task RunOnDemandBpCheckAsync(
            D365ReviewFileModel model,
            D365DiffOptions options,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (model == null || !model.IsD365Object)
            {
                return;
            }

            options = options ?? new D365DiffOptions();
            cancellationToken.ThrowIfCancellationRequested();

            string rawSource = model.RawLeftXml ?? ReadFileTextIfExists(model.RawSourceFilePath);
            string rawTarget = model.RawRightXml ?? ReadFileTextIfExists(model.RawTargetFilePath);

            var sourceDoc = D365XmlDetector.TryParseXmlSafe(rawSource);
            var targetDoc = D365XmlDetector.TryParseXmlSafe(rawTarget);
            var sourceCode = sourceDoc != null ? D365XppExtractor.Extract(sourceDoc) : new XppExtractionResult();
            var targetCode = targetDoc != null ? D365XppExtractor.Extract(targetDoc) : new XppExtractionResult();

            var sourceBpTask = _bpService.CheckAsync(
                sourceDoc, sourceCode, rawSource, model.ObjectType, model.ObjectName,
                null, false, options.BpCheckTimeoutSeconds, cancellationToken);

            var targetBpTask = _bpService.CheckAsync(
                targetDoc, targetCode, rawTarget, model.ObjectType, model.ObjectName,
                model.LocalWorkspaceFilePath, !string.IsNullOrWhiteSpace(model.LocalWorkspaceFilePath),
                options.BpCheckTimeoutSeconds, cancellationToken);

            await Task.WhenAll(sourceBpTask, targetBpTask).ConfigureAwait(false);

            model.BpCheckEnabled = true;
            PopulateBpDelta(model, sourceBpTask.Result, targetBpTask.Result, options.SeparateWorkspaceBpDiagnostics);

            // Refresh virtual .xpp files on disk if they still exist so "Open in VS Diff" also includes fresh BP results
            if (!string.IsNullOrWhiteSpace(model.SourceFilePath) && !string.IsNullOrWhiteSpace(model.TargetFilePath))
            {
                try
                {
                    var metadataDiff = RenderResolvedMetadataLines(model.MetadataChanges, model.OnlyShowChangedMetadataProperties);
                    string metadataHeaderSuffix = model.OnlyShowChangedMetadataProperties
                        ? string.Format("Changed Only | +{0} -{1} ~{2}", metadataDiff.AddedCount, metadataDiff.RemovedCount, metadataDiff.ModifiedCount)
                        : "All Flattened Properties";

                    RenderXppPairOfficialFirst(
                        rawSource, model.ObjectType, sourceCode,
                        rawTarget, model.ObjectType, targetCode,
                        allowEmptyString: false,
                        out string virtualSourceXpp,
                        out string virtualTargetXpp);
                    string virtualSource = BuildVirtualDocument(model.ObjectType, model.ObjectName, metadataHeaderSuffix, sourceBpTask.Result.RenderSection(), metadataDiff.LeftText, virtualSourceXpp);
                    string virtualTarget = BuildVirtualDocument(model.ObjectType, model.ObjectName, metadataHeaderSuffix, targetBpTask.Result.RenderSection(), metadataDiff.RightText, virtualTargetXpp);

                    var utf8NoBom = new UTF8Encoding(false);
                    if (Directory.Exists(Path.GetDirectoryName(model.SourceFilePath)))
                    {
                        File.WriteAllText(model.SourceFilePath, virtualSource, utf8NoBom);
                        File.WriteAllText(model.TargetFilePath, virtualTarget, utf8NoBom);
                    }
                }
                catch
                {
                }
            }
        }

        private static void RenderXppPairOfficialFirst(
            string rawSourceXml,
            string sourceObjectType,
            XppExtractionResult sourceCode,
            string rawTargetXml,
            string targetObjectType,
            XppExtractionResult targetCode,
            bool allowEmptyString,
            out string renderedSource,
            out string renderedTarget)
        {
            const string emptyMarker = "// (No X++ source code in this object)";
            bool sourceHasCode = sourceCode != null && sourceCode.HasAnyCode;
            bool targetHasCode = targetCode != null && targetCode.HasAnyCode;

            string officialLeft = null;
            string officialRight = null;
            bool leftOfficialOk = sourceHasCode &&
                                  D365OfficialSourceBridge.TryGetCompleteSource(rawSourceXml, sourceObjectType, out officialLeft);
            bool rightOfficialOk = targetHasCode &&
                                   D365OfficialSourceBridge.TryGetCompleteSource(rawTargetXml, targetObjectType, out officialRight);

            // Preserve original XML document order whenever either side came from official SourceBuilder
            // or from an <UnparsableSource> buffer, so both sides align 1:1 with Visual Studio's X++ editor.
            bool preserveXmlOrder = leftOfficialOk || rightOfficialOk ||
                                    (sourceCode != null && !string.IsNullOrWhiteSpace(sourceCode.UnparsableSource)) ||
                                    (targetCode != null && !string.IsNullOrWhiteSpace(targetCode.UnparsableSource));

            if (!sourceHasCode)
            {
                renderedSource = allowEmptyString ? string.Empty : emptyMarker;
            }
            else if (leftOfficialOk)
            {
                renderedSource = officialLeft;
            }
            else
            {
                renderedSource = D365XppExtractor.RenderXppSection(sourceCode, preserveXmlOrder);
            }

            if (!targetHasCode)
            {
                renderedTarget = allowEmptyString ? string.Empty : emptyMarker;
            }
            else if (rightOfficialOk)
            {
                renderedTarget = officialRight;
            }
            else
            {
                renderedTarget = D365XppExtractor.RenderXppSection(targetCode, preserveXmlOrder);
            }
        }

        private static void PopulateBpDelta(
            D365ReviewFileModel model,
            BpCheckReport leftReport,
            BpCheckReport rightReport,
            bool separateWorkspaceBpDiagnostics)
        {
            var leftDiags = leftReport != null && leftReport.Diagnostics != null
                ? leftReport.Diagnostics
                : new List<BpDiagnosticItem>();
            var rightDiags = rightReport != null && rightReport.Diagnostics != null
                ? rightReport.Diagnostics
                : new List<BpDiagnosticItem>();

            bool leftHasXppBp = System.Linq.Enumerable.Any(leftDiags, d => string.Equals(d.Source, "xppbp", StringComparison.OrdinalIgnoreCase));
            bool rightHasXppBp = System.Linq.Enumerable.Any(rightDiags, d => string.Equals(d.Source, "xppbp", StringComparison.OrdinalIgnoreCase));

            if (separateWorkspaceBpDiagnostics && rightHasXppBp && !leftHasXppBp)
            {
                // Symmetric delta on StaticBP (which runs identically on both left & right)
                var leftSymmetric = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(leftDiags, d => !string.Equals(d.Source, "xppbp", StringComparison.OrdinalIgnoreCase)));
                var rightSymmetric = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(rightDiags, d => !string.Equals(d.Source, "xppbp", StringComparison.OrdinalIgnoreCase)));

                var leftSet = new HashSet<string>(
                    System.Linq.Enumerable.Select(leftSymmetric, d => d.FormatLine()),
                    StringComparer.Ordinal);
                var rightSet = new HashSet<string>(
                    System.Linq.Enumerable.Select(rightSymmetric, d => d.FormatLine()),
                    StringComparer.Ordinal);

                model.BpAddedIssues = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(rightSymmetric, d => !leftSet.Contains(d.FormatLine())));
                model.BpRemovedIssues = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(leftSymmetric, d => !rightSet.Contains(d.FormatLine())));
                model.BpWorkspaceIssues = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(rightDiags, d => string.Equals(d.Source, "xppbp", StringComparison.OrdinalIgnoreCase)));
            }
            else
            {
                var leftSet = new HashSet<string>(
                    System.Linq.Enumerable.Select(leftDiags, d => d.FormatLine()),
                    StringComparer.Ordinal);
                var rightSet = new HashSet<string>(
                    System.Linq.Enumerable.Select(rightDiags, d => d.FormatLine()),
                    StringComparer.Ordinal);

                model.BpAddedIssues = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(rightDiags, d => !leftSet.Contains(d.FormatLine())));
                model.BpRemovedIssues = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Where(leftDiags, d => !rightSet.Contains(d.FormatLine())));
                model.BpWorkspaceIssues = new List<BpDiagnosticItem>();
            }

            model.BpStatusSummary = rightReport != null ? rightReport.StatusNote : string.Empty;
        }

        private static void WriteVirtualXppFiles(
            D365PreprocessRequest request,
            D365DiffOptions options,
            string logicalPathOrName,
            string objectName,
            string renderedSource,
            string renderedTarget,
            out string virtualSourcePath,
            out string virtualTargetPath)
        {
            string outputDir = request.OutputDirectory;
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                outputDir = Path.Combine(Path.GetTempPath(), "D365FOSmartDiffTemp", Path.GetRandomFileName());
            }

            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(logicalPathOrName));
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = SanitizeFileName(objectName);
            }
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = "D365Object";
            }

            string virtualExt = string.IsNullOrWhiteSpace(options.VirtualFileExtension) ? ".xpp" : options.VirtualFileExtension;
            if (!virtualExt.StartsWith(".", StringComparison.Ordinal))
            {
                virtualExt = "." + virtualExt;
            }

            virtualSourcePath = Path.Combine(outputDir, "source_" + baseName + virtualExt);
            virtualTargetPath = Path.Combine(outputDir, "target_" + baseName + virtualExt);

            File.WriteAllText(virtualSourcePath, renderedSource ?? string.Empty, new UTF8Encoding(false));
            File.WriteAllText(virtualTargetPath, renderedTarget ?? string.Empty, new UTF8Encoding(false));
        }

        private static MetadataDiffRenderResult RenderResolvedMetadataLines(
            System.Collections.Generic.List<D365MetadataPropertyChange> changes,
            bool onlyShowChanged)
        {
            var leftSb = new StringBuilder();
            var rightSb = new StringBuilder();
            int added = 0;
            int removed = 0;
            int modified = 0;

            if (changes != null)
            {
                foreach (var c in changes)
                {
                    if (c.ChangeKind == MetadataChangeKind.Added) added++;
                    else if (c.ChangeKind == MetadataChangeKind.Removed) removed++;
                    else if (!string.Equals(c.OldValue, c.NewValue, StringComparison.Ordinal)) modified++;

                    string xpathPart = !string.IsNullOrWhiteSpace(c.XPath)
                        ? string.Format(" | XPath: {0}", c.XPath)
                        : string.Empty;
                    string label = string.Equals(c.PropertyDisplayName, c.XmlPropertyName, StringComparison.OrdinalIgnoreCase)
                        ? string.Format("{0} | {1}{2}", c.ElementPath, c.PropertyDisplayName, xpathPart)
                        : string.Format("{0} | {1} ({2}){3}", c.ElementPath, c.PropertyDisplayName, c.XmlPropertyName, xpathPart);

                    if (c.ChangeKind != MetadataChangeKind.Added)
                    {
                        leftSb.AppendLine(string.Format("// {0} = {1}", label, (c.OldValue ?? string.Empty).Replace("\n", "\\n")));
                    }
                    if (c.ChangeKind != MetadataChangeKind.Removed)
                    {
                        rightSb.AppendLine(string.Format("// {0} = {1}", label, (c.NewValue ?? string.Empty).Replace("\n", "\\n")));
                    }
                }
            }

            string leftText = leftSb.ToString().TrimEnd();
            string rightText = rightSb.ToString().TrimEnd();

            if (onlyShowChanged && added == 0 && removed == 0 && modified == 0)
            {
                const string noChange = "// (No metadata property changes detected)";
                leftText = noChange;
                rightText = noChange;
            }
            else if (!onlyShowChanged && (changes == null || changes.Count == 0))
            {
                const string emptyNote = "// (No metadata properties)";
                leftText = emptyNote;
                rightText = emptyNote;
            }

            return new MetadataDiffRenderResult
            {
                LeftText = leftText,
                RightText = rightText,
                AddedCount = added,
                RemovedCount = removed,
                ModifiedCount = modified
            };
        }

        private static string BuildVirtualDocument(
            string objectType,
            string objectName,
            string metadataHeaderSuffix,
            string bpSection,
            string metadataSection,
            string xppSection)
        {
            var sb = new StringBuilder();
            sb.AppendLine("// ============================================================================");
            sb.AppendLine(string.Format("// D365 F&O Smart Diff | {0}: {1}", objectType, objectName));
            sb.AppendLine("// ============================================================================");
            sb.AppendLine();
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine("// Section 1: Best Practice (BP) Check");
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine(bpSection);
            sb.AppendLine();
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine(string.Format("// Section 2: Metadata / Property Differences ({0})", metadataHeaderSuffix));
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine(metadataSection);
            sb.AppendLine();
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine("// Section 3: X++ Source Code");
            sb.AppendLine("// ----------------------------------------------------------------------------");
            sb.AppendLine(xppSection);

            return sb.ToString();
        }

        private static readonly HashSet<string> KnownBinaryExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".dll", ".exe", ".pdb", ".lib", ".obj", ".so", ".dylib",
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".webp", ".tif", ".tiff", ".psd",
            ".pdf", ".zip", ".7z", ".rar", ".gz", ".tar", ".tgz", ".bz2", ".xz",
            ".vsix", ".nupkg", ".snk", ".pfx", ".cer", ".der", ".p12",
            ".xlsx", ".xls", ".xlsm", ".docx", ".doc", ".docm", ".pptx", ".ppt",
            ".bin", ".dat", ".cab", ".msi", ".msu", ".axpp", ".rsrc",
            ".woff", ".woff2", ".ttf", ".otf", ".eot",
            ".mp3", ".mp4", ".wav", ".avi", ".mov", ".wmv", ".mkv", ".flv",
            ".sqlite", ".db", ".mdf", ".ldf"
        };

        /// <summary>
        /// Determines whether a file is likely binary based on known binary extensions or NUL-byte sniffing
        /// within the first 8 KB (UTF-16 / UTF-32 BOM-encoded text files are explicitly treated as text).
        /// </summary>
        public static bool IsLikelyBinaryFile(string filePath, string logicalPathHint = null)
        {
            string hintExt = SafeGetExtension(logicalPathHint);
            if (!string.IsNullOrEmpty(hintExt) && KnownBinaryExtensions.Contains(hintExt))
            {
                return true;
            }

            string pathExt = SafeGetExtension(filePath);
            if (!string.IsNullOrEmpty(pathExt) && KnownBinaryExtensions.Contains(pathExt))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return false;
            }

            try
            {
                byte[] buffer = new byte[8192];
                int bytesRead;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bytesRead = fs.Read(buffer, 0, buffer.Length);
                }

                if (bytesRead <= 0)
                {
                    return false;
                }

                // UTF-16 LE / BE and UTF-32 LE / BE text files legitimately contain 0x00 bytes
                if ((bytesRead >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE) ||
                    (bytesRead >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF) ||
                    (bytesRead >= 4 && buffer[0] == 0x00 && buffer[1] == 0x00 && buffer[2] == 0xFE && buffer[3] == 0xFF))
                {
                    return false;
                }

                for (int i = 0; i < bytesRead; i++)
                {
                    if (buffer[i] == 0x00)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        /// <summary>
        /// Formats a byte count into a compact human-readable size string (e.g. "12.4 KB", "1.85 MB").
        /// </summary>
        public static string FormatFileSize(long bytes)
        {
            if (bytes < 0)
            {
                return "0 B";
            }

            if (bytes < 1024)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} B", bytes);
            }

            double kb = bytes / 1024.0;
            if (kb < 1024.0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.#} KB", kb);
            }

            double mb = kb / 1024.0;
            if (mb < 1024.0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.##} MB", mb);
            }

            double gb = mb / 1024.0;
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##} GB", gb);
        }

        private static long SafeGetFileLength(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return -1;
            }

            try
            {
                var info = new FileInfo(path);
                return info.Exists ? info.Length : -1;
            }
            catch
            {
                return -1;
            }
        }

        private static string SafeGetExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetExtension(path) ?? string.Empty;
            }
            catch (ArgumentException)
            {
                int dot = path.LastIndexOf('.');
                int slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
                return dot > slash && dot >= 0 ? path.Substring(dot) : string.Empty;
            }
        }

        private static string ReadFileTextIfExists(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return string.Empty;
            }

            return File.ReadAllText(path);
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            }
            return sb.ToString().Trim();
        }
    }
}
