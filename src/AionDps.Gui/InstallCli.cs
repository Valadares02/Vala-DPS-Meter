using System;
using System.Collections.Generic;
using AionDps.Core.Install;
using AionDps.Gui.Infrastructure;

namespace AionDps.Gui;

internal static class InstallCli
{
	public static int Run(CliOptions cfg)
	{
		Console2.Ensure();
		byte[] array = Payload.ProducerDll();
		if (array == null && !cfg.Detect)
		{
			Console2.Write("FATAL: this build carries no Vala DPS module payload.");
			return 3;
		}
		if (cfg.Detect)
		{
			return Detect(array);
		}
		if (cfg.StatusOf != null)
		{
			return Status(cfg.StatusOf, array);
		}
		if (cfg.UninstallFrom != null)
		{
			return Act(cfg.UninstallFrom, array, uninstall: true);
		}
		return Act(cfg.InstallTo, array, uninstall: false);
	}

	private static int Detect(byte[]? dll)
	{
		Console2.Write("Scanning for Aion clients...");
		DateTime utcNow = DateTime.UtcNow;
		List<ClientFolder> list = ClientFolder.Detect();
		int value = (int)(DateTime.UtcNow - utcNow).TotalMilliseconds;
		Console2.Write($"{list.Count} candidate(s) in {value} ms" + (ClientFolder.AnyGameRunning() ? "   (aion.bin is RUNNING)" : ""));
		Console2.Write("");
		Console2.Write("SCORE ORIGIN INSTALLED SOURCE            ROOT");
		foreach (ClientFolder item in list)
		{
			string value2;
			if (dll == null)
			{
				value2 = "?";
			}
			else
			{
				value2 = (MeterInstaller.Check(item, dll).Installed ? "yes" : "no");
			}
			Console2.Write($"{item.Score,5} {(item.IsOrigin ? "yes   " : "no    ")} {value2,-9} {item.Source,-16} {item.Root}");
		}
		return (list.Count <= 0) ? 1 : 0;
	}

	private static int Status(string path, byte[] dll)
	{
		ClientFolder clientFolder = ClientFolder.Inspect(path, "cli");
		if (clientFolder == null)
		{
			Console2.Write("NOT AN AION CLIENT: " + path + "  (no bin64\\aion.bin)");
			return 2;
		}
		MeterInstaller.Status status = MeterInstaller.Check(clientFolder, dll);
		Console2.Write("root         : " + clientFolder.Root);
		Console2.Write("origin       : " + (clientFolder.IsOrigin ? "yes (OriginLauncher.cmd)" : "no"));
		Console2.Write($"game running : {status.GameRunning}");
		Console2.Write($"Vala DPS module  : present={status.DllPresent} ours={status.DllIsOurs} size={status.DllSize:N0} sha={MeterInstaller.Short(status.DllSha)}");
		Console2.Write("expected sha : " + MeterInstaller.Short(status.ExpectedSha));
		foreach (string problem in status.Problems)
		{
			Console2.Write("               ! " + problem);
		}
		Console2.Write($"INSTALLED    : {status.Installed}");
		return (!status.Installed) ? 1 : 0;
	}

	private static int Act(string path, byte[] dll, bool uninstall)
	{
		ClientFolder clientFolder = ClientFolder.Inspect(path, "cli");
		if (clientFolder == null)
		{
			Console2.Write("NOT AN AION CLIENT: " + path + "  (no bin64\\aion.bin)");
			return 2;
		}
		Console2.Write($"payload      : Vala DPS module {dll.Length:N0} bytes sha256 {MeterInstaller.Sha256(dll)}");
		InstallResult installResult = (uninstall ? MeterInstaller.Uninstall(clientFolder, dll) : MeterInstaller.Install(clientFolder, dll));
		foreach (Step step in installResult.Steps)
		{
			Console2.Write(step.ToString());
		}
		Console2.Write("");
		Console2.Write((installResult.Success ? "RESULT: OK   - " : "RESULT: FAIL - ") + installResult.Summary);
		return (!installResult.Success) ? 1 : 0;
	}
}
