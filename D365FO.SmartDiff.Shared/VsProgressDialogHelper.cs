using System;
using D365FO.SmartDiff.Core;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace D365FO.SmartDiff
{
	/// <summary>
	/// Wrapper around Visual Studio's native IVsThreadedWaitDialog2 so long-running multi-file D365
	/// diff/parse operations display live progress without blocking the UI thread and support cancellation.
	/// </summary>
	internal sealed class VsProgressDialogHelper : IDisposable
	{
		private IVsThreadedWaitDialog2 _waitDialog;
		private bool _isStarted;
		private bool _disposed;
		private readonly string _caption;

		public VsProgressDialogHelper(string caption)
		{
			_caption = string.IsNullOrWhiteSpace(caption) ? D365Localization.Get("ProgressDialogCaption") : caption;
		}

		/// <summary>
		/// Initializes and starts the native Visual Studio threaded wait dialog. Must be called on the UI thread.
		/// </summary>
		public void Start(string initialMessage, int totalSteps)
		{
			ThreadHelper.ThrowIfNotOnUIThread();

			try
			{
				var factory = Package.GetGlobalService(typeof(SVsThreadedWaitDialogFactory)) as IVsThreadedWaitDialogFactory;
				if (factory == null)
				{
					return;
				}

				int hr = factory.CreateInstance(out _waitDialog);
				if (hr != 0 || _waitDialog == null)
				{
					_waitDialog = null;
					return;
				}

				string progressText = totalSteps > 0 ? string.Format("0 / {0}", totalSteps) : string.Empty;
				_waitDialog.StartWaitDialogWithPercentageProgress(
					szWaitCaption: _caption,
					szWaitMessage: initialMessage ?? D365Localization.Format("ProgressInitialFormat", Math.Max(1, totalSteps)),
					szProgressText: progressText,
					varStatusBmpAnim: null,
					szStatusBarText: initialMessage ?? _caption,
					fIsCancelable: true,
					iDelayToShowDialog: 0,
					iTotalSteps: Math.Max(1, totalSteps),
					iCurrentStep: 0);

				_isStarted = true;
			}
			catch
			{
				_waitDialog = null;
				_isStarted = false;
			}
		}

		/// <summary>
		/// Updates the progress dialog with the current step and filename. Thread-safe (IVsThreadedWaitDialog2 is free-threaded).
		/// Returns true if the user clicked Cancel.
		/// </summary>
		public bool Update(int currentStep, int totalSteps, string fileName, string phaseDetail = null)
		{
			if (_disposed || !_isStarted || _waitDialog == null)
			{
				return false;
			}

			try
			{
				int safeTotal = Math.Max(1, totalSteps);
				int safeCurrent = Math.Max(0, Math.Min(currentStep, safeTotal));
				string displayName = string.IsNullOrWhiteSpace(fileName) ? string.Empty : fileName;

				string waitMessage = D365Localization.Format("ProgressStepFormat", safeCurrent, safeTotal, displayName);
				string progressText = string.IsNullOrWhiteSpace(phaseDetail)
					? string.Format("{0} / {1} ({2}%)", safeCurrent, safeTotal, (int)((safeCurrent * 100.0) / safeTotal))
					: phaseDetail;

				_waitDialog.UpdateProgress(
					szUpdatedWaitMessage: waitMessage,
					szProgressText: progressText,
					szStatusBarText: waitMessage,
					iCurrentStep: safeCurrent,
					iTotalSteps: safeTotal,
					fDisableCancel: false,
					pfCanceled: out bool canceled);

				return canceled;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>
		/// Checks whether the user clicked Cancel on the wait dialog. Thread-safe.
		/// </summary>
		public bool IsCanceled
		{
			get
			{
				if (_disposed || !_isStarted || _waitDialog == null)
				{
					return false;
				}

				try
				{
					_waitDialog.HasCanceled(out bool canceled);
					return canceled;
				}
				catch
				{
					return false;
				}
			}
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			if (_isStarted && _waitDialog != null)
			{
				try
				{
					int canceled;
					_waitDialog.EndWaitDialog(out canceled);
				}
				catch
				{
				}
			}

			_waitDialog = null;
			_isStarted = false;
		}
	}
}
