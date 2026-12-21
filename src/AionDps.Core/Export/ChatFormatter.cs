using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AionDps.Core.Export;

public static class ChatFormatter
{
	public const int ChatLineMax = 255;

	private static string CompactHead(ExportFight f, int maxTitle)
	{
		string text = f.Title;
		if (text.Length > maxTitle && maxTitle >= 5)
		{
			text = text.Substring(0, maxTitle - 1).TrimEnd() + "..";
		}
		return text + " " + Num.Dur(f.DurationMs) + Tag(f);
	}

	private static string Tag(ExportFight f)
	{
		string modeTag = f.Mode switch
		{
			MeterMode.Healing => MeterMeasure.Text("HealExportTag"),
			MeterMode.DamageTaken => MeterMeasure.Text("TakenExportTag"),
			MeterMode.Cc => " [CC]",
			MeterMode.CcTaken => " [CC Taken]",
			_ => "",
		};
		return ((f.Subset != null) ? (" (" + f.Subset + ")") : "") + modeTag;
	}

	private static string CompactEntry(int rank, ExportActor a, MeterMode mode)
	{
		if (mode == MeterMode.Cc || mode == MeterMode.CcTaken)
		{
			string gs = (a.GodstoneCcProcs > 0) ? $" ({a.GodstoneCcProcs}GS)" : "";
			return $"{rank}.{a.Name} {AionDps.Core.Model.CcRules.FormatSeconds(a.Damage)}{gs}";
		}
		return $"{rank}.{a.Name} {Num.Abbrev(a.Damage)}";
	}

	private static string Entry(int rank, ExportActor a, MeterMode mode)
	{
		if (mode == MeterMode.Cc || mode == MeterMode.CcTaken)
		{
			string gs = (a.GodstoneCcProcs > 0) ? $"/{a.GodstoneCcProcs}GS" : "";
			return $"{rank}.{a.Name} {AionDps.Core.Model.CcRules.FormatSeconds(a.Damage)}/{a.CcCount}x{gs}/{Num.Pct(a.Share)}";
		}
		return $"{rank}.{a.Name} {Num.Abbrev(a.Damage)}/{Num.Abbrev(a.Dps)}/{Num.Pct(a.Share)}";
	}

	private static int NameWidth(ExportFight f)
	{
		int num = 10;
		foreach (ExportActor actor in f.Actors)
		{
			if (actor.Name.Length > num)
			{
				num = actor.Name.Length;
			}
		}
		return num;
	}

	private static int Limit(ExportFight f, ExportOptions o)
	{
		if (o.MaxActors <= 0)
		{
			return f.Actors.Count;
		}
		return Math.Min(o.MaxActors, f.Actors.Count);
	}

	public static string Compact(ExportFight f, ExportOptions? opt = null)
	{
		int listed;
		return Compact(f, opt, out listed);
	}

	public static string Compact(ExportFight f, ExportOptions? opt, out int listed)
	{
		ExportOptions o = opt ?? new ExportOptions();
		int num = Limit(f, o);
		StringBuilder stringBuilder = new StringBuilder(CompactHead(f, 22));
		listed = 0;
		for (int i = 0; i < num; i++)
		{
			string text = ((i == 0) ? " | " : " ") + CompactEntry(i + 1, f.Actors[i], f.Mode);
			if (stringBuilder.Length + text.Length > 255)
			{
				break;
			}
			stringBuilder.Append(text);
			listed++;
		}
		return stringBuilder.ToString();
	}

	public static string Detailed(ExportFight f, ExportOptions? opt = null)
	{
		int listed;
		return Detailed(f, opt, out listed);
	}

	public static string Detailed(ExportFight f, ExportOptions? opt, out int listed)
	{
		ExportOptions o = opt ?? new ExportOptions();
		int num = Limit(f, o);
		StringBuilder stringBuilder = new StringBuilder(CompactHead(f, 22));
		listed = 0;
		for (int i = 0; i < num; i++)
		{
			string text = " | " + Entry(i + 1, f.Actors[i], f.Mode);
			if (stringBuilder.Length + text.Length > 255)
			{
				break;
			}
			stringBuilder.Append(text);
			listed++;
		}
		return stringBuilder.ToString();
	}

	public static string Kills(ExportFight f, ExportOptions? opt = null)
	{
		int listed;
		return Kills(f, opt, out listed);
	}

	public static string Kills(ExportFight f, ExportOptions? opt, out int listed)
	{
		ExportOptions o = opt ?? new ExportOptions();
		(string, List<ExportActor>)[] array = new (string, byte, List<ExportActor>)[3]
		{
			(MeterMeasure.Text("AsmoShort"), 1, Side(1)),
			(MeterMeasure.Text("ElyShort"), 0, Side(0)),
			(MeterMeasure.Text("OtherShort"), byte.MaxValue, Side(byte.MaxValue))
		}.Where(((string Label, byte Race, List<ExportActor> Rows) s) => s.Rows.Count > 0 && (!o.Race.HasValue || s.Race == o.Race)).Select(((string Label, byte Race, List<ExportActor> Rows) s) => (Label: s.Label, Rows: s.Rows)).ToArray();
		int val = ((o.MaxActors > 0) ? o.MaxActors : int.MaxValue);
		string text = CompactHead(f, 22) + " K/D";
		int[] array2 = new int[array.Length];
		int num = text.Length;
		(string, List<ExportActor>)[] array3 = array;
		for (int num2 = 0; num2 < array3.Length; num2++)
		{
			(string, List<ExportActor>) tuple = array3[num2];
			num += 3 + tuple.Item1.Length + 1;
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int num3 = 0; num3 < array.Length; num3++)
			{
				if (array2[num3] < Math.Min(val, array[num3].Item2.Count))
				{
					int num4 = 1 + KdEntry(array2[num3] + 1, array[num3].Item2[array2[num3]]).Length;
					if (num + num4 <= 255)
					{
						num += num4;
						array2[num3]++;
						flag = true;
					}
				}
			}
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		listed = 0;
		for (int num5 = 0; num5 < array.Length; num5++)
		{
			if (array2[num5] != 0)
			{
				stringBuilder.Append(" | ").Append(array[num5].Item1).Append(':');
				for (int num6 = 0; num6 < array2[num5]; num6++)
				{
					stringBuilder.Append(' ').Append(KdEntry(num6 + 1, array[num5].Item2[num6]));
					listed++;
				}
			}
		}
		return stringBuilder.ToString();
		List<ExportActor> Side(byte race)
		{
			return (from a in f.Actors
				where (a.Kills > 0 || a.Deaths > 0) && a.Race == race
				orderby a.Kills descending, a.Deaths, a.Damage descending
				select a).ToList();
		}
	}

	private static string KdEntry(int rank, ExportActor a)
	{
		return $"{rank}.{a.Name} {a.Kills}/{a.Deaths}";
	}

	public static string Discord(ExportFight f, ExportOptions? opt = null)
	{
		ExportOptions o = opt ?? new ExportOptions();
		int totalWidth = NameWidth(f);
		int num = Limit(f, o);
		StringBuilder stringBuilder = new StringBuilder("```\n");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(9, 5, stringBuilder2);
		handler.AppendFormatted(f.Title);
		handler.AppendFormatted(Tag(f));
		handler.AppendLiteral("   ");
		handler.AppendFormatted(Num.Dur(f.DurationMs));
		handler.AppendLiteral("   ");
		bool isCc = f.Mode == MeterMode.Cc || f.Mode == MeterMode.CcTaken;
		handler.AppendFormatted(isCc ? AionDps.Core.Model.CcRules.FormatSeconds(f.TotalDamage) : Num.Abbrev(f.TotalDamage));
		handler.AppendFormatted(MeterMeasure.AmountSuffix(f.Mode));
		handler.AppendLiteral("   ");
		stringBuilder3.Append(ref handler).Append(MeterMeasure.Format("DiscordSummary", isCc ? f.Actors.Sum((ExportActor x) => x.CcCount).ToString() : Num.Abbrev(f.RaidDps), MeterMeasure.RateSuffix(f.Mode), f.Actors.Count, MeterMeasure.Text((f.Actors.Count == 1) ? "PlayerOne" : "PlayerMany")));
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 5, stringBuilder2);
		handler.AppendFormatted<string>("#", 2);
		handler.AppendLiteral("  ");
		handler.AppendFormatted(MeterMeasure.Text("PlayerHeading").PadRight(totalWidth));
		handler.AppendLiteral(" ");
		handler.AppendFormatted<string>(MeterMeasure.AmountLabel(f.Mode), 8);
		handler.AppendLiteral(" ");
		handler.AppendFormatted<string>(MeterMeasure.RateLabel(f.Mode), 8);
		handler.AppendLiteral(" ");
		handler.AppendFormatted<string>(MeterMeasure.Text("ShareHeading"), 7);
		handler.AppendLiteral("\n");
		stringBuilder4.Append(ref handler);
		for (int i = 0; i < num; i++)
		{
			ExportActor exportActor = f.Actors[i];
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(6, 5, stringBuilder2);
			handler.AppendFormatted(i + 1, 2);
			handler.AppendLiteral(". ");
			handler.AppendFormatted(exportActor.Name.PadRight(totalWidth));
			handler.AppendLiteral(" ");
			handler.AppendFormatted<string>(isCc ? AionDps.Core.Model.CcRules.FormatSeconds(exportActor.Damage) : Num.Abbrev(exportActor.Damage), 8);
			handler.AppendLiteral(" ");
			handler.AppendFormatted<string>(isCc ? ((exportActor.GodstoneCcProcs > 0) ? $"{exportActor.CcCount} ({exportActor.GodstoneCcProcs}GS)" : exportActor.CcCount.ToString()) : Num.Abbrev(exportActor.Dps), 8);
			handler.AppendLiteral(" ");
			handler.AppendFormatted<string>(Num.Pct(exportActor.Share), 7);
			handler.AppendLiteral("\n");
			stringBuilder5.Append(ref handler);
		}
		stringBuilder.Append("```");
		return stringBuilder.ToString();
	}

	public static string Render(ExportFight f, ChatStyle style, ExportOptions? opt = null)
	{
		int listed;
		return Render(f, style, opt, out listed);
	}

	public static string Render(ExportFight f, ChatStyle style, ExportOptions? opt, out int listed)
	{
		switch (style)
		{
		case ChatStyle.Detailed:
			return Detailed(f, opt, out listed);
		case ChatStyle.Kills:
			return Kills(f, opt, out listed);
		case ChatStyle.Discord:
			listed = Limit(f, opt ?? new ExportOptions());
			return Discord(f, opt);
		default:
			return Compact(f, opt, out listed);
		}
	}
}
