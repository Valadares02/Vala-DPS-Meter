namespace AionDps.Core.Engine;

public readonly record struct HealingMeasurement(long Observed, long? Effective = null, long? Overheal = null, long Estimated = 0L);
