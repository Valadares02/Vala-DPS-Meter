using System;
using System.Collections.Generic;
using AionDps.Core.Engine;

namespace AionDps.Core.Model;

public sealed class Session
{
	public sealed class PvpScore
	{
		public int Kills;

		public int Deaths;
	}

	public readonly record struct PvpEvent(long Ms, uint KillerId, string Killer, PlayerClass KillerClass, uint VictimId, string Victim, PlayerClass VictimClass);

	public int Index;

	public string Guid = System.Guid.NewGuid().ToString("N");

	public DateTimeOffset StartedUtc = DateTimeOffset.UtcNow;

	public DateTimeOffset EndedUtc;

	public uint MapId;

	public string MapName = "";

	public string SelfName = "";

	public long UnassignedHealing;

	public long DetachedDamage;

	public readonly List<UnassignedHeal> UnassignedHeals = new List<UnassignedHeal>();

	public long StartMs;

	public long EndMs;

	public IReadOnlyList<ActorRow>? ArchivedRows;

	public IReadOnlyList<ActorRow>? ArchivedPvpRows;

	public int FightCount;

	public int PvpFightCount;

	public int CurrentBattleIndex = 1;

	public long LastCombatMs;

	public bool CurrentBattleHasActivity;

	public int Kills;

	public int Deaths;

	public bool IsDuelSession;

	public uint DuelOpponentId;

	public string DuelOpponentName = "";

	public int DuelWins;

	public int DuelLosses;

	public int DuelDraws;

	public long ApGained;

	public long MaxSingleApGain;

	public long ApLost;

	public long GpGained;

	public SessionOutcome Outcome;

	public bool OutcomeAuthoritative;

	public long Kinah;

	public sealed class SessionLootItem
	{
		public uint TemplateId;

		public string Name = "";

		public byte Quality;

		public string Icon = "";

		public long Count;

		public long LastMs;

		public readonly Dictionary<string, long> ByLooter = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
	}

	public readonly Dictionary<uint, SessionLootItem> Loot = new Dictionary<uint, SessionLootItem>();

	public void RecordLoot(uint templateId, string name, byte quality, string icon, long count, long t, string looter)
	{
		if (count <= 0L)
		{
			return;
		}
		if (!Loot.TryGetValue(templateId, out SessionLootItem? entry))
		{
			entry = new SessionLootItem
			{
				TemplateId = templateId,
				Name = name,
				Quality = quality,
				Icon = icon
			};
			Loot[templateId] = entry;
		}
		entry.Count += count;
		entry.LastMs = t;
		string who = string.IsNullOrWhiteSpace(looter) ? "You" : looter;
		entry.ByLooter[who] = entry.ByLooter.GetValueOrDefault(who) + count;
	}

	public readonly Dictionary<uint, PvpScore> Score = new Dictionary<uint, PvpScore>();

	public readonly List<PvpEvent> PvpLog = new List<PvpEvent>();

	public List<Encounter> Fights { get; } = new List<Encounter>();

	public Encounter Totals { get; } = new Encounter(0, 0L);

	public Encounter PvpTotals { get; } = new Encounter(0, 0L);

	public List<(long A, long B)> ActiveSpans { get; } = new List<(long, long)>();

	public List<(long A, long B)> PvpSpans { get; } = new List<(long, long)>();

	public bool Closed => EndMs != 0;

	public long TotalDamage => Totals.TotalDamage;

	public long TotalHealing => Totals.TotalHealing;

	public void RecordUnassignedHeal(in UnassignedHeal heal)
	{
		UnassignedHealing += heal.Amount;
		if (UnassignedHeals.Count >= 1000)
		{
			UnassignedHeals.RemoveAt(0);
		}
		UnassignedHeals.Add(heal);
	}

	public void LogPvp(in PvpEvent e)
	{
		if (PvpLog.Count >= 4000)
		{
			PvpLog.RemoveAt(0);
		}
		PvpLog.Add(e);
	}

	public PvpScore ScoreOf(uint id)
	{
		if (!Score.TryGetValue(id, out PvpScore value))
		{
			value = (Score[id] = new PvpScore());
		}
		return value;
	}

	public void AddSpan(long a, long b)
	{
		AddSpan(ActiveSpans, a, b);
	}

	public void AddPvpSpan(long a, long b)
	{
		AddSpan(PvpSpans, a, b);
	}

	private static void AddSpan(List<(long A, long B)> spans, long a, long b)
	{
		if (b > a)
		{
			int i;
			for (i = 0; i < spans.Count && spans[i].B < a; i++)
			{
			}
			while (i < spans.Count && spans[i].A <= b)
			{
				a = Math.Min(a, spans[i].A);
				b = Math.Max(b, spans[i].B);
				spans.RemoveAt(i);
			}
			spans.Insert(i, (a, b));
		}
	}
}
