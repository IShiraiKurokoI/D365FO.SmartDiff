using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
	/// Diff All Files section in the Team Explorer Code Review Details page (ViewCodeReview),
	/// enabling D365 F&amp;O smart diff directly on Code Review Shelvesets without unshelving.
	/// </summary>
	[TeamExplorerSection(CodeReviewDetailsSection.SectionId, TeamExplorerPageIds.ViewCodeReview, 35)]
	public class CodeReviewDetailsSection : TfsDiffAllFilesSectionBase
	{
		public const string SectionId = "A5810FA2-A81C-44CA-A76A-2ED567B68D01";

		private TfsShelvesetChangesService _shelvesetChangesService;
		private string _resolvedShelvesetName;
		private string _resolvedShelvesetOwner;

		public override void Initialize(object sender, SectionInitializeEventArgs e)
		{
			base.Initialize(sender, e);

			// If IPendingChangesExt is not exposed on the Code Review page, bind our shelveset-backed adapter.
			if (FileChangesService == null)
			{
				_shelvesetChangesService = new TfsShelvesetChangesService();
				FileChangesService = _shelvesetChangesService;
				FileChangesService.PropertyChanged += _pendingChangesService_PropertyChanged;
			}

			Refresh();
		}

		public override bool IsCompareAllFilesEnabled
		{
			get
			{
				return !IsRunningCompareFilesCommand &&
				       IsVersionControlServiceAvailable &&
				       FileChangesService != null &&
				       (FileChangesService.IncludedChanges.Count + FileChangesService.ExcludedChanges.Count > 0 ||
				        !string.IsNullOrWhiteSpace(_resolvedShelvesetName));
			}
		}

		public override bool IsCompareSelectedFilesEnabled
		{
			get
			{
				return !IsRunningCompareFilesCommand &&
				       IsVersionControlServiceAvailable &&
				       FileChangesService != null &&
				       (FileChangesService.SelectedIncludedChanges.Count + FileChangesService.SelectedExcludedChanges.Count > 0);
			}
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

		protected override async Task<bool> GetIfVersionControlServiceIsAvailableAsync()
		{
			bool available = await base.GetIfVersionControlServiceIsAvailableAsync();
			if (!available)
			{
				return false;
			}

			if (_shelvesetChangesService != null)
			{
				await TryLoadCodeReviewShelvesetChangesAsync();
			}

			return true;
		}

		protected override async Task PrepareItemsBeforeCompareAsync()
		{
			if (_shelvesetChangesService != null && _shelvesetChangesService.IncludedChanges.Count == 0)
			{
				await TryLoadCodeReviewShelvesetChangesAsync();
			}
		}

		private async Task TryLoadCodeReviewShelvesetChangesAsync()
		{
			try
			{
				ITeamFoundationContext context = this.CurrentContext;
				if (context == null || !context.HasCollection)
				{
					return;
				}

				string shelvesetName = null;
				string shelvesetOwner = null;
				List<PendingChange> directPendingChanges = null;

				// Probe current Team Explorer Code Review page model/DataContext safely via reflection.
				var teamExplorer = this.GetService<ITeamExplorer>();
				var currentPage = teamExplorer != null ? teamExplorer.CurrentPage : null;
				if (currentPage != null)
				{
					TryExtractShelvesetInfo(currentPage, ref shelvesetName, ref shelvesetOwner, ref directPendingChanges, depth: 0);
				}

				_resolvedShelvesetName = shelvesetName;
				_resolvedShelvesetOwner = shelvesetOwner;

				VersionControlServer vcServer = null;
				Workspace localWorkspace = null;
				PendingChange[] loadedChanges = null;

				await Task.Run(() =>
				{
					vcServer = context.TeamProjectCollection.GetService<VersionControlServer>();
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

					if (directPendingChanges != null && directPendingChanges.Count > 0)
					{
						loadedChanges = directPendingChanges.ToArray();
						return;
					}

					if (!string.IsNullOrWhiteSpace(shelvesetName))
					{
						PendingSet[] sets = vcServer.QueryShelvedChanges(shelvesetName, shelvesetOwner);
						if (sets != null && sets.Length > 0)
						{
							loadedChanges = sets
								.Where(s => s != null && s.PendingChanges != null)
								.SelectMany(s => s.PendingChanges)
								.ToArray();
						}
					}
				});

				if (_shelvesetChangesService != null && loadedChanges != null)
				{
					_shelvesetChangesService.UpdateShelvedChanges(loadedChanges, localWorkspace);
				}
			}
			catch
			{
				// Never crash Team Explorer if the Code Review view model layout differs across VS updates.
			}
		}

		private static void TryExtractShelvesetInfo(
			object rootObj,
			ref string shelvesetName,
			ref string shelvesetOwner,
			ref List<PendingChange> pendingChanges,
			int depth)
		{
			if (rootObj == null || depth > 4)
			{
				return;
			}

			var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
			WalkObject(rootObj, visited, ref shelvesetName, ref shelvesetOwner, ref pendingChanges, depth);
		}

		private static void WalkObject(
			object obj,
			HashSet<object> visited,
			ref string shelvesetName,
			ref string shelvesetOwner,
			ref List<PendingChange> pendingChanges,
			int depth)
		{
			if (obj == null || depth > 4 || !visited.Add(obj))
			{
				return;
			}

			if (obj is Shelveset shelveset)
			{
				if (string.IsNullOrWhiteSpace(shelvesetName))
				{
					shelvesetName = shelveset.Name;
				}
				if (string.IsNullOrWhiteSpace(shelvesetOwner))
				{
					shelvesetOwner = shelveset.OwnerName;
				}
				return;
			}

			if (obj is PendingSet pendingSet && pendingSet.PendingChanges != null && pendingSet.PendingChanges.Length > 0)
			{
				if (pendingChanges == null)
				{
					pendingChanges = pendingSet.PendingChanges.ToList();
				}
				if (string.IsNullOrWhiteSpace(shelvesetName))
				{
					shelvesetName = pendingSet.Name;
				}
				if (string.IsNullOrWhiteSpace(shelvesetOwner))
				{
					shelvesetOwner = pendingSet.OwnerName;
				}
				return;
			}

			Type type = obj.GetType();
			if (type.IsPrimitive || obj is string || obj is ValueType)
			{
				return;
			}

			string[] interestingProperties =
			{
				"Shelveset",
				"ShelvesetName",
				"ShelvesetOwner",
				"ShelvesetOwnerName",
				"AssociatedContext",
				"Context",
				"Model",
				"ViewModel",
				"PageContent",
				"DataContext",
				"CodeReview",
				"Review",
				"PendingSet",
				"PendingChanges",
				"Changes"
			};

			foreach (string propName in interestingProperties)
			{
				PropertyInfo prop = null;
				try
				{
					prop = type.GetProperty(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				}
				catch
				{
					continue;
				}

				if (prop == null || prop.GetIndexParameters().Length > 0)
				{
					continue;
				}

				object val = null;
				try
				{
					val = prop.GetValue(obj, null);
				}
				catch
				{
					continue;
				}

				if (val == null)
				{
					continue;
				}

				if (propName.Equals("ShelvesetName", StringComparison.OrdinalIgnoreCase) && val is string sn && !string.IsNullOrWhiteSpace(sn))
				{
					shelvesetName = sn;
				}
				else if ((propName.Equals("ShelvesetOwner", StringComparison.OrdinalIgnoreCase) ||
				          propName.Equals("ShelvesetOwnerName", StringComparison.OrdinalIgnoreCase)) &&
				         val is string so && !string.IsNullOrWhiteSpace(so))
				{
					shelvesetOwner = so;
				}
				else if (val is IEnumerable enumerable && !(val is string))
				{
					var found = new List<PendingChange>();
					foreach (object item in enumerable)
					{
						if (item is PendingChange pc)
						{
							found.Add(pc);
						}
					}
					if (found.Count > 0 && pendingChanges == null)
					{
						pendingChanges = found;
					}
				}
				else
				{
					WalkObject(val, visited, ref shelvesetName, ref shelvesetOwner, ref pendingChanges, depth + 1);
				}

				if (!string.IsNullOrWhiteSpace(shelvesetName) && pendingChanges != null)
				{
					return;
				}
			}
		}

		private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
		{
			public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
			public new bool Equals(object x, object y) { return ReferenceEquals(x, y); }
			public int GetHashCode(object obj) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj); }
		}
	}
}
