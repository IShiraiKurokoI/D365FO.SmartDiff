using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.TeamFoundation.Client;
using Microsoft.TeamFoundation.Controls;
using Microsoft.TeamFoundation.VersionControl.Client;
using Microsoft.TeamFoundation.VersionControl.Controls.Extensibility;
using D365FO.SmartDiff.Adapters;
using D365FO.SmartDiff.DiffAllFilesBaseClasses;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff.Sections
{
	/// <summary>
	/// Diff All Files section in the Team Explorer Find Shelvesets page.
	/// Allows reviewers to select a Shelveset and smart-diff all its changes directly without unshelving.
	/// </summary>
	[TeamExplorerSection(FindShelvesetsSection.SectionId, TeamExplorerPageIds.FindShelvesets, 35)]
	public class FindShelvesetsSection : TfsDiffAllFilesSectionBase
	{
		public const string SectionId = "E3014D84-E0B4-46A3-A1AF-BC36422C7C12";

		private IFindShelvesetsExt _findShelvesetsExt;
		private TfsShelvesetChangesService _shelvesetChangesService;

		public override void Initialize(object sender, SectionInitializeEventArgs e)
		{
			base.Initialize(sender, e);

			_findShelvesetsExt = this.GetService<IFindShelvesetsExt>();
			if (_findShelvesetsExt != null)
			{
				_findShelvesetsExt.PropertyChanged += FindShelvesetsExt_PropertyChanged;
			}

			_shelvesetChangesService = new TfsShelvesetChangesService();
			FileChangesService = _shelvesetChangesService;
			FileChangesService.PropertyChanged += _pendingChangesService_PropertyChanged;

			Refresh();
		}

		public override void Dispose()
		{
			if (_findShelvesetsExt != null)
			{
				_findShelvesetsExt.PropertyChanged -= FindShelvesetsExt_PropertyChanged;
				_findShelvesetsExt = null;
			}

			base.Dispose();
		}

		private void FindShelvesetsExt_PropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == "SelectedShelvesets" || e.PropertyName == "Shelvesets")
			{
				NotifyPropertyChanged("IsCompareAllFilesEnabled");
			}
		}

		public override bool IsCompareAllFilesEnabled
		{
			get
			{
				return !IsRunningCompareFilesCommand &&
				       IsVersionControlServiceAvailable &&
				       GetSelectedShelveset() != null;
			}
		}

		public override bool IsCompareSelectedFilesEnabled
		{
			get { return false; }
		}

		public override IEnumerable<CompareVersion> CompareVersions
		{
			get { return _compareVersions; }
		}

		private readonly List<CompareVersion> _compareVersions = new List<CompareVersion>
		{
			CompareVersion.UnmodifiedVersion,
			CompareVersion.WorkspaceVersion,
			CompareVersion.LatestVersion
		};

		private Shelveset GetSelectedShelveset()
		{
			if (_findShelvesetsExt == null || _findShelvesetsExt.SelectedShelvesets == null)
			{
				return null;
			}

			return _findShelvesetsExt.SelectedShelvesets.FirstOrDefault();
		}

		protected override async Task PrepareItemsBeforeCompareAsync()
		{
			var shelveset = GetSelectedShelveset();
			if (shelveset == null)
			{
				_shelvesetChangesService.UpdateShelvedChanges(null, null);
				return;
			}

			ITeamFoundationContext context = this.CurrentContext;
			if (context == null || !context.HasCollection)
			{
				return;
			}

			PendingChange[] shelvedChanges = null;
			Workspace localWorkspace = null;

			await Task.Run(() =>
			{
				var vcServer = context.TeamProjectCollection.GetService<VersionControlServer>();
				if (vcServer == null)
				{
					return;
				}

				try
				{
					var workspaces = vcServer.QueryWorkspaces(null, vcServer.AuthorizedUser, Environment.MachineName);
					localWorkspace = workspaces != null ? workspaces.FirstOrDefault() : null;
				}
				catch
				{
					localWorkspace = null;
				}

				PendingSet[] sets = vcServer.QueryShelvedChanges(shelveset);
				if (sets != null && sets.Length > 0)
				{
					shelvedChanges = sets
						.Where(s => s != null && s.PendingChanges != null)
						.SelectMany(s => s.PendingChanges)
						.ToArray();
				}
			});

			_shelvesetChangesService.UpdateShelvedChanges(shelvedChanges, localWorkspace);
		}
	}
}
