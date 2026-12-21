namespace AionDps.Core.Engine;

public readonly record struct UnassignedHeal(long TimeMs, uint SourceId, uint TargetId, ushort SkillId, int Amount, HealingAssignment Reason);
