using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using D365FO.SmartDiff;
using D365FO.SmartDiff.Settings;
using Microsoft.VisualStudio.Shell;

namespace D365FO.SmartDiff.VS2026
{
	// Assign the VS 2026 Guid that matches the VSIX manifest to this package.
	[Guid(Guids.VS2026PackageGuidString)]
	// Expose CommandWellOnly VSCT commands invoked natively by VS 2026 Unified Settings action buttons.
	[ProvideMenuResource("Menus.ctmenu", 1)]
	// Register native VS 2026 Unified Settings manifest so all settings render in the new Settings UI.
	[ProvideSettingsManifest(PackageRelativeManifestFile = @"UnifiedSettings\registration.json")]
	// Keep classic DialogPages registered for per-window CompareVersion storage & classic fallback,
	// while IsInUnifiedSettings = true hides both legacy pages in VS 2026's new Settings UI.
	[ProvideOptionPage(typeof(DiffAllFilesSettings), "Dynamics 365 FnO Smart Diff", "General", 0, 0, true, IsInUnifiedSettings = true)]
	[ProvideOptionPage(typeof(ConfigureDiffToolSettingsPage), "Dynamics 365 FnO Smart Diff", "External Diff Tool & Maintenance", 0, 0, true, IsInUnifiedSettings = true)]
	public sealed class D365SmartDiffVS2026Package : D365SmartDiffPackage
	{
		protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
		{
			await base.InitializeAsync(cancellationToken, progress);

			var commandService = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
			if (commandService != null)
			{
				await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

				var configureDiffToolCmdId = new CommandID(Guids.VS2026UnifiedSettingsCmdSetGuid, Guids.CmdIdConfigureTfvcDiffTool);
				commandService.AddCommand(new MenuCommand((sender, args) => DiffToolActions.LaunchConfigureTfvcDiffTool(), configureDiffToolCmdId));

				var clearCachesCmdId = new CommandID(Guids.VS2026UnifiedSettingsCmdSetGuid, Guids.CmdIdClearSmartDiffCaches);
				commandService.AddCommand(new MenuCommand((sender, args) => DiffToolActions.ClearAllCaches(), clearCachesCmdId));

				var openGitHubRepoCmdId = new CommandID(Guids.VS2026UnifiedSettingsCmdSetGuid, Guids.CmdIdOpenGitHubRepository);
				commandService.AddCommand(new MenuCommand((sender, args) => DiffToolActions.OpenGitHubRepository(), openGitHubRepoCmdId));

				var reportGitHubIssueCmdId = new CommandID(Guids.VS2026UnifiedSettingsCmdSetGuid, Guids.CmdIdReportGitHubIssue);
				commandService.AddCommand(new MenuCommand((sender, args) => DiffToolActions.OpenGitHubIssues(), reportGitHubIssueCmdId));
			}
		}
	}
}
