using System;

namespace D365FO.SmartDiff
{
	static class Guids
	{
		public const string VS2026PackageGuidString = "2B8E8453-FEC6-4B46-9111-C070D86EF0EE";	// This should match the Guid in the VSIX Manifest.

		public const string VS2022PackageGuidString = "09FCC9E4-6C2E-484A-9EFD-099B500B2B00";	// This should match the Guid in the VSIX Manifest.

		public const string VS2026UnifiedSettingsCmdSetGuidString = "7A2E3B19-9D4C-4F81-A6B2-5E1C8D0F3A42";
		public static readonly Guid VS2026UnifiedSettingsCmdSetGuid = new Guid(VS2026UnifiedSettingsCmdSetGuidString);

		public const int CmdIdConfigureTfvcDiffTool = 0x0100;
		public const int CmdIdClearSmartDiffCaches = 0x0101;
		public const int CmdIdOpenGitHubRepository = 0x0102;
		public const int CmdIdReportGitHubIssue = 0x0103;
	};
}
