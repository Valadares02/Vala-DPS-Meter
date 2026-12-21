using System.Collections.Generic;

namespace AionDps.Core.Engine;

public sealed record CapturePacketWarning(string Opcode, string Fault, string Stage, int Offset, int CapturedLength, int DeclaredLength, ushort? SkillId, IReadOnlyList<uint> TargetIds, long Occurrences);
