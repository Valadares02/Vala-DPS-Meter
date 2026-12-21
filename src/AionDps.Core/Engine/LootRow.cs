using System;
using System.Collections.Generic;

namespace AionDps.Core.Engine;

public sealed class LootRow
{
	public uint TemplateId;

	public string Name = "";

	public byte Quality;

	public string Icon = "";

	public long Count;

	public long LastMs;

	public IReadOnlyList<LootLooter> Looters = Array.Empty<LootLooter>();

	public IReadOnlyList<LootRollRow> Rolls = Array.Empty<LootRollRow>();
}
