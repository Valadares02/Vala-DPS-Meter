namespace AionDps.Core.Protocol;

public static class AttackStatusCodec
{
	public static AttackStatus Parse(sbyte s)
	{
		if (s < 0)
		{
			if (s == -54 || s == -37)
			{
				return AttackStatus.Critical;
			}
			return ((s > -54) ? (s + 47) : (s + 64)) switch
			{
				0 => AttackStatus.Dodge | AttackStatus.Critical, 
				2 => AttackStatus.Parry | AttackStatus.Critical, 
				4 => AttackStatus.Block | AttackStatus.Critical, 
				6 => AttackStatus.Resist | AttackStatus.Critical, 
				_ => AttackStatus.None, 
			};
		}
		switch (s)
		{
		case 0:
		case 1:
			return AttackStatus.Dodge;
		case 2:
		case 3:
			return AttackStatus.Parry;
		case 4:
		case 5:
			return AttackStatus.Block;
		case 6:
		case 7:
			return AttackStatus.Resist;
		default:
			return AttackStatus.None;
		}
	}

	public static bool IsCritical(sbyte s)
	{
		return (Parse(s) & AttackStatus.Critical) != 0;
	}

	public static bool IsAvoided(AttackStatus st)
	{
		return (st & (AttackStatus.Dodge | AttackStatus.Parry | AttackStatus.Resist)) != 0;
	}
}
