using System;

namespace AionDps.Core.Engine;

public sealed class SessionRow
{
	public int Index;

	public long DurationMs;

	public long Damage;

	public int FightCount;

	public bool IsCurrent;

	public uint MapId;

	public string MapName = "";

	public DateTimeOffset StartedUtc;
}
