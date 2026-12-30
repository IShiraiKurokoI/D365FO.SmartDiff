using System.Runtime.InteropServices;
using D365FO.SmartDiff;
using D365FO.SmartDiff.Settings;
using Microsoft.VisualStudio.Shell;

namespace D365FO.SmartDiff.VS2022
{
	// Assign the VS 2022 Guid that matches the VSIX manifest to this package.
	[Guid(Guids.VS2022PackageGuidString)]
	// Register classic Tools -> Options pages for Visual Studio 2022.
	[ProvideOptionPage(typeof(DiffAllFilesSettings), "D365FO SmartDiff", "General", 0, 0, true)]
	[ProvideOptionPage(typeof(ConfigureDiffToolSettingsPage), "D365FO SmartDiff", "Diff Tool", 0, 0, true)]
	public sealed class D365SmartDiffVS2022Package : D365SmartDiffPackage
	{ }
}
