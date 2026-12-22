using AionDps.Core.Model;

namespace AionDps.Core.Protocol;

public readonly struct CombatEvent
{
	public readonly EventKind Kind;

	public readonly long TimeMs;

	public readonly uint SourceId;

	public readonly uint TargetId;

	public readonly int Damage;

	public readonly ushort SkillId;

	public readonly AttackStatus Status;

	public readonly byte TargetHpPct;

	public readonly uint TemplateId;

	public readonly string? Name;

	public readonly string? Name2;

	public readonly float X;

	public readonly float Y;

	public readonly float Z;

	public readonly bool Replay;

	public readonly PlayerClass Class;

	public readonly ushort Level;

	public readonly ushort LogId;

	public readonly byte GodstoneMask;

	public readonly byte Race;

	public readonly byte Heading;

	public readonly byte SpellStatus;

	public readonly long Amount;

	private CombatEvent(EventKind kind, long timeMs, uint src, uint dst, int dmg, ushort skill, AttackStatus st, byte hp, uint template, string? name, float x = 0f, float y = 0f, float z = 0f, bool replay = false, ushort logId = 0, string? name2 = null, long amount = 0L, byte heading = byte.MaxValue, byte spellStatus = 0)
	{
		Kind = kind;
		TimeMs = timeMs;
		SourceId = src;
		TargetId = dst;
		Damage = dmg;
		SkillId = skill;
		Status = st;
		TargetHpPct = hp;
		TemplateId = template;
		Name = name;
		Name2 = name2;
		X = x;
		Y = y;
		Z = z;
		Replay = replay;
		Class = PlayerClass.Unknown;
		Level = 0;
		LogId = logId;
		GodstoneMask = 0;
		Race = byte.MaxValue;
		Heading = heading;
		SpellStatus = spellStatus;
		Amount = amount;
	}

	private CombatEvent(long t, uint id, string? name, uint model, float x, float y, float z, PlayerClass cls, ushort level, byte godstoneMask, byte race, bool replay = false, byte heading = byte.MaxValue)
		: this(EventKind.SpawnPlayer, t, id, 0u, 0, 0, AttackStatus.None, 0, model, name, x, y, z, replay, 0, null, 0L, heading)
	{
		Class = cls;
		Level = level;
		GodstoneMask = godstoneMask;
		Race = race;
	}

	public static CombatEvent Hit(long t, uint src, uint dst, int dmg, ushort skill, AttackStatus st, byte hp, byte spellStatus = 0)
	{
		return new CombatEvent(EventKind.Damage, t, src, dst, dmg, skill, st, hp, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L, byte.MaxValue, spellStatus);
	}

	public static CombatEvent Dot(long t, uint dst, int dmg, ushort skill, byte hp, ushort logId)
	{
		return new CombatEvent(EventKind.DotDamage, t, 0u, dst, dmg, skill, AttackStatus.None, hp, 0u, null, 0f, 0f, 0f, replay: false, logId, null, 0L);
	}

	public static CombatEvent Healed(long t, uint src, uint dst, int amount, ushort skill, byte hp)
	{
		return new CombatEvent(EventKind.Heal, t, src, dst, amount, skill, AttackStatus.None, hp, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent CastStart(long t, uint src, uint dst, ushort skill)
	{
		return new CombatEvent(EventKind.SkillCastStart, t, src, dst, 0, skill, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Hp(long t, uint obj, byte hp)
	{
		return new CombatEvent(EventKind.HpUpdate, t, 0u, obj, 0, 0, AttackStatus.None, hp, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Member(long t, uint memberId, uint teamId, bool alliance)
	{
		return new CombatEvent(alliance ? EventKind.AllianceMember : EventKind.GroupMember, t, memberId, 0u, 0, 0, AttackStatus.None, 0, teamId, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent MemberLeft(long t, uint memberId, uint teamId, bool alliance)
	{
		return new CombatEvent(alliance ? EventKind.AllianceMemberLeft : EventKind.GroupMemberLeft, t, memberId, 0u, 0, 0, AttackStatus.None, 0, teamId, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Player(long t, uint id, string? name, uint model, float x, float y, float z, PlayerClass cls = PlayerClass.Unknown, ushort level = 0, byte godstoneMask = 0, byte race = byte.MaxValue, bool replay = false, byte heading = byte.MaxValue)
	{
		return new CombatEvent(t, id, name, model, x, y, z, cls, level, godstoneMask, race, replay, heading);
	}

	public static CombatEvent Npc(long t, uint id, uint template, uint owner, float x = 0f, float y = 0f, float z = 0f, bool replay = false, byte hpPct = byte.MaxValue)
	{
		return new CombatEvent(EventKind.SpawnNpc, t, id, owner, 0, 0, AttackStatus.None, hpPct, template, null, x, y, z, replay, 0, null, 0L);
	}

	public static CombatEvent Npc(long t, uint id, uint template)
	{
		return new CombatEvent(EventKind.SpawnNpc, t, id, 0u, 0, 0, AttackStatus.None, byte.MaxValue, template, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Remove(long t, uint id)
	{
		return new CombatEvent(EventKind.Despawn, t, id, 0u, 0, 0, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Self(long t, uint objectId)
	{
		return new CombatEvent(EventKind.SelfIdentity, t, objectId, 0u, 0, 0, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent World(long t, uint worldId, float x, float y, float z, bool replay = false, int personal = 0, uint instanceId = 0u, uint rawD0 = 0u, uint rawD1 = 0u, byte heading = byte.MaxValue)
	{
		return new CombatEvent(EventKind.WorldEnter, t, worldId, rawD1, personal, 0, AttackStatus.None, 0, instanceId, null, x, y, z, replay, 0, null, rawD0, heading);
	}

	public static CombatEvent SysMsg(long t, uint code, string? text, string? text2, int value)
	{
		return new CombatEvent(EventKind.SystemMessage, t, 0u, 0u, value, 0, AttackStatus.None, 0, code, text, 0f, 0f, 0f, replay: false, 0, text2, 0L);
	}

	public static CombatEvent Kinah(long t, uint itemId, long total, int updateType, bool listing, bool replay = false)
	{
		return new CombatEvent(EventKind.Kinah, t, itemId, 0u, updateType, 0, AttackStatus.None, 0, listing ? 1u : 0u, null, 0f, 0f, 0f, replay, 0, null, total);
	}

	public static CombatEvent ItemListed(long t, uint itemId, uint templateId, long count, bool replay = false)
	{
		return new CombatEvent(EventKind.ItemListed, t, itemId, 0u, 0, 0, AttackStatus.None, 0, templateId, null, 0f, 0f, 0f, replay, 0, null, count);
	}

	public static CombatEvent ItemAdd(long t, uint itemId, uint templateId, long count, int addType)
	{
		return new CombatEvent(EventKind.ItemAdd, t, itemId, 0u, addType, 0, AttackStatus.None, 0, templateId, null, 0f, 0f, 0f, replay: false, 0, null, count);
	}

	public static CombatEvent ItemStack(long t, uint itemId, uint nameId, long count, int updateType, string? itemName = null, bool replay = false)
	{
		return new CombatEvent(EventKind.ItemStack, t, itemId, 0u, updateType, 0, AttackStatus.None, 0, nameId, itemName, 0f, 0f, 0f, replay, 0, null, count);
	}

	public static CombatEvent LootRoll(long t, uint corpse, int index, uint itemId, uint player, uint luck)
	{
		return new CombatEvent(EventKind.LootRoll, t, player, corpse, (int)luck, (ushort)index, AttackStatus.None, 0, itemId, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent EffectList(long t, uint effected, int count)
	{
		return new CombatEvent(EventKind.EffectList, t, 0u, effected, count, 0, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Effect(long t, uint effected, uint effector, ushort skill, int remainingMs)
	{
		return new CombatEvent(EventKind.Effect, t, effector, effected, remainingMs, skill, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent Duel(long t, byte result, string? opponent)
	{
		return new CombatEvent(EventKind.DuelResult, t, 0u, 0u, result, 0, AttackStatus.None, 0, 0u, opponent, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}

	public static CombatEvent DuelStarted(long t, uint opponentId)
	{
		return new CombatEvent(EventKind.DuelStart, t, opponentId, 0u, 0, 0, AttackStatus.None, 0, 0u, null, 0f, 0f, 0f, replay: false, 0, null, 0L);
	}
}
