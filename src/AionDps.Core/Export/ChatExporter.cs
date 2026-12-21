using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AionDps.Core.Engine;
using AionDps.Core.Model;

namespace AionDps.Core.Export;

public static class ChatExporter
{
	public static string UnknownTarget => MeterMeasure.Text("UnknownTarget");

	public static ExportFight FromLive(MeterSnapshot s, ExportOptions? opt = null)
	{
		ExportFight exportFight = Build(s.EncounterTitle, s.DurationMs, s.Actors, opt);
		if (exportFight.Subset == null)
		{
			PlayerClass? classFilter = s.ClassFilter;
			if (classFilter.HasValue)
			{
				PlayerClass valueOrDefault = classFilter.GetValueOrDefault();
				exportFight.Subset = PlayerClasses.Short(valueOrDefault);
			}
		}
		exportFight.Uncertain = !s.DamageQuality.IsCertain || (exportFight.Healing && s.Actors.Any((ActorRow a) => a.EstimatedHealing > 0));
		return exportFight;
	}

	public static ExportFight FromHistory(EncounterRow h, ExportOptions? opt = null)
	{
		ExportFight exportFight = Build(h.Title, h.DurationMs, h.Actors, opt);
		exportFight.Uncertain = !h.Quality.IsCertain || (exportFight.Healing && h.Actors.Any((ActorRow a) => a.EstimatedHealing > 0));
		return exportFight;
	}

	private static ExportFight Build(string title, long durationMs, IReadOnlyList<ActorRow> rows, ExportOptions? opt)
	{
		ExportOptions exportOptions = opt ?? new ExportOptions();
		MeterMode mode = exportOptions.Mode;
		ExportFight exportFight = new ExportFight
		{
			Mode = mode,
			Title = CleanTitle(title)
		};
		PlayerClass? classFilter = exportOptions.ClassFilter;
		object subset;
		if (classFilter.HasValue)
		{
			PlayerClass valueOrDefault = classFilter.GetValueOrDefault();
			subset = PlayerClasses.Short(valueOrDefault);
		}
		else
		{
			subset = null;
		}
		exportFight.Subset = (string?)subset;
		exportFight.DurationMs = Math.Max(1L, durationMs);
		ExportFight exportFight2 = exportFight;
		long num = 0L;
		foreach (ActorRow row in rows)
		{
			if (row.Id == 4294901761u || ((exportOptions.PlayersOnly || mode == MeterMode.DamageTaken || mode == MeterMode.Cc || mode == MeterMode.CcTaken) && row.Kind == "Npc" && row.OwnerId == 0))
			{
				continue;
			}
			classFilter = exportOptions.ClassFilter;
			if (classFilter.HasValue)
			{
				PlayerClass valueOrDefault2 = classFilter.GetValueOrDefault();
				if (row.Class != valueOrDefault2)
				{
					continue;
				}
			}
			long num2 = mode switch
			{
				MeterMode.Healing => row.Healing,
				MeterMode.DamageTaken => row.DamageTaken,
				MeterMode.Cc => row.CcMs,
				MeterMode.CcTaken => row.CcTakenMs,
				_ => row.Damage,
			};
			if (num2 > 0)
			{
				num += num2;
				bool isCcMode = mode == MeterMode.Cc || mode == MeterMode.CcTaken;
				int ccCount = (mode == MeterMode.CcTaken) ? row.CcTakenCount : row.CcCount;
				int gsProcs = (mode == MeterMode.CcTaken) ? row.GodstoneCcTakenProcs : row.GodstoneCcProcs;
				exportFight2.Actors.Add(new ExportActor
				{
					Name = CleanName(row.Name),
					Damage = num2,
					Dps = ((mode == MeterMode.Damage) ? row.Dps : (isCcMode ? ccCount : MeterMeasure.Rate(num2, durationMs))),
					CritPct = ((mode == MeterMode.DamageTaken) ? row.CritTakenPct : row.CritPct),
					Class = row.Class,
					Kills = row.Kills,
					Deaths = row.Deaths,
					Race = row.Race,
					CcCount = ccCount,
					GodstoneCcProcs = gsProcs
				});
			}
		}
		exportFight2.TotalDamage = num;
		exportFight2.RaidDps = ((mode == MeterMode.Damage) ? ((double)num / ((double)exportFight2.DurationMs / 1000.0)) : MeterMeasure.Rate(num, durationMs));
		foreach (ExportActor actor in exportFight2.Actors)
		{
			actor.Share = ((num > 0) ? (100.0 * (double)actor.Damage / (double)num) : 0.0);
		}
		if (mode != MeterMode.Damage)
		{
			exportFight2.Actors.Sort((ExportActor a, ExportActor b) => b.Damage.CompareTo(a.Damage));
		}
		return exportFight2;
	}

	private static string CleanTitle(string title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return UnknownTarget;
		}
		if (title == MeterMeasure.Text("NoFightYet"))
		{
			return MeterMeasure.Text("NoFight");
		}
		if (LooksLikeRawId(title))
		{
			return UnknownTarget;
		}
		return Ascii(title, 40);
	}

	private static bool LooksLikeRawId(string s)
	{
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (s.StartsWith("npc#", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	private static string CleanName(string name)
	{
		if (!string.IsNullOrWhiteSpace(name))
		{
			return Ascii(name, 20);
		}
		return "?";
	}

	private static string Ascii(string s, int max)
	{
		StringBuilder stringBuilder = new StringBuilder(Math.Min(s.Length, max));
		foreach (char c in s)
		{
			if (stringBuilder.Length >= max)
			{
				break;
			}
			char c2 = c;
			if (c2 >= ' ' && c2 <= '~' && c2 != '[' && c2 != ']' && c2 != '|')
			{
				if (c2 == '`')
				{
					c2 = '\'';
				}
				stringBuilder.Append(c2);
			}
		}
		if (stringBuilder.Length != 0)
		{
			return stringBuilder.ToString();
		}
		return "?";
	}
}
