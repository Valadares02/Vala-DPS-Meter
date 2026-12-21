namespace AionDps.Core.Engine;

public readonly record struct BossAttemptDecision(string Reason, int EncounterIndex, long TimeMs, uint BossTemplateId, uint TargetId, uint? NextTargetId, int PhaseCount, bool DeathObserved);
