using System;
using System.Collections.Generic;

namespace AionDps.Core.Engine;

public sealed class LootRollRow
{
	public string Time = "";

	public string Mob = "";

	public IReadOnlyList<LootRollEntry> Entries = Array.Empty<LootRollEntry>();

	public bool Done;

	public bool AllPassed;

	public bool MeWon;
}
