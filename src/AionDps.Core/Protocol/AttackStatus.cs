using System;

namespace AionDps.Core.Protocol;

[Flags]
public enum AttackStatus
{
	None = 0,
	Dodge = 2,
	Parry = 4,
	Block = 8,
	Resist = 0x10,
	Critical = 0x20,
	Cast = 0x4000,
	Heal = 0x1000,
	Buff = 0x800,
	Debuff = 0x400,
	EffectEnd = 0x200,
	Shared = 0x2000,
	Estimated = 0x8000,
	Unassigned = 0x10000
}
