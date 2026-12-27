using System;
using System.Collections.Generic;
using AionDps.Core.Export;
using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public sealed class MeterSnapshot
{
	public static readonly MeterSnapshot Empty = new MeterSnapshot();

	public int EncounterIndex;

	public string EncounterTitle = MeterMeasure.Text("NoFightYet");

	public long DurationMs;

	public long TotalDamage;

	public long TotalHealing;

	public long TotalDamageTaken;

	public long TotalCcMs;

	public long TotalCcTakenMs;

	public DamageQuality DamageQuality;

	public long UnassignedHealing;

	public IReadOnlyList<UnassignedHeal> UnassignedHeals = Array.Empty<UnassignedHeal>();

	public bool InCombat;

	public byte TargetHpPct = byte.MaxValue;

	public double RaidDps;

	public IReadOnlyList<ActorRow> Actors = Array.Empty<ActorRow>();

	public IReadOnlyList<TargetRow> Targets = Array.Empty<TargetRow>();

	public IReadOnlyList<EncounterRow> History = Array.Empty<EncounterRow>();

	public string SourceName = "";

	public bool ModuleRejected;

	public bool Attached;

	public long PacketsRead;

	public long PacketsLost;

	public long EventsParsed;

	public long EventsUnparsed;

	public long PacketsTruncated;

	public IReadOnlyDictionary<int, long> UnparsedByOpcode = new Dictionary<int, long>();

	public IReadOnlyList<KeyValuePair<string, long>> ParserBranches = Array.Empty<KeyValuePair<string, long>>();

	public int KnownEntities;

	public int HistoryCount;

	public long SummonsAdopted;

	public long NpcDamageHidden;

	public IReadOnlyList<ActorRow> HiddenNpcs = Array.Empty<ActorRow>();

	public int Selection;

	public IReadOnlyList<SessionRow> Sessions = Array.Empty<SessionRow>();

	public uint TargetFilter;

	public uint SelfId;

	public string SelfName = "";

	public PlayerClass SelfClass = PlayerClass.Unknown;

	public byte SelfRace = byte.MaxValue;

	public bool SelfAuthoritative;

	public uint MapId;

	public string MapName = "";

	public bool MapPersonal;

	public long DotsAttributed;

	public long DotsUnattributed;

	public long DotsOwnerless;

	public long DotsShared;

	public int MemberScope;

	public PlayerClass? ClassFilter;

	public int SessionKills;

	public int SessionDeaths;

	public int FriendlyKills;

	public int EnemyKills;

	public SessionOutcome SessionOutcome;

	public long DropKinah;

	public long DropExp;

	public long DropAp;

	public long DropApLost;

	public long DropMobs;

	public long DropShards;

	public IReadOnlyList<LootRow> Loot = Array.Empty<LootRow>();

	public long LootVersion;

	public DateTime DropSinceUtc;

	public long SessionApGained;

	public long SessionGpGained;

	public long SessionApLost;

	public int GroupCount;

	public int AllianceCount;

	public IReadOnlyList<UnresolvedSkill> UnresolvedSkills = Array.Empty<UnresolvedSkill>();

	public int SelectedBattle;

	public IReadOnlyList<BattleSummary> Battles = Array.Empty<BattleSummary>();

	public int SelectedBossEncounter;

	public string SelectedBossName = "";

	public IReadOnlyList<BossFightSummary> BossFights = Array.Empty<BossFightSummary>();

	// Training Dummy mode: 0 = Off, 1 = Armed (waiting for 1st hit), 2 = Running, 3 = Finished
	public int DummyState;

	public long DummyTargetMs;

	public long DummyElapsedMs;

	public bool DummyActive => DummyState != 0;

	public uint ActiveBossTemplateId;

	public bool ShowBossTimers;

	public bool HasBossEnrage;

	public long BossEnrageTotalMs;

	public long BossEnrageRemainingMs;

	public long BossKillingInMs = -1L;

	public double BossGroupDps;
}

public sealed record BattleSummary(int Index, long DurationMs, long TotalDamage, bool IsPvp, bool IsLive, string BossName = "");

public sealed record BossFightSummary(int EncounterIndex, string Name, int Attempt, long DurationMs, long TotalDamage, bool IsLive);
