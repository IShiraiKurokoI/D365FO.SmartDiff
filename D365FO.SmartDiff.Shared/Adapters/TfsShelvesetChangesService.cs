using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Microsoft.TeamFoundation.VersionControl.Client;

namespace D365FO.SmartDiff.Adapters
{
	/// <summary>
	/// Adapter that wraps shelved PendingChange items queried directly from VersionControlServer.QueryShelvedChanges
	/// (used for TFVC Code Review Shelvesets and Find Shelvesets views where IPendingChangesExt is not provided).
	/// </summary>
	public sealed class TfsShelvesetChangesService : ITfsPendingChangesService
	{
		private IReadOnlyList<IFileChange> _includedChanges = new List<IFileChange>();
		private IReadOnlyList<IFileChange> _selectedIncludedChanges = new List<IFileChange>();
		private Workspace _workspace;

		public event PropertyChangedEventHandler PropertyChanged = delegate { };

		public TfsShelvesetChangesService(IEnumerable<PendingChange> shelvedChanges = null, Workspace workspace = null)
		{
			_workspace = workspace;
			if (shelvedChanges != null)
			{
				_includedChanges = shelvedChanges
					.Where(c => c != null)
					.Select(c => (IFileChange)new TfsFileChange(c))
					.ToList();
			}
		}

		public IReadOnlyList<IFileChange> IncludedChanges
		{
			get { return _includedChanges; }
		}

		public IReadOnlyList<IFileChange> ExcludedChanges
		{
			get { return EmptyList; }
		}

		public IReadOnlyList<IFileChange> SelectedIncludedChanges
		{
			get { return _selectedIncludedChanges; }
		}

		public IReadOnlyList<IFileChange> SelectedExcludedChanges
		{
			get { return EmptyList; }
		}

		public Workspace Workspace
		{
			get { return _workspace; }
		}

		public void UpdateShelvedChanges(IEnumerable<PendingChange> shelvedChanges, Workspace workspace = null)
		{
			_workspace = workspace;
			_includedChanges = shelvedChanges != null
				? shelvedChanges.Where(c => c != null).Select(c => (IFileChange)new TfsFileChange(c)).ToList()
				: new List<IFileChange>();
			_selectedIncludedChanges = new List<IFileChange>();

			NotifyPropertyChanged("IncludedChanges");
			NotifyPropertyChanged("SelectedIncludedItems");
		}

		public void UpdateSelectedChanges(IEnumerable<PendingChange> selectedChanges)
		{
			_selectedIncludedChanges = selectedChanges != null
				? selectedChanges.Where(c => c != null).Select(c => (IFileChange)new TfsFileChange(c)).ToList()
				: new List<IFileChange>();

			NotifyPropertyChanged("SelectedIncludedItems");
		}

		private void NotifyPropertyChanged(string propertyName)
		{
			PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
		}

		private static readonly IReadOnlyList<IFileChange> EmptyList = new List<IFileChange>();
	}
}
