namespace AionDps.Core.Engine;

public readonly record struct DamageQuality(long Confirmed, long Estimated, long Unassigned)
{
	public long Observed => Confirmed + Estimated + Unassigned;

	public bool IsCertain
	{
		get
		{
			if (Estimated == 0L)
			{
				return Unassigned == 0;
			}
			return false;
		}
	}

	public static DamageQuality operator +(DamageQuality a, DamageQuality b)
	{
		return new DamageQuality(a.Confirmed + b.Confirmed, a.Estimated + b.Estimated, a.Unassigned + b.Unassigned);
	}
}
