using System;
using System.IO;
using AionDps.Core.Configuration;
using AionDps.Core.Model;
using AionDps.Core.Transport;
using AionDps.Gui.Infrastructure;

namespace AionDps.Gui;

internal sealed class CliOptions
{
	public string? Replay;

	public string? SkillsJson;

	public string? NpcsJson;

	public string? OutFile;

	public string? Screenshot;

	public double Width;

	public double Height;

	public int Speed;

	public int GapMs = MeterDefaults.Int("engine.IdleGapMs");

	public bool SelfTest;

	public bool ClipboardTest;

	public bool Help;

	public bool Detect;

	public string? InstallTo;

	public string? StatusOf;

	public string? UninstallFrom;

	public bool PacketRecordingUnavailable;

	public bool NoWizard;

	public string? RankingSample;

	public bool ForceWizard;

	public string SkillsOrigin = "?";

	public string NpcsOrigin = "?";

	public static CliOptions Parse(string[] args)
	{
		CliOptions cliOptions = new CliOptions();
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i].ToLowerInvariant())
			{
			case "--replay":
				if (i + 1 < args.Length)
				{
					cliOptions.Replay = args[++i];
				}
				break;
			case "--skills":
				if (i + 1 < args.Length)
				{
					cliOptions.SkillsJson = args[++i];
				}
				break;
			case "--npcs":
				if (i + 1 < args.Length)
				{
					cliOptions.NpcsJson = args[++i];
				}
				break;
			case "--out":
				if (i + 1 < args.Length)
				{
					cliOptions.OutFile = args[++i];
				}
				break;
			case "--screenshot":
				if (i + 1 < args.Length)
				{
					cliOptions.Screenshot = args[++i];
				}
				break;
			case "--size":
				if (i + 1 < args.Length)
				{
					string[] array = args[++i].Split('x', 'X');
					if (array.Length == 2 && double.TryParse(array[0], out var result) && double.TryParse(array[1], out var result2))
					{
						cliOptions.Width = result;
						cliOptions.Height = result2;
					}
				}
				break;
			case "--speed":
				if (i + 1 < args.Length)
				{
					int.TryParse(args[++i], out cliOptions.Speed);
				}
				break;
			case "--gap":
				if (i + 1 < args.Length)
				{
					int.TryParse(args[++i], out cliOptions.GapMs);
				}
				break;
			case "--selftest":
				cliOptions.SelfTest = true;
				break;
			case "--clipboardtest":
				cliOptions.ClipboardTest = true;
				break;
			case "--detect":
				cliOptions.Detect = true;
				break;
			case "--install":
				if (i + 1 < args.Length)
				{
					cliOptions.InstallTo = args[++i];
				}
				break;
			case "--status":
				if (i + 1 < args.Length)
				{
					cliOptions.StatusOf = args[++i];
				}
				break;
			case "--uninstall":
				if (i + 1 < args.Length)
				{
					cliOptions.UninstallFrom = args[++i];
				}
				break;
			case "--record":
			case "--dumpspawns":
				cliOptions.PacketRecordingUnavailable = true;
				return cliOptions;
			case "--no-wizard":
				cliOptions.NoWizard = true;
				break;
			case "--rankingsample":
				if (i + 1 < args.Length)
				{
					cliOptions.RankingSample = args[++i];
				}
				break;
			case "--setup":
				cliOptions.ForceWizard = true;
				break;
			case "--help":
			case "-h":
			case "/?":
				cliOptions.Help = true;
				break;
			}
		}
		return cliOptions;
	}

	public static string? FindDataFile(string name)
	{
		DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
		int num = 0;
		while (num < 8 && directoryInfo != null)
		{
			string text = Path.Combine(directoryInfo.FullName, "data", name);
			if (File.Exists(text))
			{
				return text;
			}
			num++;
			directoryInfo = directoryInfo.Parent;
		}
		return null;
	}

	public JsonNameResolver LoadNames()
	{
		using Stream skillsJson = Payload.OpenTable("skills.json", SkillsJson, out SkillsOrigin);
		using Stream npcsJson = Payload.OpenTable("npcs.json", NpcsJson, out NpcsOrigin);
		JsonNameResolver jsonNameResolver = JsonNameResolver.Load(skillsJson, npcsJson);
		jsonNameResolver.ItemsLoader = () => Payload.OpenTable("items.json", null, out string _);
		return jsonNameResolver;
	}

	public IPacketSource CreateSource()
	{
		if (Replay == null)
		{
			return new SharedMemorySource(Payload.VerifyClientModule);
		}
		return new ReplayLogSource(Replay, Speed);
	}

	public MeterOptions CreateOptions(UiSettings? ui = null)
	{
		return new MeterOptions
		{
			IdleGapMs = ((GapMs <= 0) ? int.MaxValue : GapMs),
			IncludeNpcAttackers = (ui?.IncludeNpcAttackers ?? MeterDefaults.Flag("engine.IncludeNpcAttackers")),
			HistoryDepth = (ui?.HistoryDepth ?? MeterDefaults.Int("engine.HistoryDepth")),
			SessionDepth = (ui?.SessionDepth ?? MeterDefaults.Int("engine.SessionDepth")),
			AutoNewSessionOnMapChange = (ui?.AutoNewSessionOnMapChange ?? true),
			IgnoreDamageItems = (ui?.IgnoreDamageItems ?? true),
			PvpSessionsOnly = (ui?.PvpSessionsOnly ?? false),
			SaveInstanceSessionsOnly = (ui?.SaveInstanceSessionsOnly ?? false),
			ApMultiplier = PvpOutcomeDetector.ClampMultiplier(ui?.ApMultiplier ?? PvpOutcomeDetector.DefaultApMultiplier)
		};
	}
}
