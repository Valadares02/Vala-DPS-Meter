using System.Collections.Generic;
using System.IO;
using System.Resources;
using System.Text.Json;

namespace AionDps.Core.Configuration;

public static class MeterDefaults
{
	private static readonly JsonDocument Document = Load();

	private static readonly Dictionary<ushort, ushort> PeriodicDamageParents = Value("engine.PeriodicDamageParents").Deserialize<Dictionary<ushort, ushort>>() ?? throw new MissingManifestResourceException("engine.PeriodicDamageParents");

	internal static ushort CanonicalDamageSkill(ushort skillId)
	{
		return PeriodicDamageParents.GetValueOrDefault(skillId, skillId);
	}

	private static JsonDocument Load()
	{
		using Stream utf8Json = typeof(MeterDefaults).Assembly.GetManifestResourceStream("AionDps.Core.Configuration.defaults.json") ?? throw new MissingManifestResourceException("AionDps.Core.Configuration.defaults.json");
		return JsonDocument.Parse(utf8Json);
	}

	private static JsonElement Value(string key)
	{
		JsonElement result = Document.RootElement;
		string[] array = key.Split('.');
		foreach (string propertyName in array)
		{
			result = result.GetProperty(propertyName);
		}
		return result;
	}

	public static int Int(string key)
	{
		return Value(key).GetInt32();
	}

	public static byte Byte(string key)
	{
		return Value(key).GetByte();
	}

	public static double Number(string key)
	{
		return Value(key).GetDouble();
	}

	public static bool Flag(string key)
	{
		return Value(key).GetBoolean();
	}

	public static string Text(string key)
	{
		return Value(key).GetString() ?? throw new MissingManifestResourceException(key);
	}

	public static double Position(string key)
	{
		if (Value(key).ValueKind != JsonValueKind.Null)
		{
			return Number(key);
		}
		return double.NaN;
	}
}
