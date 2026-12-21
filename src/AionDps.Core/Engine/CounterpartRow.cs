using System;
using System.Collections.Generic;
using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public sealed class CounterpartRow
{
	public uint Id;

	public string Name = "";

	public string Kind = "";

	public PlayerClass Class = PlayerClass.Unknown;

	public bool IsSelf;

	public bool InParty;

	public bool InAlliance;

	public byte Race = byte.MaxValue;

	public long Amount;

	public int Hits;

	public double CritPct;

	public int MaxHit;

	public int Avoided;

	public int Dodged;

	public int Parried;

	public int Blocked;

	public int Resisted;

	public int GodstoneProcs;

	public IReadOnlyList<SkillRow> Skills = Array.Empty<SkillRow>();
}
