using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Safely detects whether an XML file or XML content represents a supported Dynamics 365 F&amp;O AOT source object.
    /// Non-D365 XML files (.csproj, App.config, AxLabelFile, generic XML, etc.) are strictly excluded.
    /// </summary>
    public static class D365XmlDetector
    {
        /// <summary>
        /// Explicit whitelist of active Dynamics 365 F&amp;O AOT XML root element names matching
        /// Microsoft.Dynamics.AX.Metadata.dll IRootNamedObject types.
        /// AxLabelFile, AxResource, and non-AOT files are intentionally excluded.
        /// </summary>
        public static readonly HashSet<string> SupportedRootElements = new HashSet<string>(StringComparer.Ordinal)
        {
            // Code, Macros & Data objects
            "AxClass",
            "AxMacroDictionary",
            "AxTable",
            "AxTableExtension",
            "AxTableCollection",
            "AxForm",
            "AxFormExtension",
            "AxFormPart",
            "AxInfoPart",
            "AxPartCue",
            "AxPartCueGroup",
            "AxPage",
            "AxView",
            "AxViewExtension",
            "AxDataEntityView",
            "AxDataEntityViewExtension",
            "AxCompositeDataEntityView",
            "AxQuery",
            "AxQuerySimple",
            "AxQuerySimpleExtension",
            "AxQueryComposite",
            "AxMap",
            "AxMapExtension",
            "AxReport",
            "AxKPI",
            "AxEventSubscription",

            // Data types, Enums, Configuration & License keys
            "AxEdt",
            "AxEdtString",
            "AxEdtInt",
            "AxEdtInt64",
            "AxEdtReal",
            "AxEdtDate",
            "AxEdtUtcDateTime",
            "AxEdtEnum",
            "AxEdtGuid",
            "AxEdtContainer",
            "AxEdtTime",
            "AxEdtExtension",
            "AxEnum",
            "AxEnumExtension",
            "AxConfigurationKey",
            "AxConfigurationKeyGroup",
            "AxLicenseCode",

            // UI, Menu, Security, Workflow, Services & Analytics
            "AxMenu",
            "AxMenuExtension",
            "AxMenuItemDisplay",
            "AxMenuItemDisplayExtension",
            "AxMenuItemAction",
            "AxMenuItemActionExtension",
            "AxMenuItemOutput",
            "AxMenuItemOutputExtension",
            "AxTile",
            "AxSecurityPrivilege",
            "AxSecurityDuty",
            "AxSecurityDutyExtension",
            "AxSecurityRole",
            "AxSecurityRoleExtension",
            "AxSecurityPolicy",
            "AxSecurityDirectAccessPermission",
            "AxService",
            "AxServiceGroup",
            "AxWorkflowType",
            "AxWorkflowTemplate",
            "AxWorkflowTemplateExtension",
            "AxWorkflowTask",
            "AxWorkflowTaskExtension",
            "AxWorkflowAutomatedTask",
            "AxWorkflowApproval",
            "AxWorkflowApprovalExtension",
            "AxWorkflowCategory",
            "AxWorkflowProvider",
            "AxWorkflowHierarchyAssignmentProvider",
            "AxWorkflowParticipantAssignmentProvider",
            "AxWorkflowQueueAssignmentProvider",
            "AxWorkflowDueDateCalculationProvider",
            "AxAggregateDataEntity",
            "AxAggregateDimension",
            "AxAggregateMeasurement",
            "AxAggregateCalculatedMeasureBaseTemplate"
        };

        /// <summary>
        /// Structural child elements characteristic of D365 F&amp;O AOT XML definitions
        /// (verified against Microsoft.Dynamics.AX.Metadata.dll DataMember schemas).
        /// Used as a secondary safeguard so unrelated XML with an accidental matching root name is not altered.
        /// </summary>
        private static readonly HashSet<string> D365StructuralMarkers = new HashSet<string>(StringComparer.Ordinal)
        {
            "SourceCode",
            "Source",
            "Macros",
            "Methods",
            "Declaration",
            "UnparsableSource",
            "Fields",
            "Indexes",
            "FullTextIndexes",
            "Relations",
            "RelationExtensions",
            "RelationModifications",
            "FieldGroups",
            "FieldGroupExtensions",
            "FieldModifications",
            "DeleteActions",
            "Mappings",
            "StateMachines",
            "Design",
            "Designs",
            "DataSources",
            "DataSourceModifications",
            "DataSourceReferences",
            "RootDataSources",
            "Controls",
            "ControlModifications",
            "Parts",
            "EnumValues",
            "ValueModifications",
            "ArrayElements",
            "PropertyModifications",
            "MenuElementModifications",
            "Customizations",
            "RangeModifications",
            "Ranges",
            "OrderByFields",
            "EntryPoints",
            "DirectAccessPermissions",
            "DataEntityPermissions",
            "FormControlOverrides",
            "ConstrainedTables",
            "Privileges",
            "Duties",
            "SubRoles",
            "Elements",
            "ServiceOperations",
            "Services",
            "Keys",
            "ViewMetadata",
            "DataMethods",
            "DataSets",
            "Tables",
            "WorkflowOutcomes",
            "WorkflowOutcomeModifications",
            "WorkflowApprovalOutcomeModifications",
            "LineItemWorkflows",
            "SupportedElements"
        };

        private static readonly HashSet<string> ExplicitlyExcludedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".csproj",
            ".rnrproj",
            ".vbproj",
            ".shproj",
            ".projitems",
            ".sln",
            ".config",
            ".props",
            ".targets",
            ".resx",
            ".xaml",
            ".vsixmanifest",
            ".nuspec",
            ".json",
            ".txt",
            ".cs",
            ".xpp"
        };

        /// <summary>
        /// Checks whether a file path is eligible for D365 XML inspection (strictly .xml files).
        /// </summary>
        public static bool IsEligibleFilePath(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            string ext;
            try
            {
                ext = Path.GetExtension(filePath);
            }
            catch (ArgumentException)
            {
                return filePath.TrimEnd().EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
            }

            if (string.IsNullOrWhiteSpace(ext) || ExplicitlyExcludedExtensions.Contains(ext))
            {
                return false;
            }

            return ext.Equals(".xml", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Safely parses XML text with DTD processing prohibited and XmlResolver disabled (XXE-safe).
        /// Returns null if input is empty or not well-formed XML.
        /// </summary>
        public static XDocument TryParseXmlSafe(string xmlContent)
        {
            if (string.IsNullOrWhiteSpace(xmlContent))
            {
                return null;
            }

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = false,
                    IgnoreProcessingInstructions = true,
                    MaxCharactersFromEntities = 1024,
                    MaxCharactersInDocument = 64 * 1024 * 1024 // 64 MB safety cap
                };

                using (var stringReader = new StringReader(xmlContent))
                using (var xmlReader = XmlReader.Create(stringReader, settings))
                {
                    return XDocument.Load(xmlReader, LoadOptions.None);
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Returns true if the parsed XML document is a supported D365 F&amp;O AOT object XML.
        /// </summary>
        public static bool IsD365SourceXml(XDocument document, out string objectType, out string objectName)
        {
            objectType = null;
            objectName = null;

            if (document == null || document.Root == null)
            {
                return false;
            }

            string rootName = document.Root.Name.LocalName;
            if (!SupportedRootElements.Contains(rootName))
            {
                return false;
            }

            var childNames = new HashSet<string>(
                document.Root.Elements().Select(e => e.Name.LocalName),
                StringComparer.Ordinal);

            // Standard D365 AOT XML has <Name> and/or one of the known structural children (SourceCode, Fields, Design, etc.)
            // or declares the standard Microsoft XML Schema Instance namespace on the root.
            bool hasNameElement = childNames.Contains("Name");
            bool hasStructuralMarker = childNames.Any(c => D365StructuralMarkers.Contains(c));
            bool hasXsiNamespace = document.Root.Attributes()
                .Any(a => a.IsNamespaceDeclaration &&
                          a.Value.IndexOf("XMLSchema-instance", StringComparison.OrdinalIgnoreCase) >= 0);

            if (!hasStructuralMarker && !(hasNameElement && hasXsiNamespace))
            {
                // Still allow simple AxEdt/AxMenuItem/AxClass stubs if they have <Name> plus at least one child property
                if (!(hasNameElement && document.Root.Elements().Count() >= 2))
                {
                    return false;
                }
            }

            objectType = rootName;
            var nameElem = document.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Name");
            objectName = nameElem != null ? (nameElem.Value ?? string.Empty).Trim() : string.Empty;
            return true;
        }
    }
}
