using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public readonly record struct LootLooter(string Name, long Count, LootScope Scope, PlayerClass Class = PlayerClass.Unknown);
