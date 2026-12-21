using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Xml.Linq;

namespace AionDps.Core.Model;

public static class MapCatalog
{
	private static readonly Dictionary<uint, string> BuiltIn = new Dictionary<uint, string>
	{
		// Capitals & Lobbies
		[110010000u] = "Sanctum",
		[110020000u] = "Cloister Of Kaisinel",
		[110070000u] = "Kaisinel Academy",
		[120010000u] = "Pandaemonium",
		[120020000u] = "Convent Of Marchutan",
		[120080000u] = "Marchutan Priory",

		// Elysea & Asmodae Open World
		[210010000u] = "Poeta",
		[210020000u] = "Eltnen",
		[210030000u] = "Verteron",
		[210040000u] = "Heiron",
		[210050000u] = "Inggison",
		[210060000u] = "Theobomos",
		[220010000u] = "Ishalgen",
		[220020000u] = "Morheim",
		[220030000u] = "Altgard",
		[220040000u] = "Beluslan",
		[220050000u] = "Brusthonin",
		[220070000u] = "Gelkmaros",
		[220110000u] = "Norsvold",

		// Instances & Dungeons
		[300010000u] = "IDAbPro",
		[300020000u] = "IDTest_Dungeon",
		[300030000u] = "Nochsana Training Camp",
		[300040000u] = "Dark Poeta",
		[300050000u] = "Asteria Chamber",
		[300060000u] = "Sulfur Tree Nest",
		[300070000u] = "Chamber Of Roah",
		[300080000u] = "Left Wing Chamber",
		[300090000u] = "Right Wing Chamber",
		[300100000u] = "Steel Rake",
		[300110000u] = "Dredgion",
		[300120000u] = "Kysis Chamber",
		[300130000u] = "Miren Chamber",
		[300140000u] = "Krotan Chamber",
		[300150000u] = "Udas Temple",
		[300160000u] = "Lower Udas Temple",
		[300170000u] = "Beshmundir Temple",
		[300190000u] = "Taloc's Hollow",
		[300200000u] = "Haramel",
		[300210000u] = "Chantra Dredgion",
		[300220000u] = "Abyssal Splinter",
		[300230000u] = "Kromede Trial",
		[300240000u] = "Aturam Sky Fortress",
		[300250000u] = "Esoterrace",
		[300260000u] = "Elementis Forest",
		[300270000u] = "Argent Manor",
		[300280000u] = "Rentus Base",
		[300290000u] = "Test_MRT_IDZone",
		[300300000u] = "Empyrean Crucible",
		[300310000u] = "Raksang",
		[300320000u] = "Crucible Challenge",
		[300330000u] = "Protector's Realm",
		[300350000u] = "Arena of Chaos",
		[300360000u] = "Arena of Discipline",
		[300380000u] = "Muada's Trencher",
		[300390000u] = "Israphel's Tract",
		[300400000u] = "Tiamaranta's Eye",
		[300410000u] = "Griffoen",
		[300420000u] = "Chaos Training Grounds",
		[300430000u] = "Discipline Training Grounds",
		[300440000u] = "Terath Dredgion",
		[300450000u] = "Arena of Harmony",
		[300460000u] = "Steel Rake Cabin",
		[300470000u] = "Satra Treasure Hoard",
		[300480000u] = "Danuar Mysticarium",
		[300490000u] = "Throne of Blood",
		[300500000u] = "Extradimensional Void",
		[300510000u] = "Tiamat Stronghold",
		[300520000u] = "Dragon Lords Refuge",
		[300530000u] = "Idgel Research Center",
		[300540000u] = "The Eternal Bastion",
		[300550000u] = "Arena of Glory",
		[300560000u] = "Shugo Imperial Tomb",
		[300570000u] = "Harmony Training Grounds",
		[300580000u] = "Void Cube",
		[300590000u] = "Ophidan Bridge",
		[300600000u] = "Unstable Splinterpath",

		// Origin Aion Custom Instances / Arenas (from WorldId.xml)
		[300630000u] = "Abyssal Splinter (2v2)",
		[300640000u] = "Krotan Barracks (2v2)",
		[300650000u] = "Beshmundir Temple (3v3)",
		[300670000u] = "Aturam Sky Fortress (3v3)",
		[300680000u] = "Tiamat Stronghold (3v3)",
		[300690000u] = "Satra Treasure Hoard (2v2)",
		[300700000u] = "The Hexway",
		[300710000u] = "Danuar Sanctuary (1v1)",
		[300720000u] = "Fire Temple (Deathmatch)",
		[300730000u] = "Muada's Trencher (1v1)",
		[300740000u] = "Spooky Stronghold",

		[300800000u] = "Infinity Shard",
		[300900000u] = "Danuar Infinity Shard",
		[301000000u] = "Idgel Storage",
		[301010000u] = "Steel Rose Cargo (Solo)",
		[301020000u] = "Steel Rose Quarters (Solo)",
		[301030000u] = "Steel Rose Cargo (Group)",
		[301040000u] = "Steel Rose Quarters (Group)",
		[301050000u] = "Steel Rose Deck",
		[301100000u] = "Unity Training Grounds",
		[301110000u] = "Danuar Reliquary",
		[301120000u] = "Kamar Battlefield",
		[301130000u] = "Sauro Supply Base",
		[301140000u] = "Danuar Sanctuary",
		[301150000u] = "Rumakiki's Conspiracy (Solo)",
		[301160000u] = "Nightmare Circus",
		[301170000u] = "Legion's Idgel Research Center",
		[301180000u] = "Legion's Void Cube",
		[301190000u] = "Legion's Danuar Mysticarium",
		[301200000u] = "The Nightmare Circus",
		[301210000u] = "Engulfed Ophidan Bridge",
		[301220000u] = "Iron Wall Warfront",
		[301230000u] = "Illuminary Obelisk",
		[301240000u] = "Legion's Kysis Barracks",
		[301250000u] = "Legion's Miren Barracks",
		[301260000u] = "Legion's Krotan Barracks",
		[301270000u] = "Linkgate Foundry",
		[301280000u] = "Kysis Barracks",
		[301290000u] = "Miren Barracks",
		[301300000u] = "Krotan Barracks",
		[301310000u] = "Idgel Dome",
		[301320000u] = "Lucky Ophidan Bridge",
		[301330000u] = "Lucky Danuar Reliquary",
		[301390000u] = "Drakenspire Depths",

		// Faction Instances
		[310010000u] = "Karamatis A",
		[310020000u] = "Karamatis B",
		[310030000u] = "Aerdina",
		[310040000u] = "Geranaia",
		[310050000u] = "Aetherogenetics Lab",
		[310060000u] = "Sliver of Darkness",
		[310070000u] = "Sliver of Darkness Stigma",
		[310080000u] = "Sanctum Underground Arena",
		[310090000u] = "Indratu Fortress",
		[310100000u] = "Azoturan Fortress",
		[310110000u] = "Theobomos Lab",
		[310120000u] = "Ataxiar A",
		[320010000u] = "Ataxiar B",
		[320020000u] = "Ataxiar C",
		[320030000u] = "Bregirun",
		[320040000u] = "Nidalber",
		[320050000u] = "Sky Temple Interior",
		[320060000u] = "Space of Oblivion",
		[320070000u] = "Space of Destiny",
		[320080000u] = "Draupnir Cave",
		[320090000u] = "Triniel Underground Arena",
		[320100000u] = "Fire Temple",
		[320110000u] = "Alquimia Research Center",
		[320120000u] = "Shadow Court Dungeon",
		[320130000u] = "Adma Stronghold",
		[320140000u] = "Ataxiar D",
		[320150000u] = "Padmarashka's Cave",

		// Abyss & Balaurea
		[400010000u] = "Reshanta",
		[400020000u] = "Belus",
		[400030000u] = "Transidium Annex",
		[400040000u] = "Aspida",
		[400050000u] = "Atanatos",
		[400060000u] = "Disillon",
		[510010000u] = "LF_Prison",
		[520010000u] = "DF_Prison",
		[600010000u] = "Silentera Canyon",
		[600020000u] = "Sarpan",
		[600030000u] = "Tiamaranta",
		[600040000u] = "Tiamaranta's Eye",
		[600050000u] = "Katalam",
		[600060000u] = "Danaria",
		[600070000u] = "Idian Depths",
		[600080000u] = "Live Party Concert Hall",
		[600081000u] = "Arena Lobby (3v3)",
		[600082000u] = "Arena (3v3)",
		[600083000u] = "Abyssal Splinter (Red)",
		[600090000u] = "Kaldor",
		[600100000u] = "Levinshor",
		[600110000u] = "Recharger",

		// Housing
		[700010000u] = "Oriel",
		[700020000u] = "Elysean Legion Housing",
		[710010000u] = "Pernon",
		[710020000u] = "Asmodian Legion Housing",
		[720010000u] = "Oriel Studio",
		[730010000u] = "Pernon Studio",

		// Test / System
		[900020000u] = "Test Basic",
		[900030000u] = "Test Server",
		[900100000u] = "Test GiantMonster",
		[900110000u] = "Housing Barrack",
		[900120000u] = "Test Empyrean Crucible",
		[900130000u] = "IDLDF5RE Test",
		[900140000u] = "Test Kgw",
		[900150000u] = "Test Basic Mj",
		[900170000u] = "Test Intro",
		[900180000u] = "Test Server Art",
		[900190000u] = "Test Tag Match",
		[900200000u] = "test_timeattack",
		[900220000u] = "System_Basic",
	};

	private static readonly Dictionary<uint, string> Custom = new Dictionary<uint, string>();

	private static readonly object Gate = new object();

	public static string Resolve(uint mapId)
	{
		if (mapId == 0)
		{
			return "";
		}
		lock (Gate)
		{
			if (Custom.TryGetValue(mapId, out string? customName) && !string.IsNullOrWhiteSpace(customName))
			{
				return customName;
			}
		}
		if (BuiltIn.TryGetValue(mapId, out string? builtInName))
		{
			return builtInName;
		}
		return $"Map #{mapId}";
	}

	public static void LoadOverrides(string? directory)
	{
		if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
		{
			return;
		}
		string xmlPath = Path.Combine(directory, "WorldId.xml");
		if (File.Exists(xmlPath))
		{
			try
			{
				XDocument doc = XDocument.Load(xmlPath);
				lock (Gate)
				{
					foreach (XElement el in doc.Descendants("data"))
					{
						string? idText = el.Attribute("id")?.Value;
						string name = el.Value.Trim();
						if (uint.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) && name.Length > 0 && !BuiltIn.ContainsKey(id))
						{
							Custom[id] = name;
						}
					}
				}
			}
			catch
			{
			}
		}
		string jsonPath = Path.Combine(directory, "maps.json");
		if (File.Exists(jsonPath))
		{
			try
			{
				Dictionary<string, string>? map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(jsonPath));
				if (map != null)
				{
					lock (Gate)
					{
						foreach (KeyValuePair<string, string> kv in map)
						{
							if (uint.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) && !string.IsNullOrWhiteSpace(kv.Value))
							{
								Custom[id] = kv.Value.Trim();
							}
						}
					}
				}
			}
			catch
			{
			}
		}
	}
}
