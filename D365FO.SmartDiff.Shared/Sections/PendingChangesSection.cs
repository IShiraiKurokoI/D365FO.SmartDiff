using System.Collections.Generic;
using System.Linq;
using Microsoft.TeamFoundation.Controls;
using D365FO.SmartDiff.DiffAllFilesBaseClasses;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff.Sections
{
	/// <summary>
	/// Diff All Files section in the Pending Changes window.
	/// </summary>
	[TeamExplorerSection(PendingChangesSection.SectionId, TeamExplorerPageIds.PendingChanges, 35)]
	public class PendingChangesSection : SupportsIncludedAndExcludedChangesTfsSectionBase
	{
		/// <summary>
		/// The unique ID of this section.
		/// </summary>
		public const string SectionId = "05FE4D2B-33CF-42F5-8F7A-B26C74FF0538";

		/// <summary>
		/// The possible file versions to compare against.
		/// </summary>
		public override IEnumerable<CompareVersion> CompareVersions
		{
			get { return _compareVersions; }
		}
		private readonly List<CompareVersion> _compareVersions = new List<CompareVersion> { CompareVersion.WorkspaceVersion, CompareVersion.LatestVersion };
	}
}
