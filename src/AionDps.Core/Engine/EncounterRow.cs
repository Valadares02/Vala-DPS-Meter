using System;
using System.Collections.Generic;

namespace AionDps.Core.Engine;

public sealed class EncounterRow
{
	public DamageQuality Quality;

	public int Index;

	public uint TargetId;

	public bool IsLive;

	public FightCategory Category;

	public string Title = "";

	public long DurationMs;

	public long Damage;

	public long Healing;

	public double RaidDps;

	public string TopActor = "";

	public long TopActorDamage;

	public IReadOnlyList<ActorRow> Actors = Array.Empty<ActorRow>();
}
