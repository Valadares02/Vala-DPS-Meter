using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Infrastructure;

internal static class Skins
{
	private sealed record Palette(string Panel, string[] Colours, string[] Ranks, string UiFont, string TitleFont);

	public const string Origin = "Origin";

	public const string Classic = "Classic";

	public static readonly string[] Names = new string[2] { "Origin", "Classic" };

	public const string Default = "Origin";

	private static readonly string[] Keys = new string[23]
	{
		"Fg", "FgSoft", "FgDim", "FgFaint", "Accent", "Warn", "Good", "Salmon", "PanelEdge", "Track",
		"HeaderLine", "MenuBg", "MenuEdge", "MenuHi", "ChipFill", "ChipEdge", "Surface", "Parchment", "FgSecondaryValue", "FgShare",
		"UpdateAlertFill", "UpdateAlertText", "UpdateAlertEdge"
	};

	private static readonly Dictionary<string, Palette> Palettes = new Dictionary<string, Palette>
	{
		["Classic"] = new Palette("#1A1C22", new string[23]
		{
			"#F2F3F5", "#D3D8DF", "#BAC2CB", "#A0ABB6", "#4FA3FF", "#FFB454", "#5BD68A", "#E07D6C", "#40FFFFFF", "#14FFFFFF",
			"#1EFFFFFF", "#F21C1F26", "#4DFFFFFF", "#332E7DD1", "#E60E1216", "#24FFFFFF", "#E622252D", "#D3D8DF", "#9CA9B6", "#7B8794",
			"#742A32", "#FFE7E4", "#BB505A"
		}, new string[8] { "#8CFFC44A", "#8C6FD0FF", "#8CFF8A5C", "#8C9B8CFF", "#8C6EE7A8", "#8CFF7DA8", "#8CC9D26A", "#8C8892A0" }, "Segoe UI", "./assets/fonts/#Pink Blue, Pink Blue, Segoe UI"),
		["Origin"] = new Palette("#0C1218", new string[23]
		{
			"#F0F2F4", "#D9DEE3", "#BCC5CE", "#A7B3BE", "#8BBBC0", "#D8B888", "#8BBBC0", "#C78F86", "#353F49", "#18222C",
			"#18FFFFFF", "#FF111820", "#46515C", "#1AFFFFFF", "#19222C", "#353F49", "#19222C", "#D8CBB2", "#9CA9B6", "#6F7B88",
			"#742A32", "#FFE7E4", "#BB505A"
		}, new string[8] { "#8BBBC0", "#8AA3C0", "#9EB8A0", "#B5A3BD", "#8BB6AF", "#BC9FA9", "#B6B792", "#94A0AB" }, "Segoe UI", "./assets/fonts/#Pink Blue, Pink Blue, Segoe UI")
	};

	public static readonly SolidColorBrush[] RankBrushes = MakeRanks();

	public static FontFamily EmbeddedFamily(string name)
	{
		return new FontFamily(UiAssets.Base, "./Assets/Fonts/#" + name);
	}

	private static SolidColorBrush[] MakeRanks()
	{
		string[] ranks = Palettes["Origin"].Ranks;
		SolidColorBrush[] array = new SolidColorBrush[ranks.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = new SolidColorBrush(Parse(ranks[i]));
		}
		return array;
	}

	public static string Normalize(string? name)
	{
		if (!(name == "Ascension"))
		{
			if (!Palettes.ContainsKey(name ?? ""))
			{
				return "Origin";
			}
			return name;
		}
		return "Origin";
	}

	public static void Apply(string? name, OverlayViewModel? vm)
	{
		Palette palette = Palettes[Normalize(name)];
		ResourceDictionary resources = Application.Current.Resources;
		for (int i = 0; i < Keys.Length; i++)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Parse(palette.Colours[i]));
			((Freezable)solidColorBrush).Freeze();
			resources[Keys[i]] = solidColorBrush;
		}
		resources["PanelColor"] = Parse(palette.Panel);
		resources["UiFont"] = new FontFamily(UiAssets.Base, palette.UiFont);
		resources["TitleFont"] = new FontFamily(UiAssets.Base, palette.TitleFont);
		resources["HudFont"] = new FontFamily(UiAssets.Base, "./assets/fonts/#Inter, Segoe UI");
		for (int j = 0; j < RankBrushes.Length && j < palette.Ranks.Length; j++)
		{
			RankBrushes[j].Color = Parse(palette.Ranks[j]);
		}
		vm?.SetPanelColor(Parse(palette.Panel));
	}

	public static Color PanelColor(string? name)
	{
		return Parse(Palettes[Normalize(name)].Panel);
	}

	private static Color Parse(string hex)
	{
		return (Color)ColorConverter.ConvertFromString(hex);
	}
}
