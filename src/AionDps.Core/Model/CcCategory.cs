using System.Globalization;

namespace AionDps.Core.Model;

public enum CcCategory : byte
{
	None = 0,
	Fear = 1,
	Sleep = 2,
	Stun = 3,
	Paralyze = 4,
	Knockdown = 5,
	Knockback = 6,
	Spin = 7,
	AetherHold = 8,
	Pull = 9,
	Root = 10,
	Polymorph = 11,
	Silence = 12,
	Blind = 13,
	Bind = 14
}

public readonly record struct CcSkillInfo(CcCategory Category, bool IsGodstone, int DurationMs = 0);

public static class CcRules
{
	public static CcCategory ParseCategory(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return CcCategory.None;
		}
		return s.ToLowerInvariant() switch
		{
			"fear" => CcCategory.Fear,
			"sleep" => CcCategory.Sleep,
			"stun" => CcCategory.Stun,
			"paralyze" => CcCategory.Paralyze,
			"kd" => CcCategory.Knockdown,
			"kb" => CcCategory.Knockback,
			"spin" => CcCategory.Spin,
			"aerial" => CcCategory.AetherHold,
			"pull" => CcCategory.Pull,
			"root" => CcCategory.Root,
			"poly" => CcCategory.Polymorph,
			"silence" => CcCategory.Silence,
			"blind" => CcCategory.Blind,
			"bind" => CcCategory.Bind,
			_ => CcCategory.None
		};
	}

	public static bool IsMagicClass(PlayerClass cls)
	{
		return cls is PlayerClass.Mage
			or PlayerClass.Sorcerer
			or PlayerClass.Spiritmaster
			or PlayerClass.Priest
			or PlayerClass.Cleric
			or PlayerClass.Engineer
			or PlayerClass.Aethertech
			or PlayerClass.Gunner
			or PlayerClass.Artist
			or PlayerClass.Bard;
	}

	public static bool IsPhysicalClass(PlayerClass cls)
	{
		return cls is PlayerClass.Warrior
			or PlayerClass.Gladiator
			or PlayerClass.Templar
			or PlayerClass.Scout
			or PlayerClass.Assassin
			or PlayerClass.Ranger
			or PlayerClass.Chanter;
	}

	public static bool AppliesToTarget(CcCategory category, PlayerClass targetClass, EntityKind targetKind)
	{
		if (category == CcCategory.None)
		{
			return false;
		}
		if (category == CcCategory.Silence)
		{
			return IsMagicClass(targetClass);
		}
		if (category == CcCategory.Blind || category == CcCategory.Bind)
		{
			return IsPhysicalClass(targetClass);
		}
		return true;
	}

	public static string CategoryLabel(CcCategory category)
	{
		return category switch
		{
			CcCategory.Fear => "Fear",
			CcCategory.Sleep => "Sleep",
			CcCategory.Stun => "Stun",
			CcCategory.Paralyze => "Paralyze",
			CcCategory.Knockdown => "KD",
			CcCategory.Knockback => "KB",
			CcCategory.Spin => "Spin",
			CcCategory.AetherHold => "Aerial",
			CcCategory.Pull => "Pull",
			CcCategory.Root => "Root",
			CcCategory.Polymorph => "Poly",
			CcCategory.Silence => "Silence",
			CcCategory.Blind => "Blind",
			CcCategory.Bind => "Bind",
			_ => ""
		};
	}

	public static string FormatSeconds(long ms)
	{
		if (ms <= 0)
		{
			return "0.0s";
		}
		return ((double)ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "s";
	}

	public static CcCategory FromSpellStatus(byte spellStatus)
	{
		// Only low 5 bits encode Aion SpellStatus CC states (1=STUMBLE/KD, 2=STAGGER/KB, 4=OPENAERIAL, 8=CLOSEAERIAL, 16=SPIN).
		// High bits (32 / 0x20, 64 / 0x40) are non-CC hit/shield flags in SM_CASTSPELL_RESULT.
		byte low = (byte)(spellStatus & 0x1F);
		if (low == 0)
		{
			return CcCategory.None;
		}
		if ((low & 4) != 0)
		{
			return CcCategory.AetherHold;
		}
		if ((low & 1) != 0)
		{
			return CcCategory.Knockdown;
		}
		if ((low & 16) != 0)
		{
			return CcCategory.Spin;
		}
		if ((low & 2) != 0)
		{
			return CcCategory.Knockback;
		}
		return CcCategory.None;
	}

	public static int PriorityRank(CcCategory category)
	{
		return category switch
		{
			CcCategory.Stun => 1,
			CcCategory.Knockdown => 1,
			CcCategory.Knockback => 1,
			CcCategory.Spin => 1,
			CcCategory.AetherHold => 1,
			CcCategory.Fear => 0,
			CcCategory.Sleep => 2,
			CcCategory.Paralyze => 2,
			CcCategory.Polymorph => 2,
			CcCategory.Pull => 2,
			CcCategory.Root => 3,
			CcCategory.Silence => 3,
			CcCategory.Blind => 3,
			CcCategory.Bind => 3,
			_ => -1
		};
	}

	public static bool IsRank1(CcCategory category)
	{
		return PriorityRank(category) == 1;
	}

	public static bool IsGenericStatusSkill(ushort skillId)
	{
		return skillId is 8217 or 8218 or 8219 or 8223 or 8224 or 8225 or 8383;
	}

	public static int DefaultDurationMs(CcCategory category)
	{
		return category switch
		{
			CcCategory.Knockdown => 3000,
			CcCategory.AetherHold => 4000,
			CcCategory.Knockback => 1500,
			CcCategory.Spin => 2000,
			CcCategory.Pull => 1500,
			CcCategory.Stun => 2000,
			CcCategory.Paralyze => 5000,
			CcCategory.Silence => 6000,
			CcCategory.Blind => 8000,
			CcCategory.Bind => 4000,
			CcCategory.Root => 5000,
			CcCategory.Fear => 10000,
			CcCategory.Sleep => 10000,
			CcCategory.Polymorph => 8000,
			_ => 2000
		};
	}
}

public sealed class CcSkillStats
{
	public ushort SkillId;

	public CcCategory Category;

	public bool IsGodstone;

	public long TotalMs;

	public int Count;

	public long MaxMs;

	public readonly System.Collections.Generic.Dictionary<uint, (long TotalMs, int Count, long MaxMs)> ByTarget = new System.Collections.Generic.Dictionary<uint, (long, int, long)>(4);

	public void AddTarget(uint target, long durationMs)
	{
		if (target == 0)
		{
			return;
		}
		ByTarget.TryGetValue(target, out var cur);
		cur.TotalMs += durationMs;
		cur.Count++;
		if (durationMs > cur.MaxMs)
		{
			cur.MaxMs = durationMs;
		}
		ByTarget[target] = cur;
	}
}
