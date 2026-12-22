namespace AionDps.Core.Protocol;

public enum EventKind : byte
{
	SelfIdentity = 0,
	None = SelfIdentity,
	Damage = 1,
	DotDamage = 2,
	Heal = 3,
	SkillCastStart = 4,
	HpUpdate = 5,
	SpawnPlayer = 6,
	SpawnNpc = 7,
	Despawn = 8,
	WorldEnter = 9,
	GroupMember = 10,
	AllianceMember = 11,
	SystemMessage = 12,
	EffectList = 13,
	Effect = 14,
	DuelResult = 15,
	Kinah = 16,
	ItemListed = 17,
	ItemAdd = 18,
	ItemStack = 19,
	LootRoll = 20,
	GroupMemberLeft = 21,
	AllianceMemberLeft = 22,
	DuelStart = 23
}
