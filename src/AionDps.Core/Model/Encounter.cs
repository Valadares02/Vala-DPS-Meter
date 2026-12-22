using System;
using System.Collections.Generic;
using AionDps.Core.Engine;
using AionDps.Core.Protocol;
using AionDps.Core.Storage;

namespace AionDps.Core.Model;

public sealed class Encounter
{
	public int Index;

	public int BattleIndex = 1;

	public long StartMs;

	public long FirstDamageMs;

	public long LastDamageMs;

	public long EndMs;

	public readonly Dictionary<uint, CombatantStats> Actors = new Dictionary<uint, CombatantStats>(32);

	public readonly Dictionary<uint, long> TargetDamage = new Dictionary<uint, long>(16);

	public long TotalDamage;

	public long TotalHealing;

	public long TotalCcMs;

	public long EstimatedDamage;

	public long UnassignedDamage;

	public long UnresolvedDamage;

	public string? Title;

	public uint TargetId;

	public bool LogsDropped;

	public bool Filed;

	private long _lastFaultPacket;

	public bool SawBelowFull;

	public byte MinHp = 100;

	public byte FirstHp;

	public byte CurrentHp = byte.MaxValue;

	public long DeathMs;

	internal long? BossPhaseExitMs;

	internal int BossPhaseCount = 1;

	public bool RearmStart;

	public bool Rearmed;

	public IReadOnlyList<ActorRow>? ClosedRows;

	public readonly EncounterChartTracker Chart = new EncounterChartTracker();

	public bool Closed => EndMs != 0;

	public DamageQuality Quality => new DamageQuality(TotalDamage - EstimatedDamage - UnassignedDamage, EstimatedDamage, UnassignedDamage + UnresolvedDamage);

	public bool CaptureIncomplete => CaptureFaults != CaptureFault.None;

	internal CaptureFault CaptureFaults { get; private set; }

	internal HashSet<int>? CaptureOpcodes { get; private set; }

	internal int TruncatedPacketCount { get; private set; }

	internal int PacketFaultCount { get; private set; }

	internal void NoteCaptureFault(CaptureFault faults)
	{
		CaptureFaults |= faults;
	}

	internal void NotePacketFault(long sequence, CaptureFault faults, int opcode)
	{
		if (_lastFaultPacket != sequence)
		{
			_lastFaultPacket = sequence;
			PacketFaultCount++;
			NoteCaptureFault(faults);
			if ((faults & CaptureFault.TruncatedPacket) != 0)
			{
				TruncatedPacketCount++;
			}
			(CaptureOpcodes ?? (CaptureOpcodes = new HashSet<int>())).Add(opcode);
		}
	}

	public Encounter(int index, long startMs)
	{
		Index = index;
		StartMs = startMs;
		LastDamageMs = startMs;
		Chart.BaseMs = startMs;
	}

	public CombatantStats Actor(uint id)
	{
		if (!Actors.TryGetValue(id, out CombatantStats value))
		{
			Dictionary<uint, CombatantStats> actors = Actors;
			CombatantStats combatantStats = new CombatantStats
			{
				Id = id
			};
			value = combatantStats;
			actors[id] = combatantStats;
		}
		return value;
	}

	public long DurationMs(long nowMs)
	{
		long start = (FirstDamageMs > 0L) ? FirstDamageMs : StartMs;
		return Math.Max(0L, (Closed ? EndMs : Math.Min(nowMs, LastDamageMs)) - start);
	}

	public void FoldActorsFrom(Encounter src)
	{
		foreach (var (num2, o) in src.Actors)
		{
			if (!Actors.TryGetValue(num2, out CombatantStats value))
			{
				Dictionary<uint, CombatantStats> actors = Actors;
				CombatantStats combatantStats2 = new CombatantStats
				{
					Id = num2
				};
				value = combatantStats2;
				actors[num2] = combatantStats2;
			}
			value.Fold(o);
		}
		TotalDamage += src.TotalDamage;
		EstimatedDamage += src.EstimatedDamage;
		UnassignedDamage += src.UnassignedDamage;
		UnresolvedDamage += src.UnresolvedDamage;
		TotalHealing += src.TotalHealing;
		TotalCcMs += src.TotalCcMs;
		Chart.FoldFrom(src.Chart, (StartMs > 0L) ? StartMs : src.StartMs);
	}

	public void AddDamage(long t, uint attacker, uint target, int dmg, ushort skill, AttackStatus st, uint viaSummon = 0u, bool recordDamageTaken = true)
	{
		if (RearmStart)
		{
			RearmStart = false;
			StartMs = t;
			Chart.Reset(t);
			foreach (CombatantStats actorStats in Actors.Values)
			{
				actorStats.ItemLog?.Clear();
			}
		}
		CombatantStats combatantStats = Actor(attacker);
		combatantStats.AddHit(t, target, dmg, skill, st, viaSummon);
		combatantStats.Note((int)Math.Max(0L, t - StartMs), skill, dmg, target, viaSummon, st);
		if (dmg > 0)
		{
			if (FirstDamageMs == 0L)
			{
				FirstDamageMs = t;
			}
			TotalDamage += dmg;
			Chart.AddDamage(t, attacker, dmg);
			if ((st & (AttackStatus.Shared | AttackStatus.Estimated)) != 0)
			{
				EstimatedDamage += dmg;
			}
			if ((st & AttackStatus.Unassigned) != 0)
			{
				UnassignedDamage += dmg;
			}
			TargetDamage[target] = TargetDamage.GetValueOrDefault(target) + dmg;
		}
		if (recordDamageTaken && target != 0 && (dmg > 0 || AttackStatusCodec.IsAvoided(st) || (st & AttackStatus.Block) != 0))
		{
			CombatantStats victim = Actor(target);
			victim.AddHitTaken(t, attacker, dmg, skill, st);
			victim.NoteTaken((int)Math.Max(0L, t - StartMs), skill, dmg, attacker, st);
			if (dmg > 0)
			{
				Chart.AddDamageTaken(t, target, dmg);
			}
		}
		if (dmg > 0)
		{
			LastDamageMs = t;
		}
	}

	public void AddDamageTaken(long t, uint attacker, uint target, int dmg, ushort skill, AttackStatus st)
	{
		if (target != 0 && (dmg > 0 || AttackStatusCodec.IsAvoided(st) || (st & AttackStatus.Block) != 0))
		{
			CombatantStats victim = Actor(target);
			victim.AddHitTaken(t, attacker, dmg, skill, st);
			victim.NoteTaken((int)Math.Max(0L, t - StartMs), skill, dmg, attacker, st);
			if (dmg > 0)
			{
				Chart.AddDamageTaken(t, target, dmg);
			}
			if (dmg > 0 && attacker != target)
			{
				victim.TouchAlive(t);
			}
		}
	}

	public void AddHealing(long t, uint healer, int amount, ushort skill, uint target = 0u, bool estimated = false)
	{
		CombatantStats combatantStats = Actor(healer);
		combatantStats.AddHeal(t, amount, skill, estimated, target);
		if (amount > 0)
		{
			combatantStats.TouchAlive(t);
			Chart.AddHealing(t, healer, amount);
		}
		TotalHealing += amount;
		AttackStatus healSt = (AttackStatus)(0x1000 | (estimated ? 32768 : 0));
		int healOff = (int)Math.Max(0L, t - StartMs);
		combatantStats.Note(healOff, skill, amount, target, 0u, healSt);
		if (amount > 0 || target != 0)
		{
			combatantStats.NoteHeal(healOff, skill, amount, target, healSt);
		}
	}

	public void AddEffect(long t, uint applier, ushort skill, int remainingMs, uint target, AttackStatus kind)
	{
		Actor(applier).Note((int)Math.Max(0L, t - StartMs), skill, remainingMs, target, 0u, kind);
	}

	public void AddCc(long t, uint applier, uint target, long durationMs, ushort skillId, CcCategory category, bool isGodstone)
	{
		if (durationMs < 0 || applier == 0)
		{
			return;
		}
		int ccOff = (int)Math.Max(0L, t - StartMs);
		CombatantStats applierStats = Actor(applier);
		applierStats.NoteCc(ccOff, skillId, durationMs, target, category, isGodstone);
		if (target != 0 && target != applier)
		{
			CombatantStats targetStats = Actor(target);
			targetStats.NoteCcTaken(ccOff, skillId, durationMs, applier, category, isGodstone);
			if (durationMs > 0)
			{
				targetStats.AddCcTaken(t, applier, durationMs, skillId, category, isGodstone);
				Chart.AddCcTaken(t, target, durationMs);
			}
		}
		if (durationMs > 0)
		{
			applierStats.AddCc(t, target, durationMs, skillId, category, isGodstone);
			Chart.AddCc(t, applier, durationMs);
			TotalCcMs += durationMs;
		}
	}

	public void AddCast(long t, uint caster, ushort skill, uint target)
	{
		Actor(caster).Note((int)(t - StartMs), skill, 0, target, 0u, AttackStatus.Cast);
	}

	public uint PrimaryTarget()
	{
		uint result = 0u;
		long num = -1L;
		foreach (var (num4, num5) in TargetDamage)
		{
			if (num5 > num)
			{
				num = num5;
				result = num4;
			}
		}
		return result;
	}
}
