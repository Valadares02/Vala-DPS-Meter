using System;
using System.Windows;
using System.Windows.Media;

namespace AionDps.Gui.Infrastructure;

internal static class TeamColors
{
	public const string DefaultFriendly = "#2ECC71";

	public const string DefaultEnemy = "#3B9EFF";

	public static readonly (string Name, string Hex)[] Presets = new (string, string)[10]
	{
		("Green", "#2ECC71"),
		("Blue", "#3B9EFF"),
		("Cyan", "#06B6D4"),
		("Teal", "#14B8A6"),
		("Red", "#EF4444"),
		("Orange", "#F97316"),
		("Yellow", "#EAB308"),
		("Purple", "#A855F7"),
		("Pink", "#EC4899"),
		("White", "#E2E8F0")
	};

	public static Brush FriendlyBrush { get; private set; } = MakeBrush(DefaultFriendly);

	public static Brush EnemyBrush { get; private set; } = MakeBrush(DefaultEnemy);

	public static string FriendlyHex { get; private set; } = DefaultFriendly;

	public static string EnemyHex { get; private set; } = DefaultEnemy;

	public static event Action? Changed;

	public static void Apply(string? friendlyHex, string? enemyHex)
	{
		FriendlyHex = Normalize(friendlyHex, DefaultFriendly);
		EnemyHex = Normalize(enemyHex, DefaultEnemy);
		FriendlyBrush = MakeBrush(FriendlyHex);
		EnemyBrush = MakeBrush(EnemyHex);
		Changed?.Invoke();
	}

	public static string Normalize(string? hex, string fallback)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fallback;
		}
		string s = hex.Trim();
		if (!s.StartsWith("#", StringComparison.Ordinal))
		{
			s = "#" + s;
		}
		try
		{
			Color c = (Color)ColorConverter.ConvertFromString(s);
			return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
		}
		catch
		{
			return fallback;
		}
	}

	public static string LabelFor(string? hex, string fallback)
	{
		string norm = Normalize(hex, fallback);
		foreach (var (name, pHex) in Presets)
		{
			if (pHex.Equals(norm, StringComparison.OrdinalIgnoreCase))
			{
				return name;
			}
		}
		return norm;
	}

	public static Brush MakeBrush(string hex)
	{
		try
		{
			SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
			((Freezable)b).Freeze();
			return b;
		}
		catch
		{
			SolidColorBrush b = new SolidColorBrush(Colors.Gray);
			((Freezable)b).Freeze();
			return b;
		}
	}
}
