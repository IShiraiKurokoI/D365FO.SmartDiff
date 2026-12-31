using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.TeamFoundation.Controls;
using Microsoft.TeamFoundation.VersionControl.Client;
using Microsoft.VisualStudio.Shell;
using D365FO.SmartDiff.Adapters;
using D365FO.SmartDiff.Core;
using D365FO.SmartDiff.DiffAllFilesBaseClasses;
using D365FO.SmartDiff.Settings;
using D365FO.SmartDiff.StructuresAndEnums;

namespace D365FO.SmartDiff
{
	/// <summary>
	/// Intercepts Visual Studio's native TFVC Team Explorer right-click Compare commands
	/// (Compare with Workspace Version / Latest Version / Previous Version) on Included Changes,
	/// Excluded Changes, Shelveset Details, and Changeset Details sections so D365 F&amp;O XML files
	/// automatically route through the D365DiffPreprocessor smart diff pipeline.
	/// </summary>
	internal static class TfsContextMenuInterceptor
	{
		private sealed class HookedViewModelState
		{
			public readonly Dictionary<ICommand, ICommand> OriginalToWrapper = new Dictionary<ICommand, ICommand>();
			public WeakReference<DiffAllFilesSectionBase> OwnerSectionRef;
			public WeakReference<object> ViewModelRef;
		}

		private static readonly ConditionalWeakTable<object, HookedViewModelState> HookedViewModels =
			new ConditionalWeakTable<object, HookedViewModelState>();

		private static readonly ConditionalWeakTable<FrameworkElement, object> HookedViews =
			new ConditionalWeakTable<FrameworkElement, object>();

		/// <summary>
		/// Attempts to discover and hook all ChangesSectionViewModel instances hosted on the current Team Explorer page
		/// (covering both Included Changes and Excluded Changes, as well as Shelveset &amp; Changeset views).
		/// Must be called on the UI thread.
		/// </summary>
		public static void TryAttach(DiffAllFilesSectionBase ownerSection, ITeamExplorer teamExplorer)
		{
			if (ownerSection == null || !ThreadHelper.CheckAccess())
			{
				return;
			}

			try
			{
				var roots = new List<DependencyObject>();

				// 1. Current Team Explorer page content (primary discovery root)
				if (teamExplorer != null && teamExplorer.CurrentPage != null)
				{
					var pageContent = teamExplorer.CurrentPage.PageContent as DependencyObject;
					if (pageContent != null)
					{
						roots.Add(pageContent);
					}
				}

				// 2. Fallback: walk up the visual tree from our own SectionContent to the Team Explorer host container
				var sectionVisual = ownerSection.SectionContent as DependencyObject;
				if (sectionVisual != null)
				{
					DependencyObject top = sectionVisual;
					int steps = 0;
					while (steps < 20)
					{
						DependencyObject parent = GetSafeParent(top);
						if (parent == null)
						{
							break;
						}
						top = parent;
						steps++;
					}

					if (top != null && !roots.Contains(top))
					{
						roots.Add(top);
					}
				}

				foreach (var root in roots)
				{
					HookRootLazyContextMenu(root as FrameworkElement, ownerSection);
					AttachInVisualSubtree(root, ownerSection);
				}
			}
			catch
			{
				// Never crash Team Explorer if VS updates internal visual tree structure.
			}
		}

		private static DependencyObject GetSafeParent(DependencyObject obj)
		{
			if (obj == null)
			{
				return null;
			}

			if (obj is Visual || obj is System.Windows.Media.Media3D.Visual3D)
			{
				return VisualTreeHelper.GetParent(obj) ?? LogicalTreeHelper.GetParent(obj);
			}

			return LogicalTreeHelper.GetParent(obj);
		}

		private static void HookRootLazyContextMenu(FrameworkElement rootElement, DiffAllFilesSectionBase ownerSection)
		{
			if (rootElement == null || ownerSection == null)
			{
				return;
			}

			object marker;
			if (HookedViews.TryGetValue(rootElement, out marker))
			{
				return;
			}

			var ownerRef = new WeakReference<DiffAllFilesSectionBase>(ownerSection);
			HookedViews.Add(rootElement, ownerRef);

			rootElement.AddHandler(FrameworkElement.ContextMenuOpeningEvent, new ContextMenuEventHandler((sender, e) =>
			{
				try
				{
					if (!ownerRef.TryGetTarget(out DiffAllFilesSectionBase owner))
					{
						return;
					}

					DependencyObject curr = e.OriginalSource as DependencyObject;
					while (curr != null)
					{
						var fe = curr as FrameworkElement;
						if (fe != null && fe.DataContext != null &&
						    string.Equals(fe.DataContext.GetType().Name, "ChangesSectionViewModel", StringComparison.Ordinal))
						{
							var state = HookViewModelCommands(fe.DataContext, owner);
							if (state != null)
							{
								HookViewContextMenuOpening(fe, state);
								var ctxMenu = FindNearestContextMenu(e.OriginalSource as DependencyObject, fe);
								ReplaceCommandsInContextMenu(ctxMenu, state);
								EnsureCustomModeMenuItems(ctxMenu, state);
							}
							break;
						}
						curr = GetSafeParent(curr);
					}
				}
				catch
				{
				}
			}), handledEventsToo: true);
		}

		private static void AttachInVisualSubtree(DependencyObject root, DiffAllFilesSectionBase ownerSection)
		{
			if (root == null)
			{
				return;
			}

			var queue = new Queue<DependencyObject>();
			queue.Enqueue(root);

			while (queue.Count > 0)
			{
				var current = queue.Dequeue();

				var fe = current as FrameworkElement;
				if (fe != null && fe.DataContext != null)
				{
					string dcTypeName = fe.DataContext.GetType().Name;
					if (string.Equals(dcTypeName, "ChangesSectionViewModel", StringComparison.Ordinal))
					{
						var state = HookViewModelCommands(fe.DataContext, ownerSection);
						if (state != null)
						{
							HookViewContextMenuOpening(fe, state);
						}
					}
				}

				int childCount = VisualTreeHelper.GetChildrenCount(current);
				for (int i = 0; i < childCount; i++)
				{
					var child = VisualTreeHelper.GetChild(current, i);
					if (child != null)
					{
						queue.Enqueue(child);
					}
				}
			}
		}

		private static HookedViewModelState HookViewModelCommands(object viewModel, DiffAllFilesSectionBase ownerSection)
		{
			if (viewModel == null)
			{
				return null;
			}

			HookedViewModelState state;
			if (HookedViewModels.TryGetValue(viewModel, out state))
			{
				return state;
			}

			state = new HookedViewModelState
			{
				OwnerSectionRef = new WeakReference<DiffAllFilesSectionBase>(ownerSection),
				ViewModelRef = new WeakReference<object>(viewModel)
			};
			Type vmType = viewModel.GetType();

			WrapCommandProperty(vmType, viewModel, "CompareWithWorkspaceVersionCommand", CompareVersion.WorkspaceVersion, ownerSection, state);
			WrapCommandProperty(vmType, viewModel, "CompareWithLatestVersionCommand", CompareVersion.LatestVersion, ownerSection, state);

			CompareVersion previousOrUnmodified =
				(ownerSection.SectionType == SectionTypes.ShelvesetDetails ||
				 ownerSection.SectionType == SectionTypes.CodeReviewDetails ||
				 ownerSection.SectionType == SectionTypes.FindShelvesets)
					? CompareVersion.UnmodifiedVersion
					: CompareVersion.PreviousVersion;
			WrapCommandProperty(vmType, viewModel, "CompareWithPreviousVersionCommand", previousOrUnmodified, ownerSection, state);

			HookedViewModels.Add(viewModel, state);
			return state;
		}

		private static void WrapCommandProperty(
			Type vmType,
			object viewModel,
			string propertyName,
			CompareVersion targetCompareVersion,
			DiffAllFilesSectionBase ownerSection,
			HookedViewModelState state)
		{
			try
			{
				var prop = vmType.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				if (prop == null || !prop.CanRead || !prop.CanWrite)
				{
					return;
				}

				var originalCmd = prop.GetValue(viewModel, null) as ICommand;
				if (originalCmd == null || originalCmd is InterceptingCompareCommand)
				{
					return;
				}

				var wrapper = new InterceptingCompareCommand(originalCmd, viewModel, targetCompareVersion, ownerSection);
				prop.SetValue(viewModel, wrapper, null);
				state.OriginalToWrapper[originalCmd] = wrapper;
			}
			catch
			{
			}
		}

		private static void HookViewContextMenuOpening(FrameworkElement view, HookedViewModelState state)
		{
			if (view == null || state == null)
			{
				return;
			}

			object marker;
			if (HookedViews.TryGetValue(view, out marker))
			{
				return;
			}

			HookedViews.Add(view, state);

			// Replace commands on any pre-built ContextMenu items (handles OneTime bindings created before our hook).
			ReplaceCommandsInContextMenu(view.ContextMenu, state);

			view.AddHandler(FrameworkElement.ContextMenuOpeningEvent, new ContextMenuEventHandler((sender, e) =>
			{
				try
				{
					var srcObj = e.OriginalSource as DependencyObject ?? sender as DependencyObject;
					var ctxMenu = FindNearestContextMenu(srcObj, view);
					ReplaceCommandsInContextMenu(ctxMenu, state);
					EnsureCustomModeMenuItems(ctxMenu, state);
				}
				catch
				{
				}
			}), handledEventsToo: true);
		}

		private static ContextMenu FindNearestContextMenu(DependencyObject start, FrameworkElement fallbackView)
		{
			DependencyObject curr = start;
			while (curr != null)
			{
				var fe = curr as FrameworkElement;
				if (fe != null && fe.ContextMenu != null)
				{
					return fe.ContextMenu;
				}
				curr = GetSafeParent(curr);
			}

			return fallbackView != null ? fallbackView.ContextMenu : null;
		}

		private const string CustomMenuItemTag = "D365DiffAllFiles_PerFileModeMenuItem";

		private static void EnsureCustomModeMenuItems(ContextMenu menu, HookedViewModelState state)
		{
			if (menu == null || state == null || state.OwnerSectionRef == null || state.ViewModelRef == null)
			{
				return;
			}

			if (!state.OwnerSectionRef.TryGetTarget(out DiffAllFilesSectionBase ownerSection) ||
			    !state.ViewModelRef.TryGetTarget(out object viewModel))
			{
				return;
			}

			// Remove previously injected items before re-evaluating selection so menu stays clean and up-to-date.
			for (int i = menu.Items.Count - 1; i >= 0; i--)
			{
				var fe = menu.Items[i] as FrameworkElement;
				if (fe != null && string.Equals(fe.Tag as string, CustomMenuItemTag, StringComparison.Ordinal))
				{
					menu.Items.RemoveAt(i);
				}
			}

			var selected = ExtractSelectedFileChanges(viewModel, null);
			bool hasXml = selected.Any(c => D365XmlDetector.IsEligibleFilePath(c.LocalOrServerFilePath));

			if (!hasXml)
			{
				return;
			}

			CompareVersion defaultVer = ownerSection.CompareVersionToUse;

			var sep = new Separator { Tag = CustomMenuItemTag };
			var smartItem = new MenuItem
			{
				Header = D365Localization.Get("CtxMenuSmartDiff"),
				Tag = CustomMenuItemTag,
				Command = new ExplicitModeCompareCommand(viewModel, defaultVer, ownerSection, forceSmartDiff: true)
			};
			var rawXmlItem = new MenuItem
			{
				Header = D365Localization.Get("CtxMenuRawXmlDiff"),
				Tag = CustomMenuItemTag,
				Command = new ExplicitModeCompareCommand(viewModel, defaultVer, ownerSection, forceSmartDiff: false)
			};

			menu.Items.Add(sep);
			menu.Items.Add(smartItem);
			menu.Items.Add(rawXmlItem);
		}

		private static void ReplaceCommandsInContextMenu(ItemsControl container, HookedViewModelState state)
		{
			if (container == null || state == null || state.OriginalToWrapper.Count == 0)
			{
				return;
			}

			foreach (object item in container.Items)
			{
				var menuItem = item as MenuItem;
				if (menuItem == null)
				{
					continue;
				}

				if (menuItem.Command != null && state.OriginalToWrapper.TryGetValue(menuItem.Command, out ICommand wrapper))
				{
					menuItem.Command = wrapper;
				}

				if (menuItem.HasItems)
				{
					ReplaceCommandsInContextMenu(menuItem, state);
				}
			}
		}

		private static List<IFileChange> ExtractSelectedFileChanges(object viewModel, object commandParameter)
		{
			var result = new List<IFileChange>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			void TryAddFromObject(object item)
			{
				if (item == null)
				{
					return;
				}

				if (item is PendingChange pc)
				{
					string key = pc.LocalOrServerItem ?? pc.ServerItem ?? Guid.NewGuid().ToString();
					if (seen.Add(key))
					{
						result.Add(new TfsFileChange(pc));
					}
					return;
				}

				// PendingChangesItem / PendingChangeTreeNode / wrapper with PendingChange property
				var prop = item.GetType().GetProperty("PendingChange", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				if (prop != null)
				{
					var nested = prop.GetValue(item, null) as PendingChange;
					if (nested != null)
					{
						TryAddFromObject(nested);
					}
				}
			}

			void TryAddFromEnumerable(IEnumerable items)
			{
				if (items == null)
				{
					return;
				}

				foreach (object item in items)
				{
					TryAddFromObject(item);
				}
			}

			try
			{
				if (commandParameter is IEnumerable paramEnum && !(commandParameter is string))
				{
					TryAddFromEnumerable(paramEnum);
				}
				else
				{
					TryAddFromObject(commandParameter);
				}

				if (result.Count == 0 && viewModel != null)
				{
					var vmType = viewModel.GetType();
					var selectedChangesProp = vmType.GetProperty("SelectedChanges", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
					if (selectedChangesProp != null)
					{
						TryAddFromEnumerable(selectedChangesProp.GetValue(viewModel, null) as IEnumerable);
					}

					if (result.Count == 0)
					{
						var selectedItemsProp = vmType.GetProperty("SelectedItems", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
						if (selectedItemsProp != null)
						{
							TryAddFromEnumerable(selectedItemsProp.GetValue(viewModel, null) as IEnumerable);
						}
					}
				}
			}
			catch
			{
			}

			return result;
		}

		private sealed class ExplicitModeCompareCommand : ICommand
		{
			private readonly WeakReference<object> _viewModelRef;
			private readonly WeakReference<DiffAllFilesSectionBase> _ownerSectionRef;
			private readonly CompareVersion _compareVersion;
			private readonly bool _forceSmartDiff;

			public ExplicitModeCompareCommand(
				object viewModel,
				CompareVersion compareVersion,
				DiffAllFilesSectionBase ownerSection,
				bool forceSmartDiff)
			{
				_viewModelRef = new WeakReference<object>(viewModel);
				_ownerSectionRef = new WeakReference<DiffAllFilesSectionBase>(ownerSection);
				_compareVersion = compareVersion;
				_forceSmartDiff = forceSmartDiff;
			}

			public event EventHandler CanExecuteChanged
			{
				add { }
				remove { }
			}

			public bool CanExecute(object parameter)
			{
				return true;
			}

			public void Execute(object parameter)
			{
				if (!_ownerSectionRef.TryGetTarget(out DiffAllFilesSectionBase ownerSection) ||
				    !_viewModelRef.TryGetTarget(out object viewModel))
				{
					return;
				}

				var selectedChanges = ExtractSelectedFileChanges(viewModel, parameter);
				if (selectedChanges.Count == 0)
				{
					return;
				}

				ownerSection.PerformCustomItemDiffsAsync(
					selectedChanges,
					_compareVersion,
					forceIndividualMode: true,
					smartDiffOverride: _forceSmartDiff).FireAndForget();
			}
		}

		private sealed class InterceptingCompareCommand : ICommand
		{
			private readonly ICommand _originalCommand;
			private readonly WeakReference<object> _viewModelRef;
			private readonly WeakReference<DiffAllFilesSectionBase> _ownerSectionRef;
			private readonly CompareVersion _compareVersion;

			public InterceptingCompareCommand(
				ICommand originalCommand,
				object viewModel,
				CompareVersion compareVersion,
				DiffAllFilesSectionBase ownerSection)
			{
				_originalCommand = originalCommand;
				_viewModelRef = new WeakReference<object>(viewModel);
				_ownerSectionRef = new WeakReference<DiffAllFilesSectionBase>(ownerSection);
				_compareVersion = compareVersion;
			}

			public event EventHandler CanExecuteChanged
			{
				add { _originalCommand.CanExecuteChanged += value; }
				remove { _originalCommand.CanExecuteChanged -= value; }
			}

			public bool CanExecute(object parameter)
			{
				return _originalCommand.CanExecute(parameter);
			}

			public void Execute(object parameter)
			{
				var settings = DiffAllFilesSettings.CurrentSettings;
				if (settings == null || !settings.EnableD365SmartDiff || !settings.InterceptContextMenuCompare)
				{
					_originalCommand.Execute(parameter);
					return;
				}

				if (!_ownerSectionRef.TryGetTarget(out DiffAllFilesSectionBase ownerSection) ||
				    !_viewModelRef.TryGetTarget(out object viewModel))
				{
					_originalCommand.Execute(parameter);
					return;
				}

				var selectedChanges = ExtractSelectedFileChanges(viewModel, parameter);
				if (selectedChanges.Count == 0)
				{
					_originalCommand.Execute(parameter);
					return;
				}

				// If none of the selected files are XML files (e.g. .rnrproj, .cs, .txt, .png, .dll),
				// delegate straight back to Visual Studio's native TFVC Compare command with zero overhead.
				bool hasAnyEligibleXml = selectedChanges.Any(c => D365XmlDetector.IsEligibleFilePath(c.LocalOrServerFilePath));
				if (!hasAnyEligibleXml)
				{
					_originalCommand.Execute(parameter);
					return;
				}

				// Route right-click Compare through our D365 Smart Diff pipeline in single/individual VS Diff mode.
				// Non-D365 XML files pass through D365DiffPreprocessor 100% untouched.
				ownerSection.PerformCustomItemDiffsAsync(selectedChanges, _compareVersion, forceIndividualMode: true).FireAndForget();
			}
		}
	}
}
