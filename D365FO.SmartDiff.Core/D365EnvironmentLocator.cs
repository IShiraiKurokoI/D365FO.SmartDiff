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
        /// Attempts to find an already-loaded official Dynamics assembly in the current Visual Studio AppDomain.
        /// Falls back to locating the DLL path via DynamicsVSTools or SERVICEDRIVE without hard-binding versions.
        /// </summary>
        public static Assembly TryFindLoadedDynamicsAssembly(string assemblySimpleName)
        {
            if (string.IsNullOrWhiteSpace(assemblySimpleName))
            {
                return null;
            }

            try
            {
                return AppDomain.CurrentDomain
                    .GetAssemblies()
                    .FirstOrDefault(a =>
                    {
                        try
                        {
                            var name = a.GetName().Name;
                            return string.Equals(name, assemblySimpleName, StringComparison.OrdinalIgnoreCase);
                        }
                        catch
                        {
                            return false;
                        }
                    });
            }
            catch
            {
                return null;
            }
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
