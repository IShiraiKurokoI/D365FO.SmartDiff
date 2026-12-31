using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;

namespace D365FO.SmartDiff.Core
{
    public enum MetadataChangeKind
    {
        Modified = 0,
        Added = 1,
        Removed = 2
    }

    /// <summary>
    /// Structured metadata property difference with resolved D365 F&amp;O AOT display name, element breadcrumb path, and exact XML XPath.
    /// </summary>
    public sealed class D365MetadataPropertyChange
    {
        public string CanonicalPath { get; set; }
        public string XPath { get; set; }
        public string ElementPath { get; set; }
        public string XmlPropertyName { get; set; }
        public string PropertyDisplayName { get; set; }
        public string Category { get; set; }
        public string OldValue { get; set; }
        public string NewValue { get; set; }
        public string OldLabelHint { get; set; }
        public string NewLabelHint { get; set; }
        public string SemanticHint { get; set; }
        public MetadataChangeKind ChangeKind { get; set; }
    }

    /// <summary>
    /// Resolves D365 F&amp;O XML metadata paths and property tags to official AOT Designer display names.
    /// Uses a two-tier lookup:
    /// 1) Runtime reflection over already-loaded Microsoft.Dynamics.Framework.Tools.* / AX.Metadata assemblies (zero hard binding)
    /// 2) Comprehensive built-in D365 F&amp;O property display-name dictionary + acronym-aware PascalCase fallback
    /// </summary>
    public static class D365PropertyMetadataResolver
    {
        private static readonly ConcurrentDictionary<string, string> RuntimeDisplayNameCache =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static int _runtimeMetadataLoaded = 0;

        private static readonly Dictionary<string, string> KnownPropertyDisplayNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // Identity & Core (including all 16 official Microsoft [LabelPropertyAttribute] properties)
                { "@type", "Element Type" },
                { "Name", "Name" },
                { "Label", "Label" },
                { "SingularLabel", "Singular Label" },
                { "CollectionLabel", "Collection Label" },
                { "ExportLabel", "Export Label" },
                { "MaxDateLabel", "Max Date Label" },
                { "ThresholdShortLabel", "Threshold Short Label" },
                { "GroupPrompt", "Group Prompt" },
                { "PromptString", "Prompt String" },
                { "Help", "Help" },
                { "HelpText", "Help Text" },
                { "Description", "Description" },
                { "Title", "Title" },
                { "DeveloperDocumentation", "Developer Documentation" },
                { "ConfigurationKey", "Configuration Key" },
                { "CountryRegionCodes", "Country Region Codes" },
                { "CountryRegionContextField", "Country Region Context Field" },
                { "Enabled", "Enabled" },
                { "Visible", "Visible" },
                { "IsObsolete", "Is Obsolete" },

                // Table & Field Properties
                { "ExtendedDataType", "Extended Data Type" },
                { "EnumType", "Enum Type" },
                { "StringSize", "String Size" },
                { "Adjustment", "Adjustment" },
                { "Mandatory", "Mandatory" },
                { "AllowEdit", "Allow Edit" },
                { "AllowEditOnCreate", "Allow Edit on Create" },
                { "IgnoreEDTRelation", "Ignore EDT Relation" },
                { "SaveContents", "Save Contents" },
                { "AssetClassification", "Asset Classification" },
                { "TableGroup", "Table Group" },
                { "TableType", "Table Type" },
                { "TableContents", "Table Contents" },
                { "SystemTable", "System Table" },
                { "CacheLookup", "Cache Lookup" },
                { "CreateRecIdIndex", "Create RecId Index" },
                { "SaveDataPerCompany", "Save Data Per Company" },
                { "SaveDataPerPartition", "Save Data Per Partition" },
                { "PrimaryIndex", "Primary Index" },
                { "ClusteredIndex", "Clustered Index" },
                { "ReplacementKey", "Replacement Key" },
                { "TitleField1", "Title Field 1" },
                { "TitleField2", "Title Field 2" },
                { "FormRef", "Form Ref" },
                { "ListPageRef", "List Page Ref" },
                { "PreviewPartRef", "Preview Part Ref" },
                { "ReportRef", "Report Ref" },
                { "AosAuthorization", "AOS Authorization" },
                { "CreatedBy", "Created By" },
                { "CreatedDateTime", "Created Date and Time" },
                { "CreatedTransactionId", "Created Transaction ID" },
                { "ModifiedBy", "Modified By" },
                { "ModifiedDateTime", "Modified Date and Time" },
                { "ModifiedTransactionId", "Modified Transaction ID" },
                { "OccEnabled", "OCC Enabled" },
                { "SupportInheritance", "Support Inheritance" },
                { "Extends", "Extends" },
                { "InstanceRelationType", "Instance Relation Type" },
                { "ValidTimeStateFieldType", "Valid Time State Field Type" },
                { "StorageMode", "Storage Mode" },
                { "Durability", "Durability" },
                { "DataSharingType", "Data Sharing Type" },
                { "AllowChangeTracking", "Allow Change Tracking" },
                { "DisableLockEscalation", "Disable Lock Escalation" },
                { "AllowArchival", "Allow Archival" },
                { "AllowRowVersionChangeTracking", "Allow Row Version Change Tracking" },
                { "DisableDatabaseLogging", "Disable Database Logging" },
                { "AllowRetention", "Allow Retention" },
                { "MapField", "Map Field" },
                { "MapFieldTo", "Map Field To" },

                // Index, Relation & Extension Positioning Properties
                { "AllowDuplicates", "Allow Duplicates" },
                { "AlternateKey", "Alternate Key" },
                { "ValidTimeStateKey", "Valid Time State Key" },
                { "ValidTimeStateMode", "Valid Time State Mode" },
                { "DataField", "Data Field" },
                { "IncludedColumn", "Included Column" },
                { "Optional", "Optional" },
                { "RelatedTable", "Related Table" },
                { "RelatedTableRole", "Related Table Role" },
                { "Role", "Role" },
                { "Cardinality", "Cardinality" },
                { "RelatedTableCardinality", "Related Table Cardinality" },
                { "RelationshipType", "Relationship Type" },
                { "OnDelete", "On Delete" },
                { "Validate", "Validate" },
                { "RelatedField", "Related Field" },
                { "Field", "Field" },
                { "Value", "Value" },
                { "ValueStr", "Value (Enum)" },
                { "PositionType", "Position Type" },
                { "PreviousSibling", "Previous Sibling" },
                { "Parent", "Parent" },

                // Form, Query & Control Properties
                { "Caption", "Caption" },
                { "Pattern", "Pattern" },
                { "PatternVersion", "Pattern Version" },
                { "Style", "Style" },
                { "Design", "Design" },
                { "FormTemplate", "Form Template" },
                { "DataSourceQuery", "Data Source Query" },
                { "InteractionClass", "Interaction Class" },
                { "AllowPreLoading", "Allow Pre-Loading" },
                { "AutoCacheUpdate", "Auto Cache Update" },
                { "AutoDeclaration", "Auto Declaration" },
                { "NeededPermission", "Needed Permission" },
                { "DataSource", "Data Source" },
                { "DataGroup", "Data Group" },
                { "DataMethod", "Data Method" },
                { "WidthMode", "Width Mode" },
                { "HeightMode", "Height Mode" },
                { "Width", "Width" },
                { "Height", "Height" },
                { "ColumnsMode", "Columns Mode" },
                { "Columns", "Columns" },
                { "AllowCreate", "Allow Create" },
                { "AllowDelete", "Allow Delete" },
                { "InsertIfEmpty", "Insert If Empty" },
                { "InsertAtEnd", "Insert At End" },
                { "JoinSource", "Join Source" },
                { "JoinMode", "Join Mode" },
                { "FetchMode", "Fetch Mode" },
                { "UseRelations", "Use Relations" },
                { "LinkType", "Link Type" },
                { "StartPosition", "Start Position" },
                { "MenuItemName", "Menu Item Name" },
                { "MenuItemType", "Menu Item Type" },
                { "MultiSelect", "Multi Select" },
                { "NeedsRecord", "Needs Record" },
                { "SaveRecord", "Save Record" },
                { "ShowLabel", "Show Label" },
                { "Skip", "Skip" },
                { "Text", "Text" },

                // Data Entity & View Properties
                { "IsPublic", "Is Public" },
                { "PublicCollectionName", "Public Collection Name" },
                { "PublicEntityName", "Public Entity Name" },
                { "DataManagementEnabled", "Data Management Enabled" },
                { "DataManagementStagingTable", "Data Management Staging Table" },
                { "EntityCategory", "Entity Category" },
                { "IsReadOnly", "Is Read Only" },
                { "IsStaged", "Is Staged" },
                { "Updatable", "Updatable" },
                { "ValidTimeStateEnabled", "Valid Time State Enabled" },
                { "Aggregation", "Aggregation" },
                { "PrimaryCompanyContext", "Primary Company Context" },
                { "DataEntityViewMethod", "Computed Column Method" },

                // EDT / Enum / Security / MenuItem
                { "UseEnumValue", "Use Enum Value" },
                { "Extensible", "Is Extensible" },
                { "Object", "Object" },
                { "ObjectType", "Object Type" },
                { "RunOn", "Run On" },
                { "SecurityPrivilege", "Security Privilege" },
                { "AccessLevel", "Access Level" },
                { "Read", "Read Access" },
                { "Update", "Update Access" },
                { "Create", "Create Access" },
                { "Correct", "Correct Access" },
                { "Delete", "Delete Access" },
                { "Invoke", "Invoke Access" },
                { "Property", "Modified Property" }
            };

        private static readonly Dictionary<string, string> KnownElementTypeLabels =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "AxTableFieldString", "String Field" },
                { "AxTableFieldInt", "Int Field" },
                { "AxTableFieldInt64", "Int64 Field" },
                { "AxTableFieldReal", "Real Field" },
                { "AxTableFieldEnum", "Enum Field" },
                { "AxTableFieldDate", "Date Field" },
                { "AxTableFieldUtcDateTime", "UTC DateTime Field" },
                { "AxTableFieldTime", "Time Field" },
                { "AxTableFieldGuid", "GUID Field" },
                { "AxTableFieldContainer", "Container Field" },
                { "AxFormStringControl", "String Control" },
                { "AxFormIntControl", "Integer Control" },
                { "AxFormIntegerControl", "Integer Control" },
                { "AxFormInt64Control", "Int64 Control" },
                { "AxFormRealControl", "Real Control" },
                { "AxFormCheckBoxControl", "CheckBox Control" },
                { "AxFormComboBoxControl", "ComboBox Control" },
                { "AxFormDateControl", "Date Control" },
                { "AxFormDateTimeControl", "DateTime Control" },
                { "AxFormTimeControl", "Time Control" },
                { "AxFormGuidControl", "GUID Control" },
                { "AxFormButtonControl", "Button Control" },
                { "AxFormMenuFunctionButtonControl", "Menu Item Button" },
                { "AxFormCommandButtonControl", "Command Button" },
                { "AxFormGroupControl", "Group Control" },
                { "AxFormGridControl", "Grid Control" },
                { "AxFormTabControl", "Tab Control" },
                { "AxFormTabPageControl", "Tab Page Control" },
                { "AxFormActionPaneControl", "Action Pane" },
                { "AxFormButtonGroupControl", "Button Group" },
                { "AxTableRelationForeignKey", "Foreign Key Relation" },
                { "AxTableRelationConstraintField", "Normal Field Constraint" },
                { "AxTableRelationConstraintFixed", "Field Fixed Constraint" },
                { "AxTableRelationConstraintRelatedFixed", "Related Field Fixed Constraint" },
                { "AxTableRelationConstraintTable", "Table Field Fixed Constraint" },
                { "AxTableRelationConstraintRelatedTable", "Related Table Field Fixed Constraint" },
                { "AxDataEntityViewMappedField", "Mapped Field" },
                { "AxDataEntityViewUnmappedFieldString", "Unmapped String Field" },
                { "AxDataEntityViewUnmappedFieldInt", "Unmapped Int Field" },
                { "AxDataEntityViewUnmappedFieldInt64", "Unmapped Int64 Field" },
                { "AxDataEntityViewUnmappedFieldReal", "Unmapped Real Field" },
                { "AxDataEntityViewUnmappedFieldEnum", "Unmapped Enum Field" },
                { "AxDataEntityViewUnmappedFieldDate", "Unmapped Date Field" },
                { "AxDataEntityViewUnmappedFieldUtcDateTime", "Unmapped UTC DateTime Field" },
                { "AxViewFieldBound", "Bound View Field" },
                { "AxViewFieldComputedString", "Computed String Field" },
                { "AxViewFieldComputedInt", "Computed Int Field" },
                { "AxViewFieldComputedInt64", "Computed Int64 Field" },
                { "AxViewFieldComputedReal", "Computed Real Field" },
                { "AxViewFieldComputedEnum", "Computed Enum Field" },
                { "AxViewFieldComputedDate", "Computed Date Field" },
                { "AxViewFieldComputedUtcDateTime", "Computed UTC DateTime Field" }
            };

        private static readonly HashSet<string> KnownAcronyms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AOS", "EDT", "SQL", "ID", "UTC", "URL", "UI", "BI", "OS", "OCC", "SSRS", "OData", "XML", "GUID", "RecId"
        };

        /// <summary>
        /// Builds structured metadata property change rows from flattened value-only left/right dictionaries.
        /// </summary>
        public static List<D365MetadataPropertyChange> BuildPropertyChanges(
            string objectType,
            SortedDictionary<string, string> leftProps,
            SortedDictionary<string, string> rightProps,
            bool onlyShowChanged,
            bool enableLabelHints = true,
            string overridePackagesRoot = null)
        {
            var leftWithXPath = WrapValueMap(objectType, leftProps);
            var rightWithXPath = WrapValueMap(objectType, rightProps);
            return BuildPropertyChanges(objectType, leftWithXPath, rightWithXPath, onlyShowChanged, enableLabelHints, overridePackagesRoot);
        }

        /// <summary>
        /// Builds structured metadata property change rows with exact XML XPaths from flattened left/right metadata maps.
        /// </summary>
        public static List<D365MetadataPropertyChange> BuildPropertyChanges(
            string objectType,
            SortedDictionary<string, FlattenedMetadataEntry> leftProps,
            SortedDictionary<string, FlattenedMetadataEntry> rightProps,
            bool onlyShowChanged,
            bool enableLabelHints = true,
            string overridePackagesRoot = null)
        {
            EnsureRuntimeMetadataIndex();

            leftProps = leftProps ?? new SortedDictionary<string, FlattenedMetadataEntry>(StringComparer.OrdinalIgnoreCase);
            rightProps = rightProps ?? new SortedDictionary<string, FlattenedMetadataEntry>(StringComparer.OrdinalIgnoreCase);

            var allKeys = new SortedSet<string>(leftProps.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var key in rightProps.Keys)
            {
                allKeys.Add(key);
            }

            var list = new List<D365MetadataPropertyChange>();

            foreach (var key in allKeys)
            {
                bool hasLeft = leftProps.TryGetValue(key, out FlattenedMetadataEntry leftEntry) && leftEntry != null;
                bool hasRight = rightProps.TryGetValue(key, out FlattenedMetadataEntry rightEntry) && rightEntry != null;
                string leftVal = hasLeft ? (leftEntry.Value ?? string.Empty) : null;
                string rightVal = hasRight ? (rightEntry.Value ?? string.Empty) : null;
                bool isSame = hasLeft && hasRight && string.Equals(leftVal, rightVal, StringComparison.Ordinal);

                if (onlyShowChanged && isSame)
                {
                    continue;
                }

                MetadataChangeKind kind;
                if (hasLeft && hasRight)
                {
                    kind = MetadataChangeKind.Modified;
                }
                else if (!hasLeft)
                {
                    kind = MetadataChangeKind.Added;
                }
                else
                {
                    kind = MetadataChangeKind.Removed;
                }

                SplitPath(key, objectType, out string elementPath, out string xmlPropName);

                string xpath = (rightEntry != null && !string.IsNullOrWhiteSpace(rightEntry.XPath))
                    ? rightEntry.XPath
                    : (leftEntry != null && !string.IsNullOrWhiteSpace(leftEntry.XPath)
                        ? leftEntry.XPath
                        : BuildFallbackXPath(objectType, key));

                // For Extension <PropertyModifications>/<Prop>/Value, use the actual property name from the path!
                string displayPropName = ResolvePropertyDisplayName(objectType, elementPath, xmlPropName);
                string category = InferCategory(elementPath, xmlPropName);

                string formattedOld = hasLeft ? FormatValueForDisplay(xmlPropName, leftVal) : string.Empty;
                string formattedNew = hasRight ? FormatValueForDisplay(xmlPropName, rightVal) : string.Empty;
                string oldLabelHint = (enableLabelHints && hasLeft) ? D365LabelResolver.BuildInlineLabelHint(leftVal, overridePackagesRoot) : string.Empty;
                string newLabelHint = (enableLabelHints && hasRight) ? D365LabelResolver.BuildInlineLabelHint(rightVal, overridePackagesRoot) : string.Empty;
                string semanticHint = BuildSemanticHint(objectType, elementPath, xmlPropName, leftVal, rightVal);

                list.Add(new D365MetadataPropertyChange
                {
                    CanonicalPath = key,
                    XPath = xpath,
                    ElementPath = elementPath,
                    XmlPropertyName = xmlPropName,
                    PropertyDisplayName = displayPropName,
                    Category = category,
                    OldValue = formattedOld,
                    NewValue = formattedNew,
                    OldLabelHint = oldLabelHint,
                    NewLabelHint = newLabelHint,
                    SemanticHint = semanticHint,
                    ChangeKind = kind
                });
            }

            return list;
        }

        private static SortedDictionary<string, FlattenedMetadataEntry> WrapValueMap(
            string objectType,
            SortedDictionary<string, string> valueMap)
        {
            var wrapped = new SortedDictionary<string, FlattenedMetadataEntry>(StringComparer.OrdinalIgnoreCase);
            if (valueMap == null)
            {
                return wrapped;
            }

            foreach (var kv in valueMap)
            {
                wrapped[kv.Key] = new FlattenedMetadataEntry
                {
                    CanonicalPath = kv.Key,
                    XPath = BuildFallbackXPath(objectType, kv.Key),
                    Value = kv.Value
                };
            }
            return wrapped;
        }

        private static string BuildFallbackXPath(string objectType, string canonicalPath)
        {
            string root = string.IsNullOrWhiteSpace(objectType) ? "Object" : objectType;
            if (string.IsNullOrWhiteSpace(canonicalPath))
            {
                return "/" + root;
            }
            if (canonicalPath.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
            {
                return "/" + canonicalPath;
            }
            return "/" + root + "/" + canonicalPath;
        }

        private static string BuildSemanticHint(string objectType, string elementPath, string xmlPropName, string oldVal, string newVal)
        {
            if (string.IsNullOrWhiteSpace(xmlPropName))
            {
                return string.Empty;
            }

            // Extension positioning hints (AxFormExtension / AxTableExtension / AxMenuExtension)
            if (xmlPropName.Equals("PositionType", StringComparison.OrdinalIgnoreCase) ||
                xmlPropName.Equals("PreviousSibling", StringComparison.OrdinalIgnoreCase) ||
                xmlPropName.Equals("Parent", StringComparison.OrdinalIgnoreCase))
            {
                return D365Localization.Get("SemanticExtensionPosition");
            }

            // Security access level semantics
            if ((objectType != null && objectType.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0) ||
                (elementPath != null && (elementPath.IndexOf("EntryPoints", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         elementPath.IndexOf("Permissions", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                if (xmlPropName.Equals("Read", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("Update", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("Create", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("Delete", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("Correct", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("Invoke", StringComparison.OrdinalIgnoreCase) ||
                    xmlPropName.Equals("AccessLevel", StringComparison.OrdinalIgnoreCase))
                {
                    return D365Localization.Get("SemanticSecurityPermission");
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// Resolves a D365 XML property name to its human-readable AOT Designer display name.
        /// </summary>
        public static string ResolvePropertyDisplayName(string objectType, string elementPath, string xmlPropertyName)
        {
            if (string.IsNullOrWhiteSpace(xmlPropertyName))
            {
                return string.Empty;
            }

            EnsureRuntimeMetadataIndex();

            // 1. Check runtime-reflected official Dynamics AutomationObjects / Metadata display names if loaded in VS
            if (RuntimeDisplayNameCache.TryGetValue(xmlPropertyName, out string runtimeDisplay) &&
                !string.IsNullOrWhiteSpace(runtimeDisplay))
            {
                return runtimeDisplay;
            }

            // 2. Check curated official D365 AOT Designer dictionary
            if (KnownPropertyDisplayNames.TryGetValue(xmlPropertyName, out string knownDisplay))
            {
                return knownDisplay;
            }

            // 3. Smart D365 acronym-aware PascalCase splitter
            return HumanizePascalCase(xmlPropertyName.TrimStart('@'));
        }

        /// <summary>
        /// Humanizes an XML type value (e.g. AxTableFieldString -> String Field (AxTableFieldString)).
        /// </summary>
        public static string FormatValueForDisplay(string xmlPropertyName, string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue))
            {
                return string.Empty;
            }

            if (string.Equals(xmlPropertyName, "@type", StringComparison.OrdinalIgnoreCase) &&
                KnownElementTypeLabels.TryGetValue(rawValue, out string friendlyType))
            {
                return string.Format("{0} ({1})", friendlyType, rawValue);
            }

            return rawValue;
        }

        private static void SplitPath(string canonicalPath, string objectType, out string elementPath, out string xmlPropertyName)
        {
            if (string.IsNullOrWhiteSpace(canonicalPath))
            {
                elementPath = "[" + (objectType ?? "Root") + "]";
                xmlPropertyName = string.Empty;
                return;
            }

            int lastSlash = canonicalPath.LastIndexOf('/');
            if (lastSlash < 0)
            {
                elementPath = "[" + (string.IsNullOrWhiteSpace(objectType) ? "Object" : objectType) + "]";
                xmlPropertyName = canonicalPath;
                return;
            }

            string rawParent = canonicalPath.Substring(0, lastSlash);
            xmlPropertyName = canonicalPath.Substring(lastSlash + 1);

            // Handle AxTableExtension / AxFormExtension PropertyModifications/<PropertyName>/Value
            string[] segments = rawParent.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2 &&
                segments[segments.Length - 2].Equals("PropertyModifications", StringComparison.OrdinalIgnoreCase) &&
                xmlPropertyName.Equals("Value", StringComparison.OrdinalIgnoreCase))
            {
                xmlPropertyName = segments[segments.Length - 1];
                elementPath = string.Join(" › ", segments.Take(segments.Length - 1));
                return;
            }

            elementPath = string.Join(" › ", segments);
        }

        private static string InferCategory(string elementPath, string xmlPropertyName)
        {
            if (string.IsNullOrEmpty(elementPath))
            {
                return "General";
            }

            if (elementPath.IndexOf("Fields", StringComparison.OrdinalIgnoreCase) >= 0) return "Fields";
            if (elementPath.IndexOf("Indexes", StringComparison.OrdinalIgnoreCase) >= 0) return "Indexes";
            if (elementPath.IndexOf("Relations", StringComparison.OrdinalIgnoreCase) >= 0) return "Relations";
            if (elementPath.IndexOf("FieldGroups", StringComparison.OrdinalIgnoreCase) >= 0) return "Field Groups";
            if (elementPath.IndexOf("Controls", StringComparison.OrdinalIgnoreCase) >= 0 ||
                elementPath.IndexOf("Design", StringComparison.OrdinalIgnoreCase) >= 0) return "Design / Controls";
            if (elementPath.IndexOf("DataSources", StringComparison.OrdinalIgnoreCase) >= 0) return "Data Sources";
            if (elementPath.IndexOf("EnumValues", StringComparison.OrdinalIgnoreCase) >= 0) return "Enum Values";
            if (elementPath.IndexOf("EntryPoints", StringComparison.OrdinalIgnoreCase) >= 0 ||
                elementPath.IndexOf("Permissions", StringComparison.OrdinalIgnoreCase) >= 0) return "Security";
            if (elementPath.IndexOf("PropertyModifications", StringComparison.OrdinalIgnoreCase) >= 0) return "Extension Modifications";

            return "Object Properties";
        }

        private static void EnsureRuntimeMetadataIndex()
        {
            if (System.Threading.Interlocked.CompareExchange(ref _runtimeMetadataLoaded, 1, 0) != 0)
            {
                return;
            }

            try
            {
                // Non-binding runtime enrichment: only inspect official Dynamics assemblies ALREADY loaded inside Visual Studio.
                var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a =>
                    {
                        try
                        {
                            string n = a.GetName().Name;
                            return n != null &&
                                   (n.StartsWith("Microsoft.Dynamics.Framework.Tools.AutomationObjects", StringComparison.OrdinalIgnoreCase) ||
                                    n.StartsWith("Microsoft.Dynamics.Framework.Tools.MetaModel", StringComparison.OrdinalIgnoreCase) ||
                                    n.StartsWith("Microsoft.Dynamics.Framework.Tools.Designers", StringComparison.OrdinalIgnoreCase) ||
                                    n.Equals("Microsoft.Dynamics.AX.Metadata", StringComparison.OrdinalIgnoreCase));
                        }
                        catch
                        {
                            return false;
                        }
                    })
                    .ToList();

                foreach (var asm in assemblies)
                {
                    Type[] types;
                    try
                    {
                        types = asm.GetExportedTypes();
                    }
                    catch (ReflectionTypeLoadException ex)
                    {
                        types = ex.Types.Where(t => t != null).ToArray();
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var type in types)
                    {
                        PropertyInfo[] props;
                        try
                        {
                            props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        }
                        catch
                        {
                            continue;
                        }

                        foreach (var prop in props)
                        {
                            if (RuntimeDisplayNameCache.ContainsKey(prop.Name))
                            {
                                continue;
                            }

                            try
                            {
                                var displayAttr = prop.GetCustomAttribute<DisplayNameAttribute>(inherit: true);
                                if (displayAttr != null &&
                                    !string.IsNullOrWhiteSpace(displayAttr.DisplayName) &&
                                    !string.Equals(displayAttr.DisplayName, prop.Name, StringComparison.Ordinal))
                                {
                                    RuntimeDisplayNameCache.TryAdd(prop.Name, displayAttr.DisplayName.Trim());
                                }
                            }
                            catch
                            {
                            }
                        }
                    }
                }
            }
            catch
            {
                // Silently fall back to curated built-in dictionary + PascalCase humanizer.
            }
        }

        internal static string HumanizePascalCase(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
            {
                return string.Empty;
            }

            if (KnownAcronyms.Contains(identifier))
            {
                return identifier;
            }

            var sb = new StringBuilder(identifier.Length + 8);
            for (int i = 0; i < identifier.Length; i++)
            {
                char c = identifier[i];
                if (i > 0)
                {
                    char prev = identifier[i - 1];
                    bool isUpper = char.IsUpper(c);
                    bool isDigit = char.IsDigit(c);
                    bool prevLower = char.IsLower(prev);
                    bool prevUpper = char.IsUpper(prev);
                    bool nextLower = (i + 1 < identifier.Length) && char.IsLower(identifier[i + 1]);

                    if ((isUpper && (prevLower || (prevUpper && nextLower))) ||
                        (isDigit && !char.IsDigit(prev)))
                    {
                        sb.Append(' ');
                    }
                }
                sb.Append(c);
            }

            return sb.ToString().Trim();
        }
    }
}
