using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Runtime bridge that invokes Microsoft's official D365 F&amp;O metadata deserializer and
    /// <c>Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.GetCompleteSource</c> directly
    /// from Visual Studio's already-loaded official Dynamics assemblies (or via %DynamicsVSTools% / %SERVICEDRIVE%),
    /// with zero compile-time version binding, zero CopyLocal DLLs, and zero hardcoded paths.
    /// </summary>
    public static class D365OfficialSourceBridge
    {
        private const string MetadataAssemblyName = "Microsoft.Dynamics.AX.Metadata";
        private const string ExtensionsAssemblyName = "Microsoft.Dynamics.AX.Metadata.Extensions";
        private const string StorageAssemblyName = "Microsoft.Dynamics.AX.Metadata.Storage";
        private const string MetaModelNamespacePrefix = "Microsoft.Dynamics.AX.Metadata.MetaModel.";
        private const string SourceBuilderTypeName = "Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder";
        private const string SerializersTypeName = "Microsoft.Dynamics.AX.Metadata.Storage.DiskProviders.Serializers";

        private static readonly HashSet<string> SupportedSourceObjectTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "AxClass",
            "AxTable",
            "AxView",
            "AxDataEntityView",
            "AxAggregateDataEntity",
            "AxCompositeDataEntityView",
            "AxMap",
            "AxForm",
            "AxQuery",
            "AxMacroDictionary"
        };

        private static readonly object InitLock = new object();
        private static int _lastProbedAssemblyCount = -1;
        private static bool _diskProbeAttempted;
        private static Assembly _metadataAssembly;
        private static Assembly _extensionsAssembly;
        private static Type _sourceBuilderType;
        private static MethodInfo[] _getCompleteSourceMethods;

        private sealed class OfficialTypeBinding
        {
            public Type MetaType;
            public DataContractSerializer Serializer;
            public MethodInfo GetCompleteSourceMethod;
        }

        private static readonly ConcurrentDictionary<string, OfficialTypeBinding> BindingCache =
            new ConcurrentDictionary<string, OfficialTypeBinding>(StringComparer.Ordinal);

        /// <summary>
        /// Indicates whether Microsoft's official D365 metadata and SourceBuilder assemblies are currently available.
        /// </summary>
        public static bool IsOfficialSourceBuilderAvailable
        {
            get
            {
                EnsureInitialized();
                return _metadataAssembly != null && _sourceBuilderType != null && _getCompleteSourceMethods != null && _getCompleteSourceMethods.Length > 0;
            }
        }

        /// <summary>
        /// Attempts to reconstruct the complete X++ source code directly through Microsoft's official
        /// <c>DataContractSerializer</c> + <c>Microsoft.Dynamics.AX.Metadata.Extensions.SourceBuilder.GetCompleteSource</c>.
        /// Returns false (never throws) when official D365 DLLs are not loaded/installed, when a future D365
        /// version changes method signatures incompatibly, or when XML deserialization fails — allowing callers
        /// to fall back seamlessly to <see cref="D365XppExtractor"/>.
        /// </summary>
        public static bool TryGetCompleteSource(string rawXml, string rootObjectType, out string completeSource)
        {
            completeSource = null;

            if (string.IsNullOrWhiteSpace(rawXml) ||
                string.IsNullOrWhiteSpace(rootObjectType) ||
                !SupportedSourceObjectTypes.Contains(rootObjectType))
            {
                return false;
            }

            EnsureInitialized();
            if (_metadataAssembly == null || _sourceBuilderType == null || _getCompleteSourceMethods == null || _getCompleteSourceMethods.Length == 0)
            {
                return false;
            }

            try
            {
                var binding = BindingCache.GetOrAdd(rootObjectType, ResolveTypeBinding);
                if (binding == null)
                {
                    return false;
                }

                object deserialized = DeserializeOfficialMetadata(rawXml, binding);
                if (deserialized == null)
                {
                    return false;
                }

                if (!TryBuildInvocationArgs(binding.GetCompleteSourceMethod, deserialized, out object[] invokeArgs))
                {
                    return false;
                }

                string officialText = binding.GetCompleteSourceMethod.Invoke(null, invokeArgs) as string;
                if (string.IsNullOrWhiteSpace(officialText))
                {
                    return false;
                }

                completeSource = NormalizeLineEndingsOnly(officialText);
                return !string.IsNullOrWhiteSpace(completeSource);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Selects the best version-compatible <c>GetCompleteSource</c> overload for <paramref name="metaType"/>
        /// (preferring exact parameter type match and fewest parameters, and rejecting any overload that requires
        /// non-optional value-type or by-ref/out parameters so future signature breaks fall back cleanly).
        /// </summary>
        public static MethodInfo SelectCompatibleGetCompleteSourceMethod(IEnumerable<MethodInfo> candidates, Type metaType)
        {
            if (candidates == null || metaType == null)
            {
                return null;
            }

            var compatible = new List<MethodInfo>();
            foreach (var m in candidates)
            {
                if (m == null || !m.IsStatic || m.ReturnType != typeof(string))
                {
                    continue;
                }

                var parameters = m.GetParameters();
                if (parameters.Length == 0 || parameters[0].IsOut || parameters[0].ParameterType.IsByRef)
                {
                    continue;
                }

                if (!parameters[0].ParameterType.IsAssignableFrom(metaType))
                {
                    continue;
                }

                if (CanSupplyTrailingParameters(parameters))
                {
                    compatible.Add(m);
                }
            }

            if (compatible.Count == 0)
            {
                return null;
            }

            return compatible
                .OrderBy(m => m.GetParameters()[0].ParameterType == metaType ? 0 : 1)
                .ThenBy(m => m.GetParameters().Length)
                .First();
        }

        /// <summary>
        /// Builds the argument array for invoking a matched <c>GetCompleteSource</c> overload,
        /// filling any trailing optional/nullable/reference parameters safely. Returns false if the
        /// signature is incompatible.
        /// </summary>
        public static bool TryBuildInvocationArgs(MethodInfo method, object firstArg, out object[] invokeArgs)
        {
            invokeArgs = null;
            if (method == null || firstArg == null)
            {
                return false;
            }

            var parameters = method.GetParameters();
            if (parameters.Length == 0 || parameters[0].IsOut || parameters[0].ParameterType.IsByRef)
            {
                return false;
            }

            if (!parameters[0].ParameterType.IsInstanceOfType(firstArg))
            {
                return false;
            }

            if (!CanSupplyTrailingParameters(parameters))
            {
                return false;
            }

            var args = new object[parameters.Length];
            args[0] = firstArg;
            for (int i = 1; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.HasDefaultValue)
                {
                    args[i] = p.DefaultValue;
                }
                else
                {
                    // Safe for reference types and Nullable<T>
                    args[i] = null;
                }
            }

            invokeArgs = args;
            return true;
        }

        private static bool CanSupplyTrailingParameters(ParameterInfo[] parameters)
        {
            for (int i = 1; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.IsOut || p.ParameterType.IsByRef)
                {
                    return false;
                }

                if (p.IsOptional && p.HasDefaultValue)
                {
                    continue;
                }

                bool isReferenceOrNullable = !p.ParameterType.IsValueType ||
                                             Nullable.GetUnderlyingType(p.ParameterType) != null;
                if (!isReferenceOrNullable)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Resets cached assembly and serializer bindings (primarily for unit tests or after environment changes).
        /// </summary>
        public static void ResetCache()
        {
            lock (InitLock)
            {
                _lastProbedAssemblyCount = -1;
                _diskProbeAttempted = false;
                _metadataAssembly = null;
                _extensionsAssembly = null;
                _sourceBuilderType = null;
                _getCompleteSourceMethods = null;
                BindingCache.Clear();
            }
        }

        private static void EnsureInitialized()
        {
            // Fast path when already resolved
            if (_metadataAssembly != null && _sourceBuilderType != null && _getCompleteSourceMethods != null)
            {
                return;
            }

            // O(1) check: if disk probe already failed and AppDomain has not loaded any new assemblies, skip re-probing.
            int currentAsmCount = GetCurrentAppDomainAssemblyCount();
            if (_diskProbeAttempted && currentAsmCount == _lastProbedAssemblyCount)
            {
                return;
            }

            lock (InitLock)
            {
                if (_metadataAssembly != null && _sourceBuilderType != null && _getCompleteSourceMethods != null)
                {
                    return;
                }

                currentAsmCount = GetCurrentAppDomainAssemblyCount();
                if (_diskProbeAttempted && currentAsmCount == _lastProbedAssemblyCount)
                {
                    return;
                }

                try
                {
                    // Prefer already-loaded AppDomain assemblies first; only hit disk once per session.
                    _metadataAssembly = _diskProbeAttempted
                        ? D365EnvironmentLocator.TryFindLoadedDynamicsAssembly(MetadataAssemblyName)
                        : D365EnvironmentLocator.TryFindOrLoadDynamicsAssembly(MetadataAssemblyName);
                    _extensionsAssembly = _diskProbeAttempted
                        ? D365EnvironmentLocator.TryFindLoadedDynamicsAssembly(ExtensionsAssemblyName)
                        : D365EnvironmentLocator.TryFindOrLoadDynamicsAssembly(ExtensionsAssemblyName);

                    if (_metadataAssembly != null && _extensionsAssembly != null)
                    {
                        _sourceBuilderType = _extensionsAssembly.GetType(SourceBuilderTypeName, throwOnError: false);
                        if (_sourceBuilderType != null)
                        {
                            _getCompleteSourceMethods = _sourceBuilderType
                                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                                .Where(m => string.Equals(m.Name, "GetCompleteSource", StringComparison.Ordinal) &&
                                            m.ReturnType == typeof(string) &&
                                            m.GetParameters().Length >= 1)
                                .ToArray();
                        }
                    }
                }
                catch
                {
                    _metadataAssembly = null;
                    _extensionsAssembly = null;
                    _sourceBuilderType = null;
                    _getCompleteSourceMethods = null;
                }

                _diskProbeAttempted = true;
                _lastProbedAssemblyCount = GetCurrentAppDomainAssemblyCount();
            }
        }

        private static int GetCurrentAppDomainAssemblyCount()
        {
            try
            {
                return AppDomain.CurrentDomain.GetAssemblies().Length;
            }
            catch
            {
                return 0;
            }
        }

        private static OfficialTypeBinding ResolveTypeBinding(string rootObjectType)
        {
            if (_metadataAssembly == null || _getCompleteSourceMethods == null)
            {
                return null;
            }

            try
            {
                Type metaType = _metadataAssembly.GetType(MetaModelNamespacePrefix + rootObjectType, throwOnError: false);
                if (metaType == null)
                {
                    return null;
                }

                MethodInfo method = SelectCompatibleGetCompleteSourceMethod(_getCompleteSourceMethods, metaType);
                if (method == null)
                {
                    return null;
                }

                var serializer = new DataContractSerializer(metaType);
                return new OfficialTypeBinding
                {
                    MetaType = metaType,
                    Serializer = serializer,
                    GetCompleteSourceMethod = method
                };
            }
            catch
            {
                return null;
            }
        }

        private static object DeserializeOfficialMetadata(string rawXml, OfficialTypeBinding binding)
        {
            var readerSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = false,
                IgnoreWhitespace = false
            };

            try
            {
                using (var sr = new StringReader(rawXml))
                using (var xr = XmlReader.Create(sr, readerSettings))
                {
                    return binding.Serializer.ReadObject(xr);
                }
            }
            catch (SerializationException)
            {
                // Older versioned schemas (e.g. AxForm V1-V5): try official Storage.DiskProviders.Serializers schema upgrader if present
                return TryDeserializeViaOfficialVersionedSerializers(rawXml, binding.MetaType, readerSettings);
            }
        }

        private static object TryDeserializeViaOfficialVersionedSerializers(string rawXml, Type metaType, XmlReaderSettings readerSettings)
        {
            try
            {
                var storageAsm = D365EnvironmentLocator.TryFindOrLoadDynamicsAssembly(StorageAssemblyName);
                if (storageAsm == null)
                {
                    return null;
                }

                var serializersType = storageAsm.GetType(SerializersTypeName, throwOnError: false);
                if (serializersType == null)
                {
                    return null;
                }

                var getInstanceMethod = serializersType.GetMethod(
                    "GetInstanceForType",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(Type) },
                    null);
                if (getInstanceMethod == null)
                {
                    return null;
                }

                object instance = getInstanceMethod.Invoke(null, new object[] { metaType });
                if (instance == null)
                {
                    return null;
                }

                // Invoke instance.MetadataSerializer(Stream, string, out PostDeserializeDelegate) to match exact schema namespace
                var metaSerializerMethod = instance.GetType()
                    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(m => string.Equals(m.Name, "MetadataSerializer", StringComparison.Ordinal) &&
                                         m.GetParameters().Length == 3);
                if (metaSerializerMethod == null)
                {
                    return null;
                }

                byte[] utf8Bytes = System.Text.Encoding.UTF8.GetBytes(rawXml);
                using (var ms = new MemoryStream(utf8Bytes))
                {
                    object[] serArgs = new object[] { ms, metaType.Name, null };
                    var dcs = metaSerializerMethod.Invoke(instance, serArgs) as DataContractSerializer;
                    if (dcs == null)
                    {
                        return null;
                    }

                    ms.Position = 0;
                    object result;
                    using (var xr = XmlReader.Create(ms, readerSettings))
                    {
                        result = dcs.ReadObject(xr);
                    }

                    var postDelegate = serArgs[2] as Delegate;
                    if (postDelegate != null && result != null)
                    {
                        result = postDelegate.DynamicInvoke(result);
                    }

                    return result;
                }
            }
            catch
            {
                return null;
            }
        }

        private static string NormalizeLineEndingsOnly(string officialSource)
        {
            if (string.IsNullOrEmpty(officialSource))
            {
                return string.Empty;
            }

            // Preserve Microsoft SourceBuilder's exact indentation, braces, and method order;
            // normalize line endings to CRLF and trim outer blank framing lines only.
            string unified = officialSource.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] lines = unified.Split('\n');

            int start = 0;
            while (start < lines.Length && string.IsNullOrWhiteSpace(lines[start]))
            {
                start++;
            }

            int end = lines.Length - 1;
            while (end >= start && string.IsNullOrWhiteSpace(lines[end]))
            {
                end--;
            }

            if (start > end)
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder(officialSource.Length);
            for (int i = start; i <= end; i++)
            {
                if (i > start)
                {
                    sb.Append("\r\n");
                }
                sb.Append(lines[i].TrimEnd(' ', '\t'));
            }
            return sb.ToString();
        }
    }
}
