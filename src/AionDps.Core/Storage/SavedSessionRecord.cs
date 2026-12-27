using System;
using System.Collections.Generic;
using System.Linq;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;

namespace AionDps.Core.Storage;

public sealed class SavedSessionRecord
{
	public int SchemaVersion { get; set; } = 1;

	public string Id { get; set; } = "";

	public DateTimeOffset StartedUtc { get; set; }

	public DateTimeOffset EndedUtc { get; set; }

	public long DurationMs { get; set; }

	public uint MapId { get; set; }

	public string MapName { get; set; } = "";

	public string SelfName { get; set; } = "";

	public byte SelfRace { get; set; } = byte.MaxValue;

	public int FightCount { get; set; }

	public int PvpFightCount { get; set; }

	public int PveFightCount { get; set; }

	public long TotalDamage { get; set; }

	public long TotalHealing { get; set; }

	public long TotalDamageTaken { get; set; }

	public long TotalCcMs { get; set; }

	public long TotalCcTakenMs { get; set; }

	public int Kills { get; set; }

	public int Deaths { get; set; }

	public int FriendlyKills { get; set; }

	public int EnemyKills { get; set; }

	public bool IsDuel { get; set; }

	public string DuelOpponent { get; set; } = "";

	public int DuelWins { get; set; }

	public int DuelLosses { get; set; }

	public int DuelDraws { get; set; }

	public SessionOutcome Outcome { get; set; }

	public bool OutcomeManual { get; set; }

	public SessionOutcome GetEffectiveOutcome(double fallbackApMultiplier = PvpOutcomeDetector.DefaultApMultiplier)
	{
		if (OutcomeManual)
		{
			return Outcome;
		}
		if (Outcome != SessionOutcome.Unknown)
		{
			return Outcome;
		}
		double mult = (ApMultiplier > 0.0) ? ApMultiplier : fallbackApMultiplier;
		return PvpOutcomeDetector.Infer(MapId, ApGained, 0L, GpGained, mult);
	}

	public static bool IsCrossRaceBattlefield(uint mapId)
	{
		return mapId is 300110000u or 300210000u or 300440000u
			or 301120000u
			or 301210000u or 300590000u
			or 301220000u
			or 301310000u;
	}

	public bool IsActorFriendly(SavedActor a)
	{
		if (IsCrossRaceBattlefield(MapId) && SelfRace <= 1 && a.Race <= 1)
		{
			return a.Race == SelfRace;
		}
		return a.IsSelf || a.InParty || a.InAlliance;
	}

	public (int All, int Pvp, int Pve) GetDisplayFightCounts()
	{
		if (Fights != null && Fights.Count > 0 && Fights.Any((SavedFight f) => f.BattleIndex > 0))
		{
			int all = Fights.Select((SavedFight f) => (f.BattleIndex > 0) ? f.BattleIndex : 1).Distinct().Count();
			int pvp = Fights.Where((SavedFight f) => f.IsPvp).Select((SavedFight f) => (f.BattleIndex > 0) ? f.BattleIndex : 1).Distinct().Count();
			int pve = Fights.Where((SavedFight f) => !f.IsPvp).Select((SavedFight f) => (f.BattleIndex > 0) ? f.BattleIndex : 1).Distinct().Count();
			return (all, pvp, pve);
		}
		int rawAll = Math.Max(FightCount, Fights?.Count ?? 0);
		int rawPvp = Math.Max(PvpFightCount, Fights?.Count((SavedFight f) => f.IsPvp) ?? 0);
		int rawPve = Math.Max(PveFightCount, Fights?.Count((SavedFight f) => !f.IsPvp) ?? 0);
		return (rawAll, rawPvp, rawPve);
	}

	public (int Friendly, int Enemy) GetTeamKills()
	{
		if (IsDuel && (DuelWins > 0 || DuelLosses > 0))
		{
			return (DuelWins, DuelLosses);
		}
		if (Actors.Count > 0 && IsCrossRaceBattlefield(MapId) && SelfRace <= 1)
		{
			int f = 0;
			int e = 0;
			foreach (SavedActor a in Actors)
			{
				if (a.Kills <= 0)
				{
					continue;
				}
				if (IsActorFriendly(a))
				{
					f += a.Kills;
				}
				else
				{
					e += a.Kills;
				}
			}
			if (f > 0 || e > 0)
			{
				return (f, e);
			}
		}
		if (FriendlyKills > 0 || EnemyKills > 0)
		{
			return (FriendlyKills, EnemyKills);
		}
		int friendly = 0;
		int enemy = 0;
		foreach (SavedActor a in Actors)
		{
			if (a.Kills <= 0)
			{
				continue;
			}
			if (IsActorFriendly(a))
			{
				friendly += a.Kills;
			}
			else
			{
				enemy += a.Kills;
			}
		}
		return (friendly, enemy);
	}

	public long ApGained { get; set; }

	public long ApLost { get; set; }

	public long GpGained { get; set; }

	public double ApMultiplier { get; set; }

	public long Kinah { get; set; }

	public List<SavedLootItem> Loot { get; set; } = new List<SavedLootItem>();

	public List<string> PlayerNames { get; set; } = new List<string>();

	public List<SavedActor> Actors { get; set; } = new List<SavedActor>();

	public List<SavedFight> Fights { get; set; } = new List<SavedFight>();

	public SavedChartData? Chart { get; set; }

	public SavedChartData? ResolveChartData(int? fightIndex, int? battleIndex, SessionContentFilter contentFilter, MeterSnapshot snap, out bool isLegacy, out bool isLegacyTruncated)
	{
		isLegacy = false;
		isLegacyTruncated = false;

		if (battleIndex.HasValue)
		{
			IEnumerable<SavedFight> q = Fights.Where((SavedFight f) => ((f.BattleIndex > 0) ? f.BattleIndex : 1) == battleIndex.Value);
			if (contentFilter == SessionContentFilter.Pvp)
			{
				q = q.Where((SavedFight f) => f.IsPvp);
			}
			else if (contentFilter == SessionContentFilter.Pve)
			{
				q = q.Where((SavedFight f) => !f.IsPvp);
			}
			List<SavedFight> matchingBattle = q.ToList();
			SavedChartData? merged = SavedChartData.MergeFights(matchingBattle);
			if (merged != null)
			{
				return merged;
			}
			isLegacy = true;
			return SavedChartData.SynthesizeFromLegacyFights(matchingBattle, out isLegacyTruncated)
				?? SavedChartData.SynthesizeFromLegacy(snap, out isLegacyTruncated);
		}

		if (fightIndex.HasValue)
		{
			SavedFight? fight = Fights.FirstOrDefault((SavedFight f) => f.Index == fightIndex.Value);
			if (fight?.Chart != null && fight.Chart.HasAnySeries)
			{
				return fight.Chart;
			}
			isLegacy = true;
			return SavedChartData.SynthesizeFromLegacy(snap, out isLegacyTruncated);
		}

		if (contentFilter != SessionContentFilter.All && contentFilter != SessionContentFilter.Duel)
		{
			bool wantPvp = contentFilter == SessionContentFilter.Pvp;
			bool isHomogeneous = wantPvp
				? (PveFightCount == 0 && (PvpFightCount > 0 || Kills > 0))
				: (PvpFightCount == 0 && Kills == 0);
			if (isHomogeneous && Chart != null && Chart.HasAnySeries)
			{
				return Chart;
			}
			List<SavedFight> matching = Fights.Where((SavedFight f) => f.IsPvp == wantPvp).ToList();
			SavedChartData? merged = SavedChartData.MergeFights(matching);
			if (merged != null)
			{
				return merged;
			}
			isLegacy = true;
			return SavedChartData.SynthesizeFromLegacyFights(matching, out isLegacyTruncated)
				?? SavedChartData.SynthesizeFromLegacy(snap, out isLegacyTruncated);
		}

		if (Chart != null && Chart.HasAnySeries)
		{
			return Chart;
		}
		SavedChartData? mergedAll = SavedChartData.MergeFights(Fights);
		if (mergedAll != null)
		{
			return mergedAll;
		}
		isLegacy = true;
		return SavedChartData.SynthesizeFromLegacy(snap, out isLegacyTruncated);
	}

	public MeterSnapshot ToSnapshot(int? fightIndex = null, SessionContentFilter contentFilter = SessionContentFilter.All)
	{
		if (fightIndex.HasValue)
		{
			SavedFight? fight = Fights.FirstOrDefault((SavedFight f) => f.Index == fightIndex.Value);
			if (fight != null)
			{
				long dur = Math.Max(1L, fight.DurationMs);
				List<ActorRow> rows = fight.Actors.Select((SavedActor a) => SanitizeTeamFlags(a.ToActorRow(dur))).ToList();
				return new MeterSnapshot
				{
					EncounterIndex = fight.Index,
					EncounterTitle = fight.Title,
					DurationMs = dur,
					TotalDamage = fight.TotalDamage,
					TotalHealing = fight.TotalHealing,
					TotalDamageTaken = fight.TotalDamageTaken,
					TotalCcMs = fight.TotalCcMs,
					TotalCcTakenMs = fight.TotalCcTakenMs,
					RaidDps = (double)fight.TotalDamage * 1000.0 / (double)dur,
					Actors = rows,
					MapId = MapId,
					SelfName = SelfName,
					SelfRace = SelfRace
				};
			}
		}
		if (contentFilter != SessionContentFilter.All && contentFilter != SessionContentFilter.Duel)
		{
			bool wantPvp = contentFilter == SessionContentFilter.Pvp;
			bool isHomogeneous = wantPvp
				? (PveFightCount == 0 && (PvpFightCount > 0 || Kills > 0))
				: (PvpFightCount == 0 && Kills == 0);
			if (!isHomogeneous)
			{
				return BuildFilteredSnapshot(wantPvp);
			}
		}
		long sessionDur = Math.Max(1L, DurationMs);
		List<ActorRow> sessionRows = Actors.Select((SavedActor a) => SanitizeTeamFlags(a.ToActorRow(sessionDur))).ToList();
		if (Fights.Count > 0 && sessionRows.All((ActorRow r) => r.Timeline.Count == 0 && r.TakenTimeline.Count == 0))
		{
			Dictionary<uint, (List<TimelineRow> Tl, bool TlTrunc, List<TimelineRow> TakenTl, bool TakenTrunc)> backfill = new Dictionary<uint, (List<TimelineRow>, bool, List<TimelineRow>, bool)>();
			for (int fi = Fights.Count - 1; fi >= 0; fi--)
			{
				SavedFight f = Fights[fi];
				if (contentFilter == SessionContentFilter.Pvp && !f.IsPvp)
				{
					continue;
				}
				if (contentFilter == SessionContentFilter.Pve && f.IsPvp)
				{
					continue;
				}
				foreach (SavedActor fa in f.Actors)
				{
					if (fa.Timeline.Count == 0 && fa.TakenTimeline.Count == 0)
					{
						continue;
					}
					if (!backfill.TryGetValue(fa.Id, out var acc))
					{
						acc = (new List<TimelineRow>(), false, new List<TimelineRow>(), false);
					}
					if (fa.TimelineTruncated)
					{
						acc.TlTrunc = true;
					}
					foreach (SavedTimelineRow t in fa.Timeline)
					{
						if (acc.Tl.Count < 6000)
						{
							acc.Tl.Add(t.ToTimelineRow());
						}
						else
						{
							acc.TlTrunc = true;
						}
					}
					if (fa.TakenTimelineTruncated)
					{
						acc.TakenTrunc = true;
					}
					foreach (SavedTimelineRow t in fa.TakenTimeline)
					{
						if (acc.TakenTl.Count < 6000)
						{
							acc.TakenTl.Add(t.ToTimelineRow());
						}
						else
						{
							acc.TakenTrunc = true;
						}
					}
					backfill[fa.Id] = acc;
				}
			}
			foreach (ActorRow sr in sessionRows)
			{
				if (backfill.TryGetValue(sr.Id, out var acc))
				{
					sr.Timeline = acc.Tl;
					sr.TimelineTruncated = acc.TlTrunc;
					sr.TakenTimeline = acc.TakenTl;
					sr.TakenTimelineTruncated = acc.TakenTrunc;
				}
			}
		}
		string title = string.IsNullOrWhiteSpace(MapName) ? "Session" : MapName;
		return new MeterSnapshot
		{
			EncounterIndex = (contentFilter == SessionContentFilter.Pvp) ? (-2) : (-1),
			EncounterTitle = title,
			DurationMs = sessionDur,
			TotalDamage = TotalDamage,
			TotalHealing = TotalHealing,
			TotalDamageTaken = TotalDamageTaken,
			TotalCcMs = TotalCcMs,
			TotalCcTakenMs = TotalCcTakenMs,
			RaidDps = (double)TotalDamage * 1000.0 / (double)sessionDur,
			Actors = sessionRows,
			MapId = MapId,
			SelfName = SelfName,
			SelfRace = SelfRace,
			SessionKills = (contentFilter == SessionContentFilter.Pve) ? 0 : Kills,
			SessionDeaths = (contentFilter == SessionContentFilter.Pve) ? 0 : Deaths
		};
	}

	public MeterSnapshot ToBattleSnapshot(int battleIndex, SessionContentFilter contentFilter = SessionContentFilter.All)
	{
		string baseTitle = $"Fight {battleIndex}";
		IEnumerable<SavedFight> q = Fights.Where((SavedFight f) => ((f.BattleIndex > 0) ? f.BattleIndex : 1) == battleIndex);
		if (contentFilter == SessionContentFilter.Pvp)
		{
			q = q.Where((SavedFight f) => f.IsPvp);
		}
		else if (contentFilter == SessionContentFilter.Pve)
		{
			q = q.Where((SavedFight f) => !f.IsPvp);
		}
		List<SavedFight> matching = q.ToList();
		return BuildMergedFightsSnapshot(matching, baseTitle, contentFilter == SessionContentFilter.Pvp);
	}

	private ActorRow SanitizeTeamFlags(ActorRow row)
	{
		if (IsCrossRaceBattlefield(MapId) && SelfRace <= 1 && row.Race <= 1)
		{
			if (row.Race != SelfRace)
			{
				row.InParty = false;
				row.InAlliance = false;
			}
			else
			{
				row.InAlliance = true;
			}
		}
		return row;
	}

	private MeterSnapshot BuildFilteredSnapshot(bool wantPvp)
	{
		string baseTitle = string.IsNullOrWhiteSpace(MapName) ? "Session" : MapName;
		List<SavedFight> matching = Fights.Where((SavedFight f) => f.IsPvp == wantPvp).ToList();
		return BuildMergedFightsSnapshot(matching, baseTitle, wantPvp);
	}

	private MeterSnapshot BuildMergedFightsSnapshot(List<SavedFight> matching, string baseTitle, bool wantPvp)
	{
		if (matching.Count == 0)
		{
			return new MeterSnapshot
			{
				EncounterIndex = wantPvp ? (-2) : (-1),
				EncounterTitle = baseTitle,
				DurationMs = 1L,
				MapId = MapId,
				SelfName = SelfName,
				SelfRace = SelfRace,
				SessionKills = wantPvp ? Kills : 0,
				SessionDeaths = wantPvp ? Deaths : 0
			};
		}
		long sumDur = 0L;
		foreach (SavedFight f in matching)
		{
			sumDur += Math.Max(1L, f.DurationMs);
		}
		long dur = (DurationMs > 0) ? Math.Max(1L, Math.Min(sumDur, DurationMs)) : Math.Max(1L, sumDur);
		double durSec = (double)dur / 1000.0;

		Dictionary<uint, (int Kills, int Deaths)>? pvpScores = null;
		if (wantPvp)
		{
			pvpScores = new Dictionary<uint, (int, int)>();
			foreach (SavedActor a in Actors)
			{
				if (a.Kills > 0 || a.Deaths > 0)
				{
					pvpScores[a.Id] = (a.Kills, a.Deaths);
				}
			}
		}

		long baseStartOffset = long.MaxValue;
		foreach (SavedFight f in matching)
		{
			if (f.StartOffsetMs < baseStartOffset)
			{
				baseStartOffset = f.StartOffsetMs;
			}
		}
		if (baseStartOffset == long.MaxValue)
		{
			baseStartOffset = 0L;
		}
		Dictionary<uint, ActorMergeAcc> actors = new Dictionary<uint, ActorMergeAcc>();
		foreach (SavedFight fight in matching)
		{
			int fightShiftMs = (int)Math.Clamp(fight.StartOffsetMs - baseStartOffset, 0L, int.MaxValue);
			foreach (SavedActor a in fight.Actors)
			{
				if (!actors.TryGetValue(a.Id, out ActorMergeAcc? acc))
				{
					acc = new ActorMergeAcc(a);
					actors[a.Id] = acc;
				}
				acc.Fold(a, fightShiftMs);
			}
		}

		List<ActorRow> rows = new List<ActorRow>(actors.Count);
		long totalDamage = 0L;
		long totalHealing = 0L;
		long totalTaken = 0L;
		long totalCcMs = 0L;
		long totalCcTakenMs = 0L;
		foreach (ActorMergeAcc acc in actors.Values)
		{
			int k = 0;
			int d = 0;
			if (wantPvp && pvpScores != null && pvpScores.TryGetValue(acc.Id, out var sc))
			{
				k = sc.Kills;
				d = sc.Deaths;
			}
			else if (wantPvp)
			{
				k = acc.Kills;
				d = acc.Deaths;
			}
			ActorRow row = SanitizeTeamFlags(acc.ToActorRow(durSec, k, d));
			rows.Add(row);
			totalDamage += row.Damage;
			if (row.Kind != "Npc" || row.OwnerId != 0)
			{
				totalHealing += row.Healing;
				totalTaken += row.DamageTaken;
				totalCcMs += row.CcMs;
				totalCcTakenMs += row.CcTakenMs;
			}
		}
		rows.Sort((ActorRow x, ActorRow y) =>
		{
			int cmp = y.Damage.CompareTo(x.Damage);
			return (cmp != 0) ? cmp : x.Id.CompareTo(y.Id);
		});
		return new MeterSnapshot
		{
			EncounterIndex = wantPvp ? (-2) : (-1),
			EncounterTitle = baseTitle,
			DurationMs = dur,
			TotalDamage = totalDamage,
			TotalHealing = totalHealing,
			TotalDamageTaken = totalTaken,
			TotalCcMs = totalCcMs,
			TotalCcTakenMs = totalCcTakenMs,
			RaidDps = (double)totalDamage / durSec,
			Actors = rows,
			MapId = MapId,
			SelfName = SelfName,
			SelfRace = SelfRace,
			SessionKills = wantPvp ? Kills : 0,
			SessionDeaths = wantPvp ? Deaths : 0
		};
	}

	private sealed class ActorMergeAcc
	{
		public uint Id;
		public string Name;
		public string Kind;
		public PlayerClass Class;
		public ushort Level;
		public long Damage;
		public long EstimatedDamage;
		public long Healing;
		public long EstimatedHealing;
		public long DamageTaken;
		public long CcMs;
		public int CcCount;
		public int GodstoneCcProcs;
		public long GodstoneCcMs;
		public long CcTakenMs;
		public int CcTakenCount;
		public int GodstoneCcTakenProcs;
		public long GodstoneCcTakenMs;
		public int Hits;
		public int HitsTaken;
		public double CritHits;
		public double CritTakenHits;
		public int Avoided;
		public int AvoidedTaken;
		public int MaxHit;
		public int MaxHitTaken;
		public int Kills;
		public int Deaths;
		public uint OwnerId;
		public bool IsSelf;
		public bool InParty;
		public bool InAlliance;
		public byte Race;
		public long ActiveMs;
		public Dictionary<(ushort, string), SkillMergeAcc> Skills = new Dictionary<(ushort, string), SkillMergeAcc>();
		public Dictionary<ushort, SkillMergeAcc> TakenSkills = new Dictionary<ushort, SkillMergeAcc>();
		public Dictionary<ushort, SkillMergeAcc> CcSkills = new Dictionary<ushort, SkillMergeAcc>();
		public Dictionary<ushort, SkillMergeAcc> CcTakenSkills = new Dictionary<ushort, SkillMergeAcc>();
		public Dictionary<uint, CounterpartMergeAcc> DamageTargets = new Dictionary<uint, CounterpartMergeAcc>();
		public Dictionary<uint, CounterpartMergeAcc> DamageSources = new Dictionary<uint, CounterpartMergeAcc>();
		public Dictionary<uint, CounterpartMergeAcc> HealTargets = new Dictionary<uint, CounterpartMergeAcc>();
		public Dictionary<uint, CounterpartMergeAcc> CcTargets = new Dictionary<uint, CounterpartMergeAcc>();
		public Dictionary<uint, CounterpartMergeAcc> CcSources = new Dictionary<uint, CounterpartMergeAcc>();
		public List<TimelineRow> Timeline = new List<TimelineRow>();
		public List<TimelineRow> TakenTimeline = new List<TimelineRow>();
		public List<TimelineRow> HealTimeline = new List<TimelineRow>();
		public List<TimelineRow> CcTimeline = new List<TimelineRow>();
		public List<TimelineRow> CcTakenTimeline = new List<TimelineRow>();
		public bool TimelineTruncated;
		public bool TakenTimelineTruncated;
		public bool HealTimelineTruncated;
		public bool CcTimelineTruncated;
		public bool CcTakenTimelineTruncated;

		public ActorMergeAcc(SavedActor a)
		{
			Id = a.Id;
			Name = a.Name;
			Kind = a.Kind;
			Class = a.Class;
			Level = a.Level;
			OwnerId = a.OwnerId;
			IsSelf = a.IsSelf;
			InParty = a.InParty;
			InAlliance = a.InAlliance;
			Race = a.Race;
		}

		public void Fold(SavedActor a, int timeShiftMs = 0)
		{
			if (string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(a.Name))
			{
				Name = a.Name;
			}
			if (Class == PlayerClass.Unknown && a.Class != PlayerClass.Unknown)
			{
				Class = a.Class;
			}
			if (a.Level > Level)
			{
				Level = a.Level;
			}
			if (Race == byte.MaxValue && a.Race != byte.MaxValue)
			{
				Race = a.Race;
			}
			if (a.ActiveMs > ActiveMs)
			{
				ActiveMs = a.ActiveMs;
			}
			if (OwnerId == 0 && a.OwnerId != 0)
			{
				OwnerId = a.OwnerId;
			}
			IsSelf |= a.IsSelf;
			InParty |= a.InParty;
			InAlliance |= a.InAlliance;
			Damage += a.Damage;
			EstimatedDamage += a.EstimatedDamage;
			Healing += a.Healing;
			EstimatedHealing += a.EstimatedHealing;
			DamageTaken += a.DamageTaken;
			CcMs += a.CcMs;
			CcCount += a.CcCount;
			GodstoneCcProcs += a.GodstoneCcProcs;
			GodstoneCcMs += a.GodstoneCcMs;
			CcTakenMs += a.CcTakenMs;
			CcTakenCount += a.CcTakenCount;
			GodstoneCcTakenProcs += a.GodstoneCcTakenProcs;
			GodstoneCcTakenMs += a.GodstoneCcTakenMs;
			Hits += a.Hits;
			HitsTaken += a.HitsTaken;
			CritHits += (double)a.Hits * a.CritPct / 100.0;
			CritTakenHits += (double)a.HitsTaken * a.CritTakenPct / 100.0;
			Avoided += a.Avoided;
			AvoidedTaken += a.AvoidedTaken;
			if (a.MaxHit > MaxHit)
			{
				MaxHit = a.MaxHit;
			}
			if (a.MaxHitTaken > MaxHitTaken)
			{
				MaxHitTaken = a.MaxHitTaken;
			}
			Kills += a.Kills;
			Deaths += a.Deaths;
			foreach (SavedSkill s in a.Skills)
			{
				(ushort, string) key = (s.Id, s.PetName ?? "");
				if (!Skills.TryGetValue(key, out SkillMergeAcc? sk))
				{
					sk = new SkillMergeAcc(s);
					Skills[key] = sk;
				}
				sk.Fold(s);
			}
			foreach (SavedSkill s in a.TakenSkills)
			{
				if (!TakenSkills.TryGetValue(s.Id, out SkillMergeAcc? sk))
				{
					sk = new SkillMergeAcc(s);
					TakenSkills[s.Id] = sk;
				}
				sk.Fold(s);
			}
			foreach (SavedSkill s in a.CcSkills)
			{
				if (!CcSkills.TryGetValue(s.Id, out SkillMergeAcc? sk))
				{
					sk = new SkillMergeAcc(s);
					CcSkills[s.Id] = sk;
				}
				sk.Fold(s);
			}
			foreach (SavedSkill s in a.CcTakenSkills)
			{
				if (!CcTakenSkills.TryGetValue(s.Id, out SkillMergeAcc? sk))
				{
					sk = new SkillMergeAcc(s);
					CcTakenSkills[s.Id] = sk;
				}
				sk.Fold(s);
			}
			FoldCounterparts(DamageTargets, a.DamageTargets);
			FoldCounterparts(DamageSources, a.DamageSources);
			FoldCounterparts(HealTargets, a.HealTargets);
			FoldCounterparts(CcTargets, a.CcTargets);
			FoldCounterparts(CcSources, a.CcSources);
			if (a.TimelineTruncated)
			{
				TimelineTruncated = true;
			}
			if (a.TakenTimelineTruncated)
			{
				TakenTimelineTruncated = true;
			}
			if (a.HealTimelineTruncated)
			{
				HealTimelineTruncated = true;
			}
			if (a.CcTimelineTruncated)
			{
				CcTimelineTruncated = true;
			}
			if (a.CcTakenTimelineTruncated)
			{
				CcTakenTimelineTruncated = true;
			}
			FoldTimeline(Timeline, a.Timeline, timeShiftMs, ref TimelineTruncated);
			FoldTimeline(TakenTimeline, a.TakenTimeline, timeShiftMs, ref TakenTimelineTruncated);
			FoldTimeline(HealTimeline, a.HealTimeline, timeShiftMs, ref HealTimelineTruncated);
			FoldTimeline(CcTimeline, a.CcTimeline, timeShiftMs, ref CcTimelineTruncated);
			FoldTimeline(CcTakenTimeline, a.CcTakenTimeline, timeShiftMs, ref CcTakenTimelineTruncated);
		}

		private static void FoldTimeline(List<TimelineRow> dest, List<SavedTimelineRow>? src, int shiftMs, ref bool trunc)
		{
			if (src == null)
			{
				return;
			}
			foreach (SavedTimelineRow t in src)
			{
				if (dest.Count < 6000)
				{
					TimelineRow row = t.ToTimelineRow();
					if (shiftMs > 0)
					{
						row.OffsetMs += shiftMs;
						row.Time = Num.Offset(row.OffsetMs);
					}
					dest.Add(row);
				}
				else
				{
					trunc = true;
				}
			}
		}

		private static void FoldCounterparts(Dictionary<uint, CounterpartMergeAcc> dest, List<SavedCounterpart> src)
		{
			foreach (SavedCounterpart cp in src)
			{
				if (!dest.TryGetValue(cp.Id, out CounterpartMergeAcc? acc))
				{
					acc = new CounterpartMergeAcc(cp);
					dest[cp.Id] = acc;
				}
				acc.Fold(cp);
			}
		}

		public ActorRow ToActorRow(double durSec, int kills, int deaths)
		{
			List<SkillRow> skills = Skills.Values.Select((SkillMergeAcc s) => s.ToSkillRow()).ToList();
			skills.Sort((SkillRow x, SkillRow y) =>
			{
				int c = y.Damage.CompareTo(x.Damage);
				return (c != 0) ? c : y.Healing.CompareTo(x.Healing);
			});
			List<SkillRow> taken = TakenSkills.Values.Select((SkillMergeAcc s) => s.ToSkillRow()).ToList();
			taken.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
			List<SkillRow> ccSkills = CcSkills.Values.Select((SkillMergeAcc s) => s.ToSkillRow()).ToList();
			ccSkills.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
			List<SkillRow> ccTakenSkills = CcTakenSkills.Values.Select((SkillMergeAcc s) => s.ToSkillRow()).ToList();
			ccTakenSkills.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
			List<CounterpartRow> dmgTargets = DamageTargets.Values.Select((CounterpartMergeAcc c) => c.ToCounterpartRow()).OrderByDescending((CounterpartRow c) => c.Amount).ToList();
			List<CounterpartRow> dmgSources = DamageSources.Values.Select((CounterpartMergeAcc c) => c.ToCounterpartRow()).OrderByDescending((CounterpartRow c) => c.Amount).ToList();
			List<CounterpartRow> healTargets = HealTargets.Values.Select((CounterpartMergeAcc c) => c.ToCounterpartRow()).OrderByDescending((CounterpartRow c) => c.Amount).ToList();
			List<CounterpartRow> ccTargets = CcTargets.Values.Select((CounterpartMergeAcc c) => c.ToCounterpartRow()).OrderByDescending((CounterpartRow c) => c.Amount).ToList();
			List<CounterpartRow> ccSources = CcSources.Values.Select((CounterpartMergeAcc c) => c.ToCounterpartRow()).OrderByDescending((CounterpartRow c) => c.Amount).ToList();
			Timeline.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
			TakenTimeline.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
			HealTimeline.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
			CcTimeline.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
			CcTakenTimeline.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
			return new ActorRow
			{
				Id = Id,
				Name = Name,
				Kind = Kind,
				Class = Class,
				Level = Level,
				Damage = Damage,
				EstimatedDamage = EstimatedDamage,
				Healing = Healing,
				EstimatedHealing = EstimatedHealing,
				DamageTaken = DamageTaken,
				CcMs = CcMs,
				CcCount = CcCount,
				GodstoneCcProcs = GodstoneCcProcs,
				GodstoneCcMs = GodstoneCcMs,
				CcTakenMs = CcTakenMs,
				CcTakenCount = CcTakenCount,
				GodstoneCcTakenProcs = GodstoneCcTakenProcs,
				GodstoneCcTakenMs = GodstoneCcTakenMs,
				Dps = (double)Damage / durSec,
				Hits = Hits,
				HitsTaken = HitsTaken,
				CritPct = (Hits > 0) ? (100.0 * CritHits / (double)Hits) : 0.0,
				CritTakenPct = (HitsTaken > 0) ? (100.0 * CritTakenHits / (double)HitsTaken) : 0.0,
				Avoided = Avoided,
				AvoidedTaken = AvoidedTaken,
				MaxHit = MaxHit,
				MaxHitTaken = MaxHitTaken,
				Kills = kills,
				Deaths = deaths,
				OwnerId = OwnerId,
				IsSelf = IsSelf,
				InParty = InParty,
				InAlliance = InAlliance,
				Race = Race,
				Skills = skills,
				TakenSkills = taken,
				CcSkills = ccSkills,
				CcTakenSkills = ccTakenSkills,
				DamageTargets = dmgTargets,
				DamageSources = dmgSources,
				HealTargets = healTargets,
				CcTargets = ccTargets,
				CcSources = ccSources,
				Timeline = Timeline,
				TimelineTruncated = TimelineTruncated,
				TakenTimeline = TakenTimeline,
				TakenTimelineTruncated = TakenTimelineTruncated,
				HealTimeline = HealTimeline,
				HealTimelineTruncated = HealTimelineTruncated,
				CcTimeline = CcTimeline,
				CcTimelineTruncated = CcTimelineTruncated,
				CcTakenTimeline = CcTakenTimeline,
				CcTakenTimelineTruncated = CcTakenTimelineTruncated
			};
		}
	}

	private sealed class CounterpartMergeAcc
	{
		public uint Id;
		public string Name;
		public string Kind;
		public PlayerClass Class;
		public bool IsSelf;
		public bool InParty;
		public bool InAlliance;
		public byte Race;
		public long ActiveMs;
		public long Amount;
		public int Hits;
		public double CritHits;
		public int MaxHit;
		public int Avoided;
		public int Dodged;
		public int Parried;
		public int Blocked;
		public int Resisted;
		public int GodstoneProcs;
		public Dictionary<(ushort, string), SkillMergeAcc> Skills = new Dictionary<(ushort, string), SkillMergeAcc>();

		public CounterpartMergeAcc(SavedCounterpart c)
		{
			Id = c.Id;
			Name = c.Name;
			Kind = c.Kind;
			Class = c.Class;
			IsSelf = c.IsSelf;
			InParty = c.InParty;
			InAlliance = c.InAlliance;
			Race = c.Race;
		}

		public void Fold(SavedCounterpart c)
		{
			if (string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(c.Name))
			{
				Name = c.Name;
			}
			if (Class == PlayerClass.Unknown && c.Class != PlayerClass.Unknown)
			{
				Class = c.Class;
			}
			if (Race == byte.MaxValue && c.Race != byte.MaxValue)
			{
				Race = c.Race;
			}
			IsSelf |= c.IsSelf;
			InParty |= c.InParty;
			InAlliance |= c.InAlliance;
			Amount += c.Amount;
			Hits += c.Hits;
			CritHits += (double)c.Hits * c.CritPct / 100.0;
			Avoided += c.Avoided;
			Dodged += c.Dodged;
			Parried += c.Parried;
			Blocked += c.Blocked;
			Resisted += c.Resisted;
			GodstoneProcs += c.GodstoneProcs;
			if (c.MaxHit > MaxHit)
			{
				MaxHit = c.MaxHit;
			}
			foreach (SavedSkill s in c.Skills)
			{
				(ushort, string) key = (s.Id, s.PetName ?? "");
				if (!Skills.TryGetValue(key, out SkillMergeAcc? sk))
				{
					sk = new SkillMergeAcc(s);
					Skills[key] = sk;
				}
				sk.Fold(s);
			}
		}

		public CounterpartRow ToCounterpartRow()
		{
			List<SkillRow> skills = Skills.Values.Select((SkillMergeAcc s) => s.ToSkillRow()).ToList();
			skills.Sort((SkillRow x, SkillRow y) => (y.Damage + y.Healing).CompareTo(x.Damage + x.Healing));
			return new CounterpartRow
			{
				Id = Id,
				Name = Name,
				Kind = Kind,
				Class = Class,
				IsSelf = IsSelf,
				InParty = InParty,
				InAlliance = InAlliance,
				Race = Race,
				Amount = Amount,
				Hits = Hits,
				CritPct = (Hits > 0) ? (100.0 * CritHits / (double)Hits) : 0.0,
				MaxHit = MaxHit,
				Avoided = Avoided,
				Dodged = Dodged,
				Parried = Parried,
				Blocked = Blocked,
				Resisted = Resisted,
				GodstoneProcs = GodstoneProcs,
				Skills = skills
			};
		}
	}

	private sealed class SkillMergeAcc
	{
		public ushort Id;
		public string Name;
		public string PetName;
		public string IconName;
		public long Damage;
		public long EstimatedDamage;
		public long Healing;
		public int Hits;
		public double CritHits;
		public int Avoided;
		public int Dodged;
		public int Parried;
		public int Blocked;
		public int Resisted;
		public int MaxHit;
		public CcCategory CcCategory;
		public bool IsGodstone;

		public SkillMergeAcc(SavedSkill s)
		{
			Id = s.Id;
			Name = s.Name;
			PetName = s.PetName;
			IconName = s.IconName;
			CcCategory = s.CcCategory;
			IsGodstone = s.IsGodstone;
		}

		public void Fold(SavedSkill s)
		{
			if (string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(s.Name))
			{
				Name = s.Name;
			}
			if (string.IsNullOrWhiteSpace(IconName) && !string.IsNullOrWhiteSpace(s.IconName))
			{
				IconName = s.IconName;
			}
			Damage += s.Damage;
			EstimatedDamage += s.EstimatedDamage;
			Healing += s.Healing;
			Hits += s.Hits;
			CritHits += (double)s.Hits * s.CritPct / 100.0;
			Avoided += s.Avoided;
			Dodged += s.Dodged;
			Parried += s.Parried;
			Blocked += s.Blocked;
			Resisted += s.Resisted;
			if (s.MaxHit > MaxHit)
			{
				MaxHit = s.MaxHit;
			}
			if (CcCategory == CcCategory.None && s.CcCategory != CcCategory.None)
			{
				CcCategory = s.CcCategory;
			}
			IsGodstone |= s.IsGodstone;
		}

		public SkillRow ToSkillRow()
		{
			return new SkillRow
			{
				Id = Id,
				Name = Name,
				PetName = PetName,
				IconName = IconName,
				Damage = Damage,
				EstimatedDamage = EstimatedDamage,
				Healing = Healing,
				Hits = Hits,
				Avoided = Avoided,
				Dodged = Dodged,
				Parried = Parried,
				Blocked = Blocked,
				Resisted = Resisted,
				CritPct = (Hits > 0) ? (100.0 * CritHits / (double)Hits) : 0.0,
				MaxHit = MaxHit,
				CcCategory = CcCategory,
				IsGodstone = IsGodstone
			};
		}
	}
}

public sealed class SavedFight
{
	public int Index { get; set; }

	public int BattleIndex { get; set; }

	public string Title { get; set; } = "";

	public bool IsPvp { get; set; }

	public bool IsBoss { get; set; }

	public uint TargetTemplateId { get; set; }

	public long StartOffsetMs { get; set; }

	public long DurationMs { get; set; }

	public long TotalDamage { get; set; }

	public long TotalHealing { get; set; }

	public long TotalDamageTaken { get; set; }

	public long TotalCcMs { get; set; }

	public long TotalCcTakenMs { get; set; }

	public List<SavedActor> Actors { get; set; } = new List<SavedActor>();

	public SavedChartData? Chart { get; set; }
}

public sealed class SavedActor
{
	public uint Id { get; set; }

	public string Name { get; set; } = "";

	public string Kind { get; set; } = "";

	public PlayerClass Class { get; set; } = PlayerClass.Unknown;

	public ushort Level { get; set; }

	public long Damage { get; set; }

	public long ActiveMs { get; set; }

	public long EstimatedDamage { get; set; }

	public long Healing { get; set; }

	public long EstimatedHealing { get; set; }

	public long DamageTaken { get; set; }

	public long CcMs { get; set; }

	public int CcCount { get; set; }

	public int GodstoneCcProcs { get; set; }

	public long GodstoneCcMs { get; set; }

	public long CcTakenMs { get; set; }

	public int CcTakenCount { get; set; }

	public int GodstoneCcTakenProcs { get; set; }

	public long GodstoneCcTakenMs { get; set; }

	public int Hits { get; set; }

	public int HitsTaken { get; set; }

	public double CritPct { get; set; }

	public double CritTakenPct { get; set; }

	public int Avoided { get; set; }

	public int AvoidedTaken { get; set; }

	public int MaxHit { get; set; }

	public int MaxHitTaken { get; set; }

	public int Kills { get; set; }

	public int Deaths { get; set; }

	public bool IsDuel { get; set; }

	public string DuelOpponent { get; set; } = "";

	public int DuelWins { get; set; }

	public int DuelLosses { get; set; }

	public int DuelDraws { get; set; }

	public uint OwnerId { get; set; }

	public bool IsSelf { get; set; }

	public bool InParty { get; set; }

	public bool InAlliance { get; set; }

	public byte Race { get; set; } = byte.MaxValue;

	public List<SavedSkill> Skills { get; set; } = new List<SavedSkill>();

	public List<SavedSkill> TakenSkills { get; set; } = new List<SavedSkill>();

	public List<SavedSkill> CcSkills { get; set; } = new List<SavedSkill>();

	public List<SavedSkill> CcTakenSkills { get; set; } = new List<SavedSkill>();

	public List<SavedCounterpart> DamageTargets { get; set; } = new List<SavedCounterpart>();

	public List<SavedCounterpart> DamageSources { get; set; } = new List<SavedCounterpart>();

	public List<SavedCounterpart> HealTargets { get; set; } = new List<SavedCounterpart>();

	public List<SavedCounterpart> CcTargets { get; set; } = new List<SavedCounterpart>();

	public List<SavedCounterpart> CcSources { get; set; } = new List<SavedCounterpart>();

	public List<SavedTimelineRow> Timeline { get; set; } = new List<SavedTimelineRow>();

	public bool TimelineTruncated { get; set; }

	public List<SavedTimelineRow> TakenTimeline { get; set; } = new List<SavedTimelineRow>();

	public bool TakenTimelineTruncated { get; set; }

	public List<SavedTimelineRow> HealTimeline { get; set; } = new List<SavedTimelineRow>();

	public bool HealTimelineTruncated { get; set; }

	public List<SavedTimelineRow> CcTimeline { get; set; } = new List<SavedTimelineRow>();

	public bool CcTimelineTruncated { get; set; }

	public List<SavedTimelineRow> CcTakenTimeline { get; set; } = new List<SavedTimelineRow>();

	public bool CcTakenTimelineTruncated { get; set; }

	public static SavedActor FromActorRow(ActorRow a, int maxSkills = 24)
	{
		int maxCounterparts = (maxSkills >= 20) ? 40 : 20;
		int maxCpSkills = (maxSkills >= 20) ? 16 : 12;
		int maxTimeline = (maxSkills >= 20) ? 6000 : 4000;
		return new SavedActor
		{
			Id = a.Id,
			Name = a.Name,
			Kind = a.Kind,
			Class = a.Class,
			Level = a.Level,
			Damage = a.Damage,
			ActiveMs = a.ActiveMs,
			EstimatedDamage = a.EstimatedDamage,
			Healing = a.Healing,
			EstimatedHealing = a.EstimatedHealing,
			DamageTaken = a.DamageTaken,
			CcMs = a.CcMs,
			CcCount = a.CcCount,
			GodstoneCcProcs = a.GodstoneCcProcs,
			GodstoneCcMs = a.GodstoneCcMs,
			CcTakenMs = a.CcTakenMs,
			CcTakenCount = a.CcTakenCount,
			GodstoneCcTakenProcs = a.GodstoneCcTakenProcs,
			GodstoneCcTakenMs = a.GodstoneCcTakenMs,
			Hits = a.Hits,
			HitsTaken = a.HitsTaken,
			CritPct = a.CritPct,
			CritTakenPct = a.CritTakenPct,
			Avoided = a.Avoided,
			AvoidedTaken = a.AvoidedTaken,
			MaxHit = a.MaxHit,
			MaxHitTaken = a.MaxHitTaken,
			Kills = a.Kills,
			Deaths = a.Deaths,
			OwnerId = a.OwnerId,
			IsSelf = a.IsSelf,
			InParty = a.InParty,
			InAlliance = a.InAlliance,
			Race = a.Race,
			Skills = a.Skills.Take(maxSkills).Select(SavedSkill.FromSkillRow).ToList(),
			TakenSkills = a.TakenSkills.Take(maxSkills).Select(SavedSkill.FromSkillRow).ToList(),
			CcSkills = a.CcSkills.Take(maxSkills).Select(SavedSkill.FromSkillRow).ToList(),
			CcTakenSkills = a.CcTakenSkills.Take(maxSkills).Select(SavedSkill.FromSkillRow).ToList(),
			DamageTargets = a.DamageTargets.Take(maxCounterparts).Select((CounterpartRow c) => SavedCounterpart.FromCounterpartRow(c, maxCpSkills)).ToList(),
			DamageSources = a.DamageSources.Take(maxCounterparts).Select((CounterpartRow c) => SavedCounterpart.FromCounterpartRow(c, maxCpSkills)).ToList(),
			HealTargets = a.HealTargets.Take(maxCounterparts).Select((CounterpartRow c) => SavedCounterpart.FromCounterpartRow(c, maxCpSkills)).ToList(),
			CcTargets = a.CcTargets.Take(maxCounterparts).Select((CounterpartRow c) => SavedCounterpart.FromCounterpartRow(c, maxCpSkills)).ToList(),
			CcSources = a.CcSources.Take(maxCounterparts).Select((CounterpartRow c) => SavedCounterpart.FromCounterpartRow(c, maxCpSkills)).ToList(),
			Timeline = a.Timeline.Take(maxTimeline).Select(SavedTimelineRow.FromTimelineRow).ToList(),
			TimelineTruncated = a.TimelineTruncated || a.Timeline.Count > maxTimeline,
			TakenTimeline = a.TakenTimeline.Take(maxTimeline).Select(SavedTimelineRow.FromTimelineRow).ToList(),
			TakenTimelineTruncated = a.TakenTimelineTruncated || a.TakenTimeline.Count > maxTimeline,
			HealTimeline = a.HealTimeline.Take(maxTimeline).Select(SavedTimelineRow.FromTimelineRow).ToList(),
			HealTimelineTruncated = a.HealTimelineTruncated || a.HealTimeline.Count > maxTimeline,
			CcTimeline = a.CcTimeline.Take(maxTimeline).Select(SavedTimelineRow.FromTimelineRow).ToList(),
			CcTimelineTruncated = a.CcTimelineTruncated || a.CcTimeline.Count > maxTimeline,
			CcTakenTimeline = a.CcTakenTimeline.Take(maxTimeline).Select(SavedTimelineRow.FromTimelineRow).ToList(),
			CcTakenTimelineTruncated = a.CcTakenTimelineTruncated || a.CcTakenTimeline.Count > maxTimeline
		};
	}

	public ActorRow ToActorRow(long durationMs)
	{
		double durSec = Math.Max(1L, durationMs) / 1000.0;
		return new ActorRow
		{
			Id = Id,
			Name = Name,
			Kind = Kind,
			Class = Class,
			Level = Level,
			Damage = Damage,
			EstimatedDamage = EstimatedDamage,
			Healing = Healing,
			EstimatedHealing = EstimatedHealing,
			DamageTaken = DamageTaken,
			CcMs = CcMs,
			CcCount = CcCount,
			GodstoneCcProcs = GodstoneCcProcs,
			GodstoneCcMs = GodstoneCcMs,
			CcTakenMs = CcTakenMs,
			CcTakenCount = CcTakenCount,
			GodstoneCcTakenProcs = GodstoneCcTakenProcs,
			GodstoneCcTakenMs = GodstoneCcTakenMs,
			Dps = (double)Damage / durSec,
			Hits = Hits,
			HitsTaken = HitsTaken,
			CritPct = CritPct,
			CritTakenPct = CritTakenPct,
			Avoided = Avoided,
			AvoidedTaken = AvoidedTaken,
			MaxHit = MaxHit,
			MaxHitTaken = MaxHitTaken,
			Kills = Kills,
			Deaths = Deaths,
			OwnerId = OwnerId,
			IsSelf = IsSelf,
			InParty = InParty,
			InAlliance = InAlliance,
			Race = Race,
			Skills = Skills.Select((SavedSkill s) => s.ToSkillRow()).ToList(),
			TakenSkills = TakenSkills.Select((SavedSkill s) => s.ToSkillRow()).ToList(),
			CcSkills = CcSkills.Select((SavedSkill s) => s.ToSkillRow()).ToList(),
			CcTakenSkills = CcTakenSkills.Select((SavedSkill s) => s.ToSkillRow()).ToList(),
			DamageTargets = DamageTargets.Select((SavedCounterpart c) => c.ToCounterpartRow()).ToList(),
			DamageSources = DamageSources.Select((SavedCounterpart c) => c.ToCounterpartRow()).ToList(),
			HealTargets = HealTargets.Select((SavedCounterpart c) => c.ToCounterpartRow()).ToList(),
			CcTargets = CcTargets.Select((SavedCounterpart c) => c.ToCounterpartRow()).ToList(),
			CcSources = CcSources.Select((SavedCounterpart c) => c.ToCounterpartRow()).ToList(),
			Timeline = Timeline.Select((SavedTimelineRow t) => t.ToTimelineRow()).ToList(),
			TimelineTruncated = TimelineTruncated,
			TakenTimeline = TakenTimeline.Select((SavedTimelineRow t) => t.ToTimelineRow()).ToList(),
			TakenTimelineTruncated = TakenTimelineTruncated,
			HealTimeline = (HealTimeline ?? new List<SavedTimelineRow>()).Select((SavedTimelineRow t) => t.ToTimelineRow()).ToList(),
			HealTimelineTruncated = HealTimelineTruncated,
			CcTimeline = (CcTimeline ?? new List<SavedTimelineRow>()).Select((SavedTimelineRow t) => t.ToTimelineRow()).ToList(),
			CcTimelineTruncated = CcTimelineTruncated,
			CcTakenTimeline = (CcTakenTimeline ?? new List<SavedTimelineRow>()).Select((SavedTimelineRow t) => t.ToTimelineRow()).ToList(),
			CcTakenTimelineTruncated = CcTakenTimelineTruncated
		};
	}
}

public sealed class SavedCounterpart
{
	public uint Id { get; set; }

	public string Name { get; set; } = "";

	public string Kind { get; set; } = "";

	public PlayerClass Class { get; set; } = PlayerClass.Unknown;

	public bool IsSelf { get; set; }

	public bool InParty { get; set; }

	public bool InAlliance { get; set; }

	public byte Race { get; set; } = byte.MaxValue;

	public long Amount { get; set; }

	public int Hits { get; set; }

	public double CritPct { get; set; }

	public int MaxHit { get; set; }

	public int Avoided { get; set; }

	public int Dodged { get; set; }

	public int Parried { get; set; }

	public int Blocked { get; set; }

	public int Resisted { get; set; }

	public int GodstoneProcs { get; set; }

	public List<SavedSkill> Skills { get; set; } = new List<SavedSkill>();

	public static SavedCounterpart FromCounterpartRow(CounterpartRow c, int maxSkills = 16)
	{
		return new SavedCounterpart
		{
			Id = c.Id,
			Name = c.Name,
			Kind = c.Kind,
			Class = c.Class,
			IsSelf = c.IsSelf,
			InParty = c.InParty,
			InAlliance = c.InAlliance,
			Race = c.Race,
			Amount = c.Amount,
			Hits = c.Hits,
			CritPct = c.CritPct,
			MaxHit = c.MaxHit,
			Avoided = c.Avoided,
			Dodged = c.Dodged,
			Parried = c.Parried,
			Blocked = c.Blocked,
			Resisted = c.Resisted,
			GodstoneProcs = c.GodstoneProcs,
			Skills = c.Skills.Take(maxSkills).Select(SavedSkill.FromSkillRow).ToList()
		};
	}

	public CounterpartRow ToCounterpartRow()
	{
		return new CounterpartRow
		{
			Id = Id,
			Name = Name,
			Kind = Kind,
			Class = Class,
			IsSelf = IsSelf,
			InParty = InParty,
			InAlliance = InAlliance,
			Race = Race,
			Amount = Amount,
			Hits = Hits,
			CritPct = CritPct,
			MaxHit = MaxHit,
			Avoided = Avoided,
			Dodged = Dodged,
			Parried = Parried,
			Blocked = Blocked,
			Resisted = Resisted,
			GodstoneProcs = GodstoneProcs,
			Skills = Skills.Select((SavedSkill s) => s.ToSkillRow()).ToList()
		};
	}
}

public sealed class SavedTimelineRow
{
	public int OffsetMs { get; set; }

	public string Time { get; set; } = "";

	public ushort SkillId { get; set; }

	public string Name { get; set; } = "";

	public string IconName { get; set; } = "";

	public int Damage { get; set; }

	public bool Crit { get; set; }

	public bool Miss { get; set; }

	public bool IsCast { get; set; }

	public string PetName { get; set; } = "";

	public string Target { get; set; } = "";

	public string Outcome { get; set; } = "";

	public static SavedTimelineRow FromTimelineRow(TimelineRow t)
	{
		return new SavedTimelineRow
		{
			OffsetMs = t.OffsetMs,
			Time = t.Time,
			SkillId = t.SkillId,
			Name = t.Name,
			IconName = t.IconName,
			Damage = t.Damage,
			Crit = t.Crit,
			Miss = t.Miss,
			IsCast = t.IsCast,
			PetName = t.PetName,
			Target = t.Target,
			Outcome = t.Outcome
		};
	}

	public TimelineRow ToTimelineRow()
	{
		return new TimelineRow
		{
			OffsetMs = OffsetMs,
			Time = Time,
			SkillId = SkillId,
			Name = Name,
			IconName = IconName,
			Damage = Damage,
			Crit = Crit,
			Miss = Miss,
			IsCast = IsCast,
			PetName = PetName,
			Target = Target,
			Outcome = Outcome
		};
	}
}

public sealed class SavedSkill
{
	public ushort Id { get; set; }

	public string Name { get; set; } = "";

	public string PetName { get; set; } = "";

	public string IconName { get; set; } = "";

	public long Damage { get; set; }

	public long ActiveMs { get; set; }

	public long EstimatedDamage { get; set; }

	public long Healing { get; set; }

	public int Hits { get; set; }

	public int Avoided { get; set; }

	public int Dodged { get; set; }

	public int Parried { get; set; }

	public int Blocked { get; set; }

	public int Resisted { get; set; }

	public double CritPct { get; set; }

	public int MaxHit { get; set; }

	public CcCategory CcCategory { get; set; }

	public bool IsGodstone { get; set; }

	public static SavedSkill FromSkillRow(SkillRow s)
	{
		return new SavedSkill
		{
			Id = s.Id,
			Name = s.Name,
			PetName = s.PetName,
			IconName = s.IconName,
			Damage = s.Damage,
			EstimatedDamage = s.EstimatedDamage,
			Healing = s.Healing,
			Hits = s.Hits,
			Avoided = s.Avoided,
			Dodged = s.Dodged,
			Parried = s.Parried,
			Blocked = s.Blocked,
			Resisted = s.Resisted,
			CritPct = s.CritPct,
			MaxHit = s.MaxHit,
			CcCategory = s.CcCategory,
			IsGodstone = s.IsGodstone
		};
	}

	public SkillRow ToSkillRow()
	{
		return new SkillRow
		{
			Id = Id,
			Name = Name,
			PetName = PetName,
			IconName = IconName,
			Damage = Damage,
			EstimatedDamage = EstimatedDamage,
			Healing = Healing,
			Hits = Hits,
			Avoided = Avoided,
			Dodged = Dodged,
			Parried = Parried,
			Blocked = Blocked,
			Resisted = Resisted,
			CritPct = CritPct,
			MaxHit = MaxHit,
			CcCategory = CcCategory,
			IsGodstone = IsGodstone
		};
	}
}

public sealed class SavedSessionSummary
{
	public string Id { get; set; } = "";

	public string FileName { get; set; } = "";

	public DateTimeOffset StartedUtc { get; set; }

	public DateTimeOffset EndedUtc { get; set; }

	public long DurationMs { get; set; }

	public uint MapId { get; set; }

	public string MapName { get; set; } = "";

	public string SelfName { get; set; } = "";

	public int FightCount { get; set; }

	public int PvpFightCount { get; set; }

	public int PveFightCount { get; set; }

	public long TotalDamage { get; set; }

	public long TotalHealing { get; set; }

	public long TotalDamageTaken { get; set; }

	public long TotalCcMs { get; set; }

	public long TotalCcTakenMs { get; set; }

	public int Kills { get; set; }

	public int Deaths { get; set; }

	public bool IsDuel { get; set; }

	public string DuelOpponent { get; set; } = "";

	public int DuelWins { get; set; }

	public int DuelLosses { get; set; }

	public int DuelDraws { get; set; }

	public SessionOutcome Outcome { get; set; }

	public bool OutcomeManual { get; set; }

	public long ApGained { get; set; }

	public long GpGained { get; set; }

	public bool OutcomeChecked { get; set; }

	public bool GpOutcomeChecked { get; set; }

	public int PlayerCount { get; set; }

	public List<string> PlayerNames { get; set; } = new List<string>();

	public List<string> FightTitles { get; set; } = new List<string>();

	public static SavedSessionSummary FromRecord(SavedSessionRecord r, string fileName)
	{
		return new SavedSessionSummary
		{
			Id = r.Id,
			FileName = fileName,
			StartedUtc = r.StartedUtc,
			EndedUtc = r.EndedUtc,
			DurationMs = r.DurationMs,
			MapId = r.MapId,
			MapName = r.MapName,
			SelfName = r.SelfName,
			FightCount = r.FightCount,
			PvpFightCount = r.PvpFightCount,
			PveFightCount = r.PveFightCount,
			TotalDamage = r.TotalDamage,
			TotalHealing = r.TotalHealing,
			TotalDamageTaken = r.TotalDamageTaken,
			Kills = r.Kills,
			Deaths = r.Deaths,
			IsDuel = r.IsDuel,
			DuelOpponent = r.DuelOpponent,
			DuelWins = r.DuelWins,
			DuelLosses = r.DuelLosses,
			DuelDraws = r.DuelDraws,
			Outcome = r.GetEffectiveOutcome(),
			OutcomeManual = r.OutcomeManual,
			ApGained = r.ApGained,
			GpGained = r.GpGained,
			OutcomeChecked = true,
			GpOutcomeChecked = true,
			PlayerCount = r.PlayerNames.Count,
			PlayerNames = new List<string>(r.PlayerNames),
			FightTitles = r.Fights.Select((SavedFight f) => f.Title).Where((string t) => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).Take(60).ToList()
		};
	}
}

public sealed class SavedLootItem
{
	public uint TemplateId { get; set; }

	public string Name { get; set; } = "";

	public byte Quality { get; set; }

	public string Icon { get; set; } = "";

	public long Count { get; set; }

	public List<SavedLooter> Looters { get; set; } = new List<SavedLooter>();

	public static SavedLootItem FromSessionLoot(Session.SessionLootItem item)
	{
		return new SavedLootItem
		{
			TemplateId = item.TemplateId,
			Name = item.Name,
			Quality = item.Quality,
			Icon = item.Icon,
			Count = item.Count,
			Looters = item.ByLooter
				.OrderByDescending((KeyValuePair<string, long> kv) => kv.Value)
				.Select((KeyValuePair<string, long> kv) => new SavedLooter { Name = kv.Key, Count = kv.Value })
				.ToList()
		};
	}
}

public sealed class SavedLooter
{
	public string Name { get; set; } = "";

	public long Count { get; set; }
}
