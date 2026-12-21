using System.Globalization;
using System.Resources;
using AionDps.Core.Model;

namespace AionDps.Gui.Resources;

internal static class UiMessages
{
	private static readonly ResourceManager Manager = new ResourceManager("AionDps.Gui.Resources.UiMessages", typeof(UiMessages).Assembly);

	public static string Get(string key)
	{
		return Manager.GetString(key) ?? throw new MissingManifestResourceException(key);
	}

	public static string Format(string key, params object[] values)
	{
		return string.Format(CultureInfo.InvariantCulture, Get(key), values);
	}

	public static string ClassName(PlayerClass playerClass, bool compact = false)
	{
		return Get($"FilterClass{(compact ? "Short" : "")}{playerClass}");
	}
}
