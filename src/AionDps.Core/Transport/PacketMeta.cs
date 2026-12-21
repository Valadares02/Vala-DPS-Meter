namespace AionDps.Core.Transport;

public readonly struct PacketMeta(long seq, long qpc, uint tickMs, int bodyLen, ushort opcode, ushort encOpcode, byte linkType, byte flags)
{
	public readonly long Seq = seq;

	public readonly long Qpc = qpc;

	public readonly uint TickMs = tickMs;

	public readonly int BodyLen = bodyLen;

	public readonly ushort Opcode = opcode;

	public readonly ushort EncOpcode = encOpcode;

	public readonly byte LinkType = linkType;

	public readonly byte Flags = flags;

	public bool Truncated => (Flags & 4) != 0;

	public bool HeaderSane => (Flags & 2) != 0;

	public bool IsReplay => (Flags & 8) != 0;
}
