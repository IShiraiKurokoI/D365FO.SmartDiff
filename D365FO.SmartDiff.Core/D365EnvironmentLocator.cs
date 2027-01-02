using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace D365FO.SmartDiff.Core
{
    /// <summary>
    /// Metadata location inferred from a local D365 F&amp;O XML file path.
    /// </summary>
    public sealed class D365LocalElementLocation
    {
        public string PackagesLocalDirectory { get; set; }
        public string PackageName { get; set; }
        public string ModelName { get; set; }
        public string ElementTypeFolder { get; set; }
        public string ElementName { get; set; }
        public string BpCheckXmlPath { get; set; }
    }

    /// <summary>
    /// Dynamically resolves D365 F&amp;O tools, PackagesLocalDirectory, and loaded assemblies
    /// exclusively through environment variables (SERVICEDRIVE, DynamicsVSTools) and active AppDomain assemblies.
    /// Never hardcodes drive letters or absolute installation paths.
    /// </summary>
    public static class D365EnvironmentLocator
    {
        public const string EnvDynamicsVsTools = "DynamicsVSTools";
        public const string EnvServiceDrive = "SERVICEDRIVE";

        private static volatile string _customPackagesLocalDirectory = string.Empty;

        /// <summary>
        /// Optional user-configured override for PackagesLocalDirectory (when set and existing on disk,
        /// takes precedence over %SERVICEDRIVE%\AosService\PackagesLocalDirectory).
        /// </summary>
        public static string CustomPackagesLocalDirectory
        {
            get { return _customPackagesLocalDirectory; }
            set { _customPackagesLocalDirectory = (value ?? string.Empty).Trim().Trim('"'); }
        }

        /// <summary>
        /// Gets the DynamicsVSTools directory from environment variables, if configured and present.
        /// </summary>
        public static string GetDynamicsVsToolsDirectory()
        {
            return GetEnvironmentDirectory(EnvDynamicsVsTools);
        }

        /// <summary>
        /// Gets the PackagesLocalDirectory path from user override (if configured and existing)
        /// or SERVICEDRIVE (e.g., %SERVICEDRIVE%\AosService\PackagesLocalDirectory).
        /// </summary>
        public static string GetPackagesLocalDirectory()
        {
            string customDir = _customPackagesLocalDirectory;
            if (!string.IsNullOrWhiteSpace(customDir) && Directory.Exists(customDir))
            {
                return customDir;
            }

            string serviceDrive = Environment.GetEnvironmentVariable(EnvServiceDrive);
            if (!string.IsNullOrWhiteSpace(serviceDrive))
            {
                string trimmed = serviceDrive.Trim().TrimEnd('\\', '/');
                if (trimmed.Length == 1)
                {
                    trimmed += ":";
                }

                string candidate = Path.Combine(trimmed + Path.DirectorySeparatorChar, "AosService", "PackagesLocalDirectory");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Locates xppbp.exe dynamically using SERVICEDRIVE and DynamicsVSTools environment variables.
        /// </summary>
        public static string LocateXppBpExecutable()
        {
            string packagesRoot = GetPackagesLocalDirectory();
            if (!string.IsNullOrEmpty(packagesRoot))
            {
                string fromServiceDrive = Path.Combine(packagesRoot, "bin", "xppbp.exe");
                if (File.Exists(fromServiceDrive))
                {
                    return fromServiceDrive;
                }
            }

            string vsToolsDir = GetDynamicsVsToolsDirectory();
            if (!string.IsNullOrEmpty(vsToolsDir))
            {
                string fromVsTools = Path.Combine(vsToolsDir, "xppbp.exe");
                if (File.Exists(fromVsTools))
                {
                    return fromVsTools;
                }
            }

            return null;
        }

        /// <summary>
        /// Attempts to find an already-loaded official Dynamics assembly in the current Visual Studio AppDomain
        /// by simple name (version-agnostic, ignoring AssemblyVersion/PublicKeyToken, and also matching
        /// version-suffixed names such as <c>Name.17.0</c> or <c>Name.18.0</c> when an exact match is absent).
        /// </summary>
        public static Assembly TryFindLoadedDynamicsAssembly(string assemblySimpleName)
        {
            if (string.IsNullOrWhiteSpace(assemblySimpleName))
            {
                return null;
            }

            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                Assembly versionedFallback = null;

                foreach (var asm in assemblies)
                {
                    try
                    {
                        string name = asm.GetName().Name;
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        if (string.Equals(name, assemblySimpleName, StringComparison.OrdinalIgnoreCase))
                        {
                            return asm;
                        }

                        if (versionedFallback == null && IsVersionSuffixedMatch(name, assemblySimpleName))
                        {
                            versionedFallback = asm;
                        }
                    }
                    catch
                    {
                    }
                }

                return versionedFallback;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Finds an already-loaded official Dynamics assembly in the current Visual Studio AppDomain,
        /// or lazily loads it from %DynamicsVSTools% or %SERVICEDRIVE%\AosService\PackagesLocalDirectory\bin
        /// without hardcoding any absolute path or assembly version.
        /// </summary>
        public static Assembly TryFindOrLoadDynamicsAssembly(string assemblySimpleName)
        {
            var loaded = TryFindLoadedDynamicsAssembly(assemblySimpleName);
            if (loaded != null)
            {
                return loaded;
            }

            if (string.IsNullOrWhiteSpace(assemblySimpleName))
            {
                return null;
            }

            string baseName = assemblySimpleName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? assemblySimpleName.Substring(0, assemblySimpleName.Length - 4)
                : assemblySimpleName;

            string vsToolsDir = GetDynamicsVsToolsDirectory();
            var fromVsTools = TryLoadAssemblyFromDirectory(vsToolsDir, baseName);
            if (fromVsTools != null)
            {
                return fromVsTools;
            }

            string packagesRoot = GetPackagesLocalDirectory();
            if (!string.IsNullOrEmpty(packagesRoot))
            {
                var fromServiceDrive = TryLoadAssemblyFromDirectory(Path.Combine(packagesRoot, "bin"), baseName);
                if (fromServiceDrive != null)
                {
                    return fromServiceDrive;
                }
            }

            return null;
        }

        private static Assembly TryLoadAssemblyFromDirectory(string directory, string assemblyBaseName)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return null;
            }

            // 1. Exact file name (e.g. Microsoft.Dynamics.AX.Metadata.Extensions.dll)
            string exactPath = Path.Combine(directory, assemblyBaseName + ".dll");
            if (File.Exists(exactPath))
            {
                try
                {
                    return Assembly.LoadFrom(exactPath);
                }
                catch
                {
                }
            }

            // 2. Version-suffixed file name (e.g. *.17.0.dll, *.18.0.dll), preferring highest version
            try
            {
                var versionedCandidates = Directory.GetFiles(directory, assemblyBaseName + ".*.dll")
                    .Where(p =>
                    {
                        string fileNoExt = Path.GetFileNameWithoutExtension(p);
                        return IsVersionSuffixedMatch(fileNoExt, assemblyBaseName);
                    })
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (string candidate in versionedCandidates)
                {
                    try
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static bool IsVersionSuffixedMatch(string candidateName, string baseName)
        {
            if (string.IsNullOrEmpty(candidateName) || string.IsNullOrEmpty(baseName))
            {
                return false;
            }

            if (candidateName.Length <= baseName.Length + 1 ||
                !candidateName.StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Only accept numeric version suffixes like ".17.0", ".18.0" (never ".Extensions" or ".resources")
            string suffix = candidateName.Substring(baseName.Length + 1);
            if (suffix.Length == 0 || !char.IsDigit(suffix[0]))
            {
                return false;
            }

            for (int i = 0; i < suffix.Length; i++)
            {
                if (!char.IsDigit(suffix[i]) && suffix[i] != '.')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Infers D365 Package/Model/Element info from a local file path such as:
        ///   ...\PackagesLocalDirectory\&lt;Package&gt;\&lt;Model&gt;\&lt;AxClass&gt;\MyClass.xml
        /// or a mapped TFVC metadata path:
        ///   ...\Metadata\&lt;Package&gt;\&lt;Model&gt;\&lt;AxClass&gt;\MyClass.xml
        /// </summary>
        public static D365LocalElementLocation TryInferElementLocation(string localXmlFilePath, string overridePackagesRoot = null)
        {
            if (string.IsNullOrWhiteSpace(localXmlFilePath))
            {
                return null;
            }

            string normalizedPath = localXmlFilePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            string[] segments = normalizedPath.Split(new[] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 4)
            {
                return null;
            }

            string fileName = segments[segments.Length - 1];
            string elementTypeFolder = segments[segments.Length - 2];
            string modelName = segments[segments.Length - 3];
            string packageName = segments[segments.Length - 4];

            if (!elementTypeFolder.StartsWith("Ax", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string elementName = Path.GetFileNameWithoutExtension(fileName);

            // Determine packagesRoot: prefer explicit override, else directory above <Package> if it's PackagesLocalDirectory, else SERVICEDRIVE.
            string packagesRoot = overridePackagesRoot;
            if (string.IsNullOrWhiteSpace(packagesRoot))
            {
                string dirOfFile = Path.GetDirectoryName(normalizedPath);
                string modelDir = dirOfFile != null ? Path.GetDirectoryName(dirOfFile) : null;
                string packageDir = modelDir != null ? Path.GetDirectoryName(modelDir) : null;
                string rootCandidate = packageDir != null ? Path.GetDirectoryName(packageDir) : null;

                if (!string.IsNullOrEmpty(rootCandidate) &&
                    Path.GetFileName(rootCandidate).Equals("PackagesLocalDirectory", StringComparison.OrdinalIgnoreCase))
                {
                    packagesRoot = rootCandidate;
                }
                else
                {
                    packagesRoot = GetPackagesLocalDirectory();
                }
            }

            string bpLogPath = null;
            if (!string.IsNullOrEmpty(packagesRoot))
            {
                string pkgBp = Path.Combine(packagesRoot, packageName, "BPCheck.xml");
                string modelBp = Path.Combine(packagesRoot, packageName, modelName, "BPCheck.xml");
                if (File.Exists(modelBp))
                {
                    bpLogPath = modelBp;
                }
                else if (File.Exists(pkgBp))
                {
                    bpLogPath = pkgBp;
                }
                else
                {
                    bpLogPath = pkgBp;
                }
            }

            return new D365LocalElementLocation
            {
                PackagesLocalDirectory = packagesRoot,
                PackageName = packageName,
                ModelName = modelName,
                ElementTypeFolder = elementTypeFolder,
                ElementName = elementName,
                BpCheckXmlPath = bpLogPath
            };
        }

        private static string GetEnvironmentDirectory(string variableName)
        {
            string val = Environment.GetEnvironmentVariable(variableName);
            if (string.IsNullOrWhiteSpace(val))
            {
                return null;
            }

            string trimmed = val.Trim().Trim('"');
            return Directory.Exists(trimmed) ? trimmed : null;
        }
    }
}
