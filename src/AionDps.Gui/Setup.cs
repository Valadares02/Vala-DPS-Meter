using System.IO;
using System.Windows;
using AionDps.Core.Install;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.Views;
using Microsoft.Win32;

namespace AionDps.Gui;

internal static class Setup
{
	private static string Brand => UiMessages.Get("AppName");

	public static void Run(UiSettings s, Window? owner, bool forcePick)
	{
		byte[] array = Payload.ProducerDll();
		if (array == null)
		{
			Show(owner, UiMessages.Get("ThisOriginDpsDownloadIsIncompleteDownloadItAgain"), MessageBoxImage.Hand);
			return;
		}
		ClientFolder clientFolder = (forcePick ? null : ClientFolder.Inspect(s.ClientRoot, "remembered"));
		if (clientFolder == null)
		{
			clientFolder = Pick(owner, s.ClientRoot);
		}
		if (clientFolder == null)
		{
			return;
		}
		if (s.ClientRoot != clientFolder.Root)
		{
			s.ClientRoot = clientFolder.Root;
			s.Save();
		}
		string text = null;
		InstallResult installResult;
		while (true)
		{
			MeterInstaller.Status status = MeterInstaller.Check(clientFolder, array);
			if (status.Installed)
			{
				Remember(s, clientFolder);
				if (forcePick)
				{
					Show(owner, UiMessages.Format("AlreadyInstalled0", clientFolder.Root), MessageBoxImage.Asterisk);
				}
				return;
			}
			string text2;
			if (text != null)
			{
				text2 = text;
			}
			else if (clientFolder.IsGameRunning() && !status.DllIsOurs)
			{
				text2 = UiMessages.Get("AionIsRunningCloseTheGameThenClickInstall");
			}
			else if (status.DllIsOldRelease)
			{
				text2 = UiMessages.Get("UpdateDinput8Dll");
			}
			else
			{
				text2 = (status.DllPresent ? UiMessages.Get("ReplaceDinput8Dll") : UiMessages.Get("InstallDinput8Dll"));
			}
			if (!InstallPrompt.Show(owner, UiMessages.Format("01", text2, clientFolder.Root)))
			{
				if (owner is MainWindow mainWindow)
				{
					mainWindow.Close();
				}
				else
				{
					Application.Current.Shutdown();
				}
				return;
			}
			installResult = MeterInstaller.Install(clientFolder, array);
			if (installResult.Success)
			{
				break;
			}
			text = installResult.Summary;
		}
		Remember(s, clientFolder);
		if (ClientFolder.AnyGameRunning())
		{
			Show(owner, UiMessages.Get("InstalledRestartAion"), MessageBoxImage.Exclamation);
		}
		else if (owner is MainWindow mainWindow2)
		{
			mainWindow2.Toast(installResult.AlreadyCurrent ? UiMessages.Get("AlreadyInstalled") : UiMessages.Get("Installed"));
		}
	}

	private static void Remember(UiSettings s, ClientFolder c)
	{
		if (!s.SetupDone || !(s.ClientRoot == c.Root))
		{
			s.ClientRoot = c.Root;
			s.SetupDone = true;
			s.Save();
		}
	}

	private static ClientFolder? Pick(Window? owner, string? startAt)
	{
		OpenFolderDialog openFolderDialog;
		do
		{
			openFolderDialog = new OpenFolderDialog
			{
				Title = UiMessages.Get("PickYourAionClientFolder")
			};
			try
			{
				if (!string.IsNullOrWhiteSpace(startAt) && Directory.Exists(startAt))
				{
					openFolderDialog.InitialDirectory = startAt;
				}
			}
			catch
			{
			}
			if (((owner != null) ? openFolderDialog.ShowDialog(owner) : openFolderDialog.ShowDialog()) != true)
			{
				return null;
			}
			ClientFolder clientFolder = ClientFolder.Inspect(openFolderDialog.FolderName, "picked");
			if (clientFolder != null)
			{
				return clientFolder;
			}
		}
		while (Ask(owner, UiMessages.Format("NotAnAionClientFolder0PickAnother", openFolderDialog.FolderName)) == MessageBoxResult.Yes);
		return null;
	}

	private static void Show(Window? o, string m, MessageBoxImage i)
	{
		if (o == null)
		{
			MessageBox.Show(m, Brand, MessageBoxButton.OK, i);
		}
		else
		{
			MessageBox.Show(o, m, Brand, MessageBoxButton.OK, i);
		}
	}

	private static MessageBoxResult Ask(Window? o, string m)
	{
		if (o == null)
		{
			return MessageBox.Show(m, Brand, MessageBoxButton.YesNo, MessageBoxImage.Question);
		}
		return MessageBox.Show(o, m, Brand, MessageBoxButton.YesNo, MessageBoxImage.Question);
	}
}
