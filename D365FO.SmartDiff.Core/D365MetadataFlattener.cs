using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Represents the rendered metadata diff sections for the left and right sides.
    /// </summary>
    public sealed class MetadataDiffRenderResult
    {
        public string LeftText { get; set; }
        public string RightText { get; set; }
        public int AddedCount { get; set; }
        public int RemovedCount { get; set; }
        public int ModifiedCount { get; set; }
        public int TotalChangedCount { get { return AddedCount + RemovedCount + ModifiedCount; } }
    }

    /// <summary>
    /// Represents a single flattened metadata property entry with both its order-independent canonical key
    /// and its real, unambiguous XML XPath (e.g. /AxTable/Fields/AxTableField[Name='CustAccount']/Mandatory).
    /// </summary>
    public sealed class FlattenedMetadataEntry
    {
        public string CanonicalPath { get; set; }
        public string XPath { get; set; }
        public string Value { get; set; }
    }

    /// <summary>
    /// Flattens D365 F&amp;O XML metadata (excluding X++ source code nodes) into canonical, order-independent key/value paths
    /// with full XPath preservation, matching Microsoft.Dynamics.AX.Metadata.dll IKeyedObject / DataContract schemas.
    /// </summary>
    public static class D365MetadataFlattener
    {
        private static readonly XName XsiTypeName = XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance");

        /// <summary>
        /// Candidate child element names used to identify keyed items inside D365 XML collections
        /// (verified against Microsoft.Dynamics.AX.Metadata.dll IKeyedObject / INamedObject classes)
        /// so that XML element reordering does not create false diffs.
        /// </summary>
        private static readonly string[] KeyChildNames =
        {
            "Name",
            "DataField",
            "Property",
            "MapField",
            "Moniker",
            "Field",
            "RelatedField",
            "Table",
            "ObjectName",
            "Reference",
            "Ordinal"
        };

        /// <summary>
        /// Flattens all non-SourceCode metadata properties of a D365 XML document into sorted canonical paths (value-only view).
        /// </summary>
        public static SortedDictionary<string, string> Flatten(XDocument document)
        {
            var withXPath = FlattenWithXPath(document);
            var map = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in withXPath)
            {
                map[kv.Key] = kv.Value.Value;
            }
            return map;
        }

        /// <summary>
        /// Flattens all non-SourceCode metadata properties of a D365 XML document into sorted canonical paths,
        /// preserving the exact XML XPath of every property and attribute.
        /// </summary>
        public static SortedDictionary<string, FlattenedMetadataEntry> FlattenWithXPath(XDocument document)
        {
            var map = new SortedDictionary<string, FlattenedMetadataEntry>(StringComparer.OrdinalIgnoreCase);
            if (document == null || document.Root == null)
            {
                return map;
            }

            string rootName = document.Root.Name.LocalName;
            string rootXPath = "/" + rootName;
            RecordAttributes(document.Root, rootName, rootXPath, map);

            // Process direct children of root except X++ source code nodes
            var children = document.Root.Elements()
                .Where(e => !IsSourceCodeNode(e))
                .ToList();

            FlattenChildElements(children, string.Empty, rootXPath, map);
            return map;
        }

        /// <summary>
        /// Computes aligned left/right metadata text sections for diffing.
        /// </summary>
        public static MetadataDiffRenderResult RenderMetadataComparison(
            SortedDictionary<string, string> leftProps,
            SortedDictionary<string, string> rightProps,
            bool onlyShowChanged)
        {
            leftProps = leftProps ?? new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            rightProps = rightProps ?? new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var allKeys = new SortedSet<string>(leftProps.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var key in rightProps.Keys)
            {
                allKeys.Add(key);
            }

            var leftSb = new StringBuilder();
            var rightSb = new StringBuilder();

            int added = 0;
            int removed = 0;
            int modified = 0;

            foreach (var key in allKeys)
            {
                bool hasLeft = leftProps.TryGetValue(key, out string leftVal);
                bool hasRight = rightProps.TryGetValue(key, out string rightVal);

                bool isSame = hasLeft && hasRight && string.Equals(leftVal, rightVal, StringComparison.Ordinal);

                if (hasLeft && hasRight && !isSame)
                {
                    modified++;
                }
                else if (!hasLeft && hasRight)
                {
                    added++;
                }
                else if (hasLeft && !hasRight)
                {
                    removed++;
                }

                if (onlyShowChanged && isSame)
                {
                    continue;
                }

                if (hasLeft)
                {
                    leftSb.AppendLine(FormatPropertyLine(key, leftVal));
                }

                if (hasRight)
                {
                    rightSb.AppendLine(FormatPropertyLine(key, rightVal));
                }
            }

            string leftText = leftSb.ToString().TrimEnd();
            string rightText = rightSb.ToString().TrimEnd();

            if (onlyShowChanged && added == 0 && removed == 0 && modified == 0)
            {
                const string noChangeNote = "// (No metadata property changes detected)";
                leftText = noChangeNote;
                rightText = noChangeNote;
            }
            else if (!onlyShowChanged && allKeys.Count == 0)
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

        /// <summary>
        /// Determines whether an XML node holds X++ source code (and therefore belongs in Section 3 rather than metadata).
        /// Carefully distinguishes X++ &lt;Methods&gt;/&lt;Method&gt; from security permission metadata such as
        /// AxSecurityDataEntityPermission/&lt;Methods&gt;/&lt;AxSecurityDataEntityMethodPermission&gt;.
        /// </summary>
        private static bool IsSourceCodeNode(XElement element)
        {
            if (element == null)
            {
                return false;
            }

            string localName = element.Name.LocalName;
            if (localName == "SourceCode")
            {
                return true;
            }

            // AxMacroDictionary/<Source> holds X++ macro source code
            if (localName == "Source" &&
                element.Parent != null &&
                element.Parent.Name.LocalName == "AxMacroDictionary")
            {
                return true;
            }

            if (localName == "Methods")
            {
                // Security DataEntity permissions contain metadata child elements named <AxSecurityDataEntityMethodPermission> inside <Methods>
                string parentName = element.Parent != null ? element.Parent.Name.LocalName : string.Empty;
                if (parentName.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    parentName.IndexOf("Permission", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }

                var childElements = element.Elements().ToList();
                if (childElements.Count == 0)
                {
                    // Empty <Methods /> container carries no metadata properties
                    return true;
                }

                // Treat as X++ source code ONLY when children are <Method> or <AxMethod>
                return childElements.All(c => c.Name.LocalName == "Method" || c.Name.LocalName == "AxMethod");
            }

            return false;
        }

        private sealed class ElementIdentity
        {
            public string CanonicalSegment { get; set; }
            public string XPathSegment { get; set; }
        }

        private static void FlattenChildElements(
            List<XElement> elements,
            string parentCanonicalPath,
            string parentXPath,
            SortedDictionary<string, FlattenedMetadataEntry> map)
        {
            // Group siblings by canonical segment to disambiguate anonymous duplicates deterministically.
            var keyGroups = new Dictionary<string, List<Tuple<XElement, ElementIdentity>>>(StringComparer.OrdinalIgnoreCase);

            foreach (var elem in elements)
            {
                if (IsSourceCodeNode(elem))
                {
                    continue;
                }

                ElementIdentity id = ComputeElementIdentity(elem);
                if (!keyGroups.TryGetValue(id.CanonicalSegment, out var list))
                {
                    list = new List<Tuple<XElement, ElementIdentity>>();
                    keyGroups[id.CanonicalSegment] = list;
                }
                list.Add(Tuple.Create(elem, id));
            }

            foreach (var group in keyGroups.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var items = group.Value;
                if (items.Count == 1)
                {
                    string canonicalPath = CombinePath(parentCanonicalPath, items[0].Item2.CanonicalSegment);
                    string xpath = CombineXPath(parentXPath, items[0].Item2.XPathSegment);
                    FlattenElement(items[0].Item1, canonicalPath, xpath, map);
                }
                else
                {
                    // Multiple sibling elements share the same segment (e.g., anonymous items).
                    // Sort deterministically by normalized XML fingerprint so order changes don't flip indices.
                    var ordered = items
                        .Select(item => new { Element = item.Item1, Identity = item.Item2, Fingerprint = ComputeStructuralFingerprint(item.Item1) })
                        .OrderBy(x => x.Fingerprint, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    for (int i = 0; i < ordered.Count; i++)
                    {
                        string indexedCanonical = string.Format("{0}[{1}]", ordered[i].Identity.CanonicalSegment, i);
                        string indexedXPath = string.Format("{0}[{1}]", ordered[i].Identity.XPathSegment, i + 1);
                        string canonicalPath = CombinePath(parentCanonicalPath, indexedCanonical);
                        string xpath = CombineXPath(parentXPath, indexedXPath);
                        FlattenElement(ordered[i].Element, canonicalPath, xpath, map);
                    }
                }
            }
        }

        private static void FlattenElement(
            XElement element,
            string currentCanonicalPath,
            string currentXPath,
            SortedDictionary<string, FlattenedMetadataEntry> map)
        {
            RecordAttributes(element, currentCanonicalPath, currentXPath, map);

            var childElements = element.Elements()
                .Where(e => !IsSourceCodeNode(e))
                .ToList();

            if (childElements.Count == 0)
            {
                string val = NormalizePropertyValue(element.Value);
                bool isExplicitEmptyExtensionValue =
                    val.Length == 0 &&
                    element.Name.LocalName == "Value" &&
                    element.Parent != null &&
                    element.Parent.Name.LocalName == "AxPropertyModification";

                if (val.Length > 0 || isExplicitEmptyExtensionValue)
                {
                    map[currentCanonicalPath] = new FlattenedMetadataEntry
                    {
                        CanonicalPath = currentCanonicalPath,
                        XPath = currentXPath,
                        Value = val
                    };
                }
                return;
            }

            FlattenChildElements(childElements, currentCanonicalPath, currentXPath, map);
        }

        private static void RecordAttributes(
            XElement element,
            string currentCanonicalPath,
            string currentXPath,
            SortedDictionary<string, FlattenedMetadataEntry> map)
        {
            foreach (var attr in element.Attributes().OrderBy(a => a.Name.LocalName, StringComparer.OrdinalIgnoreCase))
            {
                if (attr.IsNamespaceDeclaration)
                {
                    continue;
                }

                bool isXsiType = attr.Name == XsiTypeName;
                string canonicalAttrName = isXsiType ? "@type" : "@" + attr.Name.LocalName;
                string xpathAttrName = isXsiType ? "@i:type" : "@" + attr.Name.LocalName;

                string canonicalPath = CombinePath(currentCanonicalPath, canonicalAttrName);
                string xpath = CombineXPath(currentXPath, xpathAttrName);
                map[canonicalPath] = new FlattenedMetadataEntry
                {
                    CanonicalPath = canonicalPath,
                    XPath = xpath,
                    Value = NormalizePropertyValue(attr.Value)
                };
            }
        }

        private static ElementIdentity ComputeElementIdentity(XElement element)
        {
            string tag = element.Name.LocalName;

            if (!element.HasElements)
            {
                return new ElementIdentity { CanonicalSegment = tag, XPathSegment = tag };
            }

            // Check for semantic identifying child (e.g. <Name>AccountNum</Name> inside <AxTableField>)
            foreach (string keyName in KeyChildNames)
            {
                var keyElem = element.Elements().FirstOrDefault(e => e.Name.LocalName == keyName && !e.HasElements);
                if (keyElem != null && !string.IsNullOrWhiteSpace(keyElem.Value))
                {
                    string keyVal = keyElem.Value.Trim();

                    // Compound key: AxTableRelationConstraintField / AxTableRelationConstraintFixed / Table (Field + RelatedField or Value/ValueStr)
                    if (keyName == "Field")
                    {
                        string relatedVal = GetSimpleChildValue(element, "RelatedField");
                        if (!string.IsNullOrEmpty(relatedVal))
                        {
                            return new ElementIdentity
                            {
                                CanonicalSegment = string.Format("{0}[{1}->{2}]", tag, keyVal, relatedVal),
                                XPathSegment = string.Format("{0}[Field={1} and RelatedField={2}]", tag, FormatXPathLiteral(keyVal), FormatXPathLiteral(relatedVal))
                            };
                        }

                        string fixedVal = GetSimpleChildValue(element, "ValueStr");
                        string fixedTag = "ValueStr";
                        if (string.IsNullOrEmpty(fixedVal))
                        {
                            fixedVal = GetSimpleChildValue(element, "Value");
                            fixedTag = "Value";
                        }
                        if (!string.IsNullOrEmpty(fixedVal))
                        {
                            return new ElementIdentity
                            {
                                CanonicalSegment = string.Format("{0}[{1}={2}]", tag, keyVal, fixedVal),
                                XPathSegment = string.Format("{0}[Field={1} and {2}={3}]", tag, FormatXPathLiteral(keyVal), fixedTag, FormatXPathLiteral(fixedVal))
                            };
                        }
                    }

                    // Compound key: AxTableRelationConstraintRelatedFixed / RelatedTable (RelatedField + Value/ValueStr)
                    if (keyName == "RelatedField")
                    {
                        string fixedVal = GetSimpleChildValue(element, "ValueStr");
                        string fixedTag = "ValueStr";
                        if (string.IsNullOrEmpty(fixedVal))
                        {
                            fixedVal = GetSimpleChildValue(element, "Value");
                            fixedTag = "Value";
                        }
                        if (!string.IsNullOrEmpty(fixedVal))
                        {
                            return new ElementIdentity
                            {
                                CanonicalSegment = string.Format("{0}[{1}={2}]", tag, keyVal, fixedVal),
                                XPathSegment = string.Format("{0}[RelatedField={1} and {2}={3}]", tag, FormatXPathLiteral(keyVal), fixedTag, FormatXPathLiteral(fixedVal))
                            };
                        }
                    }

                    // Compound key: AxEdtRelation / AxEdtTableReference (Table + RelatedField + optional Value)
                    if (keyName == "Table")
                    {
                        string relatedVal = GetSimpleChildValue(element, "RelatedField");
                        if (!string.IsNullOrEmpty(relatedVal))
                        {
                            string filterVal = GetSimpleChildValue(element, "Value");
                            if (!string.IsNullOrEmpty(filterVal))
                            {
                                return new ElementIdentity
                                {
                                    CanonicalSegment = string.Format("{0}[{1}.{2}={3}]", tag, keyVal, relatedVal, filterVal),
                                    XPathSegment = string.Format("{0}[Table={1} and RelatedField={2} and Value={3}]",
                                        tag, FormatXPathLiteral(keyVal), FormatXPathLiteral(relatedVal), FormatXPathLiteral(filterVal))
                                };
                            }
                            return new ElementIdentity
                            {
                                CanonicalSegment = string.Format("{0}[{1}.{2}]", tag, keyVal, relatedVal),
                                XPathSegment = string.Format("{0}[Table={1} and RelatedField={2}]",
                                    tag, FormatXPathLiteral(keyVal), FormatXPathLiteral(relatedVal))
                            };
                        }
                    }

                    // Compound key: AxTableMappingConnection (MapField -> MapFieldTo)
                    if (keyName == "MapField")
                    {
                        string toVal = GetSimpleChildValue(element, "MapFieldTo");
                        if (!string.IsNullOrEmpty(toVal))
                        {
                            return new ElementIdentity
                            {
                                CanonicalSegment = string.Format("{0}[{1}->{2}]", tag, keyVal, toVal),
                                XPathSegment = string.Format("{0}[MapField={1} and MapFieldTo={2}]",
                                    tag, FormatXPathLiteral(keyVal), FormatXPathLiteral(toVal))
                            };
                        }
                    }

                    string xpathStep = string.Format("{0}[{1}={2}]", tag, keyName, FormatXPathLiteral(keyVal));

                    // Clean readable canonical path: use Name directly for standard Ax* item tags inside plural containers
                    // e.g., Fields/AccountNum while XPath preserves /AxTable/Fields/AxTableField[Name='AccountNum']
                    if (tag.StartsWith("Ax", StringComparison.Ordinal) || tag == "Field" || tag == "Control" || tag == "DataSource")
                    {
                        return new ElementIdentity { CanonicalSegment = keyVal, XPathSegment = xpathStep };
                    }

                    return new ElementIdentity
                    {
                        CanonicalSegment = string.Format("{0}[{1}]", tag, keyVal),
                        XPathSegment = xpathStep
                    };
                }
            }

            return new ElementIdentity { CanonicalSegment = tag, XPathSegment = tag };
        }

        private static string GetSimpleChildValue(XElement element, string localName)
        {
            var child = element.Elements().FirstOrDefault(e => e.Name.LocalName == localName && !e.HasElements);
            return child != null ? (child.Value ?? string.Empty).Trim() : string.Empty;
        }

        private static string FormatXPathLiteral(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "''";
            }

            if (value.IndexOf('\'') < 0)
            {
                return "'" + value + "'";
            }

            if (value.IndexOf('"') < 0)
            {
                return "\"" + value + "\"";
            }

            // Standard XPath 1.0 concat() escaping for strings containing both single and double quotes
            var parts = value.Split('\'');
            return "concat('" + string.Join("',\"'\",'", parts) + "')";
        }

        private static string ComputeStructuralFingerprint(XElement element)
        {
            var sb = new StringBuilder();
            sb.Append(element.Name.LocalName);
            foreach (var attr in element.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.LocalName))
            {
                sb.Append('|').Append(attr.Name.LocalName).Append('=').Append(attr.Value.Trim());
            }

            foreach (var child in element.Elements().Where(e => !IsSourceCodeNode(e)).OrderBy(e => e.Name.LocalName))
            {
                sb.Append(';').Append(child.Name.LocalName).Append('=');
                if (!child.HasElements)
                {
                    sb.Append(child.Value.Trim());
                }
                else
                {
                    sb.Append(ComputeStructuralFingerprint(child));
                }
            }
            return sb.ToString();
        }

        private static string CombinePath(string parent, string child)
        {
            if (string.IsNullOrEmpty(parent))
            {
                return child;
            }
            return parent + "/" + child;
        }

        private static string CombineXPath(string parentXPath, string childStep)
        {
            if (string.IsNullOrEmpty(parentXPath))
            {
                return "/" + childStep;
            }
            return parentXPath + "/" + childStep;
        }

        private static string NormalizePropertyValue(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.Replace("\r\n", "\n").Replace("\r", "\n").Trim();
        }

        private static string FormatPropertyLine(string path, string value)
        {
            string safeValue = value.Replace("\n", "\\n");
            return string.Format("// {0} = {1}", path, safeValue);
        }
    }
}
