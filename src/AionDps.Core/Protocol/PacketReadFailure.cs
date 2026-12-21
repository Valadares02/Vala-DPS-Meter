namespace AionDps.Core.Protocol;

internal sealed record PacketReadFailure(string Stage, int Offset, ushort? SkillId, uint[] TargetIds);
