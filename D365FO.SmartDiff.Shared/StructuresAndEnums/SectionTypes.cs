using System.Linq;

namespace D365FO.SmartDiff.StructuresAndEnums
{
	public enum SectionTypes
	{
		None = 0,
		PendingChanges = 1,
		ChangesetDetails = 2,
		ShelvesetDetails = 3,
		CodeReviewDetails = 4,
		FindShelvesets = 5
	}
}
