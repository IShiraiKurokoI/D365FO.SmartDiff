using Microsoft.TeamFoundation.VersionControl.Client;

namespace D365FO.SmartDiff.Adapters
{
	public interface ITfsPendingChangesService : IFileChangesService
	{
		/// <summary>
		/// Gets the workspace.
		/// </summary>
		Workspace Workspace { get; }
	}
}
