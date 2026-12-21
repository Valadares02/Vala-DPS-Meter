using System.Collections.Generic;

namespace AionDps.Core.Export;

public sealed class ExportFight
{
	public bool Uncertain;

	public MeterMode Mode;

	public bool Healing
	{
		get => Mode == MeterMode.Healing;
		set
		{
			if (value)
			{
				Mode = MeterMode.Healing;
			}
			else if (Mode == MeterMode.Healing)
			{
				Mode = MeterMode.Damage;
			}
		}
	}

	public string Title = "";

	public string? Subset;

	public long DurationMs;

	public long TotalDamage;

	public double RaidDps;

	public List<ExportActor> Actors = new List<ExportActor>();
}
