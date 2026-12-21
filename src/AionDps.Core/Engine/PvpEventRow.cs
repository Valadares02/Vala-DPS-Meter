using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public sealed class PvpEventRow
{
	public string Time = "";

	public bool IsKill;

	public string Other = "";

	public PlayerClass OtherClass = PlayerClass.Unknown;
}
