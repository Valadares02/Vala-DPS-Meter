namespace AionDps.Core.Model;

public interface INameResolver
{
	string? ResolveNpc(uint templateId);

	byte ResolveNpcGrade(uint templateId);

	string? ResolveSkill(ushort skillId);

	bool IsSummonSkill(ushort skillId);

	int SkillCastMs(ushort skillId);

	string? SkillIcon(ushort skillId);

	bool IsSummonedName(string? name);

	byte ProcElementBit(ushort skillId);

	PlayerClass ProcSkillClass(ushort skillId);

	ProcKind ProcStatusKind(ushort skillId);

	CcSkillInfo ResolveCc(ushort skillId)
	{
		return default(CcSkillInfo);
	}

	ItemInfo? ResolveItem(uint templateId);

	uint ItemTemplateByNameId(uint nameId);

	uint ItemTemplateByName(string name)
	{
		return 0u;
	}
}
