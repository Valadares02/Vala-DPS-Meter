using AionDps.Core.Protocol;

namespace AionDps.Core.Model;

public readonly struct HitRecord(int offsetMs, ushort skill, int dmg, uint target, uint viaSummon, AttackStatus st)
{
	public readonly int OffsetMs = offsetMs;

	public readonly ushort SkillId = skill;

	public readonly int Damage = dmg;

	public readonly uint TargetId = target;

	public readonly uint ViaSummon = viaSummon;

	public readonly AttackStatus Status = st;
}

public readonly record struct ItemUseRecord(int OffsetMs, uint TemplateId, string Name, string IconName);
