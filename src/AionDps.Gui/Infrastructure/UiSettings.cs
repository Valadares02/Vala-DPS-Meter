using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using AionDps.Core.Configuration;
using AionDps.Core.Ranking;

namespace AionDps.Gui.Infrastructure;

public sealed class UiSettings
{
	public const int CurrentSchema = 3;

	public const string FileName = "origin-dps.ui.json";

	private static readonly string DefaultRankingToken = typeof(UiSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault((AssemblyMetadataAttribute attribute) => attribute.Key == "OriginDpsMeterRankingToken")?.Value ?? "";

	private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
	{
		WriteIndented = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public int SchemaVersion { get; set; } = 3;

	public double Left { get; set; } = MeterDefaults.Position("ui.Left");

	public double Top { get; set; } = MeterDefaults.Position("ui.Top");

	public double Width { get; set; } = MeterDefaults.Number("ui.Width");

	public double Height { get; set; } = MeterDefaults.Number("ui.Height");

	public int PanelAlpha { get; set; } = MeterDefaults.Int("ui.PanelAlpha");

	public bool FitHeightToRows { get; set; } = MeterDefaults.Flag("ui.FitHeightToRows");

	public int MaximumVisibleRows { get; set; } = MeterDefaults.Int("ui.MaximumVisibleRows");

	public int RowSize { get; set; } = MeterDefaults.Int("ui.RowSize");

	public double AppScale { get; set; } = MeterDefaults.Number("ui.AppScale");

	public string Skin { get; set; } = MeterDefaults.Text("ui.Skin");

	public bool LockPosition { get; set; } = MeterDefaults.Flag("ui.LockPosition");

	public bool TransparentMode { get; set; }

	public double TransparentWidth { get; set; } = 320.0;

	public double TransparentHeight { get; set; } = 232.0;

	public bool ClickThrough { get; set; } = MeterDefaults.Flag("ui.ClickThrough");

	public bool CompactNumbers { get; set; } = MeterDefaults.Flag("ui.CompactNumbers");

	public bool HealingMode { get; set; } = MeterDefaults.Flag("ui.HealingMode");

	public string MeterTab { get; set; } = "";

	public AionDps.Core.Export.MeterMode GetMeterMode()
	{
		if (!string.IsNullOrWhiteSpace(MeterTab) && Enum.TryParse<AionDps.Core.Export.MeterMode>(MeterTab, ignoreCase: true, out var parsed))
		{
			return parsed;
		}
		return HealingMode ? AionDps.Core.Export.MeterMode.Healing : AionDps.Core.Export.MeterMode.Damage;
	}

	public void SetMeterMode(AionDps.Core.Export.MeterMode mode)
	{
		MeterTab = mode.ToString();
		HealingMode = mode == AionDps.Core.Export.MeterMode.Healing;
	}

	public bool ShowHits { get; set; } = MeterDefaults.Flag("ui.ShowHits");

	public bool ShowCrit { get; set; } = MeterDefaults.Flag("ui.ShowCrit");

	public bool ShowShare { get; set; } = MeterDefaults.Flag("ui.ShowShare");

	public bool NotifyProcDamage { get; set; } = MeterDefaults.Flag("ui.NotifyProcDamage");

	public bool NotifyProcParalysis { get; set; } = MeterDefaults.Flag("ui.NotifyProcParalysis");

	public bool NotifyProcBlind { get; set; } = MeterDefaults.Flag("ui.NotifyProcBlind");

	public bool NotifyProcSilence { get; set; } = MeterDefaults.Flag("ui.NotifyProcSilence");

	public bool NotifyKillSound { get; set; } = MeterDefaults.Flag("ui.NotifyKillSound");

	public bool NotifyKillText { get; set; } = MeterDefaults.Flag("ui.NotifyKillText");

	public bool NotifyKillFeed { get; set; } = MeterDefaults.Flag("ui.NotifyKillFeed");

	public bool ShowKillApPopups { get; set; } = true;

	public bool ShowInstanceEnemiesPopup { get; set; } = true;

#if !PUBLIC_RELEASE
	public bool DebugPacketLog { get; set; }
#endif

	public int NotifyMaximumMessages { get; set; } = MeterDefaults.Int("ui.NotifyMaximumMessages");

	public static int MinimumNotificationMessages => MeterDefaults.Int("notifications.MinimumVisibleMessages");

	public static int MaximumNotificationMessages => MeterDefaults.Int("notifications.MaximumVisibleMessages");

	public int NotifyVolume { get; set; } = MeterDefaults.Int("ui.NotifyVolume");

	public double NotifyPosX { get; set; } = MeterDefaults.Position("ui.NotifyPosX");

	public double NotifyPosY { get; set; } = MeterDefaults.Position("ui.NotifyPosY");

	public bool RankingUpload { get; set; } = MeterDefaults.Flag("ui.RankingUpload");

	public string RankingUrl { get; set; } = MeterDefaults.Text("ui.RankingUrl");

	public string RankingToken { get; set; } = DefaultRankingToken;

	public string RankingServer { get; set; } = MeterDefaults.Text("ui.RankingServer");

	public bool RankingRotation { get; set; } = MeterDefaults.Flag("ui.RankingRotation");

	public int DropGrades { get; set; } = MeterDefaults.Int("ui.DropGrades");

	public int DropScope { get; set; } = MeterDefaults.Int("ui.DropScope");

	public string CopyStyle { get; set; } = MeterDefaults.Text("ui.CopyStyle");

	public int CopyTopN { get; set; } = MeterDefaults.Int("ui.CopyTopN");

	public bool PlayersOnlyInCopy { get; set; } = MeterDefaults.Flag("ui.PlayersOnlyInCopy");

	public string? ClientRoot { get; set; }

	public bool SetupDone { get; set; } = MeterDefaults.Flag("ui.SetupDone");

	public int IdleGapMs { get; set; } = MeterDefaults.Int("engine.IdleGapMs");

	public bool IncludeNpcAttackers { get; set; } = MeterDefaults.Flag("engine.IncludeNpcAttackers");

	public int SnapshotIntervalMs { get; set; } = MeterDefaults.Int("engine.SnapshotIntervalMs");

	public int HistoryDepth { get; set; } = MeterDefaults.Int("engine.HistoryDepth");

	public int SessionDepth { get; set; } = MeterDefaults.Int("engine.SessionDepth");

	public bool AutoNewSessionOnMapChange { get; set; } = true;

	public bool IgnoreDamageItems { get; set; } = true;

	public bool PvpSessionsOnly { get; set; }

	public bool SaveInstanceSessionsOnly { get; set; }

	public double ApMultiplier { get; set; } = 1.5;

	public string FriendlyColor { get; set; } = "#2ECC71";

	public string EnemyColor { get; set; } = "#3B9EFF";


	public int RefreshMs { get; set; } = MeterDefaults.Int("ui.RefreshMs");

	public bool ShowFightsElyos { get; set; } = MeterDefaults.Flag("ui.ShowFightsElyos");

	public bool ShowFightsAsmodian { get; set; } = MeterDefaults.Flag("ui.ShowFightsAsmodian");

	public bool ShowFightsCommon { get; set; } = MeterDefaults.Flag("ui.ShowFightsCommon");

	public bool ShowFightsElite { get; set; } = MeterDefaults.Flag("ui.ShowFightsElite");

	public bool ShowFightsBoss { get; set; } = MeterDefaults.Flag("ui.ShowFightsBoss");

	[JsonIgnore]
	public string Path { get; private set; } = "";

	[JsonExtensionData]
	public Dictionary<string, JsonElement>? ExtensionData { get; set; }

	public RankingConfig GetRankingConfig()
	{
		string text = RankingUrl?.Trim() ?? "";
		if (text.Equals(MeterDefaults.Text("ui.PreviousRankingUrl"), StringComparison.OrdinalIgnoreCase))
		{
			return new RankingConfig(RankingUpload, MeterDefaults.Text("ui.RankingUrl"), "", RankingServer, RankingRotation);
		}
		return new RankingConfig(RankingUpload, text, RankingToken ?? "", RankingServer, RankingRotation);
	}

	public static string ResolvePath(string? dataDirectory = null)
	{
		return System.IO.Path.Combine(dataDirectory ?? MeterDataDirectory.Resolve(), "origin-dps.ui.json");
	}

	public static UiSettings Load(string? dataDirectory = null)
	{
		string path = ResolvePath(dataDirectory);
		UiSettings uiSettings;
		try
		{
			uiSettings = (File.Exists(path) ? (JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(path), Opts) ?? new UiSettings()) : new UiSettings());
		}
		catch
		{
			uiSettings = new UiSettings();
		}
		uiSettings.Path = path;
		uiSettings.Clamp();
		return uiSettings;
	}

	public void Clamp()
	{
		PanelAlpha = Math.Clamp(PanelAlpha, 77, 255);
		RowSize = Math.Clamp(RowSize, 0, 2);
		MaximumVisibleRows = Math.Clamp(MaximumVisibleRows, 1, 24);
		NotifyMaximumMessages = Math.Clamp(NotifyMaximumMessages, MinimumNotificationMessages, MaximumNotificationMessages);
		AppScale = ((double.IsNaN(AppScale) || AppScale <= 0.0) ? MeterDefaults.Number("ui.AppScale") : Math.Clamp(AppScale, 0.5, 2.5));
		Width = (double.IsNaN(Width) ? Math.Max(OverlayLayout.MinimumWidth, MeterDefaults.Number("ui.Width")) : Math.Clamp(Width, OverlayLayout.MinimumWidth, 4000.0));
		Height = (double.IsNaN(Height) ? MeterDefaults.Number("ui.Height") : Math.Clamp(Height, 120.0, 3000.0));
		CopyTopN = Math.Clamp(CopyTopN, 0, 100);
		IdleGapMs = Math.Clamp(IdleGapMs, 1000, 600000);
		SnapshotIntervalMs = Math.Clamp(SnapshotIntervalMs, 50, 1000);
		HistoryDepth = Math.Clamp(HistoryDepth, 10, 2000);
		SessionDepth = Math.Clamp(SessionDepth, 1, 200);
		RefreshMs = Math.Clamp(RefreshMs, 50, 2000);
		SchemaVersion = 3;
	}

	public void Save()
	{
		if (string.IsNullOrEmpty(Path))
		{
			Path = ResolvePath();
		}
		try
		{
			Clamp();
			string directoryName = System.IO.Path.GetDirectoryName(Path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string text = Path + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(this, Opts));
			File.Move(text, Path, overwrite: true);
		}
		catch
		{
		}
	}
}
