using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AionDps.Core.Model;

public sealed class JsonNameResolver : INameResolver
{
	private readonly Dictionary<uint, string> _skills = new Dictionary<uint, string>();

	private readonly Dictionary<uint, string> _npcs = new Dictionary<uint, string>();

	private readonly Dictionary<uint, byte> _npcGrade = new Dictionary<uint, byte>();

	private readonly HashSet<ushort> _summonSkills = new HashSet<ushort>();

	private volatile ItemTable? _items;

	private volatile bool _itemsTried;

	private readonly object _itemsGate = new object();

	private readonly Dictionary<ushort, byte> _procElement = new Dictionary<ushort, byte>();

	private readonly Dictionary<ushort, PlayerClass> _procClass = new Dictionary<ushort, PlayerClass>();

	private readonly Dictionary<ushort, ProcKind> _procStatus = new Dictionary<ushort, ProcKind>();

	private readonly Dictionary<ushort, CcSkillInfo> _ccInfo = new Dictionary<ushort, CcSkillInfo>();

	private static readonly (string Prefix, PlayerClass Class)[] ProcClassRules = new (string, PlayerClass)[5]
	{
		("Apply Lethal Venom", PlayerClass.Assassin),
		("Poison Slash", PlayerClass.Assassin),
		("Promise of Wind", PlayerClass.Chanter),
		("Blessing of Wind", PlayerClass.Chanter),
		("Reroute Power", PlayerClass.Templar)
	};

	private readonly Dictionary<uint, int> _castMs = new Dictionary<uint, int>();

	private readonly Dictionary<uint, string> _icons = new Dictionary<uint, string>();

	private readonly HashSet<string> _summonNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public int SkillCount => _skills.Count;

	public int NpcCount => _npcs.Count;

	public int SummonSkillCount => _summonSkills.Count;

	public Func<Stream?>? ItemsLoader { get; set; }

	public ItemTable? Items
	{
		get
		{
			if (_items != null || _itemsTried)
			{
				return _items;
			}
			lock (_itemsGate)
			{
				if (_items != null || _itemsTried)
				{
					return _items;
				}
				try
				{
					using Stream stream = ItemsLoader?.Invoke();
					if (stream != null)
					{
						_items = ItemTable.Load(stream);
					}
				}
				catch
				{
				}
				_itemsTried = true;
				return _items;
			}
		}
	}

	public int ItemCount => Items?.Count ?? 0;

	public static JsonNameResolver Load(string? skillsJson, string? npcsJson)
	{
		JsonNameResolver jsonNameResolver = new JsonNameResolver();
		if (skillsJson != null && File.Exists(skillsJson))
		{
			jsonNameResolver.LoadInto(File.ReadAllBytes(skillsJson), jsonNameResolver._skills, jsonNameResolver._castMs, jsonNameResolver._icons, null, jsonNameResolver._ccInfo);
		}
		if (npcsJson != null && File.Exists(npcsJson))
		{
			jsonNameResolver.LoadInto(File.ReadAllBytes(npcsJson), jsonNameResolver._npcs, null, null, jsonNameResolver._npcGrade);
		}
		jsonNameResolver.DeriveSummons();
		return jsonNameResolver;
	}

	public static JsonNameResolver Load(Stream? skillsJson, Stream? npcsJson)
	{
		JsonNameResolver jsonNameResolver = new JsonNameResolver();
		if (skillsJson != null)
		{
			jsonNameResolver.LoadInto(ReadAll(skillsJson), jsonNameResolver._skills, jsonNameResolver._castMs, jsonNameResolver._icons, null, jsonNameResolver._ccInfo);
		}
		if (npcsJson != null)
		{
			jsonNameResolver.LoadInto(ReadAll(npcsJson), jsonNameResolver._npcs, null, null, jsonNameResolver._npcGrade);
		}
		jsonNameResolver.DeriveSummons();
		return jsonNameResolver;
	}

	private static byte[] ReadAll(Stream s)
	{
		using MemoryStream memoryStream = new MemoryStream();
		s.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public void WarmItems()
	{
		_ = Items;
	}

	public ItemInfo? ResolveItem(uint templateId)
	{
		ItemTable items = Items;
		if (items == null || !items.TryGet(templateId, out var info))
		{
			return null;
		}
		return info;
	}

	public uint ItemTemplateByNameId(uint nameId)
	{
		return Items?.TemplateByNameId(nameId) ?? 0;
	}

	public uint ItemTemplateByName(string name)
	{
		return Items?.TemplateByName(name) ?? 0;
	}

	public byte ProcElementBit(ushort skillId)
	{
		return _procElement.GetValueOrDefault(skillId);
	}

	public PlayerClass ProcSkillClass(ushort skillId)
	{
		if (!_procClass.TryGetValue(skillId, out var value))
		{
			return PlayerClass.Unknown;
		}
		return value;
	}

	public ProcKind ProcStatusKind(ushort skillId)
	{
		if (!_procStatus.TryGetValue(skillId, out var value))
		{
			return ProcKind.None;
		}
		return value;
	}

	public CcSkillInfo ResolveCc(ushort skillId)
	{
		return _ccInfo.GetValueOrDefault(skillId);
	}

	private static ProcKind StatusProcKind(string name)
	{
		switch (name)
		{
		case "Paralyze":
		case "Paralyze Effect":
		case "Paralyzed.":
			return ProcKind.Paralysis;
		case "Blindness":
		case "Blind Effect":
			return ProcKind.Blind;
		case "Silence":
		case "Silence Effect":
			return ProcKind.Silence;
		case "Stunned":
		case "Stun":
		case "Stun Effect":
			return ProcKind.Stun;
		default:
			return ProcKind.None;
		}
	}

	private void DeriveProcs()
	{
		foreach (KeyValuePair<uint, string> skill in _skills)
		{
			skill.Deconstruct(out var key, out var value);
			uint num = key;
			string text = value;
			if (num > 65535)
			{
				continue;
			}
			Match match = Regex.Match(text, "^Magical (\\w+) Damage Effect");
			if (match.Success)
			{
				value = match.Groups[1].Value;
				byte b;
				switch (value)
				{
				case "Fire":
					b = 1;
					break;
				case "Water":
					b = 2;
					break;
				case "Earth":
					b = 4;
					break;
				case "Wind":
				case "Air":
					b = 8;
					break;
				default:
					b = 0;
					break;
				}
				byte b2 = b;
				if (b2 != 0)
				{
					_procElement[(ushort)num] = b2;
				}
			}
			(string, PlayerClass)[] procClassRules = ProcClassRules;
			for (int i = 0; i < procClassRules.Length; i++)
			{
				var (value2, value3) = procClassRules[i];
				if (text.StartsWith(value2, StringComparison.Ordinal))
				{
					_procClass[(ushort)num] = value3;
					break;
				}
			}
			if (num >= 8000 && num < 9000)
			{
				ProcKind procKind = StatusProcKind(text);
				if (procKind != ProcKind.None)
				{
					_procStatus[(ushort)num] = procKind;
				}
			}
		}
	}

	private void DeriveSummons()
	{
		foreach (var (num2, text2) in _skills)
		{
			if (num2 <= 65535 && text2.StartsWith("Summon", StringComparison.OrdinalIgnoreCase))
			{
				_summonSkills.Add((ushort)num2);
			}
		}
		BuildSummonNames();
		DeriveProcs();
		DeriveMissingSkillIcons();
	}

	private void DeriveMissingSkillIcons()
	{
		Dictionary<string, string> exactIcon = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> baseIcon = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (id, name) in _skills)
		{
			if (string.IsNullOrWhiteSpace(name) || !_icons.TryGetValue(id, out string? icon) || string.IsNullOrWhiteSpace(icon))
			{
				continue;
			}
			exactIcon.TryAdd(name.Trim(), icon);
			string baseName = NormalizeSkillBaseName(name);
			if (baseName.Length > 0)
			{
				baseIcon.TryAdd(baseName, icon);
			}
		}
		foreach (var (id, name) in _skills)
		{
			if (string.IsNullOrWhiteSpace(name) || _icons.ContainsKey(id))
			{
				continue;
			}
			string trimmed = name.Trim();
			if (exactIcon.TryGetValue(trimmed, out string? icon))
			{
				_icons[id] = icon;
				continue;
			}
			string baseName = NormalizeSkillBaseName(trimmed);
			if (baseName.Length > 0 && baseIcon.TryGetValue(baseName, out icon))
			{
				_icons[id] = icon;
			}
		}
	}

	private static string NormalizeSkillBaseName(string name)
	{
		string s = name.Trim();
		bool changed = true;
		while (changed && s.Length > 0)
		{
			changed = false;
			string[] suffixes = new string[] { " Effect", " Proc", " Damage", " Reflection", " Activation", " Buff", " Debuff" };
			for (int i = 0; i < suffixes.Length; i++)
			{
				if (s.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
				{
					s = s.Substring(0, s.Length - suffixes[i].Length).TrimEnd();
					changed = true;
				}
			}
			int lastSpace = s.LastIndexOf(' ');
			if (lastSpace > 0)
			{
				string tail = s.Substring(lastSpace + 1);
				if (tail is "I" or "II" or "III" or "IV" or "V" or "VI" or "VII" or "VIII" or "IX" or "X" or "XI" or "XII")
				{
					s = s.Substring(0, lastSpace).TrimEnd();
					changed = true;
				}
			}
		}
		return s;
	}

	private void LoadInto(byte[] json, Dictionary<uint, string> into, Dictionary<uint, int>? castInto = null, Dictionary<uint, string>? iconInto = null, Dictionary<uint, byte>? gradeInto = null, Dictionary<ushort, CcSkillInfo>? ccInto = null)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
		{
			return;
		}
		foreach (JsonProperty item in jsonDocument.RootElement.EnumerateObject())
		{
			if (!uint.TryParse(item.Name, out var result) || item.Value.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			if ((item.Value.TryGetProperty("name", out var value) || item.Value.TryGetProperty("Name", out value)) && value.ValueKind == JsonValueKind.String)
			{
				string value2 = value.GetString();
				if (!string.IsNullOrWhiteSpace(value2))
				{
					into[result] = value2;
				}
			}
			if (gradeInto != null && item.Value.TryGetProperty("gradeId", out var value3) && value3.ValueKind == JsonValueKind.Number && value3.TryGetInt32(out var value4) && value4 > 0 && value4 < 256)
			{
				gradeInto[result] = (byte)value4;
			}
			if (iconInto != null && item.Value.TryGetProperty("icon", out var value5) && value5.ValueKind == JsonValueKind.String)
			{
				string text = value5.GetString();
				if (!string.IsNullOrWhiteSpace(text))
				{
					iconInto[result] = text.ToLowerInvariant();
				}
			}
			if (castInto != null && item.Value.TryGetProperty("castTime", out var value6) && value6.ValueKind == JsonValueKind.Number && value6.TryGetInt32(out var value7) && value7 > 0)
			{
				castInto[result] = value7;
			}
			if (ccInto != null && result <= 65535)
			{
				CcCategory ccCat = CcCategory.None;
				if (item.Value.TryGetProperty("cc", out var ccProp) && ccProp.ValueKind == JsonValueKind.String)
				{
					ccCat = CcRules.ParseCategory(ccProp.GetString());
				}
				bool isGs = item.Value.TryGetProperty("gs", out var gsProp) && gsProp.ValueKind == JsonValueKind.True;
				int ccDur = 0;
				if (item.Value.TryGetProperty("ccDur", out var durProp) && durProp.ValueKind == JsonValueKind.Number && durProp.TryGetInt32(out int dVal) && dVal > 0)
				{
					ccDur = dVal;
				}
				if (ccCat != CcCategory.None || isGs)
				{
					ccInto[(ushort)result] = new CcSkillInfo(ccCat, isGs, ccDur);
				}
			}
		}
	}

	public string? ResolveNpc(uint templateId)
	{
		return _npcs.GetValueOrDefault(templateId);
	}

	public byte ResolveNpcGrade(uint templateId)
	{
		return _npcGrade.GetValueOrDefault(templateId);
	}

	public string? ResolveSkill(ushort skillId)
	{
		return _skills.GetValueOrDefault(skillId);
	}

	public bool IsSummonSkill(ushort skillId)
	{
		return _summonSkills.Contains(skillId);
	}

	public int SkillCastMs(ushort skillId)
	{
		return _castMs.GetValueOrDefault(skillId);
	}

	public string? SkillIcon(ushort skillId)
	{
		return _icons.GetValueOrDefault(skillId);
	}

	public bool IsSummonedName(string? name)
	{
		if (name != null)
		{
			return _summonNames.Contains(name);
		}
		return false;
	}

	private void BuildSummonNames()
	{
		foreach (ushort summonSkill in _summonSkills)
		{
			string text = ResolveSkill(summonSkill);
			if (text != null && text.StartsWith("Summon ", StringComparison.OrdinalIgnoreCase))
			{
				string text2 = text;
				int length = "Summon ".Length;
				text = text2.Substring(length, text2.Length - length).Trim();
				int num = text.LastIndexOf(' ');
				if (num > 0 && IsRank(text.AsSpan(num + 1)))
				{
					text = text.Substring(0, num).Trim();
				}
				if (text.Length > 2)
				{
					_summonNames.Add(text);
				}
			}
		}
	}

	private static bool IsRank(ReadOnlySpan<char> s)
	{
		if (s.Length == 0 || s.Length > 6)
		{
			return false;
		}
		ReadOnlySpan<char> readOnlySpan = s;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			bool flag;
			switch (readOnlySpan[i])
			{
			case 'I':
			case 'L':
			case 'V':
			case 'X':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return false;
			}
		}
		return true;
	}
}
