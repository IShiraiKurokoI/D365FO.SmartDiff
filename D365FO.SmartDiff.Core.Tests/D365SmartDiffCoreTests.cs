using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365FO.SmartDiff.Core;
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
                var enGap = UnifiedDiffEngine.ComputeDiff(leftText, rightText, 2).Hunks.Single(h => h.IsCollapsedGap);
                Assert.Contains("Expand", enGap.HunkHeaderText);
                Assert.True(D365LabelResolver.TryResolve("@MyModel:OrderTitle", out string enLabel, tempPkgRoot));
                Assert.Equal("Sales order title", enLabel);

                // 3. Chinese
                D365Localization.SetLanguageFromLcid(2052);
                Assert.Equal(D365UiLanguage.Chinese, D365Localization.CurrentLanguage);
                Assert.Equal("全部文件", D365Localization.Get("BtnAllFiles"));
                Assert.Contains("原生 XML", D365Localization.Get("CtxMenuRawXmlDiff"));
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
            Assert.Contains("// [UnparsableSource]", renderedBroken);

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
    }
}
