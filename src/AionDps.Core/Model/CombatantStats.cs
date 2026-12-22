using System.Collections.Generic;
using AionDps.Core.Protocol;

namespace AionDps.Core.Model;

public sealed class CombatantStats
{
	public uint Id;

	public long TotalDamage;

	public long EstimatedDamage;

	public long DamageTaken;

	public int HitsTaken;

	public int CritsTaken;

	public int AvoidedTaken;

	public int MaxHitTaken;

	public long Healing;

	public long EstimatedHealing;

	public long CcMs;

	public int CcCount;

	public int GodstoneCcProcs;

	public long GodstoneCcMs;

	public long CcTakenMs;

	public int CcTakenCount;

	public int GodstoneCcTakenProcs;

	public long GodstoneCcTakenMs;

	public int Hits;

	public int Crits;

	public int Avoided;

	public int MaxHit;

	public long FirstMs = long.MaxValue;

	public long LastMs;

	public List<(long A, long B)>? AliveSpans;

	private bool _deadSinceLastSpan;

	public void TouchAlive(long t, long gapMs = 15000L)
	{
		if (t <= 0L)
		{
			return;
		}
		if (AliveSpans == null)
		{
			AliveSpans = new List<(long, long)>(4);
		}
		if (!_deadSinceLastSpan && AliveSpans.Count > 0)
		{
			(long A, long B) last = AliveSpans[AliveSpans.Count - 1];
			if (t >= last.A && t - last.B <= gapMs)
			{
				if (t > last.B)
				{
					AliveSpans[AliveSpans.Count - 1] = (last.A, t);
				}
				return;
			}
		}
		_deadSinceLastSpan = false;
		AliveSpans.Add((t, t + 1000L));
	}

	public void MarkDead(long t)
	{
		_deadSinceLastSpan = true;
		if (AliveSpans != null && AliveSpans.Count > 0 && t > 0L)
		{
			(long A, long B) last = AliveSpans[AliveSpans.Count - 1];
			if (t >= last.A && t < last.B)
			{
				AliveSpans[AliveSpans.Count - 1] = (last.A, System.Math.Max(last.A + 1000L, t));
			}
			else if (t > last.B && t - last.B <= 15000L)
			{
				AliveSpans[AliveSpans.Count - 1] = (last.A, t);
			}
		}
	}

	public long ComputeAliveMs()
	{
		return SumSpans(AliveSpans);
	}

	public static long SumSpans(List<(long A, long B)>? spans)
	{
		if (spans == null || spans.Count == 0)
		{
			return 0L;
		}
		if (spans.Count == 1)
		{
			return System.Math.Max(0L, spans[0].B - spans[0].A);
		}
		List<(long A, long B)> copy = new List<(long, long)>(spans);
		copy.Sort(((long A, long B) x, (long A, long B) y) => x.A.CompareTo(y.A));
		long curA = copy[0].A;
		long curB = copy[0].B;
		long sum = 0L;
		for (int i = 1; i < copy.Count; i++)
		{
			if (copy[i].A <= curB)
			{
				if (copy[i].B > curB)
				{
					curB = copy[i].B;
				}
			}
			else
			{
				sum += System.Math.Max(0L, curB - curA);
				curA = copy[i].A;
				curB = copy[i].B;
			}
		}
		return sum + System.Math.Max(0L, curB - curA);
	}

	public readonly Dictionary<ulong, SkillStats> Skills = new Dictionary<ulong, SkillStats>(16);

	public readonly Dictionary<ushort, SkillStats> TakenSkills = new Dictionary<ushort, SkillStats>(8);

	public readonly Dictionary<ushort, CcSkillStats> CcSkills = new Dictionary<ushort, CcSkillStats>(8);

	public readonly Dictionary<ushort, CcSkillStats> CcTakenSkills = new Dictionary<ushort, CcSkillStats>(8);

	public readonly Dictionary<uint, long> ByTarget = new Dictionary<uint, long>(8);

	public List<HitRecord>? Log;

	public bool LogTruncated;

	public List<HitRecord>? TakenLog;

	public bool TakenLogTruncated;

	public List<HitRecord>? HealLog;

	public bool HealLogTruncated;

	public List<HitRecord>? CcLog;

	public bool CcLogTruncated;

	public List<HitRecord>? CcTakenLog;

	public bool CcTakenLogTruncated;

	public List<ItemUseRecord>? ItemLog;

	public double CritPct
	{
		get
		{
			if (Hits <= 0)
			{
				return 0.0;
			}
			return 100.0 * (double)Crits / (double)Hits;
		}
	}

	public double CritTakenPct
	{
		get
		{
			if (HitsTaken <= 0)
			{
				return 0.0;
			}
			return 100.0 * (double)CritsTaken / (double)HitsTaken;
		}
	}

	public long ActiveMs
	{
		get
		{
			if (LastMs <= FirstMs)
			{
				return 0L;
			}
			return LastMs - FirstMs;
		}
	}

	public void Note(int offsetMs, ushort skill, int dmg, uint target, uint viaSummon, AttackStatus st)
	{
		if (Log == null)
		{
			Log = new List<HitRecord>(32);
		}
		Log.Add(new HitRecord(offsetMs, skill, dmg, target, viaSummon, st));
	}

	public void NoteTaken(int offsetMs, ushort skill, int dmg, uint attacker, AttackStatus st)
	{
		if (TakenLog == null)
		{
			TakenLog = new List<HitRecord>(16);
		}
		if (TakenLog.Count >= 4000)
		{
			TakenLogTruncated = true;
			return;
		}
		TakenLog.Add(new HitRecord(offsetMs, skill, dmg, attacker, 0u, st));
	}

	public void NoteHeal(int offsetMs, ushort skill, int amount, uint target, AttackStatus st)
	{
		if (HealLog == null)
		{
			HealLog = new List<HitRecord>(16);
		}
		if (HealLog.Count >= 4000)
		{
			HealLogTruncated = true;
			return;
		}
		HealLog.Add(new HitRecord(offsetMs, skill, amount, target, 0u, st));
	}

	public void NoteCc(int offsetMs, ushort skill, long durationMs, uint target, CcCategory category, bool isGodstone)
	{
		if (CcLog == null)
		{
			CcLog = new List<HitRecord>(16);
		}
		if (CcLog.Count >= 4000)
		{
			CcLogTruncated = true;
			return;
		}
		int dur = (int)System.Math.Clamp(durationMs, 0L, int.MaxValue);
		AttackStatus st = AttackStatus.Debuff | (isGodstone ? AttackStatus.Critical : AttackStatus.None);
		CcLog.Add(new HitRecord(offsetMs, skill, dur, target, (uint)category, st));
	}

	public void NoteCcTaken(int offsetMs, ushort skill, long durationMs, uint applier, CcCategory category, bool isGodstone)
	{
		if (CcTakenLog == null)
		{
			CcTakenLog = new List<HitRecord>(16);
		}
		if (CcTakenLog.Count >= 4000)
		{
			CcTakenLogTruncated = true;
			return;
		}
		int dur = (int)System.Math.Clamp(durationMs, 0L, int.MaxValue);
		AttackStatus st = AttackStatus.Debuff | (isGodstone ? AttackStatus.Critical : AttackStatus.None);
		CcTakenLog.Add(new HitRecord(offsetMs, skill, dur, applier, (uint)category, st));
	}

	public void RecordItemUse(int offsetMs, uint templateId, string name, string iconName)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return;
		}
		if (ItemLog == null)
		{
			ItemLog = new List<ItemUseRecord>(8);
		}
		for (int i = ItemLog.Count - 1; i >= 0; i--)
		{
			ItemUseRecord prev = ItemLog[i];
			if (offsetMs - prev.OffsetMs > 1500)
			{
				break;
			}
			if (System.Math.Abs(offsetMs - prev.OffsetMs) <= 1500 && string.Equals(prev.Name, name, System.StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
		}
		if (ItemLog.Count >= 1000)
		{
			return;
		}
		ItemLog.Add(new ItemUseRecord(offsetMs, templateId, name, iconName ?? ""));
	}

	private SkillStats Skill(ushort id, uint viaSummon = 0u)
	{
		ulong key = id | ((ulong)viaSummon << 32);
		if (!Skills.TryGetValue(key, out SkillStats value))
		{
			Dictionary<ulong, SkillStats> skills = Skills;
			SkillStats skillStats = new SkillStats
			{
				SkillId = id,
				SummonId = viaSummon
			};
			value = skillStats;
			skills[key] = skillStats;
		}
		return value;
	}

	public void AddHit(long t, uint target, int dmg, ushort skill, AttackStatus st, uint viaSummon = 0u)
	{
		if (t < FirstMs)
		{
			FirstMs = t;
		}
		if (t > LastMs)
		{
			LastMs = t;
		}
		SkillStats skillStats = Skill(skill, viaSummon);
		if (dmg <= 0 && (AttackStatusCodec.IsAvoided(st) || (st & AttackStatus.Block) != 0))
		{
			Avoided++;
			skillStats.Avoided++;
			if ((st & AttackStatus.Dodge) != 0)
			{
				skillStats.Dodged++;
			}
			if ((st & AttackStatus.Parry) != 0)
			{
				skillStats.Parried++;
			}
			if ((st & AttackStatus.Block) != 0)
			{
				skillStats.Blocked++;
			}
			if ((st & AttackStatus.Resist) != 0)
			{
				skillStats.Resisted++;
			}
			skillStats.AddAvoidedTarget(target, st);
		}
		else if (dmg > 0)
		{
			if ((st & AttackStatus.Shared) != 0)
			{
				skillStats.Shared = true;
			}
			bool flag = (st & AttackStatus.Critical) != 0;
			TotalDamage += dmg;
			bool flag2 = (st & (AttackStatus.Shared | AttackStatus.Estimated)) != 0;
			if (flag2)
			{
				EstimatedDamage += dmg;
				skillStats.EstimatedDamage += dmg;
			}
			Hits++;
			if (flag)
			{
				Crits++;
			}
			if (dmg > MaxHit)
			{
				MaxHit = dmg;
			}
			skillStats.Total += dmg;
			skillStats.Hits++;
			if (flag)
			{
				skillStats.Crits++;
			}
			if (dmg > skillStats.Max)
			{
				skillStats.Max = dmg;
			}
			if ((st & AttackStatus.Dodge) != 0)
			{
				skillStats.Dodged++;
			}
			if ((st & AttackStatus.Parry) != 0)
			{
				skillStats.Parried++;
			}
			if ((st & AttackStatus.Block) != 0)
			{
				skillStats.Blocked++;
			}
			if ((st & AttackStatus.Resist) != 0)
			{
				skillStats.Resisted++;
			}
			skillStats.AddTarget(target, dmg, flag, flag2, st);
			ByTarget[target] = ByTarget.GetValueOrDefault(target) + dmg;
		}
	}

	private SkillStats TakenSkill(ushort id)
	{
		if (!TakenSkills.TryGetValue(id, out SkillStats? value))
		{
			value = new SkillStats
			{
				SkillId = id
			};
			TakenSkills[id] = value;
		}
		return value;
	}

	public void AddHitTaken(long t, uint attacker, int dmg, ushort skill, AttackStatus st)
	{
		if (dmg <= 0 && (AttackStatusCodec.IsAvoided(st) || (st & AttackStatus.Block) != 0))
		{
			SkillStats skillStats = TakenSkill(skill);
			AvoidedTaken++;
			skillStats.Avoided++;
			if ((st & AttackStatus.Dodge) != 0)
			{
				skillStats.Dodged++;
			}
			if ((st & AttackStatus.Parry) != 0)
			{
				skillStats.Parried++;
			}
			if ((st & AttackStatus.Block) != 0)
			{
				skillStats.Blocked++;
			}
			if ((st & AttackStatus.Resist) != 0)
			{
				skillStats.Resisted++;
			}
			skillStats.AddAvoidedTarget(attacker, st);
		}
		else if (dmg > 0)
		{
			if (t < FirstMs)
			{
				FirstMs = t;
			}
			if (t > LastMs)
			{
				LastMs = t;
			}
			SkillStats skillStats = TakenSkill(skill);
			bool flag = (st & AttackStatus.Critical) != 0;
			DamageTaken += dmg;
			HitsTaken++;
			if (flag)
			{
				CritsTaken++;
			}
			if (dmg > MaxHitTaken)
			{
				MaxHitTaken = dmg;
			}
			skillStats.Total += dmg;
			skillStats.Hits++;
			if (flag)
			{
				skillStats.Crits++;
			}
			if (dmg > skillStats.Max)
			{
				skillStats.Max = dmg;
			}
			if ((st & AttackStatus.Dodge) != 0)
			{
				skillStats.Dodged++;
			}
			if ((st & AttackStatus.Parry) != 0)
			{
				skillStats.Parried++;
			}
			if ((st & AttackStatus.Block) != 0)
			{
				skillStats.Blocked++;
			}
			if ((st & AttackStatus.Resist) != 0)
			{
				skillStats.Resisted++;
			}
			if (attacker != 0)
			{
				skillStats.AddTarget(attacker, dmg, flag, false, st);
			}
		}
	}

	public void AddHeal(long t, int amount, ushort skill, bool estimated = false, uint target = 0u)
	{
		if (t < FirstMs)
		{
			FirstMs = t;
		}
		if (t > LastMs)
		{
			LastMs = t;
		}
		Healing += amount;
		if (estimated)
		{
			EstimatedHealing += amount;
		}
		SkillStats sk = Skill(skill);
		sk.Healing += amount;
		if (target != 0)
		{
			sk.AddHealTarget(target, amount, estimated);
		}
	}

	public void AddCc(long t, uint target, long durationMs, ushort skillId, CcCategory category, bool isGodstone)
	{
		if (durationMs <= 0)
		{
			return;
		}
		if (t > 0 && t < FirstMs)
		{
			FirstMs = t;
		}
		if (t > LastMs)
		{
			LastMs = t;
		}
		CcMs += durationMs;
		CcCount++;
		if (isGodstone)
		{
			GodstoneCcProcs++;
			GodstoneCcMs += durationMs;
		}
		if (!CcSkills.TryGetValue(skillId, out CcSkillStats? sk))
		{
			sk = new CcSkillStats
			{
				SkillId = skillId,
				Category = category,
				IsGodstone = isGodstone
			};
			CcSkills[skillId] = sk;
		}
		else
		{
			if (sk.Category == CcCategory.None && category != CcCategory.None)
			{
				sk.Category = category;
			}
			sk.IsGodstone |= isGodstone;
		}
		sk.TotalMs += durationMs;
		sk.Count++;
		if (durationMs > sk.MaxMs)
		{
			sk.MaxMs = durationMs;
		}
		sk.AddTarget(target, durationMs);
	}

	public void AddCcTaken(long t, uint attacker, long durationMs, ushort skillId, CcCategory category, bool isGodstone)
	{
		if (durationMs <= 0)
		{
			return;
		}
		if (t > 0 && t < FirstMs)
		{
			FirstMs = t;
		}
		if (t > LastMs)
		{
			LastMs = t;
		}
		CcTakenMs += durationMs;
		CcTakenCount++;
		if (isGodstone)
		{
			GodstoneCcTakenProcs++;
			GodstoneCcTakenMs += durationMs;
		}
		if (!CcTakenSkills.TryGetValue(skillId, out CcSkillStats? sk))
		{
			sk = new CcSkillStats
			{
				SkillId = skillId,
				Category = category,
				IsGodstone = isGodstone
			};
			CcTakenSkills[skillId] = sk;
		}
		else
		{
			if (sk.Category == CcCategory.None && category != CcCategory.None)
			{
				sk.Category = category;
			}
			sk.IsGodstone |= isGodstone;
		}
		sk.TotalMs += durationMs;
		sk.Count++;
		if (durationMs > sk.MaxMs)
		{
			sk.MaxMs = durationMs;
		}
		sk.AddTarget(attacker, durationMs);
	}

	public void Fold(CombatantStats o)
	{
		TotalDamage += o.TotalDamage;
		EstimatedDamage += o.EstimatedDamage;
		DamageTaken += o.DamageTaken;
		HitsTaken += o.HitsTaken;
		CritsTaken += o.CritsTaken;
		AvoidedTaken += o.AvoidedTaken;
		if (o.MaxHitTaken > MaxHitTaken)
		{
			MaxHitTaken = o.MaxHitTaken;
		}
		Healing += o.Healing;
		EstimatedHealing += o.EstimatedHealing;
		CcMs += o.CcMs;
		CcCount += o.CcCount;
		GodstoneCcProcs += o.GodstoneCcProcs;
		GodstoneCcMs += o.GodstoneCcMs;
		CcTakenMs += o.CcTakenMs;
		CcTakenCount += o.CcTakenCount;
		GodstoneCcTakenProcs += o.GodstoneCcTakenProcs;
		GodstoneCcTakenMs += o.GodstoneCcTakenMs;
		Hits += o.Hits;
		Crits += o.Crits;
		Avoided += o.Avoided;
		if (o.MaxHit > MaxHit)
		{
			MaxHit = o.MaxHit;
		}
		if (o.FirstMs < FirstMs)
		{
			FirstMs = o.FirstMs;
		}
		if (o.LastMs > LastMs)
		{
			LastMs = o.LastMs;
		}
		foreach (KeyValuePair<ulong, SkillStats> skill in o.Skills)
		{
			skill.Deconstruct(out var key, out var value);
			ulong key2 = key;
			SkillStats skillStats = value;
			if (!Skills.TryGetValue(key2, out SkillStats value2))
			{
				Dictionary<ulong, SkillStats> skills = Skills;
				SkillStats skillStats2 = new SkillStats
				{
					SkillId = skillStats.SkillId,
					SummonId = skillStats.SummonId,
					Name = skillStats.Name
				};
				value2 = skillStats2;
				skills[key2] = skillStats2;
			}
			value2.Total += skillStats.Total;
			value2.Hits += skillStats.Hits;
			value2.Crits += skillStats.Crits;
			value2.Avoided += skillStats.Avoided;
			value2.EstimatedDamage += skillStats.EstimatedDamage;
			value2.Dodged += skillStats.Dodged;
			value2.Parried += skillStats.Parried;
			value2.Blocked += skillStats.Blocked;
			value2.Resisted += skillStats.Resisted;
			value2.Healing += skillStats.Healing;
			if (skillStats.Max > value2.Max)
			{
				value2.Max = skillStats.Max;
			}
			if (skillStats.Shared)
			{
				value2.Shared = true;
			}
			value = value2;
			if (value.Name == null)
			{
				value.Name = skillStats.Name;
			}
			foreach (var (tgtId, tgtStats) in skillStats.ByTarget)
			{
				value2.ByTarget.TryGetValue(tgtId, out var curTgt);
				curTgt.Damage += tgtStats.Damage;
				curTgt.EstimatedDamage += tgtStats.EstimatedDamage;
				curTgt.Hits += tgtStats.Hits;
				curTgt.Crits += tgtStats.Crits;
				curTgt.Avoided += tgtStats.Avoided;
				curTgt.Dodged += tgtStats.Dodged;
				curTgt.Parried += tgtStats.Parried;
				curTgt.Blocked += tgtStats.Blocked;
				curTgt.Resisted += tgtStats.Resisted;
				if (tgtStats.Max > curTgt.Max)
				{
					curTgt.Max = tgtStats.Max;
				}
				value2.ByTarget[tgtId] = curTgt;
			}
			foreach (var (tgtId, tgtStats) in skillStats.HealByTarget)
			{
				value2.HealByTarget.TryGetValue(tgtId, out var curTgt);
				curTgt.Damage += tgtStats.Damage;
				curTgt.EstimatedDamage += tgtStats.EstimatedDamage;
				curTgt.Hits += tgtStats.Hits;
				if (tgtStats.Max > curTgt.Max)
				{
					curTgt.Max = tgtStats.Max;
				}
				value2.HealByTarget[tgtId] = curTgt;
			}
		}
		if (o.AliveSpans != null && o.AliveSpans.Count > 0)
		{
			if (AliveSpans == null)
			{
				AliveSpans = new List<(long, long)>(o.AliveSpans.Count);
			}
			AliveSpans.AddRange(o.AliveSpans);
		}
		foreach (var (tgtId, tgtDmg) in o.ByTarget)
		{
			ByTarget[tgtId] = ByTarget.GetValueOrDefault(tgtId) + tgtDmg;
		}
		foreach (KeyValuePair<ushort, SkillStats> skill in o.TakenSkills)
		{
			ushort key2 = skill.Key;
			SkillStats skillStats = skill.Value;
			if (!TakenSkills.TryGetValue(key2, out SkillStats? value2))
			{
				value2 = new SkillStats
				{
					SkillId = skillStats.SkillId,
					Name = skillStats.Name
				};
				TakenSkills[key2] = value2;
			}
			value2.Total += skillStats.Total;
			value2.Hits += skillStats.Hits;
			value2.Crits += skillStats.Crits;
			value2.Avoided += skillStats.Avoided;
			value2.Dodged += skillStats.Dodged;
			value2.Parried += skillStats.Parried;
			value2.Blocked += skillStats.Blocked;
			value2.Resisted += skillStats.Resisted;
			if (skillStats.Max > value2.Max)
			{
				value2.Max = skillStats.Max;
			}
			if (value2.Name == null)
			{
				value2.Name = skillStats.Name;
			}
			foreach (var (attId, attStats) in skillStats.ByTarget)
			{
				value2.ByTarget.TryGetValue(attId, out var curAtt);
				curAtt.Damage += attStats.Damage;
				curAtt.EstimatedDamage += attStats.EstimatedDamage;
				curAtt.Hits += attStats.Hits;
				curAtt.Crits += attStats.Crits;
				curAtt.Avoided += attStats.Avoided;
				curAtt.Dodged += attStats.Dodged;
				curAtt.Parried += attStats.Parried;
				curAtt.Blocked += attStats.Blocked;
				curAtt.Resisted += attStats.Resisted;
				if (attStats.Max > curAtt.Max)
				{
					curAtt.Max = attStats.Max;
				}
				value2.ByTarget[attId] = curAtt;
			}
		}
		foreach (var (ccSkillId, ccSkill) in o.CcSkills)
		{
			if (!CcSkills.TryGetValue(ccSkillId, out CcSkillStats? dest))
			{
				dest = new CcSkillStats
				{
					SkillId = ccSkill.SkillId,
					Category = ccSkill.Category,
					IsGodstone = ccSkill.IsGodstone
				};
				CcSkills[ccSkillId] = dest;
			}
			else
			{
				if (dest.Category == CcCategory.None && ccSkill.Category != CcCategory.None)
				{
					dest.Category = ccSkill.Category;
				}
				dest.IsGodstone |= ccSkill.IsGodstone;
			}
			dest.TotalMs += ccSkill.TotalMs;
			dest.Count += ccSkill.Count;
			if (ccSkill.MaxMs > dest.MaxMs)
			{
				dest.MaxMs = ccSkill.MaxMs;
			}
			foreach (var (tgtId, tgtCc) in ccSkill.ByTarget)
			{
				dest.ByTarget.TryGetValue(tgtId, out var curTgt);
				curTgt.TotalMs += tgtCc.TotalMs;
				curTgt.Count += tgtCc.Count;
				if (tgtCc.MaxMs > curTgt.MaxMs)
				{
					curTgt.MaxMs = tgtCc.MaxMs;
				}
				dest.ByTarget[tgtId] = curTgt;
			}
		}
		foreach (var (ccSkillId, ccSkill) in o.CcTakenSkills)
		{
			if (!CcTakenSkills.TryGetValue(ccSkillId, out CcSkillStats? dest))
			{
				dest = new CcSkillStats
				{
					SkillId = ccSkill.SkillId,
					Category = ccSkill.Category,
					IsGodstone = ccSkill.IsGodstone
				};
				CcTakenSkills[ccSkillId] = dest;
			}
			else
			{
				if (dest.Category == CcCategory.None && ccSkill.Category != CcCategory.None)
				{
					dest.Category = ccSkill.Category;
				}
				dest.IsGodstone |= ccSkill.IsGodstone;
			}
			dest.TotalMs += ccSkill.TotalMs;
			dest.Count += ccSkill.Count;
			if (ccSkill.MaxMs > dest.MaxMs)
			{
				dest.MaxMs = ccSkill.MaxMs;
			}
			foreach (var (attId, attCc) in ccSkill.ByTarget)
			{
				dest.ByTarget.TryGetValue(attId, out var curAtt);
				curAtt.TotalMs += attCc.TotalMs;
				curAtt.Count += attCc.Count;
				if (attCc.MaxMs > curAtt.MaxMs)
				{
					curAtt.MaxMs = attCc.MaxMs;
				}
				dest.ByTarget[attId] = curAtt;
			}
		}
	}
}
