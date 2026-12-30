using System.Runtime.InteropServices;
using D365FO.SmartDiff;
using D365FO.SmartDiff.Settings;
using Microsoft.VisualStudio.Shell;

namespace D365FO.SmartDiff.VS2026
{
	// Assign the VS 2026 Guid that matches the VSIX manifest to this package.
	[Guid(Guids.VS2026PackageGuidString)]
	// Register native VS 2026 Unified Settings manifest so General settings render in the new Settings UI.
	[ProvideSettingsManifest(PackageRelativeManifestFile = @"UnifiedSettings\registration.json")]
	// Keep DiffAllFilesSettings registered for per-window CompareVersion storage & classic fallback,
	// while IsInUnifiedSettings = true hides the unmigrated legacy General page in VS 2026's new Settings UI.
	[ProvideOptionPage(typeof(DiffAllFilesSettings), "D365FO SmartDiff", "General", 0, 0, true, IsInUnifiedSettings = true)]
	// Nest the TFVC Diff Tool configuration launcher cleanly under the migrated D365FO SmartDiff category.
	[ProvideOptionPage(typeof(ConfigureDiffToolSettingsPage), "D365FO SmartDiff", "Diff Tool", 0, 0, true, UnifiedSettingsCategoryMoniker = "d365foSmartDiff")]
	public sealed class D365SmartDiffVS2026Package : D365SmartDiffPackage
	{ }
}
