using System.Collections.Generic;
using AionDps.Core.Protocol;

namespace AionDps.Core.Model;

public sealed class SkillStats
{
	public ushort SkillId;

	public long Total;

	public long EstimatedDamage;

	public int Hits;

	public int Crits;

	public int Avoided;

	public bool Shared;

	public int Dodged;

	public int Parried;

	public int Blocked;

	public int Resisted;

	public int Max;

	public long Healing;

	public string? Name;

	public uint SummonId;

	public readonly Dictionary<uint, SkillTargetStats> ByTarget = new Dictionary<uint, SkillTargetStats>(4);

	public readonly Dictionary<uint, SkillTargetStats> HealByTarget = new Dictionary<uint, SkillTargetStats>(2);

	public void AddTarget(uint target, int dmg, bool crit, bool estimated, AttackStatus st = AttackStatus.None)
	{
		ByTarget.TryGetValue(target, out var value);
		value.Damage += dmg;
		if (estimated)
		{
			value.EstimatedDamage += dmg;
		}
		value.Hits++;
		if (crit)
		{
			value.Crits++;
		}
		if (dmg > value.Max)
		{
			value.Max = dmg;
		}
		if ((st & AttackStatus.Dodge) != 0)
		{
			value.Dodged++;
		}
		if ((st & AttackStatus.Parry) != 0)
		{
			value.Parried++;
		}
		if ((st & AttackStatus.Block) != 0)
		{
			value.Blocked++;
		}
		if ((st & AttackStatus.Resist) != 0)
		{
			value.Resisted++;
		}
		ByTarget[target] = value;
	}

	public void AddAvoidedTarget(uint target, AttackStatus st)
	{
		if (target == 0)
		{
			return;
		}
		ByTarget.TryGetValue(target, out var value);
		value.Avoided++;
		if ((st & AttackStatus.Dodge) != 0)
		{
			value.Dodged++;
		}
		if ((st & AttackStatus.Parry) != 0)
		{
			value.Parried++;
		}
		if ((st & AttackStatus.Block) != 0)
		{
			value.Blocked++;
		}
		if ((st & AttackStatus.Resist) != 0)
		{
			value.Resisted++;
		}
		ByTarget[target] = value;
	}

	public void AddHealTarget(uint target, int amount, bool estimated)
	{
		HealByTarget.TryGetValue(target, out var value);
		value.Damage += amount;
		if (estimated)
		{
			value.EstimatedDamage += amount;
		}
		value.Hits++;
		if (amount > value.Max)
		{
			value.Max = amount;
		}
		HealByTarget[target] = value;
	}
}
