namespace AionDps.Core.Engine;

public readonly record struct LootRollEntry(string Name, int Value, bool Passed, bool IsMe, bool IsWinner);
