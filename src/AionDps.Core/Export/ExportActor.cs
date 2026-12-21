using AionDps.Core.Model;

namespace AionDps.Core.Export;

public sealed class ExportActor
{
	public string Name = "";

	public long Damage;

	public double Dps;

	public double Share;

	public double CritPct;

	public PlayerClass Class = PlayerClass.Unknown;

	public int Kills;

	public int Deaths;

	public byte Race = byte.MaxValue;

	public int CcCount;

	public int GodstoneCcProcs;
}
