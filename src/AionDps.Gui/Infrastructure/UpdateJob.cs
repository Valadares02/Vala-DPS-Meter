namespace AionDps.Gui.Infrastructure;

internal sealed record UpdateJob(string Target, string TargetHash, int ParentId, long ParentStartTicks);
