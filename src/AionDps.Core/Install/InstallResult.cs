using System.Collections.Generic;

namespace AionDps.Core.Install;

public sealed class InstallResult
{
	public bool Success { get; init; }

	public string Summary { get; init; } = "";

	public List<Step> Steps { get; } = new List<Step>();

	public bool AlreadyCurrent { get; init; }
}
