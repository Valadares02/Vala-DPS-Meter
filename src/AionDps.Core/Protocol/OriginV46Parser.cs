using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using AionDps.Core.Model;

namespace AionDps.Core.Protocol;

public sealed class OriginV46Parser
{
	public const int PayloadStart = 5;

	private static readonly HashSet<uint> AttackTypeWide = new HashSet<uint>
	{
		1u, 2u, 33u, 34u, 65u, 66u, 1025u, 1026u, 1057u, 1089u,
		1090u
	};

	private static readonly HashSet<byte> HitTypeAdd28 = new HashSet<byte>
	{
		1, 3, 9, 11, 16, 17, 18, 24, 33, 35,
		48, 49
	};

	private static readonly HashSet<byte> HitTypeAdd12 = new HashSet<byte> { 8, 9, 10, 11, 24, 40 };

	private static readonly HashSet<byte> B3Add12 = new HashSet<byte> { 1, 2, 4, 8, 33, 34, 36, 40, 65, 66, 68, 72 };

	private static readonly HashSet<byte> B3Add1 = new HashSet<byte> { 16, 48, 80 };

	private static readonly HashSet<byte> B7Add12 = new HashSet<byte>
	{
		2, 18, 22, 24, 28, 38, 50, 54, 82, 86,
		114, 118
	};

	private static readonly HashSet<ushort> NonDamageSkills = new HashSet<ushort> { 1771, 1788, 2642 };

	private static readonly Dictionary<uint, byte> GodstoneElement = new Dictionary<uint, byte>
	{
		{ 168000028u, 1 },
		{ 168000029u, 1 },
		{ 168000030u, 4 },
		{ 168000031u, 4 },
		{ 168000043u, 1 },
		{ 168000044u, 2 },
		{ 168000045u, 4 },
		{ 168000046u, 8 },
		{ 168000047u, 1 },
		{ 168000048u, 2 },
		{ 168000049u, 4 },
		{ 168000050u, 8 },
		{ 168000051u, 1 },
		{ 168000052u, 2 },
		{ 168000053u, 4 },
		{ 168000054u, 8 },
		{ 168000055u, 1 },
		{ 168000056u, 2 },
		{ 168000057u, 4 },
		{ 168000058u, 8 },
		{ 168000126u, 1 },
		{ 168000127u, 2 },
		{ 168000128u, 4 },
		{ 168000129u, 8 },
		{ 168000130u, 1 },
		{ 168000131u, 2 },
		{ 168000132u, 4 },
		{ 168000133u, 8 },
		{ 168000141u, 1 },
		{ 168000142u, 2 },
		{ 168000143u, 4 },
		{ 168000144u, 8 },
		{ 168000145u, 1 },
		{ 168000146u, 2 },
		{ 168000147u, 4 },
		{ 168000148u, 8 },
		{ 168000149u, 1 },
		{ 168000150u, 2 },
		{ 168000151u, 4 },
		{ 168000152u, 8 },
		{ 168000153u, 1 },
		{ 168000154u, 2 },
		{ 168000155u, 4 },
		{ 168000156u, 8 }
	};

	public long Seen;

	public long Parsed;

	public long Unparsed;

	public long Hits;

	public long Truncated;

	public long Br43TargetAbsent;

	public long Br43CastType2;

	public long Br43Header;

	public long Br43MultiHit;

	public long Br43MultiSub;

	public long Br43B3Add12;

	public long Br43B3Add1;

	public long Br43B7Add12;

	public long Br43Sub28;

	public long Br43Sub12;

	public long Br54Wide;

	public long Br54MultiHit;

	public long Br25Desc;

	public long Br25Str;

	public long Br50Type2;

	public long Br50Type1;

	public long Br50Other;

	public long Br185Result;

	public long Br185Other;

	public long Br26Kinah;

	public long Br29Kinah;

	public long Br26Items;

	public long Br26Clipped;

	public long Br27Items;

	public long Br27Odd;

	public long Br29Stack;

	public long Br135Roll;

	private bool _replay;

	private readonly Dictionary<int, long> _unparsedByOpcode = new Dictionary<int, long>();

	private readonly List<CombatEvent> _out = new List<CombatEvent>(16);

	private const uint KinahTemplateId = 182400001u;

	private const uint KinahNameId = 1403355u;

	public IReadOnlyDictionary<int, long> UnparsedByOpcode
	{
		get
		{
			lock (_unparsedByOpcode)
			{
				return new Dictionary<int, long>(_unparsedByOpcode);
			}
		}
	}

	internal PacketReadFailure? LastReadFailure { get; private set; }

	public IReadOnlyList<KeyValuePair<string, long>> BranchCounts()
	{
		return new KeyValuePair<string, long>[27]
		{
			new KeyValuePair<string, long>("op43 target absent (tflag != 0)", Br43TargetAbsent),
			new KeyValuePair<string, long>("op43 castType 2 (+8)", Br43CastType2),
			new KeyValuePair<string, long>("op43 headerFlag (+13)", Br43Header),
			new KeyValuePair<string, long>("op43 multi-hit (hits > 1)", Br43MultiHit),
			new KeyValuePair<string, long>("op43 multi-sub (subs > 1)", Br43MultiSub),
			new KeyValuePair<string, long>("op43 b3 +12", Br43B3Add12),
			new KeyValuePair<string, long>("op43 b3 +1", Br43B3Add1),
			new KeyValuePair<string, long>("op43 b7 +12", Br43B7Add12),
			new KeyValuePair<string, long>("op43 sub hitType +28", Br43Sub28),
			new KeyValuePair<string, long>("op43 sub hitType +12", Br43Sub12),
			new KeyValuePair<string, long>("op54 wide attackType (+12)", Br54Wide),
			new KeyValuePair<string, long>("op54 multi-hit (n > 1)", Br54MultiHit),
			new KeyValuePair<string, long>("op25 description-id param", Br25Desc),
			new KeyValuePair<string, long>("op25 string param", Br25Str),
			new KeyValuePair<string, long>("op50 type 2 (player, effector)", Br50Type2),
			new KeyValuePair<string, long>("op50 type 1 (no effector)", Br50Type1),
			new KeyValuePair<string, long>("op50 other type", Br50Other),
			new KeyValuePair<string, long>("op185 duel result", Br185Result),
			new KeyValuePair<string, long>("op185 other (start / end)", Br185Other),
			new KeyValuePair<string, long>("op26 kinah in the login listing", Br26Kinah),
			new KeyValuePair<string, long>("op29 kinah update", Br29Kinah),
			new KeyValuePair<string, long>("op26 item listed", Br26Items),
			new KeyValuePair<string, long>("op26 listing clipped by the ring", Br26Clipped),
			new KeyValuePair<string, long>("op27 item added", Br27Items),
			new KeyValuePair<string, long>("op27 odd record (count taken as 1)", Br27Odd),
			new KeyValuePair<string, long>("op29 stack count", Br29Stack),
			new KeyValuePair<string, long>("op135 party roll", Br135Roll)
		};
	}

	private bool FailRead(string stage, int offset, uint target = 0u, ushort? skill = null, uint[]? targets = null)
	{
		LastReadFailure = new PacketReadFailure(stage, offset, skill, targets ?? ((target == 0) ? Array.Empty<uint>() : new uint[1] { target }));
		return false;
	}

	private void FailAtPrefix(int opcode, ReadOnlySpan<byte> body, string stage)
	{
		uint target = 0u;
		ushort? skill = null;
		switch (opcode)
		{
		case 54:
			if (body.Length >= 18)
			{
				target = U32(body, 14);
			}
			break;
		case 43:
			if (body.Length >= 10)
			{
				bool flag3 = body[9] == 0;
				if (flag3 && body.Length >= 14)
				{
					target = U32(body, 10);
				}
				int num = (flag3 ? 14 : 22);
				if (body.Length >= num + 2)
				{
					skill = U16(body, num);
				}
			}
			break;
		case 5:
			if (body.Length >= 9)
			{
				target = U32(body, 5);
			}
			if (body.Length >= 17)
			{
				skill = U16(body, 15);
			}
			break;
		case 33:
		{
			if (body.Length >= 11)
			{
				skill = U16(body, 9);
			}
			bool flag = body.Length >= 17;
			if (flag)
			{
				byte b = body[12];
				bool flag2 = ((b == 0 || (uint)(b - 3) <= 1u || b == 198) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				target = U32(body, 13);
			}
			break;
		}
		}
		FailRead(stage, body.Length, target, skill);
	}

	public IReadOnlyList<CombatEvent> Parse(int opcode, ReadOnlySpan<byte> body, long timeMs, int declaredLen = 0, bool replay = false)
	{
		_out.Clear();
		LastReadFailure = null;
		_replay = replay;
		Seen++;
		bool flag = declaredLen > 0 && body.Length < declaredLen;
		if (flag)
		{
			bool flag2;
			switch (opcode)
			{
			case 5:
			case 33:
			case 43:
			case 54:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag)
		{
			Truncated++;
			FailAtPrefix(opcode, body, "capture_end");
			return _out;
		}
		if (opcode switch
		{
			54 => ParseAutoAttack(body, timeMs), 
			43 => ParseSkillAttack(body, timeMs), 
			5 => ParseHitPointOther(body, timeMs), 
			33 => ParseUseSkill(body, timeMs), 
			32 => ParsePutUser(body, timeMs), 
			14 => ParsePutNpc(body, timeMs), 
			22 => ParseRemoveObject(body, timeMs), 
			15 => ParseWorld(body, timeMs), 
			1 => ParseSelf(body, timeMs), 
			91 => ParseMember(body, timeMs, alliance: false), 
			246 => ParseMember(body, timeMs, alliance: true), 
			25 => ParseSystemMessage(body, timeMs), 
			50 => ParseAbnormalEffect(body, timeMs), 
			185 => ParseDuel(body, timeMs), 
			26 => ParseInventoryInfo(body, timeMs), 
			29 => ParseInventoryUpdateItem(body, timeMs), 
			27 => ParseInventoryAddItem(body, timeMs), 
			135 => ParseGroupLoot(body, timeMs), 
			_ => true, 
		})
		{
			Parsed++;
		}
		else
		{
			Unparsed++;
			if (LastReadFailure == null && Op.AffectsBossCapture(opcode))
			{
				FailAtPrefix(opcode, body, "packet_body");
			}
			lock (_unparsedByOpcode)
			{
				_unparsedByOpcode[opcode] = _unparsedByOpcode.GetValueOrDefault(opcode) + 1;
			}
		}
		return _out;
	}

	private bool ParseAutoAttack(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 26)
		{
			return false;
		}
		uint num = U32(b, 5);
		uint num2 = U32(b, 14);
		byte hp = b[18];
		uint attackType = U32(b, 20);
		bool flag = AttackTypeWide.Contains(attackType);
		byte autoSpellStatus = flag ? (byte)(attackType & 0x1F) : (byte)0;
		if (flag)
		{
			Br54Wide++;
		}
		int num3 = (flag ? 36 : 24);
		if (num3 >= b.Length)
		{
			return FailRead("attack_hit_count", num3, num2);
		}
		int num4 = b[num3];
		switch (num4)
		{
		default:
			return FailRead("attack_hit_count", num3, num2);
		case 2:
		case 3:
		case 4:
		case 5:
		case 6:
		case 7:
		case 8:
		case 9:
		case 10:
		case 11:
		case 12:
		case 13:
		case 14:
		case 15:
		case 16:
		case 17:
		case 18:
		case 19:
		case 20:
		case 21:
		case 22:
		case 23:
		case 24:
		case 25:
		case 26:
		case 27:
		case 28:
		case 29:
		case 30:
		case 31:
		case 32:
			Br54MultiHit++;
			break;
		case 1:
			break;
		}
		int num5 = num3 + 1;
		for (int i = 0; i < num4; i++)
		{
			if (num5 + 6 > b.Length)
			{
				return FailRead("attack_hit", num5, num2);
			}
			int num6 = I32(b, num5);
			sbyte s = (sbyte)b[num5 + 4];
			byte item = b[num5 + 5];
			num5 += 6;
			if (HitTypeAdd28.Contains(item))
			{
				if (num5 + 28 > b.Length)
				{
					return FailRead("attack_reflection", num5, num2);
				}
				int num7 = I32(b, num5 + 12);
				ushort num8 = U16(b, num5 + 16);
				num5 += 28;
				if (num8 != 0 && num7 > 0)
				{
					_out.Add(CombatEvent.Hit(t, num2, num, num7, num8, AttackStatus.None, byte.MaxValue));
					Hits++;
				}
			}
			if (HitTypeAdd12.Contains(item))
			{
				if (num5 + 12 > b.Length)
				{
					return FailRead("attack_extension", num5, num2);
				}
				num5 += 12;
			}
			if (num6 < 0 || num6 > 10000000)
			{
				return FailRead("attack_damage", num5, num2);
			}
			byte reportedHp = (num6 == 0 && hp == 0) ? byte.MaxValue : hp;
			_out.Add(CombatEvent.Hit(t, num, num2, num6, 0, AttackStatusCodec.Parse(s), reportedHp, (i == 0) ? autoSpellStatus : (byte)0));
			Hits++;
		}
		if (num5 + 1 != b.Length)
		{
			uint[] array = (from combatEvent in _out
				select combatEvent.TargetId into id
				where id != 0
				select id).Distinct().ToArray();
			_out.Clear();
			int offset = num5 + 1;
			uint[] targets = array;
			return FailRead("attack_body_length", offset, 0u, null, targets);
		}
		return true;
	}

	private bool ParseSkillAttack(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 29)
		{
			return false;
		}
		int num = 5;
		uint src = U32(b, num);
		num += 4;
		byte b2 = b[num];
		num++;
		uint num2;
		if (b2 == 0)
		{
			num2 = U32(b, num);
			num += 4;
		}
		else
		{
			num2 = 0u;
			num += 12;
			Br43TargetAbsent++;
		}
		if (num + 12 > b.Length)
		{
			return FailRead("skill_header", num, num2, (num + 2 <= b.Length) ? new ushort?(U16(b, num)) : ((ushort?)null));
		}
		ushort num3 = U16(b, num);
		num += 2;
		num++;
		num += 4;
		num += 2;
		num++;
		num++;
		if (num >= b.Length)
		{
			return FailRead("skill_cast_type", num, num2, num3);
		}
		byte b3 = b[num];
		num++;
		if (b3 == 2)
		{
			num += 8;
			Br43CastType2++;
		}
		if (num >= b.Length)
		{
			return FailRead("skill_hit_header", num, num2, num3);
		}
		byte b4 = b[num];
		num++;
		if (((uint)(b4 - 1) <= 3u || b4 == 6) ? true : false)
		{
			num += 13;
			Br43Header++;
		}
		if (num + 2 > b.Length)
		{
			return FailRead("skill_hit_count", num, num2, num3);
		}
		int num4 = U16(b, num);
		num += 2;
		switch (num4)
		{
		default:
			return FailRead("skill_hit_count", num - 2, num2, num3);
		case 2:
		case 3:
		case 4:
		case 5:
		case 6:
		case 7:
		case 8:
		case 9:
		case 10:
		case 11:
		case 12:
		case 13:
		case 14:
		case 15:
		case 16:
		case 17:
		case 18:
		case 19:
		case 20:
		case 21:
		case 22:
		case 23:
		case 24:
		case 25:
		case 26:
		case 27:
		case 28:
		case 29:
		case 30:
		case 31:
		case 32:
		case 33:
		case 34:
		case 35:
		case 36:
		case 37:
		case 38:
		case 39:
		case 40:
		case 41:
		case 42:
		case 43:
		case 44:
		case 45:
		case 46:
		case 47:
		case 48:
		case 49:
		case 50:
		case 51:
		case 52:
		case 53:
		case 54:
		case 55:
		case 56:
		case 57:
		case 58:
		case 59:
		case 60:
		case 61:
		case 62:
		case 63:
		case 64:
			Br43MultiHit++;
			break;
		case 1:
			break;
		}
		bool flag = NonDamageSkills.Contains(num3);
		int count = _out.Count;
		for (int i = 0; i < num4; i++)
		{
			if (num + 10 > b.Length)
			{
				uint target = ((num + 4 <= b.Length) ? U32(b, num) : ((num4 == 1) ? num2 : 0u));
				return FailRead("skill_hit_header", num, target, num3);
			}
			uint num5 = U32(b, num);
			num += 4;
			num++;
			byte hp = b[num];
			num++;
			num++;
			byte item = b[num];
			num++;
			byte item2 = b[num];
			num++;
			if (B3Add12.Contains(item))
			{
				num += 12;
				Br43B3Add12++;
			}
			else if (B3Add1.Contains(item))
			{
				num++;
				Br43B3Add1++;
			}
			else if (B7Add12.Contains(item2))
			{
				num += 12;
				Br43B7Add12++;
			}
			num += 3;
			if (num + 1 > b.Length)
			{
				return FailRead("skill_effect_count", num, num5, num3);
			}
			int num6 = b[num];
			num++;
			if (num6 > 64)
			{
				return FailRead("skill_effect_count", num - 1, num5, num3);
			}
			if (num6 > 1)
			{
				Br43MultiSub++;
			}
			int num7 = 0;
			int num8 = 0;
			AttackStatus attackStatus = AttackStatus.None;
			for (int j = 0; j < num6; j++)
			{
				if (num + 7 > b.Length)
				{
					return FailRead("skill_effect", num, num5, num3);
				}
				byte b5 = b[num];
				num++;
				int num9 = I32(b, num);
				num += 4;
				sbyte s = (sbyte)b[num];
				num++;
				byte item3 = b[num];
				num++;
				if (HitTypeAdd28.Contains(item3))
				{
					if (num + 28 > b.Length)
					{
						return FailRead("skill_effect_extension", num, num5, num3);
					}
					num += 28;
					Br43Sub28++;
				}
				if (HitTypeAdd12.Contains(item3))
				{
					if (num + 12 > b.Length)
					{
						return FailRead("skill_effect_extension", num, num5, num3);
					}
					num += 12;
					Br43Sub12++;
				}
				attackStatus |= AttackStatusCodec.Parse(s);
				if (b5 == 1)
				{
					continue;
				}
				if (num9 > 0)
				{
					if (!flag)
					{
						num7 += num9;
					}
				}
				else
				{
					num8 += -num9;
				}
			}
			if (num8 > 0)
			{
				_out.Add(CombatEvent.Healed(t, src, num5, num8, num3, hp));
			}
			if (num7 > 0 || num8 == 0)
			{
				byte reportedHp = (num7 == 0 && hp == 0) ? byte.MaxValue : hp;
				_out.Add(CombatEvent.Hit(t, src, num5, num7, num3, attackStatus, reportedHp, item));
				Hits++;
			}
		}
		if (num != b.Length)
		{
			uint[] targets = (from combatEvent in _out.Skip(count)
				select combatEvent.TargetId into id
				where id != 0
				select id).Distinct().ToArray();
			_out.RemoveRange(count, _out.Count - count);
			return FailRead("skill_body_length", num, 0u, num3, targets);
		}
		return true;
	}

	private bool ParseHitPointOther(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 17)
		{
			return false;
		}
		uint num = U32(b, 5);
		int num2 = I32(b, 9);
		byte b2 = b[13];
		byte hp = b[14];
		ushort skill = U16(b, 15);
		ushort logId = (ushort)((b.Length >= 19) ? U16(b, 17) : 0);
		if (b2 > 19)
		{
			return true;
		}
		if (num2 == 0)
		{
			if (hp > 0 && hp <= 100)
			{
				_out.Add(CombatEvent.Hp(t, num, hp));
			}
			return true;
		}
		if (num2 < 0)
		{
			_out.Add(CombatEvent.Dot(t, num, -num2, skill, hp, logId));
		}
		else
		{
			_out.Add(CombatEvent.Healed(t, 0u, num, num2, skill, hp));
		}
		return true;
	}

	private bool ParseUseSkill(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 13)
		{
			return false;
		}
		uint src = U32(b, 5);
		ushort num = U16(b, 9);
		byte b2 = b[12];
		int num2 = 13;
		uint num3 = 0u;
		if ((b2 == 0 || (uint)(b2 - 3) <= 1u || b2 == 198) ? true : false)
		{
			if (num2 + 4 > b.Length)
			{
				return FailRead("cast_target", num2, 0u, num);
			}
			num3 = U32(b, num2);
			num2 += 4;
		}
		else
		{
			switch (b2)
			{
			case 1:
				num2 += 12;
				break;
			case 2:
				num2 += 44;
				break;
			}
		}
		num2 += 8;
		if (num2 != b.Length)
		{
			return FailRead("cast_body_length", num2, num3, num);
		}
		_out.Add(CombatEvent.CastStart(t, src, num3, num));
		return true;
	}

	private bool ParsePutUser(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 21)
		{
			return false;
		}
		uint id = U32(b, 17);
		uint model = ((b.Length >= 25) ? U32(b, 21) : 0u);
		float x = F32(b, 5);
		float y = F32(b, 9);
		float z = F32(b, 13);
		string name = ReadUtf16(b, 53);
		PlayerClass playerClass = (PlayerClass)((b.Length > 40) ? b[40] : byte.MaxValue);
		ushort level = (ushort)((b.Length > 52) ? b[52] : 0);
		byte b2 = ((b.Length > 39) ? b[39] : byte.MaxValue);
		if (b2 > 1)
		{
			b2 = byte.MaxValue;
		}
		if (!Enum.IsDefined(playerClass))
		{
			playerClass = PlayerClass.Unknown;
		}
		byte b3 = 0;
		for (int i = 0; i + 4 <= b.Length; i++)
		{
			uint num = U32(b, i);
			if (num >= 168000000 && num < 169000000 && GodstoneElement.TryGetValue(num, out var value))
			{
				b3 |= value;
			}
		}
		_out.Add(CombatEvent.Player(t, id, name, model, x, y, z, playerClass, level, b3, b2, _replay, byte.MaxValue));
		return true;
	}

	private bool ParsePutNpc(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 25)
		{
			return false;
		}
		float x = F32(b, 5);
		float y = F32(b, 9);
		float z = F32(b, 13);
		uint id = U32(b, 17);
		uint templateId = U32(b, 21);
		uint owner = 0u;
		if (b.Length >= 52)
		{
			uint num = U32(b, 48);
			if (num >> 24 == 2)
			{
				owner = num;
			}
		}
		byte hpPct = byte.MaxValue;
		bool isDeadState = b.Length >= 32 && (U16(b, 30) & 7) == 7;
		if (b.Length >= 55)
		{
			int off = 52;
			while (off + 2 <= b.Length && (b[off] != 0 || b[off + 1] != 0))
			{
				off += 2;
			}
			off += 2;
			if (off < b.Length)
			{
				hpPct = b[off];
			}
		}
		if (isDeadState)
		{
			hpPct = 0;
		}
		_out.Add(CombatEvent.Npc(t, id, templateId, owner, x, y, z, _replay, hpPct));
		return true;
	}

	private bool ParseRemoveObject(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 9)
		{
			return false;
		}
		_out.Add(CombatEvent.Remove(t, U32(b, 5)));
		return true;
	}

	private bool ParseMember(ReadOnlySpan<byte> b, long t, bool alliance)
	{
		if (b.Length < 65)
		{
			return false;
		}
		uint teamId = U32(b, 5);
		uint num = U32(b, 9);
		if (num >> 24 != 2)
		{
			return true;
		}
		if (b[64] == 0)
		{
			_out.Add(CombatEvent.MemberLeft(t, num, teamId, alliance));
			return true;
		}
		_out.Add(CombatEvent.Member(t, num, teamId, alliance));
		int maxHp = I32(b, 13);
		int curHp = I32(b, 17);
		if (maxHp >= 500 && maxHp <= 2_000_000 && curHp >= 0 && curHp <= maxHp + 50_000)
		{
			byte hpPct = (curHp <= 0) ? (byte)0 : (byte)Math.Clamp((int)Math.Round(100.0 * curHp / maxHp), 1, 100);
			_out.Add(CombatEvent.Hp(t, num, hpPct));
		}
		return true;
	}

	private bool ParseSelf(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 9)
		{
			return false;
		}
		uint num = U32(b, 5);
		if (num == 0 || (num & 0x80000000u) != 0)
		{
			return false;
		}
		_out.Add(CombatEvent.Self(t, num));
		return true;
	}

	private bool ParseWorld(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 30)
		{
			return false;
		}
		uint d0 = U32(b, 5);
		uint d1 = U32(b, 9);
		uint d2 = U32(b, 13);
		int personal = ((b.Length > 17) ? b[17] : 0);
		static bool LooksLikeMapId(uint id) => id >= 100_000_000u && id < 1_000_000_000u;
		uint mapId;
		if (LooksLikeMapId(d1) && !LooksLikeMapId(d0))
		{
			mapId = d1;
		}
		else if (LooksLikeMapId(d0))
		{
			mapId = d0;
		}
		else if (LooksLikeMapId(d1))
		{
			mapId = d1;
		}
		else
		{
			uint unmasked0 = d0 & 0x7FFFFFFFu;
			uint unmasked1 = d1 & 0x7FFFFFFFu;
			mapId = LooksLikeMapId(unmasked1) ? unmasked1 : (LooksLikeMapId(unmasked0) ? unmasked0 : d0);
		}
		uint instanceKey = (d2 != 0) ? d2 : ((d0 != mapId) ? d0 : 0u);
		byte heading = (b.Length > 30 && b[30] < 120) ? b[30] : byte.MaxValue;
		_out.Add(CombatEvent.World(t, mapId, F32(b, 18), F32(b, 22), F32(b, 26), _replay, personal, instanceKey, d0, d1, heading));
		return true;
	}

	private bool ParseSystemMessage(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 17)
		{
			return false;
		}
		uint code = U32(b, 11);
		int num = b[15];
		int i = 16;
		string text = null;
		string text2 = null;
		int value = 0;
		bool flag = false;
		for (int j = 0; j < num; j++)
		{
			if (i + 2 <= b.Length && b[i] == 36 && b[i + 1] == 0)
			{
				if (i + 8 > b.Length)
				{
					return false;
				}
				i += 8;
				Br25Desc++;
				continue;
			}
			int num2 = i;
			for (; i + 2 <= b.Length && (b[i] != 0 || b[i + 1] != 0); i += 2)
			{
			}
			if (i + 2 > b.Length)
			{
				return false;
			}
			string text3 = Encoding.Unicode.GetString(b.Slice(num2, i - num2));
			i += 2;
			Br25Str++;
			if (!flag && int.TryParse(text3, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				value = result;
				flag = true;
			}
			else if (text == null)
			{
				text = text3;
			}
			else if (text2 == null)
			{
				text2 = text3;
			}
		}
		if (i >= b.Length)
		{
			return false;
		}
		if (b[i++] == 1)
		{
			for (; i + 2 <= b.Length && (b[i] != 0 || b[i + 1] != 0); i += 2)
			{
			}
			if (i + 2 > b.Length)
			{
				return false;
			}
			i += 2;
		}
		if (i != b.Length)
		{
			return false;
		}
		_out.Add(CombatEvent.SysMsg(t, code, text, text2, value));
		return true;
	}

	private static bool TrailingCount(ReadOnlySpan<byte> b, int blobStart, int blobLen, out long count)
	{
		count = 1L;
		int num = blobStart + blobLen;
		if (blobLen < 32 || num > b.Length)
		{
			return false;
		}
		int num2 = num - 32;
		if (b[num2] != 0 || b[num2 + 11] != 0 || b[num2 + 12] != 0)
		{
			return false;
		}
		long num3 = I64(b, num2 + 3);
		if (num3 < 0)
		{
			return false;
		}
		count = num3;
		return true;
	}

	private static bool ReadItemName(ReadOnlySpan<byte> b, ref int offset, out uint nameId, out string? name)
	{
		nameId = 0u;
		name = null;
		if (offset + 2 > b.Length)
		{
			return false;
		}
		if (U16(b, offset) == 36)
		{
			if (offset + 8 > b.Length || U16(b, offset + 6) != 0)
			{
				return false;
			}
			nameId = U32(b, offset + 2);
			offset += 8;
			return true;
		}
		int num = offset;
		while (offset + 2 <= b.Length && U16(b, offset) != 0)
		{
			offset += 2;
		}
		if (offset + 2 > b.Length)
		{
			return false;
		}
		Encoding unicode = Encoding.Unicode;
		int num2 = num;
		name = unicode.GetString(b.Slice(num2, offset - num2));
		offset += 2;
		return true;
	}

	private bool ParseInventoryInfo(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 11)
		{
			return true;
		}
		int num = U16(b, 9);
		int num2 = 11;
		for (int i = 0; i < num; i++)
		{
			if (num2 + 8 > b.Length)
			{
				Br26Clipped++;
				break;
			}
			int offset = num2 + 8;
			if (!ReadItemName(b, ref offset, out uint _, out string _) || offset + 2 > b.Length)
			{
				Br26Clipped++;
				break;
			}
			int num3 = U16(b, offset);
			offset += 2;
			if (offset + num3 + 3 > b.Length)
			{
				Br26Clipped++;
				break;
			}
			uint itemId = U32(b, num2);
			uint num4 = U32(b, num2 + 4);
			bool flag = TrailingCount(b, offset, num3, out var count);
			if (num4 == 182400001)
			{
				if (flag)
				{
					_out.Add(CombatEvent.Kinah(t, itemId, count, 0, listing: true, _replay));
					Br26Kinah++;
				}
			}
			else
			{
				_out.Add(CombatEvent.ItemListed(t, itemId, num4, count, _replay));
				Br26Items++;
			}
			num2 = offset + num3 + 3;
		}
		return true;
	}

	private bool ParseGroupLoot(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length != 38)
		{
			return false;
		}
		_out.Add(CombatEvent.LootRoll(t, U32(b, 25), (int)U32(b, 9), U32(b, 17), U32(b, 30), U32(b, 34)));
		Br135Roll++;
		return true;
	}

	private bool ParseInventoryAddItem(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 9)
		{
			return false;
		}
		int addType = U16(b, 5);
		int num = U16(b, 7);
		int num2 = 9;
		for (int i = 0; i < num; i++)
		{
			if (num2 + 8 > b.Length)
			{
				Br27Odd++;
				break;
			}
			int offset = num2 + 8;
			if (!ReadItemName(b, ref offset, out uint _, out string _) || offset + 2 > b.Length)
			{
				Br27Odd++;
				break;
			}
			int num3 = U16(b, offset);
			offset += 2;
			bool flag = offset + num3 + 3 <= b.Length;
			long count = 1L;
			if (flag)
			{
				TrailingCount(b, offset, num3, out count);
			}
			_out.Add(_replay ? CombatEvent.ItemListed(t, U32(b, num2), U32(b, num2 + 4), count, replay: true) : CombatEvent.ItemAdd(t, U32(b, num2), U32(b, num2 + 4), count, addType));
			Br27Items++;
			if (!flag)
			{
				Br27Odd++;
				break;
			}
			num2 = offset + num3 + 3;
		}
		return true;
	}

	private bool ParseInventoryUpdateItem(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 11)
		{
			return false;
		}
		int offset = 9;
		if (!ReadItemName(b, ref offset, out uint nameId, out string name) || offset + 2 > b.Length)
		{
			return false;
		}
		int num = U16(b, offset);
		offset += 2;
		bool flag = offset + num + 2 == b.Length;
		long count = 1L;
		bool flag2 = flag && TrailingCount(b, offset, num, out count);
		if (nameId == 1403355)
		{
			if (!flag2)
			{
				return false;
			}
			_out.Add(CombatEvent.Kinah(t, U32(b, 5), count, U16(b, offset + num), listing: false, _replay));
			Br29Kinah++;
			return true;
		}
		if (!flag2)
		{
			return true;
		}
		_out.Add(CombatEvent.ItemStack(t, U32(b, 5), nameId, count, U16(b, offset + num), name, _replay));
		Br29Stack++;
		return true;
	}

	private bool ParseAbnormalEffect(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 25)
		{
			return false;
		}
		uint effected = U32(b, 5);
		int num = b[9];
		int num2 = U16(b, 23);
		if (25 + num2 * num switch
		{
			1 => 8, 
			2 => 12, 
			_ => 3, 
		} != b.Length)
		{
			return false;
		}
		switch (num)
		{
		case 2:
			Br50Type2++;
			break;
		case 1:
			Br50Type1++;
			break;
		default:
			Br50Other++;
			break;
		}
		if (num == 2)
		{
			_out.Add(CombatEvent.EffectList(t, effected, num2));
			int num3 = 25;
			int num4 = 0;
			while (num4 < num2)
			{
				_out.Add(CombatEvent.Effect(t, effected, U32(b, num3), U16(b, num3 + 4), I32(b, num3 + 8)));
				num4++;
				num3 += 12;
			}
			return true;
		}
		if (num == 1)
		{
			_out.Add(CombatEvent.EffectList(t, effected, num2));
			int num3 = 25;
			int num4 = 0;
			while (num4 < num2)
			{
				_out.Add(CombatEvent.Effect(t, effected, 0u, U16(b, num3), I32(b, num3 + 4)));
				num4++;
				num3 += 8;
			}
			return true;
		}
		return true;
	}

	private bool ParseDuel(ReadOnlySpan<byte> b, long t)
	{
		if (b.Length < 6)
		{
			return false;
		}
		if (b[5] != 1)
		{
			if (b[5] == 0 && b.Length >= 10)
			{
				uint oppId = U32(b, 6);
				_out.Add(CombatEvent.DuelStarted(t, oppId));
			}
			Br185Other++;
			return true;
		}
		if (b.Length < 13)
		{
			return false;
		}
		byte b2 = b[6];
		if (b2 > 2)
		{
			return false;
		}
		int i;
		for (i = 11; i + 2 <= b.Length && (b[i] != 0 || b[i + 1] != 0); i += 2)
		{
		}
		if (i + 2 != b.Length)
		{
			return false;
		}
		string opponent = Encoding.Unicode.GetString(b.Slice(11, i - 11));
		Br185Result++;
		_out.Add(CombatEvent.Duel(t, b2, opponent));
		return true;
	}

	private static string? ReadUtf16(ReadOnlySpan<byte> b, int off)
	{
		if (off + 2 > b.Length)
		{
			return null;
		}
		int i = off;
		int num = 0;
		for (; i + 2 <= b.Length; i += 2)
		{
			if (num >= 32)
			{
				break;
			}
			char c = (char)(b[i] | (b[i + 1] << 8));
			if (c == '\0')
			{
				break;
			}
			if (!char.IsLetterOrDigit(c) && c != ' ' && c != '\'' && c != '-')
			{
				return null;
			}
			num++;
		}
		if (num < 2 || i + 2 > b.Length || b[i] != 0 || b[i + 1] != 0)
		{
			return null;
		}
		return Encoding.Unicode.GetString(b.Slice(off, num * 2));
	}

	private static uint U32(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(o, 4));
	}

	private static int I32(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(b.Slice(o, 4));
	}

	private static ushort U16(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(o, 2));
	}

	private static long I64(ReadOnlySpan<byte> b, int o)
	{
		return BinaryPrimitives.ReadInt64LittleEndian(b.Slice(o, 8));
	}

	private static float F32(ReadOnlySpan<byte> b, int o)
	{
		return BitConverter.Int32BitsToSingle(I32(b, o));
	}
}
