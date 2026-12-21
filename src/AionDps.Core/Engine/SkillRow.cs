using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public sealed class SkillRow
{
	public string PetName = "";

	public string IconName = "";

	public ushort Id;

	public string Name = "";

	public long Damage;

	public long EstimatedDamage;

	public long Healing;

	public int Hits;

	public int Avoided;

	public int Dodged;

	public int Parried;

	public int Blocked;

	public int Resisted;

	public double CritPct;

	public int MaxHit;

	public CcCategory CcCategory;

	public bool IsGodstone;
}
