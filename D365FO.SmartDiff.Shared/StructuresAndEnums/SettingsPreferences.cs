namespace D365FO.SmartDiff.StructuresAndEnums
{
	/// <summary>
	/// Default code diff layout when opening the GitHub PR-style review window.
	/// </summary>
	public enum PrDiffLayoutMode
	{
		Unified = 0,
		Split = 1
	}

	/// <summary>
	/// UI and D365 label resolution language preference.
	/// </summary>
	public enum UiLanguagePreference
	{
		Auto = 0,
		English = 1,
		Chinese = 2,
		Japanese = 3
	}
}
