using System;
using System.Collections.Generic;
using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public sealed class ActorRow
{
	public uint Id;

	public string Name = "";

	public string Kind = "";

	public PlayerClass Class = PlayerClass.Unknown;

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

	public int HitsTaken;

	public double CritTakenPct;

	public int AvoidedTaken;

	public int MaxHitTaken;

	public double Dps;

	public long ActiveMs;

	internal List<(long A, long B)>? AliveSpans;

	public double Share;

	public double CritPct;

	public int Hits;

	public int Avoided;

	public int MaxHit;

	public int Kills;

	public int Deaths;

	public uint OwnerId;

	public bool IsSelf;

	public bool InParty;

	public bool InAlliance;

	public byte Race = byte.MaxValue;

	public IReadOnlyList<SkillRow> Skills = Array.Empty<SkillRow>();

	public IReadOnlyList<SkillRow> TakenSkills = Array.Empty<SkillRow>();

	public IReadOnlyList<SkillRow> CcSkills = Array.Empty<SkillRow>();

	public IReadOnlyList<SkillRow> CcTakenSkills = Array.Empty<SkillRow>();

	public IReadOnlyList<CounterpartRow> DamageTargets = Array.Empty<CounterpartRow>();

	public IReadOnlyList<CounterpartRow> DamageSources = Array.Empty<CounterpartRow>();

	public IReadOnlyList<CounterpartRow> HealTargets = Array.Empty<CounterpartRow>();

	public IReadOnlyList<CounterpartRow> CcTargets = Array.Empty<CounterpartRow>();

	public IReadOnlyList<CounterpartRow> CcSources = Array.Empty<CounterpartRow>();

	public IReadOnlyList<TimelineRow> Timeline = Array.Empty<TimelineRow>();

	public bool TimelineTruncated;

	public IReadOnlyList<TimelineRow> TakenTimeline = Array.Empty<TimelineRow>();

	public bool TakenTimelineTruncated;

	public IReadOnlyList<TimelineRow> HealTimeline = Array.Empty<TimelineRow>();

	public bool HealTimelineTruncated;

	public IReadOnlyList<TimelineRow> CcTimeline = Array.Empty<TimelineRow>();

	public bool CcTimelineTruncated;

	public IReadOnlyList<TimelineRow> CcTakenTimeline = Array.Empty<TimelineRow>();

	public bool CcTakenTimelineTruncated;

	public IReadOnlyList<PvpEventRow> PvpHistory = Array.Empty<PvpEventRow>();

	public HealingMeasurement HealingDetail
	{
		get
		{
			long healing = Healing;
			long estimatedHealing = EstimatedHealing;
			return new HealingMeasurement(healing, null, null, estimatedHealing);
		}
	}

	public ActorRow CloneWithShare(double share)
	{
		ActorRow actorRow = (ActorRow)MemberwiseClone();
		actorRow.Share = share;
		return actorRow;
	}
}
