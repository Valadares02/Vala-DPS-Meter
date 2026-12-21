using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AionDps.Core.Model;

public sealed class ItemTable
{
	private readonly Dictionary<uint, (string Name, byte Quality, int Icon)> _items;

	private readonly Dictionary<uint, uint> _byNameId;

	private readonly string[] _icons;

	private readonly Dictionary<string, uint> _byName = new Dictionary<string, uint>(StringComparer.Ordinal);

	public int Count => _items.Count;

	public int NameIdCount => _byNameId.Count;

	private ItemTable(Dictionary<uint, (string, byte, int)> items, Dictionary<uint, uint> byNameId, string[] icons)
	{
		_items = items;
		_byNameId = byNameId;
		_icons = icons;
		foreach (var (value, tuple2) in items)
		{
			if (tuple2.Item1.Length != 0 && !_byName.TryAdd(tuple2.Item1, value))
			{
				_byName[tuple2.Item1] = 0u;
			}
		}
	}

	public static ItemTable Load(Stream s)
	{
		using MemoryStream memoryStream = new MemoryStream();
		s.CopyTo(memoryStream);
		using JsonDocument jsonDocument = JsonDocument.Parse(memoryStream.ToArray());
		JsonElement rootElement = jsonDocument.RootElement;
		List<string> list = new List<string>();
		foreach (JsonElement item3 in rootElement.GetProperty("icons").EnumerateArray())
		{
			list.Add(item3.GetString() ?? "");
		}
		Dictionary<uint, (string, byte, int)> dictionary = new Dictionary<uint, (string, byte, int)>(110000);
		Dictionary<uint, uint> dictionary2 = new Dictionary<uint, uint>(100000);
		foreach (JsonProperty item4 in rootElement.GetProperty("items").EnumerateObject())
		{
			if (!uint.TryParse(item4.Name, out var result))
			{
				continue;
			}
			JsonElement value = item4.Value;
			if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < 3)
			{
				continue;
			}
			string item = value[0].GetString() ?? "";
			byte item2 = (byte)Math.Clamp(value[1].GetInt32(), 0, 255);
			int @int = value[2].GetInt32();
			dictionary[result] = (item, item2, @int);
			if (value.GetArrayLength() >= 4)
			{
				uint uInt = value[3].GetUInt32();
				if (uInt != 0)
				{
					dictionary2.TryAdd(uInt, result);
				}
			}
		}
		return new ItemTable(dictionary, dictionary2, list.ToArray());
	}

	public bool TryGet(uint templateId, out ItemInfo info)
	{
		if (_items.TryGetValue(templateId, out (string, byte, int) value))
		{
			info = new ItemInfo(value.Item1, value.Item2, (value.Item3 >= 0 && value.Item3 < _icons.Length) ? _icons[value.Item3] : "");
			return true;
		}
		info = default;
		return false;
	}

	public uint TemplateByNameId(uint nameId)
	{
		return _byNameId.GetValueOrDefault(nameId);
	}

	public uint TemplateByName(string name)
	{
		return _byName.GetValueOrDefault(name);
	}
}
