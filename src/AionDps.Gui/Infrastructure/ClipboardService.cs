using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Infrastructure;

internal static class ClipboardService
{
	private const int ClipbrdECantOpen = -2147221040;

	private const int MaxRetries = 1;

	private const int RetryDelayMs = 150;

	public static async Task<CopyResult> CopyAsync(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return new CopyResult(Ok: false, UiMessages.Get("NothingToCopy"));
		}
		Application current = Application.Current;
		Dispatcher val = ((current != null) ? ((DispatcherObject)current).Dispatcher : null);
		if (val != null && !val.CheckAccess())
		{
			return await val.InvokeAsync<Task<CopyResult>>((Func<Task<CopyResult>>)(() => CopyAsync(text))).Task.Unwrap().ConfigureAwait(continueOnCapturedContext: false);
		}
		DataObject data = new DataObject();
		data.SetData(DataFormats.UnicodeText, text);
		data.SetData(DataFormats.Text, text);
		int attempt = 0;
		while (true)
		{
			try
			{
				Clipboard.SetDataObject(data, copy: true);
				return new CopyResult(Ok: true, "");
			}
			catch (ExternalException ex)
			{
				if (attempt >= 1)
				{
					return new CopyResult(Ok: false, (ex.HResult == -2147221040) ? UiMessages.Get("ClipboardBusyAnotherProgramIsHoldingItClickCopyAgain") : UiMessages.Format("ClipboardError0X0X8", ex.HResult));
				}
				await Task.Delay(150);
			}
			attempt++;
		}
	}
}
