using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.Core.AiReview;
using Xunit;

namespace D365FO.SmartDiff.Core.Tests
{
    public class D365SmartDiffCoreTests
    {
        private const string SampleAxClassV1 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>SalesOrderHelper</Name>
	<SourceCode>
		<Declaration><![CDATA[
public final class SalesOrderHelper
{
    SalesId salesId;
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>zebraHelper</Name>
				<Source><![CDATA[
    private boolean zebraHelper(int _a, int _b)
    {
        return _a < _b && _b > 0;
    }
]]></Source>
			</Method>
			<Method>
				<Name>calcTotal</Name>
				<Source>    public AmountCur calcTotal(Qty _qty, Price _price)
    {
        if (_qty &lt;= 0 &amp;&amp; _price &gt; 0)
        {
            error(&quot;Invalid quantity&quot;);
        }
        return _qty * _price;
    }</Source>
			</Method>
		</Methods>
	</SourceCode>
</AxClass>";

        private const string SampleAxClassV2 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>SalesOrderHelper</Name>
	<SourceCode>
		<Declaration><![CDATA[
public final class SalesOrderHelper
{
    SalesId salesId;
    CustAccount custAccount;
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>calcTotal</Name>
				<Source><![CDATA[
    /// <summary>
    /// Calculates line total.
    /// </summary>
    public AmountCur calcTotal(Qty _qty, Price _price)
    {
        if (_qty <= 0)
        {
            throw error(""@SYS12345"");
        }
        return _qty * _price;
    }
]]></Source>
			</Method>
			<Method>
				<Name>zebraHelper</Name>
				<Source><![CDATA[
    private boolean zebraHelper(int _a, int _b)
    {
        return _a < _b && _b > 0;
    }
]]></Source>
			</Method>
		</Methods>
	</SourceCode>
</AxClass>";

        private const string SampleAxTableV1 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxTable xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>CustomSalesTable</Name>
	<SourceCode>
		<Declaration><![CDATA[
public class CustomSalesTable extends common
{
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>validateWrite</Name>
				<Source><![CDATA[
    public boolean validateWrite()
    {
        boolean ret = super();
        return ret;
    }
]]></Source>
			</Method>
		</Methods>
	</SourceCode>
	<Label>@MyModel:CustomSales</Label>
	<CacheLookup>Found</CacheLookup>
	<TitleField1>SalesId</TitleField1>
	<Fields>
		<AxTableField xmlns="""" i:type=""AxTableFieldString"">
			<Name>SalesId</Name>
			<ExtendedDataType>SalesIdBase</ExtendedDataType>
			<Mandatory>Yes</Mandatory>
		</AxTableField>
		<AxTableField xmlns="""" i:type=""AxTableFieldString"">
			<Name>CustAccount</Name>
			<ExtendedDataType>CustAccount</ExtendedDataType>
			<Mandatory>No</Mandatory>
		</AxTableField>
	</Fields>
	<Indexes>
		<AxTableIndex>
			<Name>SalesIdx</Name>
			<AllowDuplicates>No</AllowDuplicates>
			<Fields>
				<AxTableIndexField>
					<DataField>SalesId</DataField>
				</AxTableIndexField>
			</Fields>
		</AxTableIndex>
	</Indexes>
</AxTable>";

        // Reordered fields + one modified property + one added field
        private const string SampleAxTableV2ReorderedAndChanged = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxTable xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>CustomSalesTable</Name>
	<Label>@MyModel:CustomSales</Label>
	<CacheLookup>Found</CacheLookup>
	<TitleField1>SalesId</TitleField1>
	<Fields>
		<AxTableField xmlns="""" i:type=""AxTableFieldString"">
			<Name>CustAccount</Name>
			<ExtendedDataType>CustAccount</ExtendedDataType>
			<Mandatory>Yes</Mandatory>
		</AxTableField>
		<AxTableField xmlns="""" i:type=""AxTableFieldInt64"">
			<Name>DeliveryRefRecId</Name>
			<ExtendedDataType>RefRecId</ExtendedDataType>
		</AxTableField>
		<AxTableField xmlns="""" i:type=""AxTableFieldString"">
			<Name>SalesId</Name>
			<Mandatory>Yes</Mandatory>
			<ExtendedDataType>SalesIdBase</ExtendedDataType>
		</AxTableField>
	</Fields>
	<Indexes>
		<AxTableIndex>
			<Name>SalesIdx</Name>
			<AllowDuplicates>No</AllowDuplicates>
			<Fields>
				<AxTableIndexField>
					<DataField>SalesId</DataField>
				</AxTableIndexField>
			</Fields>
		</AxTableIndex>
	</Indexes>
	<SourceCode>
		<Declaration><![CDATA[
public class CustomSalesTable extends common
{
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>validateWrite</Name>
				<Source><![CDATA[
    public boolean validateWrite()
    {
        boolean ret = super();
        return ret;
    }
]]></Source>
			</Method>
		</Methods>
	</SourceCode>
</AxTable>";

        private const string SampleAxForm = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxForm xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>CustomSalesForm</Name>
	<SourceCode>
		<Declaration><![CDATA[
[Form]
public class CustomSalesForm extends FormRun
{
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>init</Name>
				<Source><![CDATA[
    public void init()
    {
        super();
    }
]]></Source>
			</Method>
		</Methods>
		<DataSources>
			<DataSource>
				<Name>SalesTable</Name>
				<Methods>
					<Method>
						<Name>active</Name>
						<Source><![CDATA[
        public int active()
        {
            return super();
        }
]]></Source>
					</Method>
				</Methods>
				<Fields>
					<Field>
						<DataField>CustAccount</DataField>
						<Methods>
							<Method>
								<Name>modified</Name>
								<Source><![CDATA[
            public void modified()
            {
                super();
            }
]]></Source>
							</Method>
						</Methods>
					</Field>
				</Fields>
			</DataSource>
		</DataSources>
		<DataControls>
			<Control>
				<Name>OkButton</Name>
				<Methods>
					<Method>
						<Name>clicked</Name>
						<Source><![CDATA[
        public void clicked()
        {
            super();
        }
]]></Source>
					</Method>
				</Methods>
			</Control>
		</DataControls>
	</SourceCode>
</AxForm>";

        [Fact]
        public async Task NonD365Files_MustPassThroughUntouched()
        {
            var preprocessor = new D365DiffPreprocessor();
            var options = new D365DiffOptions();

            // 1. .csproj
            var csprojRes = await preprocessor.PreprocessXmlContentAsync(
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup /></Project>",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup /></Project>",
                @"C:\Repo\MyApp.csproj",
                null,
                options);
            Assert.False(csprojRes.WasTransformed);

            // 2. App.config
            var configRes = await preprocessor.PreprocessXmlContentAsync(
                "<configuration><appSettings><add key=\"a\" value=\"1\" /></appSettings></configuration>",
                "<configuration><appSettings><add key=\"a\" value=\"2\" /></appSettings></configuration>",
                @"C:\Repo\App.config",
                null,
                options);
            Assert.False(configRes.WasTransformed);

            // 3. AxLabelFile (explicitly excluded)
            var labelRes = await preprocessor.PreprocessXmlContentAsync(
                "<AxLabelFile><Name>MyLabels_en-US</Name><LabelContentFileName>MyLabels.en-US.label.txt</LabelContentFileName></AxLabelFile>",
                "<AxLabelFile><Name>MyLabels_en-US</Name><LabelContentFileName>MyLabels.en-US.label.txt</LabelContentFileName></AxLabelFile>",
                @"K:\AosService\PackagesLocalDirectory\MyPkg\MyModel\AxLabelFile\MyLabels_en-US.xml",
                null,
                options);
            Assert.False(labelRes.WasTransformed);

            // 4. Generic XML
            var genericXmlRes = await preprocessor.PreprocessXmlContentAsync(
                "<Settings><Endpoint>https://a</Endpoint></Settings>",
                "<Settings><Endpoint>https://b</Endpoint></Settings>",
                @"C:\Repo\settings.xml",
                null,
                options);
            Assert.False(genericXmlRes.WasTransformed);

            // 5. XXE / DTD payload must be rejected safely without throwing
            var xxeRes = await preprocessor.PreprocessXmlContentAsync(
                "<?xml version=\"1.0\"?><!DOCTYPE AxClass [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><AxClass><Name>&xxe;</Name></AxClass>",
                "<AxClass><Name>Safe</Name></AxClass>",
                @"C:\Repo\AxClass\Evil.xml",
                null,
                options);
            Assert.False(xxeRes.WasTransformed);
        }

        [Fact]
        public void XppExtractor_ExtractsUnescapesNormalizesAndSortsMethods()
        {
            var doc = D365XmlDetector.TryParseXmlSafe(SampleAxClassV1);
            Assert.NotNull(doc);

            var extracted = D365XppExtractor.Extract(doc);
            Assert.True(extracted.HasAnyCode);
            Assert.Contains("public final class SalesOrderHelper", extracted.Declaration);
            Assert.Equal(2, extracted.Methods.Count);

            // Sorted alphabetically: calcTotal before zebraHelper
            Assert.Equal("calcTotal", extracted.Methods[0].Name);
            Assert.Equal("zebraHelper", extracted.Methods[1].Name);

            // XML entities (&lt;, &amp;, &gt;, &quot;) properly unescaped
            Assert.Contains("if (_qty <= 0 && _price > 0)", extracted.Methods[0].Code);
            Assert.Contains("error(\"Invalid quantity\");", extracted.Methods[0].Code);

            // Common indentation stripped cleanly while preserving relative indentation
            Assert.StartsWith("public AmountCur calcTotal", extracted.Methods[0].Code);
        }

        [Fact]
        public void XppExtractor_HandlesNestedFormDataSourcesFieldsAndControls()
        {
            var doc = D365XmlDetector.TryParseXmlSafe(SampleAxForm);
            var extracted = D365XppExtractor.Extract(doc);

            Assert.Equal(4, extracted.Methods.Count);
            Assert.Equal("init", extracted.Methods[0].Name);
            Assert.Equal(string.Empty, extracted.Methods[0].Scope);

            Assert.Contains(extracted.Methods, m => m.Scope == "Control:OkButton" && m.Name == "clicked");
            Assert.Contains(extracted.Methods, m => m.Scope == "DataSource:SalesTable" && m.Name == "active");
            Assert.Contains(extracted.Methods, m => m.Scope == "DataSource:SalesTable.Field:CustAccount" && m.Name == "modified");
        }

        [Fact]
        public void MetadataFlattener_IgnoresXmlOrderNoiseAndShowsOnlyChangedProperties()
        {
            var doc1 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV1);
            var doc2 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV2ReorderedAndChanged);

            var left = D365MetadataFlattener.Flatten(doc1);
            var right = D365MetadataFlattener.Flatten(doc2);

            // OnlyShowChanged = true
            var diff = D365MetadataFlattener.RenderMetadataComparison(left, right, onlyShowChanged: true);

            // SalesId was reordered in XML, NOT changed -> must NOT appear in changed-only diff!
            Assert.DoesNotContain("Fields/SalesId", diff.LeftText);
            Assert.DoesNotContain("Fields/SalesId", diff.RightText);
            Assert.DoesNotContain("Indexes/SalesIdx", diff.LeftText);

            // CustAccount Mandatory changed No -> Yes
            Assert.Contains("// Fields/CustAccount/Mandatory = No", diff.LeftText);
            Assert.Contains("// Fields/CustAccount/Mandatory = Yes", diff.RightText);
            Assert.Equal(1, diff.ModifiedCount);

            // DeliveryRefRecId field added on right (including @type=AxTableFieldInt64)
            Assert.Contains("// Fields/DeliveryRefRecId/@type = AxTableFieldInt64", diff.RightText);
            Assert.Contains("// Fields/DeliveryRefRecId/ExtendedDataType = RefRecId", diff.RightText);
            Assert.True(diff.AddedCount >= 3);
            Assert.Equal(0, diff.RemovedCount);

            // OnlyShowChanged = false includes unchanged properties like CacheLookup and SalesId
            var full = D365MetadataFlattener.RenderMetadataComparison(left, right, onlyShowChanged: false);
            Assert.Contains("// CacheLookup = Found", full.LeftText);
            Assert.Contains("// Fields/SalesId/ExtendedDataType = SalesIdBase", full.LeftText);
        }

        [Fact]
        public async Task Preprocessor_EndToEnd_GeneratesThreeSectionsAndRespectsOptions()
        {
            var preprocessor = new D365DiffPreprocessor();

            // Default options: EnableSmartDiff=true, OnlyShowChangedMetadataProperties=true, EnableBpCheck=false
            var defaultOptions = new D365DiffOptions();
            Assert.True(defaultOptions.EnableSmartDiff);
            Assert.True(defaultOptions.OnlyShowChangedMetadataProperties);
            Assert.False(defaultOptions.EnableBpCheck);

            var res = await preprocessor.PreprocessXmlContentAsync(
                SampleAxClassV1,
                SampleAxClassV2,
                @"$/Project/Metadata/MyPkg/MyModel/AxClass/SalesOrderHelper.xml",
                null,
                defaultOptions);

            Assert.True(res.WasTransformed);
            Assert.Equal("AxClass", res.ObjectType);
            Assert.Equal("SalesOrderHelper", res.ObjectName);
            Assert.Contains("Section 1: Best Practice (BP) Check", res.RenderedSourceContent);
            Assert.Contains("BP Check disabled", res.RenderedSourceContent);
            Assert.Contains("Section 2: Metadata / Property Differences", res.RenderedSourceContent);
            Assert.Contains("Section 3: X++ Source Code", res.RenderedSourceContent);

            // With EnableBpCheck = true: V1 has hardcoded error("Invalid quantity") & missing XML doc; V2 fixed both!
            var bpOptions = new D365DiffOptions { EnableBpCheck = true };
            var bpRes = await preprocessor.PreprocessXmlContentAsync(
                SampleAxClassV1,
                SampleAxClassV2,
                @"$/Project/Metadata/MyPkg/MyModel/AxClass/SalesOrderHelper.xml",
                null,
                bpOptions);

            Assert.Contains("BPHardcodedLabelString", bpRes.RenderedSourceContent);
            Assert.Contains("BPXmlDocNoDocumentationComments", bpRes.RenderedSourceContent);
            Assert.DoesNotContain("BPHardcodedLabelString", bpRes.RenderedTargetContent);
            Assert.DoesNotContain("BPXmlDocNoDocumentationComments", bpRes.RenderedTargetContent);
        }

        [Fact]
        public async Task Preprocessor_HandlesAddedAndDeletedFilesAndWritesVirtualXppFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "D365DiffTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string srcPath = Path.Combine(tempDir, "source_SalesOrderHelper.xml");
                string tgtPath = Path.Combine(tempDir, "target_SalesOrderHelper.xml");
                File.WriteAllText(srcPath, string.Empty); // Added file in Shelveset/Pending Changes
                File.WriteAllText(tgtPath, SampleAxClassV2);

                var preprocessor = new D365DiffPreprocessor();
                var result = await preprocessor.PreprocessAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = srcPath,
                        TargetFilePath = tgtPath,
                        OriginalLogicalPath = @"$/Main/Metadata/MyPkg/MyModel/AxClass/SalesOrderHelper.xml",
                        OutputDirectory = tempDir
                    },
                    new D365DiffOptions());

                Assert.True(result.WasTransformed);
                Assert.EndsWith(".xpp", result.SourceFilePath, StringComparison.OrdinalIgnoreCase);
                Assert.EndsWith(".xpp", result.TargetFilePath, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(result.SourceFilePath));
                Assert.True(File.Exists(result.TargetFilePath));
                Assert.Contains("public final class SalesOrderHelper", File.ReadAllText(result.TargetFilePath));
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void BpService_ParsesOfficialBpCheckXmlAndFiltersByObject()
        {
            const string sampleBpXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Results CreatedUtcDateTime=""2026-05-11T10:00:00Z"" Module=""MyPackage"">
  <Diagnostics>
    <Diagnostic>
      <DiagnosticType>BestPractices</DiagnosticType>
      <Severity>Warning</Severity>
      <Path>dynamics://Class/SalesOrderHelper/Method/calcTotal</Path>
      <Moniker>BPCheckNestedLoopinCode</Moniker>
      <Line>42</Line>
      <Message>Avoid nested while select statements.</Message>
    </Diagnostic>
    <Diagnostic>
      <DiagnosticType>BestPractices</DiagnosticType>
      <Severity>Warning</Severity>
      <Path>dynamics://Class/UnrelatedClass/Method/run</Path>
      <Moniker>BPCheckOther</Moniker>
      <Line>10</Line>
      <Message>Should not match SalesOrderHelper.</Message>
    </Diagnostic>
  </Diagnostics>
</Results>";

            var items = D365BpService.ParseBpCheckXml(sampleBpXml, "AxClass", "SalesOrderHelper");
            Assert.Single(items);
            Assert.Equal("BPCheckNestedLoopinCode", items[0].Moniker);
            Assert.Equal("xppbp", items[0].Source);
            Assert.Contains("L42", items[0].Location);
        }

        [Fact]
        public void EnvironmentLocator_InfersPackageModelAndElementFromPath()
        {
            var loc = D365EnvironmentLocator.TryInferElementLocation(
                @"K:\AosService\PackagesLocalDirectory\MyPackage\MyModel\AxTable\CustomSalesTable.xml",
                overridePackagesRoot: @"K:\AosService\PackagesLocalDirectory");

            Assert.NotNull(loc);
            Assert.Equal("MyPackage", loc.PackageName);
            Assert.Equal("MyModel", loc.ModelName);
            Assert.Equal("AxTable", loc.ElementTypeFolder);
            Assert.Equal("CustomSalesTable", loc.ElementName);
        }

        [Fact]
        public void PropertyMetadataResolver_ResolvesOfficialD365DisplayNamesAndPaths()
        {
            Assert.Equal("Extended Data Type", D365PropertyMetadataResolver.ResolvePropertyDisplayName("AxTable", "Fields/CustAccount", "ExtendedDataType"));
            Assert.Equal("Allow Edit on Create", D365PropertyMetadataResolver.ResolvePropertyDisplayName("AxTable", "Fields/CustAccount", "AllowEditOnCreate"));
            Assert.Equal("Cache Lookup", D365PropertyMetadataResolver.ResolvePropertyDisplayName("AxTable", "AxTable", "CacheLookup"));
            Assert.Equal("Element Type", D365PropertyMetadataResolver.ResolvePropertyDisplayName("AxTable", "Fields/CustAccount", "@type"));

            // Acronym-aware PascalCase fallback for unknown/custom properties
            Assert.Equal("Custom EDT Rule ID", D365PropertyMetadataResolver.ResolvePropertyDisplayName("AxTable", "AxTable", "CustomEDTRuleID"));

            // Structured property changes for SampleAxTableV1 vs V2
            var doc1 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV1);
            var doc2 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV2ReorderedAndChanged);
            var changes = D365PropertyMetadataResolver.BuildPropertyChanges(
                "AxTable",
                D365MetadataFlattener.Flatten(doc1),
                D365MetadataFlattener.Flatten(doc2),
                onlyShowChanged: true);

            var mandatoryChange = changes.FirstOrDefault(c => c.ElementPath == "Fields › CustAccount" && c.XmlPropertyName == "Mandatory");
            Assert.NotNull(mandatoryChange);
            Assert.Equal("Fields/CustAccount/Mandatory", mandatoryChange.CanonicalPath);
            Assert.Equal("Mandatory", mandatoryChange.PropertyDisplayName);
            Assert.Equal("No", mandatoryChange.OldValue);
            Assert.Equal("Yes", mandatoryChange.NewValue);
            Assert.Equal(MetadataChangeKind.Modified, mandatoryChange.ChangeKind);

            var edtChange = changes.FirstOrDefault(c => c.ElementPath == "Fields › DeliveryRefRecId" && c.XmlPropertyName == "ExtendedDataType");
            Assert.NotNull(edtChange);
            Assert.Equal("Extended Data Type", edtChange.PropertyDisplayName);
            Assert.Equal("RefRecId", edtChange.NewValue);
            Assert.Equal(MetadataChangeKind.Added, edtChange.ChangeKind);

            var typeChange = changes.FirstOrDefault(c => c.ElementPath == "Fields › DeliveryRefRecId" && c.XmlPropertyName == "@type");
            Assert.NotNull(typeChange);
            Assert.Equal("Element Type", typeChange.PropertyDisplayName);
            Assert.Contains("Int64 Field", typeChange.NewValue);
        }

        [Fact]
        public void UnifiedDiffEngine_FoldsUnchangedContextAndHandlesLine1EditsCleanly()
        {
            var leftLines = Enumerable.Range(1, 30).Select(i =>
                i == 1 ? "// [Method] calcTotal" :
                i == 2 ? "public AmountCur calcTotal()" :
                $"    int v{i} = {i};").ToList();

            var rightLines = leftLines.ToList();
            // Edit line 1 (top of file) AND line 28 (far down) to trigger both top edit and middle collapsed gap
            rightLines[0] = "// [Method] calcTotalUpdated";
            rightLines[27] = "    int v28 = 2800;";

            string leftText = string.Join("\n", leftLines);
            string rightText = string.Join("\n", rightLines);

            var folded = UnifiedDiffEngine.ComputeDiff(leftText, rightText, contextLines: 3);
            Assert.Equal(2, folded.AddedLines);
            Assert.Equal(2, folded.RemovedLines);
            Assert.True(folded.HasChanges);

            // First hunk starts cleanly at line 1 with no header bleed
            var firstHunk = folded.Hunks.First(h => !h.IsCollapsedGap);
            Assert.Equal(1, firstHunk.OldStartLine);
            Assert.Equal(1, firstHunk.NewStartLine);
            Assert.Equal(DiffLineKind.Removed, firstHunk.Lines[0].Kind);
            Assert.Equal("// [Method] calcTotal", firstHunk.Lines[0].Text);
            Assert.Equal(DiffLineKind.Added, firstHunk.Lines[1].Kind);
            Assert.Equal("// [Method] calcTotalUpdated", firstHunk.Lines[1].Text);

            // Middle unchanged block is collapsed into an expandable gap hunk
            var gapHunk = folded.Hunks.FirstOrDefault(h => h.IsCollapsedGap);
            Assert.NotNull(gapHunk);
            Assert.True(gapHunk.Lines.Count > 10);
            Assert.Contains(gapHunk.Lines.Count.ToString(), gapHunk.HunkHeaderText);

            // Second hunk carries nearest method context in its @@ header
            var secondHunk = folded.Hunks.Last(h => !h.IsCollapsedGap);
            Assert.Contains("[Method] calcTotal", secondHunk.HunkHeaderText);

            // contextLines = -1 shows full file with zero collapsed gaps
            var full = UnifiedDiffEngine.ComputeDiff(leftText, rightText, contextLines: -1);
            Assert.DoesNotContain(full.Hunks, h => h.IsCollapsedGap);
            Assert.Equal(2, full.AddedLines);
            Assert.Equal(2, full.RemovedLines);
        }

        [Fact]
        public async Task Preprocessor_BuildReviewFileAsync_ProducesStructuredPrCardAndVirtualXppPaths()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "D365ReviewTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string srcPath = Path.Combine(tempDir, "source_CustomSalesTable.xml");
                string tgtPath = Path.Combine(tempDir, "target_CustomSalesTable.xml");
                File.WriteAllText(srcPath, SampleAxTableV1);
                File.WriteAllText(tgtPath, SampleAxTableV2ReorderedAndChanged);

                var preprocessor = new D365DiffPreprocessor();
                var model = await preprocessor.BuildReviewFileAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = srcPath,
                        TargetFilePath = tgtPath,
                        OriginalLogicalPath = @"$/Main/Metadata/MyPkg/MyModel/AxTable/CustomSalesTable.xml",
                        OutputDirectory = tempDir
                    },
                    new D365DiffOptions(),
                    contextLines: 3);

                Assert.True(model.IsD365Object);
                Assert.Equal("AxTable", model.ObjectType);
                Assert.Equal("CustomSalesTable", model.ObjectName);
                Assert.Equal("CustomSalesTable.xml", model.DisplayFileName);
                Assert.True(model.MetadataChanges.Count >= 4);
                Assert.Contains(model.MetadataChanges, m => m.PropertyDisplayName == "Extended Data Type" && m.ElementPath == "Fields › DeliveryRefRecId");
                Assert.Equal(0, model.AddedLines);
                Assert.Equal(0, model.RemovedLines);
                Assert.True(File.Exists(model.SourceFilePath));
                Assert.True(File.Exists(model.TargetFilePath));
                Assert.EndsWith(".xpp", model.TargetFilePath, StringComparison.OrdinalIgnoreCase);

                // Non-D365 file passes through as raw text diff in PR card
                string csLeft = Path.Combine(tempDir, "source_Helper.cs");
                string csRight = Path.Combine(tempDir, "target_Helper.cs");
                File.WriteAllText(csLeft, "line1\nline2\n");
                File.WriteAllText(csRight, "line1\nline2_changed\nline3\n");

                var csModel = await preprocessor.BuildReviewFileAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = csLeft,
                        TargetFilePath = csRight,
                        OriginalLogicalPath = @"$/Main/Src/Helper.cs",
                        OutputDirectory = tempDir
                    },
                    new D365DiffOptions(),
                    contextLines: 3);

                Assert.False(csModel.IsD365Object);
                Assert.Equal("CS", csModel.ObjectType);
                Assert.Equal(2, csModel.AddedLines);
                Assert.Equal(1, csModel.RemovedLines);

                // Verify raw XML paths & raw XML text are preserved for dynamic per-file Native XML switching
                Assert.Equal(srcPath, model.RawSourceFilePath);
                Assert.Equal(tgtPath, model.RawTargetFilePath);
                Assert.Contains("<AxTable", model.RawRightXml);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void UnifiedDiffEngine_SupportsIgnoreWhitespaceIntraLineAndSplitRows()
        {
            string left = "public void run()\n{\n    int total = calc(10, 20);\n    info(\"done\");\n}";
            string right = "public void run()\n{\n        int total = calc(10, 99);\n        info(\"done\");\n}";

            // Without ignore-whitespace: both indented lines differ
            var strict = UnifiedDiffEngine.ComputeDiff(left, right, contextLines: 3, ignoreWhitespace: false);
            Assert.Equal(2, strict.AddedLines);
            Assert.Equal(2, strict.RemovedLines);

            // With ignore-whitespace: ONLY the line with 20 -> 99 differs; info("done") indent change is ignored!
            var wsIgnored = UnifiedDiffEngine.ComputeDiff(left, right, contextLines: 3, ignoreWhitespace: true);
            Assert.Equal(1, wsIgnored.AddedLines);
            Assert.Equal(1, wsIgnored.RemovedLines);

            var hunk = Assert.Single(wsIgnored.Hunks);
            var removedLine = hunk.Lines.Single(l => l.Kind == DiffLineKind.Removed);
            var addedLine = hunk.Lines.Single(l => l.Kind == DiffLineKind.Added);

            // Intra-line word highlight flags "20" on left and "99" on right
            Assert.NotNull(removedLine.InlineSegments);
            Assert.Contains(removedLine.InlineSegments, s => s.IsHighlighted && s.Text == "20");
            Assert.NotNull(addedLine.InlineSegments);
            Assert.Contains(addedLine.InlineSegments, s => s.IsHighlighted && s.Text == "99");

            // Split rows align the paired removed/added lines side-by-side on the same row
            Assert.Contains(hunk.SplitRows, r => r.LeftLine == removedLine && r.RightLine == addedLine);
        }

        [Fact]
        public void LabelResolver_ResolvesSessionAndDiskModernAndLegacyLabels()
        {
            D365LabelResolver.ClearAllCaches();
            string tempPkgRoot = Path.Combine(Path.GetTempPath(), "D365LabelTest_" + Guid.NewGuid().ToString("N"));

            try
            {
                string labelDir = Path.Combine(tempPkgRoot, "MyPkg", "MyModel", "AxLabelFile", "LabelResources", "en-US");
                Directory.CreateDirectory(labelDir);
                File.WriteAllText(Path.Combine(labelDir, "MyModel.en-US.label.txt"),
                    "CustomSales=Custom sales orders\n ;comment line\nOldCaption=Old caption text\n");
                File.WriteAllText(Path.Combine(labelDir, "SYS.en-US.label.txt"),
                    "@SYS12345=Invalid quantity entered\n");

                // Disk resolution (modern + legacy @SYS)
                Assert.True(D365LabelResolver.TryResolve("@MyModel:CustomSales", out string modernText, tempPkgRoot));
                Assert.Equal("Custom sales orders", modernText);

                Assert.True(D365LabelResolver.TryResolve("@SYS12345", out string legacyText, tempPkgRoot));
                Assert.Equal("Invalid quantity entered", legacyText);

                // In-session overlay overrides disk value (simulates editing a label in current Shelveset/Pending Changes)
                D365LabelResolver.RegisterSessionLabelFileContent("MyModel.en-US.label.txt", "CustomSales=Updated sales order label\n");
                Assert.True(D365LabelResolver.TryResolve("@MyModel:CustomSales", out string overlaidText, tempPkgRoot));
                Assert.Equal("Updated sales order label", overlaidText);

                // Inline code hint extraction
                string hint = D365LabelResolver.BuildInlineLabelHint("throw error(\"@SYS12345\");", tempPkgRoot);
                Assert.Contains("@SYS12345", hint);
                Assert.Contains("Invalid quantity entered", hint);
            }
            finally
            {
                D365LabelResolver.ClearAllCaches();
                Directory.Delete(tempPkgRoot, true);
            }
        }

        [Fact]
        public async Task BpService_DetectsTtsMismatchWhileSelectTtsBeginAndPublicDataEntity_AndRunsOnDemand()
        {
            const string badClassXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>BadTxHelper</Name>
	<SourceCode>
		<Declaration><![CDATA[
public final class BadTxHelper
{
}
]]></Declaration>
		<Methods>
			<Method>
				<Name>processOrders</Name>
				<Source><![CDATA[
    /// <summary>
    /// Processes orders.
    /// </summary>
    public void processOrders()
    {
        SalesTable st;
        while select forupdate st
        {
            ttsbegin;
            st.update();
        }
    }
]]></Source>
			</Method>
		</Methods>
	</SourceCode>
</AxClass>";

            const string badEntityXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxDataEntityView xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
	<Name>CustomOrderEntity</Name>
	<IsPublic>Yes</IsPublic>
	<DataSources />
</AxDataEntityView>";

            var classDoc = D365XmlDetector.TryParseXmlSafe(badClassXml);
            var classCode = D365XppExtractor.Extract(classDoc);
            var classIssues = D365BpService.RunStaticBpRules(classDoc, classCode, "AxClass");

            Assert.Contains(classIssues, i => i.Moniker == "BPTtsBeginCommitMismatch");
            Assert.Contains(classIssues, i => i.Moniker == "BPWhileSelectWithTtsBegin");

            var entityDoc = D365XmlDetector.TryParseXmlSafe(badEntityXml);
            var entityIssues = D365BpService.RunStaticBpRules(entityDoc, null, "AxDataEntityView");
            Assert.Contains(entityIssues, i => i.Moniker == "BPDataEntityMissingPublicName");

            // On-demand BP execution directly on an existing D365ReviewFileModel (with BP initially disabled)
            string tempDir = Path.Combine(Path.GetTempPath(), "D365OnDemandBp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string srcPath = Path.Combine(tempDir, "source_BadTxHelper.xml");
                string tgtPath = Path.Combine(tempDir, "target_BadTxHelper.xml");
                File.WriteAllText(srcPath, string.Empty);
                File.WriteAllText(tgtPath, badClassXml);

                var preprocessor = new D365DiffPreprocessor();
                var initialOptions = new D365DiffOptions { EnableBpCheck = false };
                var model = await preprocessor.BuildReviewFileAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = srcPath,
                        TargetFilePath = tgtPath,
                        OriginalLogicalPath = @"$/Main/AxClass/BadTxHelper.xml",
                        OutputDirectory = tempDir
                    },
                    initialOptions);

                Assert.False(model.BpCheckEnabled);
                Assert.Empty(model.BpAddedIssues);

                await preprocessor.RunOnDemandBpCheckAsync(model, new D365DiffOptions { EnableBpCheck = true });
                Assert.True(model.BpCheckEnabled);
                Assert.Contains(model.BpAddedIssues, i => i.Moniker == "BPTtsBeginCommitMismatch");
                Assert.Contains("BPTtsBeginCommitMismatch", File.ReadAllText(model.TargetFilePath));
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void Localization_DetectsVsLcidsAndResolvesEnZhJaStringsAndLabels()
        {
            string tempPkgRoot = Path.Combine(Path.GetTempPath(), "D365LocLabelTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Visual Studio LCID detection (en-US, en-GB, zh-CN, zh-TW, ja-JP, fallback de-DE)
                Assert.Equal(D365UiLanguage.English, D365Localization.DetectLanguageFromLcid(1033));
                Assert.Equal(D365UiLanguage.English, D365Localization.DetectLanguageFromLcid(2057));
                Assert.Equal(D365UiLanguage.Chinese, D365Localization.DetectLanguageFromLcid(2052));
                Assert.Equal(D365UiLanguage.Chinese, D365Localization.DetectLanguageFromLcid(1028));
                Assert.Equal(D365UiLanguage.Japanese, D365Localization.DetectLanguageFromLcid(1041));
                Assert.Equal(D365UiLanguage.English, D365Localization.DetectLanguageFromLcid(1031));

                // Prepare sample diff for collapsed gap localization check
                var leftLines = Enumerable.Range(1, 20).Select(i => $"    int x{i} = {i};").ToList();
                var rightLines = leftLines.ToList();
                rightLines[0] = "    int x1 = 100;";
                rightLines[19] = "    int x20 = 2000;";
                string leftText = string.Join("\n", leftLines);
                string rightText = string.Join("\n", rightLines);

                // Prepare multi-culture D365 label files on disk
                string enDir = Path.Combine(tempPkgRoot, "MyPkg", "MyModel", "AxLabelFile", "LabelResources", "en-US");
                string zhDir = Path.Combine(tempPkgRoot, "MyPkg", "MyModel", "AxLabelFile", "LabelResources", "zh-Hans");
                string jaDir = Path.Combine(tempPkgRoot, "MyPkg", "MyModel", "AxLabelFile", "LabelResources", "ja");
                Directory.CreateDirectory(enDir);
                Directory.CreateDirectory(zhDir);
                Directory.CreateDirectory(jaDir);
                File.WriteAllText(Path.Combine(enDir, "MyModel.en-US.label.txt"), "OrderTitle=Sales order title\nEnglishOnly=Fallback English\n");
                File.WriteAllText(Path.Combine(zhDir, "MyModel.zh-Hans.label.txt"), "OrderTitle=销售订单标题\n");
                File.WriteAllText(Path.Combine(jaDir, "MyModel.ja.label.txt"), "OrderTitle=受注タイトル\n");

                // 2. English
                D365Localization.SetLanguageFromLcid(1033);
                Assert.Equal(D365UiLanguage.English, D365Localization.CurrentLanguage);
                Assert.Equal("All Files", D365Localization.Get("BtnAllFiles"));
                Assert.Contains("Native XML", D365Localization.Get("CtxMenuRawXmlDiff"));
                Assert.Equal("D365 Smart Diff", D365Localization.Get("DiffBarSmartBadge"));
                Assert.Equal("Switch to Raw XML", D365Localization.Get("DiffBarSwitchToRawXml"));
                var enGap = UnifiedDiffEngine.ComputeDiff(leftText, rightText, 2).Hunks.Single(h => h.IsCollapsedGap);
                Assert.Contains("Expand", enGap.HunkHeaderText);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:OrderTitle", out string enLabel, tempPkgRoot));
                Assert.Equal("Sales order title", enLabel);

                // 3. Chinese
                D365Localization.SetLanguageFromLcid(2052);
                Assert.Equal(D365UiLanguage.Chinese, D365Localization.CurrentLanguage);
                Assert.Equal("全部文件", D365Localization.Get("BtnAllFiles"));
                Assert.Contains("原生 XML", D365Localization.Get("CtxMenuRawXmlDiff"));
                Assert.Equal("D365 智能对比", D365Localization.Get("DiffBarSmartBadge"));
                Assert.Equal("切换为原生 XML", D365Localization.Get("DiffBarSwitchToRawXml"));
                var zhGap = UnifiedDiffEngine.ComputeDiff(leftText, rightText, 2).Hunks.Single(h => h.IsCollapsedGap);
                Assert.Contains("展开", zhGap.HunkHeaderText);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:OrderTitle", out string zhLabel, tempPkgRoot));
                Assert.Equal("销售订单标题", zhLabel);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:EnglishOnly", out string zhFallback, tempPkgRoot));
                Assert.Equal("Fallback English", zhFallback);

                // 4. Japanese
                D365Localization.SetLanguageFromLcid(1041);
                Assert.Equal(D365UiLanguage.Japanese, D365Localization.CurrentLanguage);
                Assert.Equal("すべてのファイル", D365Localization.Get("BtnAllFiles"));
                Assert.Contains("ネイティブ XML", D365Localization.Get("CtxMenuRawXmlDiff"));
                Assert.Equal("D365 スマート比較", D365Localization.Get("DiffBarSmartBadge"));
                Assert.Equal("生 XML に切替", D365Localization.Get("DiffBarSwitchToRawXml"));
                var jaGap = UnifiedDiffEngine.ComputeDiff(leftText, rightText, 2).Hunks.Single(h => h.IsCollapsedGap);
                Assert.Contains("展開", jaGap.HunkHeaderText);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:OrderTitle", out string jaLabel, tempPkgRoot));
                Assert.Equal("受注タイトル", jaLabel);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:EnglishOnly", out string jaFallback, tempPkgRoot));
                Assert.Equal("Fallback English", jaFallback);
            }
            finally
            {
                D365Localization.ResetToAutoDetect();
                D365LabelResolver.ClearAllCaches();
                if (Directory.Exists(tempPkgRoot))
                {
                    Directory.Delete(tempPkgRoot, true);
                }
            }
        }

        [Fact]
        public async Task MetadataFlattener_GeneratesAccurateXPathsAndPreservesSecurityMethods()
        {
            // 1. Real XPath verification on AxTable diff
            var doc1 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV1);
            var doc2 = D365XmlDetector.TryParseXmlSafe(SampleAxTableV2ReorderedAndChanged);
            var changes = D365PropertyMetadataResolver.BuildPropertyChanges(
                "AxTable",
                D365MetadataFlattener.FlattenWithXPath(doc1),
                D365MetadataFlattener.FlattenWithXPath(doc2),
                onlyShowChanged: true);

            var mandatoryChange = changes.Single(c => c.XmlPropertyName == "Mandatory" && c.ElementPath == "Fields › CustAccount");
            Assert.Equal("/AxTable/Fields/AxTableField[Name='CustAccount']/Mandatory", mandatoryChange.XPath);

            var typeChange = changes.Single(c => c.XmlPropertyName == "@type" && c.ElementPath == "Fields › DeliveryRefRecId");
            Assert.Equal("/AxTable/Fields/AxTableField[Name='DeliveryRefRecId']/@i:type", typeChange.XPath);

            // Virtual .xpp diff output must also include XPath alongside resolved property name
            var preprocessor = new D365DiffPreprocessor();
            var preRes = await preprocessor.PreprocessXmlContentAsync(
                SampleAxTableV1, SampleAxTableV2ReorderedAndChanged,
                @"$/Main/AxTable/CustomSalesTable.xml", null, new D365DiffOptions());
            Assert.Contains("XPath: /AxTable/Fields/AxTableField[Name='CustAccount']/Mandatory", preRes.RenderedTargetContent);

            // 2. Security Privilege <Methods>/<AxSecurityDataEntityMethodPermission> must NOT be skipped as X++ code
            const string secV1 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxSecurityPrivilege xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>CustomOrderMaintain</Name>
  <DataEntityPermissions>
    <AxSecurityDataEntityPermission>
      <Name>SalesOrderEntity</Name>
      <Methods>
        <AxSecurityDataEntityMethodPermission>
          <Name>postOrder</Name>
          <Grant><Invoke>Deny</Invoke></Grant>
        </AxSecurityDataEntityMethodPermission>
      </Methods>
    </AxSecurityDataEntityPermission>
  </DataEntityPermissions>
</AxSecurityPrivilege>";
            const string secV2 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxSecurityPrivilege xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>CustomOrderMaintain</Name>
  <DataEntityPermissions>
    <AxSecurityDataEntityPermission>
      <Name>SalesOrderEntity</Name>
      <Methods>
        <AxSecurityDataEntityMethodPermission>
          <Name>postOrder</Name>
          <Grant><Invoke>Allow</Invoke></Grant>
        </AxSecurityDataEntityMethodPermission>
      </Methods>
    </AxSecurityDataEntityPermission>
  </DataEntityPermissions>
</AxSecurityPrivilege>";

            var secChanges = D365PropertyMetadataResolver.BuildPropertyChanges(
                "AxSecurityPrivilege",
                D365MetadataFlattener.FlattenWithXPath(D365XmlDetector.TryParseXmlSafe(secV1)),
                D365MetadataFlattener.FlattenWithXPath(D365XmlDetector.TryParseXmlSafe(secV2)),
                onlyShowChanged: true);
            var invokeChange = Assert.Single(secChanges);
            Assert.Equal("Invoke Access", invokeChange.PropertyDisplayName);
            Assert.Equal("/AxSecurityPrivilege/DataEntityPermissions/AxSecurityDataEntityPermission[Name='SalesOrderEntity']/Methods/AxSecurityDataEntityMethodPermission[Name='postOrder']/Grant/Invoke", invokeChange.XPath);
            Assert.Equal("Deny", invokeChange.OldValue);
            Assert.Equal("Allow", invokeChange.NewValue);

            // 3. Extension PropertyModification clearing value to empty <Value /> + compound relation constraint keys
            const string extV1 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxTableExtension xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>SalesTable.MyExt</Name>
  <PropertyModifications>
    <AxPropertyModification>
      <Name>Label</Name>
      <Value>@MyModel:OldLabel</Value>
    </AxPropertyModification>
  </PropertyModifications>
  <Relations>
    <AxTableRelation>
      <Name>CustRel</Name>
      <Constraints>
        <AxTableRelationConstraint i:type=""AxTableRelationConstraintRelatedFixed"">
          <RelatedField>Status</RelatedField>
          <Value>1</Value>
        </AxTableRelationConstraint>
      </Constraints>
    </AxTableRelation>
  </Relations>
</AxTableExtension>";
            const string extV2 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxTableExtension xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>SalesTable.MyExt</Name>
  <PropertyModifications>
    <AxPropertyModification>
      <Name>Label</Name>
      <Value />
    </AxPropertyModification>
  </PropertyModifications>
  <Relations>
    <AxTableRelation>
      <Name>CustRel</Name>
      <Constraints>
        <AxTableRelationConstraint i:type=""AxTableRelationConstraintRelatedFixed"">
          <RelatedField>Status</RelatedField>
          <Value>2</Value>
        </AxTableRelationConstraint>
      </Constraints>
    </AxTableRelation>
  </Relations>
</AxTableExtension>";

            var extChanges = D365PropertyMetadataResolver.BuildPropertyChanges(
                "AxTableExtension",
                D365MetadataFlattener.FlattenWithXPath(D365XmlDetector.TryParseXmlSafe(extV1)),
                D365MetadataFlattener.FlattenWithXPath(D365XmlDetector.TryParseXmlSafe(extV2)),
                onlyShowChanged: true);
            var labelMod = extChanges.Single(c => c.XmlPropertyName == "Label");
            Assert.Equal("/AxTableExtension/PropertyModifications/AxPropertyModification[Name='Label']/Value", labelMod.XPath);
            Assert.Equal("@MyModel:OldLabel", labelMod.OldValue);
            Assert.Equal(string.Empty, labelMod.NewValue);
            Assert.Equal(MetadataChangeKind.Modified, labelMod.ChangeKind);
            Assert.Contains(extChanges, c => c.XPath == "/AxTableExtension/Relations/AxTableRelation[Name='CustRel']/Constraints/AxTableRelationConstraint[RelatedField='Status' and Value='2']/Value");
        }

        [Fact]
        public void XppExtractor_MatchesMicrosoftOfficialSchemas_UnparsableConflictMacrosAndStringTabs()
        {
            // 1. AxClass with <UnparsableSource> (saved by VS when X++ contains syntax errors)
            const string unparsableClassXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>BrokenDraftClass</Name>
  <SourceCode>
    <UnparsableSource><![CDATA[
public class BrokenDraftClass
{
    str tabText = ""Col1	Col2"";
    public void run(
}
]]></UnparsableSource>
  </SourceCode>
</AxClass>";
            var brokenDoc = D365XmlDetector.TryParseXmlSafe(unparsableClassXml);
            var brokenCode = D365XppExtractor.Extract(brokenDoc);
            Assert.True(brokenCode.HasAnyCode);
            Assert.Contains("public class BrokenDraftClass", brokenCode.UnparsableSource);
            // Literal tab inside string literal must be preserved!
            Assert.Contains("\"Col1\tCol2\"", brokenCode.UnparsableSource);
            string renderedBroken = D365XppExtractor.RenderXppSection(brokenCode);
            Assert.StartsWith("public class BrokenDraftClass", renderedBroken);
            Assert.DoesNotContain("// [UnparsableSource]", renderedBroken);

            // 2. AxForm with <Members>/<Conflict> (AxFormParentNotFoundForMethodPropertyCollection)
            const string formWithConflictXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxForm xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>ConflictForm</Name>
  <SourceCode>
    <Members>
      <Conflict>
        <OriginalPath>DataSources/SalesTable</OriginalPath>
        <Method>
          <Name>orphanedMethod</Name>
          <Source><![CDATA[
	public void orphanedMethod()
	{
		info(""A	B"");
	}
]]></Source>
        </Method>
      </Conflict>
    </Members>
  </SourceCode>
</AxForm>";
            var conflictCode = D365XppExtractor.Extract(D365XmlDetector.TryParseXmlSafe(formWithConflictXml));
            var orphan = Assert.Single(conflictCode.Methods);
            Assert.Equal("Conflict:DataSources/SalesTable", orphan.Scope);
            Assert.Equal("orphanedMethod", orphan.Name);
            // Leading tab expanded to 4 spaces, inner literal tab preserved
            Assert.Contains("    info(\"A\tB\");", orphan.Code);

            // 3. AxMacroDictionary detection & source extraction
            const string macroXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxMacroDictionary xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>MyCustomMacros</Name>
  <Source><![CDATA[
#define.MaxRetries(3)
#define.DefaultPrefix('INV')
]]></Source>
</AxMacroDictionary>";
            var macroDoc = D365XmlDetector.TryParseXmlSafe(macroXml);
            Assert.True(D365XmlDetector.IsD365SourceXml(macroDoc, out string macroType, out string macroName));
            Assert.Equal("AxMacroDictionary", macroType);
            Assert.Equal("MyCustomMacros", macroName);
            var macroCode = D365XppExtractor.Extract(macroDoc);
            Assert.Contains("#define.MaxRetries(3)", macroCode.Declaration);

            // 4. Case-insensitive legacy label (@sys12345) matching LabelEditor.17.0.dll
            D365LabelResolver.ClearAllCaches();
            try
            {
                D365LabelResolver.RegisterSessionLabelFileContent("SYS.en-US.label.txt", "@SYS12345=Line1\\nLine2\n");
                Assert.True(D365LabelResolver.TryResolve("@sys12345", out string resolvedLegacy));
                Assert.Equal("Line1 Line2", resolvedLegacy);
            }
            finally
            {
                D365LabelResolver.ClearAllCaches();
            }
        }

        [Fact]
        public async Task BuildReviewFileAsync_DetectsBinaryFilesSafely_AndTreatsUtf16XmlAsText()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "D365SmartDiffBinaryTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // 1. Known binary extension (.png) -> detected immediately without garbled diff
                string oldPng = Path.Combine(tempDir, "old_logo.png");
                string newPng = Path.Combine(tempDir, "new_logo.png");
                File.WriteAllBytes(oldPng, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01 });
                File.WriteAllBytes(newPng, new byte[2048]);

                var preprocessor = new D365DiffPreprocessor();
                var pngModel = await preprocessor.BuildReviewFileAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = oldPng,
                        TargetFilePath = newPng,
                        OriginalLogicalPath = @"$/Main/Resources/logo.png",
                        OutputDirectory = tempDir
                    },
                    new D365DiffOptions());

                Assert.True(pngModel.IsBinaryFile);
                Assert.False(pngModel.IsD365Object);
                Assert.Equal("PNG", pngModel.ObjectType);
                Assert.Equal("Modified", pngModel.ChangeStatusLabel);
                Assert.Equal("10 B -> 2 KB", pngModel.BinarySizeSummary);
                Assert.Empty(pngModel.CodeDiff.Hunks);
                Assert.True(pngModel.HasAnyVisualChanges);

                // 2. Unknown extension (.custom) containing NUL byte -> sniffed as binary
                string unknownBin = Path.Combine(tempDir, "blob.custom");
                File.WriteAllBytes(unknownBin, new byte[] { 0x41, 0x42, 0x00, 0x43, 0x44 });
                Assert.True(D365DiffPreprocessor.IsLikelyBinaryFile(unknownBin));

                // 3. UTF-16 LE BOM XML file (contains 0x00 bytes legitimately) -> MUST NOT be misclassified as binary!
                string utf16Xml = Path.Combine(tempDir, "Utf16Class.xml");
                File.WriteAllText(utf16Xml, SampleAxClassV1, System.Text.Encoding.Unicode);
                Assert.False(D365DiffPreprocessor.IsLikelyBinaryFile(utf16Xml, @"$/Main/AxClass/Utf16Class.xml"));

                // 4. UTF-16 BE BOM XML file -> MUST NOT be misclassified as binary!
                string utf16BeXml = Path.Combine(tempDir, "Utf16BeClass.xml");
                File.WriteAllText(utf16BeXml, SampleAxClassV1, System.Text.Encoding.BigEndianUnicode);
                Assert.False(D365DiffPreprocessor.IsLikelyBinaryFile(utf16BeXml, @"$/Main/AxClass/Utf16BeClass.xml"));

                // 5. Non-XML paths in TFVC server format must be excluded by IsEligibleFilePath
                Assert.False(D365XmlDetector.IsEligibleFilePath(@"$/Main/MyModel/MyProject.rnrproj"));
                Assert.False(D365XmlDetector.IsEligibleFilePath(@"$/Main/MyModel/Labels/en-US/MyLabel.label.txt"));
                Assert.True(D365XmlDetector.IsEligibleFilePath(@"$/Main/MyModel/AxClass/SalesCalc.xml"));

                // 6. File size formatting
                Assert.Equal("512 B", D365DiffPreprocessor.FormatFileSize(512));
                Assert.Equal("12.4 KB", D365DiffPreprocessor.FormatFileSize(12700));
                Assert.Equal("1.5 MB", D365DiffPreprocessor.FormatFileSize(1572864));
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public async Task BuildReviewFileAsync_HonorsConfigurableDiffOptions_LabelHintsWhitespaceInlineDiffAndPackagesOverride()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "D365ConfigurableOptsTest_" + Guid.NewGuid().ToString("N"));
            string pkgRoot = Path.Combine(tempRoot, "PackagesLocalDirectory");
            string labelDir = Path.Combine(pkgRoot, "MyPkg", "MyModel", "AxLabelFile", "LabelResources", "en-US");
            Directory.CreateDirectory(labelDir);
            File.WriteAllText(Path.Combine(labelDir, "MyModel.en-US.label.txt"), "OrderLabel=Custom Order Caption\n");

            const string leftXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>OptTestClass</Name>
  <Label>@MyModel:OrderLabel</Label>
  <SourceCode>
    <Declaration><![CDATA[
public final class OptTestClass
{
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>run</Name>
        <Source><![CDATA[
    public void run()
    {
        int x = 10;
        info(""@MyModel:OrderLabel"");
    }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            const string rightXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>OptTestClass</Name>
  <Label>UpdatedLabel</Label>
  <SourceCode>
    <Declaration><![CDATA[
public final class OptTestClass
{
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>run</Name>
        <Source><![CDATA[
    public void run()
    {
            int x = 20;
            info(""@MyModel:OrderLabel"");
    }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            D365LabelResolver.ClearAllCaches();
            try
            {
                string srcPath = Path.Combine(tempRoot, "src.xml");
                string tgtPath = Path.Combine(tempRoot, "tgt.xml");
                File.WriteAllText(srcPath, leftXml);
                File.WriteAllText(tgtPath, rightXml);

                var preprocessor = new D365DiffPreprocessor();
                var req = new D365PreprocessRequest
                {
                    SourceFilePath = srcPath,
                    TargetFilePath = tgtPath,
                    OriginalLogicalPath = @"$/Main/AxClass/OptTestClass.xml",
                    OutputDirectory = tempRoot
                };

                // 1. With label hints enabled + PackagesLocalDirectoryOverride + ignoreWhitespace + inline word diff disabled
                var optsNoInline = new D365DiffOptions
                {
                    EnableSmartDiff = true,
                    EnableLabelHints = true,
                    IgnoreWhitespace = true,
                    EnableInlineWordDiff = false,
                    PackagesLocalDirectoryOverride = pkgRoot
                };
                var model1 = await preprocessor.BuildReviewFileAsync(req, optsNoInline, contextLines: 5);

                // Whitespace-only indentation change on info(...) is ignored -> only 1 added & 1 removed line
                Assert.Equal(1, model1.AddedLines);
                Assert.Equal(1, model1.RemovedLines);
                // Inline word diff disabled -> no InlineSegments computed
                var modifiedLine = model1.CodeDiff.Hunks.SelectMany(h => h.Lines).First(l => l.Kind == DiffLineKind.Added);
                Assert.Null(modifiedLine.InlineSegments);
                // Label hint resolved from custom PackagesLocalDirectoryOverride on both metadata and code context lines
                Assert.Contains(model1.MetadataChanges, m => !string.IsNullOrEmpty(m.OldLabelHint) && m.OldLabelHint.Contains("Custom Order Caption"));
                Assert.Contains(model1.CodeDiff.Hunks.SelectMany(h => h.Lines), l => !string.IsNullOrEmpty(l.LabelHint) && l.LabelHint.Contains("Custom Order Caption"));

                // 2. With EnableLabelHints = false -> both metadata and code label hints suppressed
                var optsNoHints = new D365DiffOptions
                {
                    EnableSmartDiff = true,
                    EnableLabelHints = false,
                    IgnoreWhitespace = false,
                    EnableInlineWordDiff = true,
                    PackagesLocalDirectoryOverride = pkgRoot
                };
                var model2 = await preprocessor.BuildReviewFileAsync(req, optsNoHints, contextLines: 3);

                Assert.Equal(2, model2.AddedLines);
                Assert.Equal(2, model2.RemovedLines);
                Assert.All(model2.MetadataChanges, m => Assert.True(string.IsNullOrEmpty(m.OldLabelHint) && string.IsNullOrEmpty(m.NewLabelHint)));
                Assert.All(model2.CodeDiff.Hunks.SelectMany(h => h.Lines), l => Assert.True(string.IsNullOrEmpty(l.LabelHint)));
            }
            finally
            {
                D365LabelResolver.ClearAllCaches();
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [Fact]
        public void EnvironmentLocator_PrefersCustomPackagesLocalDirectoryOverride()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "D365CustomPkgRoot_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string previous = D365EnvironmentLocator.CustomPackagesLocalDirectory;

            try
            {
                D365EnvironmentLocator.CustomPackagesLocalDirectory = tempDir;
                Assert.Equal(tempDir, D365EnvironmentLocator.GetPackagesLocalDirectory());

                // Non-existent override falls back cleanly without throwing
                D365EnvironmentLocator.CustomPackagesLocalDirectory = Path.Combine(tempDir, "DoesNotExist");
                Assert.NotEqual(Path.Combine(tempDir, "DoesNotExist"), D365EnvironmentLocator.GetPackagesLocalDirectory());
            }
            finally
            {
                D365EnvironmentLocator.CustomPackagesLocalDirectory = previous;
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void LabelDiffEngine_AlignsEntriesByKeyIgnoresOrderAndTracksComments()
        {
            var defaultOptions = new D365DiffOptions();
            Assert.True(defaultOptions.EnableStructuredLabelDiff);
            Assert.False(defaultOptions.EnableMissingLabelTranslationCheck);
            Assert.True(defaultOptions.SeparateWorkspaceBpDiagnostics);

            string leftLabel =
                "OrderTitle=Sales order\n" +
                " ;Main form title\n" +
                "RemovedKey=Legacy text\n" +
                "UnchangedKey=Keep me\n";

            // Reorder UnchangedKey and OrderTitle, edit OrderTitle + comment, remove RemovedKey, add NewKey
            string rightLabel =
                "UnchangedKey=Keep me\n" +
                "OrderTitle=Sales order header\n" +
                " ;Updated form title\n" +
                "NewKey=New button caption\n" +
                " ;Added button\n";

            var changes = D365LabelDiffEngine.ComputeLabelChanges(leftLabel, rightLabel);

            Assert.Equal(3, changes.Count);
            Assert.DoesNotContain(changes, c => c.LabelId == "UnchangedKey");

            var added = Assert.Single(changes, c => c.LabelId == "NewKey");
            Assert.Equal(MetadataChangeKind.Added, added.ChangeKind);
            Assert.Equal("New button caption", added.NewText);
            Assert.Equal("Added button", added.NewComment);

            var modified = Assert.Single(changes, c => c.LabelId == "OrderTitle");
            Assert.Equal(MetadataChangeKind.Modified, modified.ChangeKind);
            Assert.Equal("Sales order", modified.OldText);
            Assert.Equal("Sales order header", modified.NewText);
            Assert.Equal("Main form title", modified.OldComment);
            Assert.Equal("Updated form title", modified.NewComment);

            var removed = Assert.Single(changes, c => c.LabelId == "RemovedKey");
            Assert.Equal(MetadataChangeKind.Removed, removed.ChangeKind);
            Assert.Equal("Legacy text", removed.OldText);
        }

        [Fact]
        public void LabelDiffEngine_PopulatesMissingCrossLanguageTranslationsFromSessionAndDisk()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "D365MissingLblTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string enDir = Path.Combine(tempRoot, "MyModel", "AxLabelFile", "LabelResources", "en-US");
                string zhDir = Path.Combine(tempRoot, "MyModel", "AxLabelFile", "LabelResources", "zh-Hans");
                string jaDir = Path.Combine(tempRoot, "MyModel", "AxLabelFile", "LabelResources", "ja");
                Directory.CreateDirectory(enDir);
                Directory.CreateDirectory(zhDir);
                Directory.CreateDirectory(jaDir);

                string enFile = Path.Combine(enDir, "MyModel.en-US.label.txt");
                string zhFile = Path.Combine(zhDir, "MyModel.zh-Hans.label.txt");
                string jaFile = Path.Combine(jaDir, "MyModel.ja.label.txt");

                string enOld = "ExistingKey=Existing\n";
                string enNew = "ExistingKey=Existing\nSharedNewKey=Shared\nMissingInJaKey=Only EN and ZH\n";
                string zhNew = "ExistingKey=已有\nSharedNewKey=共享\nMissingInJaKey=仅中英\n";
                string jaDisk = "ExistingKey=既存\nSharedNewKey=共有\n";

                File.WriteAllText(enFile, enNew);
                File.WriteAllText(zhFile, zhNew);
                File.WriteAllText(jaFile, jaDisk);

                var enModel = new D365ReviewFileModel
                {
                    DisplayFileName = "MyModel.en-US.label.txt",
                    LogicalPath = enFile,
                    LocalWorkspaceFilePath = enFile,
                    IsLabelFile = true,
                    LabelFileId = "MyModel",
                    LabelCulture = "en-US",
                    RawLeftXml = enOld,
                    RawRightXml = enNew,
                    LabelChanges = D365LabelDiffEngine.ComputeLabelChanges(enOld, enNew)
                };

                var zhModel = new D365ReviewFileModel
                {
                    DisplayFileName = "MyModel.zh-Hans.label.txt",
                    LogicalPath = zhFile,
                    LocalWorkspaceFilePath = zhFile,
                    IsLabelFile = true,
                    LabelFileId = "MyModel",
                    LabelCulture = "zh-Hans",
                    RawLeftXml = "ExistingKey=已有\n",
                    RawRightXml = zhNew,
                    LabelChanges = D365LabelDiffEngine.ComputeLabelChanges("ExistingKey=已有\n", zhNew)
                };

                var models = new List<D365ReviewFileModel> { enModel, zhModel };
                D365LabelDiffEngine.PopulateMissingTranslations(models);

                // SharedNewKey exists in en-US, zh-Hans (in-session), and ja (on disk) -> NOT missing
                Assert.DoesNotContain(enModel.MissingLabelTranslations, m => m.LabelId == "SharedNewKey");

                // MissingInJaKey exists in en-US and zh-Hans, missing in ja -> reported cleanly!
                var missing = Assert.Single(enModel.MissingLabelTranslations, m => m.LabelId == "MissingInJaKey");
                Assert.Equal("en-US", missing.SourceCulture);
                Assert.Contains("ja", missing.MissingCultures);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [Fact]
        public async Task Preprocessor_BuildsStructuredLabelReviewModelAndRespectsToggle()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "D365LabelReviewTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string srcPath = Path.Combine(tempDir, "source_MyMod.en-US.label.txt");
                string tgtPath = Path.Combine(tempDir, "target_MyMod.en-US.label.txt");
                File.WriteAllText(srcPath, "Alpha=First\nBeta=Second\n");
                File.WriteAllText(tgtPath, "Beta=Second\nAlpha=First updated\nGamma=Third\n");

                var preprocessor = new D365DiffPreprocessor();
                var req = new D365PreprocessRequest
                {
                    SourceFilePath = srcPath,
                    TargetFilePath = tgtPath,
                    OriginalLogicalPath = @"$/Main/Metadata/MyPkg/MyMod/AxLabelFile/LabelResources/en-US/MyMod.en-US.label.txt",
                    OutputDirectory = tempDir
                };

                // 1. Enabled (default)
                var structuredModel = await preprocessor.BuildReviewFileAsync(req, new D365DiffOptions { EnableStructuredLabelDiff = true }, contextLines: 3);
                Assert.True(structuredModel.IsLabelFile);
                Assert.Equal("AxLabel", structuredModel.ObjectType);
                Assert.Equal("MyMod", structuredModel.LabelFileId);
                Assert.Equal("en-US", structuredModel.LabelCulture);
                Assert.Equal(2, structuredModel.LabelChanges.Count);

                // 2. Disabled -> plain text fallback
                var rawModel = await preprocessor.BuildReviewFileAsync(req, new D365DiffOptions { EnableStructuredLabelDiff = false }, contextLines: 3);
                Assert.False(rawModel.IsLabelFile);
                Assert.Empty(rawModel.LabelChanges);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void BpService_CachesParsedBpCheckXmlAndInvalidatesOnTimestampChange()
        {
            D365BpService.ClearCache();
            string tempDir = Path.Combine(Path.GetTempPath(), "D365BpCacheTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string bpXmlPath = Path.Combine(tempDir, "BPCheck.xml");
                string xmlV1 = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Results>
  <Diagnostics>
    <Diagnostic>
      <DiagnosticType>BestPractices</DiagnosticType>
      <Severity>Warning</Severity>
      <Path>dynamics://Class/CachedHelper/Method/run</Path>
      <Moniker>BPOldRule</Moniker>
      <Line>10</Line>
      <Message>Old message</Message>
    </Diagnostic>
  </Diagnostics>
</Results>";

                File.WriteAllText(bpXmlPath, xmlV1);
                var t1 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(bpXmlPath, t1);

                var firstRead = D365BpService.GetDiagnosticsFromCachedBpLog(bpXmlPath, "AxClass", "CachedHelper");
                Assert.Single(firstRead);
                Assert.Equal("BPOldRule", firstRead[0].Moniker);

                // Rewrite file with updated timestamp -> cache must invalidate and return new diagnostic
                string xmlV2 = xmlV1.Replace("BPOldRule", "BPNewRule").Replace("Old message", "New message");
                File.WriteAllText(bpXmlPath, xmlV2);
                File.SetLastWriteTimeUtc(bpXmlPath, t1.AddMinutes(5));

                var secondRead = D365BpService.GetDiagnosticsFromCachedBpLog(bpXmlPath, "AxClass", "CachedHelper");
                Assert.Single(secondRead);
                Assert.Equal("BPNewRule", secondRead[0].Moniker);
            }
            finally
            {
                D365BpService.ClearCache();
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void ReviewMarkdownExporter_GeneratesLocalizedMarkdownWithMetadataLabelsAndBp()
        {
            var prevLang = D365Localization.CurrentLanguage;
            try
            {
                D365Localization.SetLanguage(D365UiLanguage.English);

                var model1 = new D365ReviewFileModel
                {
                    DisplayFileName = "SalesOrderHelper.xml",
                    LogicalPath = "$/Main/SalesOrderHelper.xml",
                    ObjectType = "AxClass",
                    ChangeStatusLabel = "Modified",
                    CodeDiff = UnifiedDiffEngine.ComputeDiff("int a = 1;", "int a = 2;\nint b = 3;", 3),
                    MetadataChanges = new List<D365MetadataPropertyChange>
                    {
                        new D365MetadataPropertyChange
                        {
                            ElementPath = "Fields › CustAccount",
                            PropertyDisplayName = "Mandatory",
                            OldValue = "No",
                            NewValue = "Yes",
                            ChangeKind = MetadataChangeKind.Modified
                        }
                    },
                    BpAddedIssues = new List<BpDiagnosticItem>
                    {
                        new BpDiagnosticItem { Severity = "Warning", Moniker = "BPNew", Location = "L12", Message = "Avoid nested loop" }
                    },
                    BpWorkspaceIssues = new List<BpDiagnosticItem>
                    {
                        new BpDiagnosticItem { Severity = "Warning", Moniker = "BPExisting", Location = "L5", Message = "Existing xppbp warning" }
                    }
                };

                var model2 = new D365ReviewFileModel
                {
                    DisplayFileName = "MyMod.en-US.label.txt",
                    LogicalPath = "$/Main/MyMod.en-US.label.txt",
                    ObjectType = "AxLabel",
                    IsLabelFile = true,
                    ChangeStatusLabel = "Modified",
                    LabelChanges = new List<D365LabelEntryChange>
                    {
                        new D365LabelEntryChange { LabelId = "NewBtn", OldText = string.Empty, NewText = "Save", ChangeKind = MetadataChangeKind.Added }
                    },
                    MissingLabelTranslations = new List<D365MissingLabelTranslation>
                    {
                        new D365MissingLabelTranslation { LabelId = "NewBtn", SourceCulture = "en-US", MissingCultures = new List<string> { "zh-Hans", "ja" } }
                    }
                };

                string mdEn = D365ReviewMarkdownExporter.BuildMarkdownSummary("Shelveset 'PR-101'", new[] { model1, model2 });
                Assert.Contains("## Shelveset 'PR-101'", mdEn);
                Assert.Contains("SalesOrderHelper.xml", mdEn);
                Assert.Contains("Fields › CustAccount", mdEn);
                Assert.Contains("`NewBtn`", mdEn);
                Assert.Contains("zh-Hans, ja", mdEn);
                Assert.Contains("BPNew", mdEn);
                Assert.Contains("BPExisting", mdEn);

                D365Localization.SetLanguage(D365UiLanguage.Chinese);
                string mdZh = D365ReviewMarkdownExporter.BuildMarkdownSummary("搁置集 'PR-101'", new[] { model1, model2 });
                Assert.Contains("变更文件列表", mdZh);
                Assert.Contains("标签变更", mdZh);

                D365Localization.SetLanguage(D365UiLanguage.Japanese);
                string mdJa = D365ReviewMarkdownExporter.BuildMarkdownSummary("シェルブセット 'PR-101'", new[] { model1, model2 });
                Assert.Contains("変更ファイル一覧", mdJa);
                Assert.Contains("ラベル変更", mdJa);
            }
            finally
            {
                D365Localization.SetLanguage(prevLang);
            }
        }

        [Fact]
        public void AiReviewConfiguration_DefaultsDisabled_AndValidatesAllProviders()
        {
            var def = new AiReviewConfiguration();
            Assert.False(def.Enabled);
            Assert.Equal(AiReviewProviderKind.None, def.Provider);
            Assert.False(def.IsConfigured());

            // OpenAI Compatible requires Model + API Key (endpoint defaults to https://api.openai.com/v1)
            Assert.False(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.OpenAiCompatible, ModelName = "gpt-4o" }.IsConfigured());
            Assert.True(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.OpenAiCompatible, ModelName = "gpt-4o", ApiKey = "sk-test" }.IsConfigured());

            // Azure OpenAI requires Endpoint + Deployment + API Key
            Assert.False(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.AzureOpenAi, EndpointUrl = "https://res.openai.azure.com", ApiKey = "k" }.IsConfigured());
            Assert.True(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.AzureOpenAi, EndpointUrl = "https://res.openai.azure.com", AzureDeploymentName = "gpt4o-dep", ApiKey = "k" }.IsConfigured());

            // Anthropic requires Model + API Key
            Assert.True(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.Anthropic, ModelName = "claude-sonnet-4-20250514", ApiKey = "sk-ant-test" }.IsConfigured());

            // Ollama (local) requires Model only (no API key needed; endpoint defaults to http://localhost:11434)
            Assert.True(new AiReviewConfiguration { Enabled = true, Provider = AiReviewProviderKind.Ollama, ModelName = "qwen2.5-coder:14b" }.IsConfigured());
        }

        [Fact]
        public async Task AiReviewService_BlocksAllNetworkCallsWhenDisabled()
        {
            bool networkCalled = false;
            var service = new AiCodeReviewService(() => new MockAiHttpHandler((req, body) =>
            {
                networkCalled = true;
                throw new InvalidOperationException("Network must never be called when disabled!");
            }));

            var disabledCfg = new AiReviewConfiguration
            {
                Enabled = false,
                Provider = AiReviewProviderKind.OpenAiCompatible,
                ModelName = "gpt-4o",
                ApiKey = "sk-test"
            };

            var res = await service.ReviewAsync(new AiReviewRequest { SessionTitle = "Test" }, disabledCfg);
            Assert.False(res.Success);
            Assert.False(networkCalled);
        }

        [Fact]
        public void AiReviewPromptBuilder_BuildsPromptTruncatesAndParsesJsonAndProseFallback()
        {
            var req = new AiReviewRequest
            {
                SessionTitle = "Shelveset 'SalesOrderFix'",
                ResponseLanguage = D365UiLanguage.Chinese,
                Files = new List<D365ReviewFileModel>
                {
                    new D365ReviewFileModel
                    {
                        DisplayFileName = "SalesOrderHelper.xml",
                        ObjectType = "AxClass",
                        ChangeStatusLabel = "Modified",
                        CodeDiff = UnifiedDiffEngine.ComputeDiff("int a = 1;", "while select forupdate salesTable\n{\n    ttsbegin;\n    salesTable.update();\n}", 3),
                        MetadataChanges = new List<D365MetadataPropertyChange>
                        {
                            new D365MetadataPropertyChange
                            {
                                ElementPath = "Fields › CustAccount",
                                XPath = "/AxTable/Fields/AxTableField[Name='CustAccount']/Mandatory",
                                PropertyDisplayName = "Mandatory",
                                OldValue = "No",
                                NewValue = "Yes",
                                ChangeKind = MetadataChangeKind.Modified
                            }
                        }
                    }
                }
            };

            string sys = AiReviewPromptBuilder.BuildSystemPrompt(new AiReviewConfiguration { CustomSystemPrompt = "Enforce prefix Custom_" }, D365UiLanguage.Chinese);
            Assert.Contains("Simplified Chinese", sys);
            Assert.Contains("Enforce prefix Custom_", sys);

            string userPrompt = AiReviewPromptBuilder.BuildUserPrompt(req, 48000, out bool truncated);
            Assert.False(truncated);
            Assert.Contains("SalesOrderHelper.xml", userPrompt);
            Assert.Contains("ttsbegin;", userPrompt);
            Assert.Contains("Mandatory", userPrompt);

            // Structured JSON wrapped in markdown fences -> parses and sorts Critical before Suggestion
            string fencedJson = "```json\n{\"summary\":\"Found transaction risk.\",\"findings\":[" +
                "{\"severity\":\"suggestion\",\"category\":\"BestPractice\",\"file\":\"SalesOrderHelper.xml\",\"location\":\"calc\",\"title\":\"Use label\",\"detail\":\"Hardcoded text\",\"suggestion\":\"Use @MyMod:Txt\"}," +
                "{\"severity\":\"critical\",\"category\":\"Transaction\",\"file\":\"SalesOrderHelper.xml\",\"location\":\"process\",\"title\":\"Unmatched ttsbegin\",\"detail\":\"Missing ttscommit inside loop\",\"suggestion\":\"Move ttsbegin/ttscommit outside while select\"}" +
                "]}\n```";
            var parsed = AiReviewPromptBuilder.ParseModelResponse(fencedJson, "OpenAI Compatible", "gpt-4o", false);
            Assert.True(parsed.Success);
            Assert.Equal("Found transaction risk.", parsed.Summary);
            Assert.Equal(2, parsed.Findings.Count);
            Assert.Equal(AiReviewFindingSeverity.Critical, parsed.Findings[0].Severity);
            Assert.Equal(AiReviewFindingSeverity.Suggestion, parsed.Findings[1].Severity);

            // Plain prose fallback
            var prose = AiReviewPromptBuilder.ParseModelResponse("Looks good overall, no blocking issues.", "Ollama", "qwen", false);
            Assert.True(prose.Success);
            Assert.Empty(prose.Findings);
            Assert.Contains("Looks good overall", prose.Summary);
        }

        [Fact]
        public async Task AiCodeReviewProviders_AllFourBuiltInProvidersFormatRequestsAndParseResponses()
        {
            var reviewReq = new AiReviewRequest
            {
                SessionTitle = "PR-42",
                ResponseLanguage = D365UiLanguage.English,
                Files = new List<D365ReviewFileModel>
                {
                    new D365ReviewFileModel
                    {
                        DisplayFileName = "OrderService.xml",
                        ObjectType = "AxClass",
                        CodeDiff = UnifiedDiffEngine.ComputeDiff("return 0;", "return 1;", 3)
                    }
                }
            };

            string findingJson = "{\\\"summary\\\":\\\"Clean change.\\\",\\\"findings\\\":[{\\\"severity\\\":\\\"warning\\\",\\\"category\\\":\\\"Performance\\\",\\\"file\\\":\\\"OrderService.xml\\\",\\\"location\\\":\\\"run\\\",\\\"title\\\":\\\"Check index\\\",\\\"detail\\\":\\\"Verify index coverage\\\",\\\"suggestion\\\":\\\"Add index\\\"}]}";

            // 1. OpenAI Compatible
            Uri openAiUri = null;
            string openAiAuth = null;
            var openAiSvc = new AiCodeReviewService(() => new MockAiHttpHandler((req, body) =>
            {
                openAiUri = req.RequestUri;
                openAiAuth = req.Headers.Authorization != null ? req.Headers.Authorization.ToString() : null;
                return "{\"choices\":[{\"message\":{\"content\":\"" + findingJson + "\"}}]}";
            }));
            var openAiRes = await openAiSvc.ReviewAsync(reviewReq, new AiReviewConfiguration
            {
                Enabled = true,
                Provider = AiReviewProviderKind.OpenAiCompatible,
                EndpointUrl = "https://api.example.com/v1",
                ModelName = "gpt-4o",
                ApiKey = "sk-demo"
            });
            Assert.True(openAiRes.Success);
            Assert.Equal("https://api.example.com/v1/chat/completions", openAiUri.ToString());
            Assert.Equal("Bearer sk-demo", openAiAuth);
            Assert.Single(openAiRes.Findings);

            // 2. Azure OpenAI
            Uri azureUri = null;
            string azureKeyHeader = null;
            var azureSvc = new AiCodeReviewService(() => new MockAiHttpHandler((req, body) =>
            {
                azureUri = req.RequestUri;
                azureKeyHeader = req.Headers.TryGetValues("api-key", out var vals) ? vals.FirstOrDefault() : null;
                return "{\"choices\":[{\"message\":{\"content\":\"" + findingJson + "\"}}]}";
            }));
            var azureRes = await azureSvc.ReviewAsync(reviewReq, new AiReviewConfiguration
            {
                Enabled = true,
                Provider = AiReviewProviderKind.AzureOpenAi,
                EndpointUrl = "https://myres.openai.azure.com",
                AzureDeploymentName = "d365-gpt4o",
                AzureApiVersion = "2024-10-21",
                ApiKey = "az-secret"
            });
            Assert.True(azureRes.Success);
            Assert.Equal("https://myres.openai.azure.com/openai/deployments/d365-gpt4o/chat/completions?api-version=2024-10-21", azureUri.ToString());
            Assert.Equal("az-secret", azureKeyHeader);
            Assert.Single(azureRes.Findings);

            // 3. Anthropic Claude
            Uri anthUri = null;
            string anthKey = null;
            string anthVer = null;
            var anthSvc = new AiCodeReviewService(() => new MockAiHttpHandler((req, body) =>
            {
                anthUri = req.RequestUri;
                anthKey = req.Headers.TryGetValues("x-api-key", out var kv) ? kv.FirstOrDefault() : null;
                anthVer = req.Headers.TryGetValues("anthropic-version", out var vv) ? vv.FirstOrDefault() : null;
                return "{\"content\":[{\"type\":\"text\",\"text\":\"" + findingJson + "\"}]}";
            }));
            var anthRes = await anthSvc.ReviewAsync(reviewReq, new AiReviewConfiguration
            {
                Enabled = true,
                Provider = AiReviewProviderKind.Anthropic,
                EndpointUrl = "https://api.anthropic.com",
                ModelName = "claude-sonnet-4-20250514",
                ApiKey = "sk-ant-demo"
            });
            Assert.True(anthRes.Success);
            Assert.Equal("https://api.anthropic.com/v1/messages", anthUri.ToString());
            Assert.Equal("sk-ant-demo", anthKey);
            Assert.Equal("2023-06-01", anthVer);
            Assert.Single(anthRes.Findings);

            // 4. Local Ollama (no API key)
            Uri ollamaUri = null;
            var ollamaSvc = new AiCodeReviewService(() => new MockAiHttpHandler((req, body) =>
            {
                ollamaUri = req.RequestUri;
                return "{\"message\":{\"role\":\"assistant\",\"content\":\"" + findingJson + "\"}}";
            }));
            var ollamaRes = await ollamaSvc.ReviewAsync(reviewReq, new AiReviewConfiguration
            {
                Enabled = true,
                Provider = AiReviewProviderKind.Ollama,
                ModelName = "qwen2.5-coder:14b"
            });
            Assert.True(ollamaRes.Success);
            Assert.Equal("http://localhost:11434/api/chat", ollamaUri.ToString());
            Assert.Single(ollamaRes.Findings);
        }

        [Fact]
        public async Task AiCodeReviewService_SupportsCustomRegisteredProvider()
        {
            var svc = new AiCodeReviewService();
            svc.RegisterProvider(new StubCustomAiProvider());

            var res = await svc.ReviewAsync(
                new AiReviewRequest { SessionTitle = "CustomTest" },
                new AiReviewConfiguration
                {
                    Enabled = true,
                    Provider = AiReviewProviderKind.OpenAiCompatible,
                    ModelName = "custom-model",
                    ApiKey = "k"
                });

            Assert.True(res.Success);
            Assert.Equal("Custom Enterprise AI", res.ProviderDisplayName);
            Assert.Equal("Reviewed by custom provider.", res.Summary);
        }

        [Fact]
        public void XppExtractor_RendersMethodsInsideClassBracesMatchingMicrosoftSourceBuilder()
        {
            // 1. Standard AxClass with empty declaration body + multiple methods
            const string classXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>ORION_SysUserManagement</Name>
  <SourceCode>
    <Declaration><![CDATA[
/// <summary>
/// Event handlers for SysUserManagement.
/// </summary>
class ORION_SysUserManagement
{
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>UserInfo_OnValidatingWrite</Name>
        <Source><![CDATA[
    public static void UserInfo_OnValidatingWrite()
    {
        info(""ok"");
    }
]]></Source>
      </Method>
      <Method>
        <Name>Alpha_Init</Name>
        <Source><![CDATA[
    public void Alpha_Init()
    {
        return;
    }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            var extracted = D365XppExtractor.Extract(D365XmlDetector.TryParseXmlSafe(classXml));
            string rendered = D365XppExtractor.RenderXppSection(extracted);

            // Must NOT close the class right after '{' and must NOT emit synthetic // [Declaration] / // [Method] markers
            Assert.DoesNotContain("// [Declaration]", rendered);
            Assert.DoesNotContain("// [Method]", rendered);
            Assert.DoesNotContain("{\r\n}", rendered);
            Assert.EndsWith("\r\n}", rendered);
            Assert.Contains("class ORION_SysUserManagement\r\n{\r\n    public void Alpha_Init()", rendered);
            Assert.Contains("    public static void UserInfo_OnValidatingWrite()\r\n    {\r\n        info(\"ok\");\r\n    }\r\n}", rendered);

            // 2. Declaration containing '}' inside a comment and string literal must still split at the real class closing '}'
            const string commentBraceXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>CommentBraceClass</Name>
  <SourceCode>
    <Declaration><![CDATA[
class CommentBraceClass
{
    str marker = ""}""; // trailing comment with }
    /* block comment with } */
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>run</Name>
        <Source><![CDATA[
    public void run()
    {
    }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            string commentRendered = D365XppExtractor.RenderXppSection(D365XppExtractor.Extract(D365XmlDetector.TryParseXmlSafe(commentBraceXml)));
            Assert.Contains("/* block comment with } */\r\n\r\n    public void run()", commentRendered);
            Assert.EndsWith("\r\n}", commentRendered);

            // 3. Namespace-wrapped class must insert methods inside the inner class '}' with 8-space indentation
            const string namespacedClassXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>Contoso.Sales.SalesHelper</Name>
  <SourceCode>
    <Declaration><![CDATA[
namespace Contoso.Sales
{
    public class SalesHelper
    {
        int count;
    }
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>execute</Name>
        <Source><![CDATA[
        public void execute()
        {
            count++;
        }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            string nsRendered = D365XppExtractor.RenderXppSection(D365XppExtractor.Extract(D365XmlDetector.TryParseXmlSafe(namespacedClassXml)));
            Assert.Contains("        int count;\r\n\r\n        public void execute()\r\n        {\r\n            count++;\r\n        }\r\n    }\r\n}", nsRendered);
        }

        [Fact]
        public async Task DiffPreprocessor_StructuredXmlVsUnparsableSource_ProducesMinimalNoiseFreeDiff()
        {
            // Reproduces real VS scenario: Left (TFVC baseline) has structured <Declaration> + <Methods>,
            // while Right (local draft with syntax error) has unified <UnparsableSource>.
            const string leftStructuredXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>ORION_SysUserManagement</Name>
  <SourceCode>
    <Declaration><![CDATA[
/// <summary>
/// Event handlers for SysUserManagement.
/// </summary>
class ORION_SysUserManagement
{
}
]]></Declaration>
    <Methods>
      <Method>
        <Name>UserInfo_OnValidatingWrite</Name>
        <Source><![CDATA[
    public static void UserInfo_OnValidatingWrite()
    {
        info(""before"");
    }
]]></Source>
      </Method>
      <Method>
        <Name>Alpha_AfterInXml</Name>
        <Source><![CDATA[
    public static void Alpha_AfterInXml()
    {
        info(""unchanged"");
    }
]]></Source>
      </Method>
    </Methods>
  </SourceCode>
</AxClass>";

            const string rightUnparsableXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxClass xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>ORION_SysUserManagement</Name>
  <SourceCode>
    <UnparsableSource><![CDATA[
/// <summary>
/// Event handlers for SysUserManagement.
/// </summary>
class ORION_SysUserManagement
{
    public static void UserInfo_OnValidatingWrite()
    {
        info(""after"");
    }

    public static void Alpha_AfterInXml()
    {
        info(""unchanged"");
    }
}
]]></UnparsableSource>
  </SourceCode>
</AxClass>";

            string tempDir = Path.Combine(Path.GetTempPath(), "d365smartdiff_unparsable_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string leftPath = Path.Combine(tempDir, "left.xml");
                string rightPath = Path.Combine(tempDir, "right.xml");
                File.WriteAllText(leftPath, leftStructuredXml, Encoding.UTF8);
                File.WriteAllText(rightPath, rightUnparsableXml, Encoding.UTF8);

                var preprocessor = new D365DiffPreprocessor();
                var model = await preprocessor.BuildReviewFileAsync(
                    new D365PreprocessRequest
                    {
                        SourceFilePath = leftPath,
                        TargetFilePath = rightPath,
                        OriginalLogicalPath = "AxClass/ORION_SysUserManagement.xml",
                        OutputDirectory = tempDir
                    },
                    new D365DiffOptions { EnableSmartDiff = true, EnableBpCheck = false },
                    contextLines: 3);

                // ONLY the single changed line info("before") -> info("after") should differ!
                Assert.Equal(1, model.CodeDiff.AddedLines);
                Assert.Equal(1, model.CodeDiff.RemovedLines);
                var changeHunk = Assert.Single(model.CodeDiff.Hunks, h => !h.IsCollapsedGap);
                Assert.Equal(1, changeHunk.Lines.Count(l => l.Kind == DiffLineKind.Added));
                Assert.Equal(1, changeHunk.Lines.Count(l => l.Kind == DiffLineKind.Removed));
                Assert.DoesNotContain("// [Declaration]", model.PureLeftCode);
                Assert.DoesNotContain("// [UnparsableSource]", model.PureRightCode);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Fact]
        public void XppExtractor_AxForm_PromotesClassDeclarationAndRendersNestedDataSourceFieldAndControlClasses()
        {
            const string formXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<AxForm xmlns:i=""http://www.w3.org/2001/XMLSchema-instance"">
  <Name>DemoOrderForm</Name>
  <SourceCode>
    <Methods>
      <Method>
        <Name>classDeclaration</Name>
        <Source><![CDATA[
[Form]
public class DemoOrderForm extends FormRun
{
    SalesId activeSalesId;
}
]]></Source>
      </Method>
      <Method>
        <Name>init</Name>
        <Source><![CDATA[
    public void init()
    {
        super();
    }
]]></Source>
      </Method>
    </Methods>
    <DataSources>
      <DataSource>
        <Name>SalesTable</Name>
        <Methods>
          <Method>
            <Name>active</Name>
            <Source><![CDATA[
        public int active()
        {
            return super();
        }
]]></Source>
          </Method>
        </Methods>
        <Fields>
          <Field>
            <DataField>CustAccount</DataField>
            <Methods>
              <Method>
                <Name>modified</Name>
                <Source><![CDATA[
            public void modified()
            {
                super();
            }
]]></Source>
              </Method>
            </Methods>
          </Field>
        </Fields>
      </DataSource>
    </DataSources>
    <DataControls>
      <Control>
        <Name>SubmitBtn</Name>
        <Methods>
          <Method>
            <Name>clicked</Name>
            <Source><![CDATA[
        public void clicked()
        {
            super();
        }
]]></Source>
          </Method>
        </Methods>
      </Control>
    </DataControls>
  </SourceCode>
  <Design>
    <Controls>
      <AxFormControl xmlns="""" i:type=""AxFormButtonControl"">
        <Name>SubmitBtn</Name>
        <Type>Button</Type>
      </AxFormControl>
    </Controls>
  </Design>
</AxForm>";

            var extracted = D365XppExtractor.Extract(D365XmlDetector.TryParseXmlSafe(formXml));
            Assert.Contains("public class DemoOrderForm extends FormRun", extracted.Declaration);
            Assert.DoesNotContain(extracted.Methods, m => string.Equals(m.Name, "classDeclaration", StringComparison.OrdinalIgnoreCase));

            string rendered = D365XppExtractor.RenderXppSection(extracted);
            Assert.Contains("    SalesId activeSalesId;\r\n\r\n    public void init()", rendered);
            Assert.Contains("    [DataSource]\r\n    class SalesTable\r\n    {\r\n        public int active()", rendered);
            Assert.Contains("        [DataField]\r\n        class CustAccount\r\n        {\r\n            public void modified()", rendered);
            Assert.Contains("    [Control(\"Button\")]\r\n    class SubmitBtn\r\n    {\r\n        public void clicked()", rendered);
            Assert.EndsWith("\r\n}", rendered);
        }

        [Fact]
        public void UnifiedDiffEngine_HunkHeader_DetectsRealXppMethodSignatureContext()
        {
            var left = new List<string>
            {
                "class DemoClass",
                "{",
                "    public static void UserInfo_OnValidatingWrite(FormDataSource sender)"
            };
            left.Add("    {");
            for (int i = 0; i < 15; i++)
            {
                left.Add("        int line" + i + " = " + i + ";");
            }
            left.Add("    }");
            left.Add("}");

            var right = new List<string>(left);
            right[15] = "        int line11 = 999;";

            var diff = UnifiedDiffEngine.ComputeDiff(string.Join("\r\n", left), string.Join("\r\n", right), contextLines: 3);
            var activeHunk = Assert.Single(diff.Hunks, h => !h.IsCollapsedGap);
            Assert.Contains("public static void UserInfo_OnValidatingWrite(FormDataSource sender)", activeHunk.HunkHeaderText);
        }

        [Fact]
        public void OfficialSourceBridge_AdaptsCompatibleSignaturesAndFallsBackOnBreakingChanges()
        {
            var fakeObj = new FakeMetaModelSub();

            // 1. Compatible 2-arg (current D365 10.0.x) and future 3-arg optional signatures are selected & invoked cleanly
            var compatibleMethods = typeof(FakeFutureSourceBuilder).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var selectedExact = D365OfficialSourceBridge.SelectCompatibleGetCompleteSourceMethod(compatibleMethods, typeof(FakeMetaModelSub));
            Assert.NotNull(selectedExact);
            Assert.True(D365OfficialSourceBridge.TryBuildInvocationArgs(selectedExact, fakeObj, out object[] argsExact));
            Assert.Equal("sub-3arg-True", selectedExact.Invoke(null, argsExact));

            // 2. Assignable base-type overload (e.g. AxTable -> AxDataEntity) with 2 args works
            var baseOnlyMethods = compatibleMethods.Where(m => m.GetParameters()[0].ParameterType == typeof(FakeMetaModelBase));
            var selectedBase = D365OfficialSourceBridge.SelectCompatibleGetCompleteSourceMethod(baseOnlyMethods, typeof(FakeMetaModelSub));
            Assert.NotNull(selectedBase);
            Assert.True(D365OfficialSourceBridge.TryBuildInvocationArgs(selectedBase, fakeObj, out object[] argsBase));
            Assert.Equal("base-2arg", selectedBase.Invoke(null, argsBase));

            // 3. Breaking signature changes (required value-type param or out param) MUST be rejected -> clean fallback
            var breakingMethods = typeof(FakeBreakingSourceBuilder).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var selectedBreaking = D365OfficialSourceBridge.SelectCompatibleGetCompleteSourceMethod(breakingMethods, typeof(FakeMetaModelSub));
            Assert.Null(selectedBreaking);

            // 4. Absent official DLLs in non-D365 environment returns false without throwing
            D365OfficialSourceBridge.ResetCache();
            Assert.False(D365OfficialSourceBridge.TryGetCompleteSource("<AxClass><Name>A</Name></AxClass>", "AxClass", out string unused));
            Assert.Null(unused);
        }

        private class FakeMetaModelBase { }
        private sealed class FakeMetaModelSub : FakeMetaModelBase { }

        private static class FakeFutureSourceBuilder
        {
            public static string GetCompleteSource(FakeMetaModelBase entity, object collector)
            {
                return "base-2arg";
            }

            public static string GetCompleteSource(FakeMetaModelSub sub, object collector, bool includeRegions = true)
            {
                return "sub-3arg-" + includeRegions;
            }
        }

        private static class FakeBreakingSourceBuilder
        {
            public static string GetCompleteSource(FakeMetaModelSub sub, int requiredNewFlags)
            {
                return "breaking-int-" + requiredNewFlags;
            }

            public static string GetCompleteSource(FakeMetaModelSub sub, out string diagnostics)
            {
                diagnostics = "none";
                return "breaking-out";
            }
        }

        private sealed class MockAiHttpHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, string, string> _responder;

            public MockAiHttpHandler(Func<HttpRequestMessage, string, string> responder)
            {
                _responder = responder;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string reqBody = request.Content != null ? await request.Content.ReadAsStringAsync() : string.Empty;
                string respJson = _responder(request, reqBody);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(respJson, Encoding.UTF8, "application/json")
                };
            }
        }

        private sealed class StubCustomAiProvider : IAiCodeReviewProvider
        {
            public AiReviewProviderKind ProviderKind { get { return AiReviewProviderKind.OpenAiCompatible; } }
            public string DisplayName { get { return "Custom Enterprise AI"; } }

            public Task<AiReviewResult> ReviewAsync(AiReviewRequest request, AiReviewConfiguration config, CancellationToken cancellationToken)
            {
                return Task.FromResult(new AiReviewResult
                {
                    Success = true,
                    ProviderDisplayName = DisplayName,
                    ModelName = config.ModelName,
                    Summary = "Reviewed by custom provider."
                });
            }
        }
    }
}


