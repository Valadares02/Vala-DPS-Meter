namespace AionDps.Core.Engine;

public sealed class TimelineRow
{
	public int OffsetMs;

	public string Time = "";

	public ushort SkillId;

	public string Name = "";

	public string IconName = "";

	public int Damage;

	public bool Crit;

	public bool Miss;

	public bool IsCast;

	public string PetName = "";

	public string Target = "";

	public string Outcome = "";
}
