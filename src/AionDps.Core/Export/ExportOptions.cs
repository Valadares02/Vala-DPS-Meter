using AionDps.Core.Model;

namespace AionDps.Core.Export;

public sealed class ExportOptions
{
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

	public bool PlayersOnly = true;

	public int MaxActors;

	public PlayerClass? ClassFilter;

	public byte? Race;
}
