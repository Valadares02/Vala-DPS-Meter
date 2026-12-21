using System;
using System.IO;

namespace AionDps.Gui.Infrastructure;

public static class MeterDataDirectory
{
	public const string InstanceMutexName = "Local\\origindpsmeter.gui.v1";

	public const string RootName = "OriginAion";

	public const string FolderName = "dpsmeter";

	public const string SettingsName = "origin-dps.ui.json";

	public const string QueueName = "origin-dps.ranking.queue.jsonl";

	public const string GuiLogName = "origin-dps.gui.log";

	public const string ApiLogName = "origin-dps.api.log";

	public static string Resolve()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OriginAion", "dpsmeter");
	}
}
